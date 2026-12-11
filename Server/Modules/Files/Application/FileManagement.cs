using ConsoleKit.Tenancy;
using ConsoleKit.Identity;
using Microsoft.AspNetCore.DataProtection;
using static ConsoleKit.Files.FileAssetRepository;
using System.Security.Claims;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Files;

// 协调文件元数据和存储对象的生命周期，上传完成后才允许下载。
static class FileManagement {
    /// <summary>从已认证请求提取账号标识。</summary>
    /// <param name="h">承载本次请求、响应和已认证主体的 HTTP 上下文。</param>
    /// <returns>NameIdentifier 声明值；缺失时为空字符串。</returns>
    static string Uid(HttpContext h)=>h.User.FindFirstValue(ClaimTypes.NameIdentifier)??"";
    /// <summary>构造存储服务不可用的响应。</summary>
    /// <returns>HTTP 503。</returns>
    static IResult Failure()=>ApiContract.Error(503,"文件存储暂时不可用。","files.storage_unavailable");
    /// <summary>按成员文件数据范围分页，并使用相同可见范围计算用量。</summary>
    /// <param name="h">承载本次请求、响应和已认证主体的 HTTP 上下文。</param>
    /// <param name="t">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="query">文件名、日期区间、页码及页大小。</param>
    /// <param name="db">提供应用数据库连接、事务相关配置和持久化服务。</param>
    /// <param name="providers">已验证并注册的租户文件存储实现及其限额。</param>
    /// <returns>当前页文件及各行删除权限，并附存储提供程序、配额和可见范围内的用量。</returns>
    public static IResult List(HttpContext h,string t,PageQuery query,Store db,StorageProviders providers){
        using var c=db.Open();
        var a=Gate(c,null,t,Uid(h),h);if(a is null)return Results.NotFound();
        if(!a.Can("files"))return Results.StatusCode(403);
        if(ApiContract.ValidatePage(query) is { } invalid)return invalid;
        var scope=ResolveDataScope(c,null,a,"files");
        var (rows,usage)=FileAssetRepository.List(c,scope,query);
        var deletion=ResolveDataScope(c,null,a.ForOperation("deleteFile"),"files",true);
        var upload=ResolveDataScope(c,null,a.ForOperation("uploadFile"),"files",true);
        var items=rows.Select(row=>new{id=row.Id,name=row.Name,provider=row.Provider,size=row.Bytes,
            createdAt=row.Created,canDelete=deletion.ForRow(t,row.Actor,row.Department),
            isImage=IsImageFile(row.Name),protectedUrl=$"/api/t/{Uri.EscapeDataString(t)}/files/{Uri.EscapeDataString(row.Id)}/download"}).ToArray();
        return ApiContract.Page(items,query,new{
            providers=providers.Names,defaultProvider=providers.Default,maxFileBytes=providers.MaxFileBytes,quotaBytes=providers.QuotaBytes,
            usageBytes=usage,usageIsScoped=!scope.All,editable=deletion.Allowed||upload.Allowed,
            canUpload=upload.ForRow(t,a.User,upload.ActorDepartment)});
    }
    /// <summary>验证配额与写权限后暂存元数据，再保存对象并确认 ready。失败时按数据库状态决定补偿，保护已经提交的文件。</summary>
    /// <param name="h">承载本次请求、响应和已认证主体的 HTTP 上下文。</param>
    /// <param name="t">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="db">提供应用数据库连接、事务相关配置和持久化服务。</param>
    /// <param name="providers">已验证并注册的租户文件存储实现及其限额。</param>
    /// <returns>成功返回 201、公开资产信息和下载地址；权限变更或存储失败返回对应错误。</returns>
    public static async Task<IResult> Upload(HttpContext h,string t,Store db,StorageProviders providers){
        var uid=Uid(h);
        using(var c=db.Open()){
            var gate=Gate(c,null,t,uid,h);
            if(gate is null)return Results.NotFound();
            var scope=ResolveDataScope(c,null,gate,"files",true);
            if(!scope.ForRow(t,uid,scope.ActorDepartment))return Results.StatusCode(403);
        }
        var form=await UploadForm.Read(h,providers.MaxFileBytes,h.RequestAborted);
        if(form is null)return UploadForm.Invalid(providers.MaxFileBytes);
        var file=form.Files[0];
        var name=FileRules.Name(file.FileName);
        if(name is null)return ApiContract.Error(400,"文件名无效或超过 150 字符。","files.invalid_filename");
        var selected=form["provider"].ToString();
        if(selected.Length==0)selected=providers.Default;
        if(providers.Get(selected) is not { } adapter)return ApiContract.Error(400,"不支持所选存储提供商。","files.unsupported_storage_provider");
        var asset=new FileAsset(t,Key(),selected,name,file.Length,Now(),uid,"uploading");
        using(var c=db.Open())using(var tx=c.BeginTransaction()){
            Lock(c,tx,"tenant:"+t);
            var a=Gate(c,tx,t,uid,h);
            if(a is null)return Results.NotFound();
            var scope=ResolveDataScope(c,tx,a,"files",true);
            if(!scope.ForRow(t,uid,scope.ActorDepartment))return Results.StatusCode(403);
            if(Usage(c,tx,t)>providers.QuotaBytes-asset.Size)
                return ApiContract.Error(413,"文件将超过该租户的存储配额。","files.storage_quota_exceeded");
            FileAssetRepository.Insert(c,tx,asset);
            tx.Commit();
        }
        try{
            await using var source=file.OpenReadStream();
            await adapter.Save(asset,source,h.RequestAborted);
            using var c=db.Open();using var tx=c.BeginTransaction();
            Lock(c,tx,"tenant:"+t);
            var current=Gate(c,tx,t,uid,h);
            var scope=current is null?null:ResolveDataScope(c,tx,current,"files",true);
            if(scope is null||!scope.ForRow(t,uid,scope.ActorDepartment))throw new ScopeChangedException();
            if(Transition(Orm(c,tx),t,asset.Id,"uploading","ready")!=1)
                throw new IOException("Upload claim disappeared.");
            Audit(c,tx,t,uid,"files.upload",asset.Id);tx.Commit();
        }catch(Exception e){
            var log=h.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("ConsoleKit.Files");
            log.LogWarning("Upload failed for {Provider} ({FailureType})",asset.Provider,e.GetType().Name);
            // A lost commit acknowledgement may leave a ready row. Claim only an unfinished upload.
            using(var c=db.Open()){
                var orm=Orm(c);
                // 先认领失败状态再清理对象，避免删除已成功转为 ready 的文件。
                if(Transition(orm,t,asset.Id,"uploading","failed")!=1){
                    if(Find(orm,t,asset.Id)?.State=="ready")
                        return Results.Created($"/api/t/{t}/files/{asset.Id}/download",asset.Public());
                    return Failure();
                }
            }
            try{await adapter.Remove(asset,CancellationToken.None);}
            catch(Exception cleanupError){
                log.LogWarning("Upload cleanup deferred for {Provider} ({FailureType})",asset.Provider,cleanupError.GetType().Name);
                return Failure();
            }
            using(var c=db.Open())Remove(Orm(c),t,asset.Id,"failed");
            return e is ScopeChangedException?Results.StatusCode(403):Failure();
        }
        return Results.Created($"/api/t/{t}/files/{asset.Id}/download",asset.Public());
    }
    /// <summary>在当前成员的数据范围内寻找 ready 文件，读取其存储对象作为下载响应。</summary>
    /// <param name="h">承载本次请求、响应和已认证主体的 HTTP 上下文。</param>
    /// <param name="t">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="id">要操作的记录在当前资源范围内的标识。</param>
    /// <param name="db">提供应用数据库连接、事务相关配置和持久化服务。</param>
    /// <param name="providers">已验证并注册的租户文件存储实现及其限额。</param>
    /// <returns>包含下载名称的二进制文件响应；资产或存储对象不存在时返回 404。</returns>
    public static async Task<IResult> Download(HttpContext h,string t,string id,Store db,StorageProviders providers,bool inline=false){
        FileAsset asset;
        using(var c=db.Open()){
            var a=Gate(c,null,t,Uid(h),h);if(a is null)return Results.NotFound();
            if(!a.Can("files"))return Results.StatusCode(403);
            var scope=ResolveDataScope(c,null,a,"files");
            var row=FindReady(c,null,scope,id);
            if(row is null)return Results.NotFound();
            asset=row.ToDomain();
        }
        return await StreamAsset(h,asset,providers,inline);
    }

    /// <summary>校验文件读权限并签发短时效签名链接，同时返回受保护的同源下载地址。</summary>
    public static IResult CreateShareLink(HttpContext h,string t,string id,Store db,Microsoft.AspNetCore.DataProtection.IDataProtectionProvider dp,int minutes){
        var ttl=Math.Clamp(minutes,1,60);
        using var c=db.Open();
        var a=Gate(c,null,t,Uid(h),h);if(a is null)return Results.NotFound();
        if(!a.Can("files"))return Results.StatusCode(403);
        var scope=ResolveDataScope(c,null,a,"files");
        var row=FindReady(c,null,scope,id);
        if(row is null)return Results.NotFound();
        var protector=dp.CreateProtector("ConsoleKit.FileShare.v1").ToTimeLimitedDataProtector();
        var expiresAt=DateTimeOffset.UtcNow.AddMinutes(ttl);
        var payload=System.Text.Json.JsonSerializer.Serialize(new SharePayload(t,row.Id));
        var token=Microsoft.AspNetCore.WebUtilities.WebEncoders.Base64UrlEncode(
            System.Text.Encoding.UTF8.GetBytes(protector.Protect(payload,expiresAt)));
        var protectedUrl=$"/api/t/{Uri.EscapeDataString(t)}/files/{Uri.EscapeDataString(row.Id)}/download";
        var signedUrl=$"/api/files/shared/{token}";
        return Results.Ok(new{url=signedUrl,protectedUrl,expiresAt=expiresAt.ToUnixTimeSeconds()});
    }

    /// <summary>凭短时效签名令牌读取已就绪文件，供受控外链分享或内联预览使用。</summary>
    public static async Task<IResult> DownloadShared(HttpContext h,string token,Store db,StorageProviders providers,Microsoft.AspNetCore.DataProtection.IDataProtectionProvider dp,bool inline=false){
        SharePayload? payload;
        try{
            var raw=System.Text.Encoding.UTF8.GetString(Microsoft.AspNetCore.WebUtilities.WebEncoders.Base64UrlDecode(token));
            var protector=dp.CreateProtector("ConsoleKit.FileShare.v1").ToTimeLimitedDataProtector();
            var json=protector.Unprotect(raw);
            payload=System.Text.Json.JsonSerializer.Deserialize<SharePayload>(json);
        }catch{return Results.NotFound();}
        if(payload is null||string.IsNullOrWhiteSpace(payload.Tenant)||string.IsNullOrWhiteSpace(payload.Id))return Results.NotFound();
        FileAsset asset;
        using(var c=db.Open()){
            var row=Find(Orm(c),payload.Tenant,payload.Id);
            if(row is null||row.State!="ready")return Results.NotFound();
            asset=row.ToDomain();
        }
        return await StreamAsset(h,asset,providers,inline);
    }

    static async Task<IResult> StreamAsset(HttpContext h,FileAsset asset,StorageProviders providers,bool inline){
        if(providers.Get(asset.Provider) is not { } adapter)return Failure();
        try{
            var stream=await adapter.Open(asset,h.RequestAborted);
            var contentType=inline?DetectImageMime(asset.Name):"application/octet-stream";
            if(inline && IsImageFile(asset.Name))
                return Results.File(stream,contentType,enableRangeProcessing:false);
            return Results.File(stream,"application/octet-stream",asset.Name,enableRangeProcessing:false);
        }catch(FileNotFoundException){return Results.NotFound();}
        catch(Exception e){
            h.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("ConsoleKit.Files")
                .LogWarning("Download failed for {Provider} ({FailureType})",asset.Provider,e.GetType().Name);
            return Failure();
        }
    }

    static bool IsImageFile(string name){
        var ext=Path.GetExtension(name).ToLowerInvariant();
        return ext is ".png" or ".jpg" or ".jpeg" or ".gif" or ".webp" or ".bmp" or ".avif";
    }

    static string DetectImageMime(string name)=>Path.GetExtension(name).ToLowerInvariant() switch{
        ".png"=>"image/png",
        ".jpg" or ".jpeg"=>"image/jpeg",
        ".gif"=>"image/gif",
        ".webp"=>"image/webp",
        ".bmp"=>"image/bmp",
        ".avif"=>"image/avif",
        _=>"application/octet-stream"
    };

    sealed record SharePayload(string Tenant,string Id);
    /// <summary>先认领待删除状态，再移除对象和元数据；存储失败时尝试恢复可用状态。</summary>
    /// <param name="h">承载本次请求、响应和已认证主体的 HTTP 上下文。</param>
    /// <param name="t">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="id">要操作的记录在当前资源范围内的标识。</param>
    /// <param name="db">提供应用数据库连接、事务相关配置和持久化服务。</param>
    /// <param name="providers">已验证并注册的租户文件存储实现及其限额。</param>
    /// <returns>删除成功返回 204；无法移除对象时返回存储失败响应。</returns>
    public static async Task<IResult> Delete(HttpContext h,string t,string id,Store db,StorageProviders providers){
        var uid=Uid(h);FileAsset asset;
        using(var c=db.Open())using(var tx=c.BeginTransaction()){
            Lock(c,tx,"tenant:"+t);
            var a=Gate(c,tx,t,uid,h);if(a is null)return Results.NotFound();
            if(!a.Can("files",true))return Results.StatusCode(403);
            var scope=ResolveDataScope(c,tx,a,"files",true);
            var row=FindReady(c,tx,scope,id);
            if(row is null)return Results.NotFound();
            asset=row.ToDomain();
            if(providers.Get(asset.Provider) is null)return Failure();
            if(Transition(Orm(c,tx),t,id,"ready","deleting")!=1)return Results.NotFound();
            tx.Commit();
        }
        try{await providers.Get(asset.Provider)!.Remove(asset,CancellationToken.None);}
        catch(Exception e){
            using var c=db.Open();
            Transition(Orm(c),t,id,"deleting","ready");
            h.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("ConsoleKit.Files")
                .LogWarning("Delete failed for {Provider} ({FailureType})",asset.Provider,e.GetType().Name);
            return Failure();
        }
        using(var c=db.Open())using(var tx=c.BeginTransaction()){
            Remove(Orm(c,tx),t,id,"deleting");
            Audit(c,tx,t,uid,"files.delete",id);tx.Commit();
        }
        return Results.NoContent();
    }
    sealed class ScopeChangedException : Exception {}
}
