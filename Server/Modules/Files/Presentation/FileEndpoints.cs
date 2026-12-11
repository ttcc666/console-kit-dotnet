namespace ConsoleKit.Files;

// 将文件列表、上传、下载和删除请求分派给文件应用服务。
static class FileEndpoints {
    /// <summary>装配文件存储提供程序，注册租户文件上传、下载、列表及删除操作。</summary>
    /// <param name="app">承载服务及 HTTP 路由注册的应用实例。</param>
    /// <param name="store">提供应用数据库连接、事务相关配置和持久化服务。</param>
    public static void Map(WebApplication app,Store store){
        var providers=new StorageProviders(app.Configuration,app.Environment,app.Services.GetServices<IFileStorageProvider>());
        var pdf=new DictionaryPdf(app.Configuration,app.Services.GetRequiredService<ILogger<DictionaryPdf>>(),
            app.Services.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<ConsoleKit.Infrastructure.Foundation.SharedResource>>());
        var group=app.MapGroup("/api/t/{tenant}").RequireAuthorization();
        // GET /files：列出文件并汇总可见用量。
        // 处理器输入：h — 承载本次请求、响应和已认证主体的 HTTP 上下文；tenant — 操作所属租户的标识，也是读取和写入时的数据隔离键；query — 页码、每页条数、搜索词及适用的时间区间。
        group.MapGet("/files",(HttpContext h,string tenant,[AsParameters] PageQuery query)=>FileManagement.List(h,tenant,query,store,providers))
            .WithMetadata(FilesSpecs.ListFiles, new ConsoleKit.Tenancy.PermissionResourceMetadata("files","tenant-permission","files:read"));
        // POST /files：校验权限和配额后上传文件。
        // 处理器输入：h — 承载本次请求、响应和已认证主体的 HTTP 上下文；tenant — 操作所属租户的标识，也是读取和写入时的数据隔离键。
        group.MapPost("/files",(HttpContext h,string tenant)=>FileManagement.Upload(h,tenant,store,providers))
            .WithMetadata(FilesSpecs.UploadFile, new ConsoleKit.Tenancy.PermissionResourceMetadata("files","tenant-permission","files:write"))
            .Accepts<Dictionary<string,object>>("multipart/form-data");
        // GET /files/{id}/download：按文件 ID 下载或内联预览已就绪对象。
        group.MapGet("/files/{id}/download",(HttpContext h,string tenant,string id,bool? inline)=>FileManagement.Download(h,tenant,id,store,providers,inline==true))
            .WithMetadata(FilesSpecs.DownloadFile, new ConsoleKit.Tenancy.PermissionResourceMetadata("files","tenant-permission","files:read"));
        // POST /files/{id}/share-link：签发短时效签名访问链接，同时返回受保护同源地址。
        group.MapPost("/files/{id}/share-link",(HttpContext h,string tenant,string id,Microsoft.AspNetCore.DataProtection.IDataProtectionProvider dp,FileShareInput? input)=>
            FileManagement.CreateShareLink(h,tenant,id,store,dp,input?.Minutes??15))
            .WithMetadata(FilesSpecs.CreateFileShareLink, new ConsoleKit.Tenancy.PermissionResourceMetadata("files","tenant-permission","files:read"));
        // GET /api/files/shared/{token}：凭短时效签名令牌下载或预览文件。
        app.MapGet("/api/files/shared/{token}",(HttpContext h,string token,bool? inline,Microsoft.AspNetCore.DataProtection.IDataProtectionProvider dp)=>
            FileManagement.DownloadShared(h,token,store,providers,dp,inline==true))
            .WithMetadata(FilesSpecs.DownloadSharedFile, new ConsoleKit.Tenancy.PermissionResourceMetadata("files","provider-signed"));
        // DELETE /files/{id}：删除当前成员可管理的文件。
        // 处理器输入：h — 承载本次请求、响应和已认证主体的 HTTP 上下文；tenant — 操作所属租户的标识，也是读取和写入时的数据隔离键；id — 要操作的记录在当前资源范围内的标识。
        group.MapDelete("/files/{id}",(HttpContext h,string tenant,string id)=>FileManagement.Delete(h,tenant,id,store,providers))
            .WithMetadata(FilesSpecs.DeleteFile, new ConsoleKit.Tenancy.PermissionResourceMetadata("files","tenant-permission","files:write"));
        // GET /reports/dictionary.pdf：生成当前租户的字典 PDF。
        // 处理器输入：h — 承载本次请求、响应和已认证主体的 HTTP 上下文；tenant — 操作所属租户的标识，也是读取和写入时的数据隔离键。
        group.MapGet("/reports/dictionary.pdf",(HttpContext h,string tenant)=>pdf.Export(h,tenant,store))
            .WithMetadata(FilesSpecs.DownloadDictionaryReport, new ConsoleKit.Tenancy.PermissionResourceMetadata("dictionary","tenant-permission","dictionary:read"));
    }
    sealed record FileShareInput(int? Minutes);
}
