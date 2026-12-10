using Aliyun.OSS;
using COSXML;
using COSXML.Auth;
using COSXML.Model.Object;

namespace ConsoleKit.Files;

// 统一本地与云存储的保存、读取和删除接口，在配置阶段校验后端和大小限制。
// Adapters honor one app-generated object key per tenant and never return cloud credentials/signed URLs.
public interface IFileStorageProvider{
    string Name {get;}
    /// <summary>将输入流保存到资产的存储对象键。调用方等待任务完成后再提交文件状态。</summary>
    /// <param name="asset">包含租户、文件 ID、存储后端、大小及状态的资产元数据。</param>
    /// <param name="source">本次读取或传输使用的流。</param>
    /// <param name="ct">由调用方传入的取消信号，在等待或读写期间传递给底层操作。</param>
    /// <returns>对象写入完成时结束的任务；写入失败通过任务传递。</returns>
    Task Save(FileAsset asset,Stream source,CancellationToken ct);
    /// <summary>打开资产的存储对象供下载。</summary>
    /// <param name="asset">包含租户、文件 ID、存储后端、大小及状态的资产元数据。</param>
    /// <param name="ct">由调用方传入的取消信号，在等待或读写期间传递给底层操作。</param>
    /// <returns>可读取的内容流，由调用方负责释放。</returns>
    Task<Stream> Open(FileAsset asset,CancellationToken ct);
    /// <summary>删除资产关联的存储对象。</summary>
    /// <param name="asset">包含租户、文件 ID、存储后端、大小及状态的资产元数据。</param>
    /// <param name="ct">由调用方传入的取消信号，在等待或读写期间传递给底层操作。</param>
    /// <returns>存储提供程序完成删除操作时结束的任务。</returns>
    Task Remove(FileAsset asset,CancellationToken ct);
}
sealed class StorageProviders {
    readonly Dictionary<string,IFileStorageProvider> sources=new(StringComparer.Ordinal);
    public long MaxFileBytes {get;}
    public long QuotaBytes {get;}
    public string Default {get;}
    /// <summary>列出本实例已注册的存储提供程序名称。</summary>
    /// <value>按名称排序的提供程序键数组。</value>
    public string[] Names=>sources.Keys.Order().ToArray();
    /// <summary>按名称取得文件存储实现。</summary>
    /// <param name="name">供存储或展示的名称。</param>
    /// <returns>注册的提供程序；名称不存在时为 null。</returns>
    public IFileStorageProvider? Get(string name)=>sources.GetValueOrDefault(name);
    /// <summary>从配置建立本地及云存储提供程序，核对根目录、默认后端及配额和大小限制。</summary>
    /// <param name="cfg">当前应用配置，从对应模块配置节读取所需选项。</param>
    /// <param name="env">用于确定内容根目录和公开文件目录的宿主环境。</param>
    /// <param name="plugins">额外注册的文件存储提供程序。</param>
    public StorageProviders(IConfiguration cfg,IWebHostEnvironment env,IEnumerable<IFileStorageProvider> plugins){
        var s=cfg.GetSection("Files");
        var bodyLimit=Math.Clamp(s.RequireValue<long>("BodyLimitBytes"),1,1024L*1024*1024);
        MaxFileBytes=Math.Clamp(s.RequireValue<long>("MaxFileBytes"),1,Math.Min(bodyLimit,16L*1024*1024));
        QuotaBytes=Math.Clamp(s.RequireValue<long>("QuotaBytes"),MaxFileBytes,10L*1024*1024*1024);
        var root=Path.GetFullPath(s.Require("Root"),env.ContentRootPath);
        var web=Path.GetFullPath(env.WebRootPath??Path.Combine(env.ContentRootPath,"wwwroot"));
        if(Inside(web,root)||Inside(root,web))
            throw new InvalidOperationException("Files:Root must be a dedicated directory separate from the public web root.");
        sources.Add("local",new LocalStorage(root));
        string? ossEndpoint=s["Oss:Endpoint"],ossBucket=s["Oss:Bucket"],ossId=s["Oss:AccessKeyId"],ossKey=s["Oss:AccessKeySecret"];
        if(new[]{ossEndpoint,ossBucket,ossId,ossKey}.Any(x=>!string.IsNullOrWhiteSpace(x))){
            if(!Uri.TryCreate(ossEndpoint,UriKind.Absolute,out var endpoint)||endpoint.Scheme!="https"
                ||endpoint.UserInfo.Length>0||endpoint.PathAndQuery!="/"||!string.IsNullOrEmpty(endpoint.Fragment)
                ||string.IsNullOrWhiteSpace(ossBucket)||string.IsNullOrWhiteSpace(ossId)||string.IsNullOrWhiteSpace(ossKey))
                throw new InvalidOperationException("Configure Files:Oss HTTPS regional endpoint, bucket, access-key ID and secret together.");
            sources.Add("oss",new AlibabaStorage(new OssClient(endpoint.ToString().TrimEnd('/'),ossId,ossKey),ossBucket,root));
        }
        string? cosRegion=s["Cos:Region"],cosBucket=s["Cos:Bucket"],cosId=s["Cos:SecretId"],cosKey=s["Cos:SecretKey"];
        if(new[]{cosRegion,cosBucket,cosId,cosKey}.Any(x=>!string.IsNullOrWhiteSpace(x))){
            if(string.IsNullOrWhiteSpace(cosRegion)||string.IsNullOrWhiteSpace(cosBucket)||!cosBucket.Contains('-')||
                string.IsNullOrWhiteSpace(cosId)||string.IsNullOrWhiteSpace(cosKey))
                throw new InvalidOperationException("Configure Files:Cos region, bucket including APPID, secret ID and secret key together.");
            var cosConfig=new CosXmlConfig.Builder().SetRegion(cosRegion).IsHttps(true).Build();
            sources.Add("cos",new TencentStorage(new CosXmlServer(cosConfig,new DefaultQCloudCredentialProvider(cosId,cosKey,Math.Clamp(s.RequireValue<int>("Cos:CredentialTtlSeconds"),60,3600))),cosBucket,root));
        }
        foreach(var plugin in plugins){
            if(string.IsNullOrEmpty(plugin.Name)||plugin.Name.Length>30||
                plugin.Name.Any(ch=>ch is not (>= 'a' and <= 'z' or >= '0' and <= '9' or '-'))||
                !sources.TryAdd(plugin.Name,plugin))
                throw new InvalidOperationException("Invalid or duplicate custom file storage provider name.");
        }
        Default=s.Require("DefaultProvider");
        if(!sources.ContainsKey(Default))throw new InvalidOperationException("Files:DefaultProvider is not configured.");
    }
    /// <summary>根据相对路径判断候选路径是否为父目录自身或其后代。</summary>
    /// <param name="parent">用于路径包含关系判断的目录或候选路径。</param>
    /// <param name="candidate">待验证是否位于 parent 之下的路径。</param>
    /// <returns>候选路径等于父目录或位于其目录树内时为 true。</returns>
    static bool Inside(string parent,string candidate){
        var rel=Path.GetRelativePath(parent,candidate);
        return rel=="."||(!Path.IsPathRooted(rel)&&rel!=".."&&!rel.StartsWith(".."+Path.DirectorySeparatorChar,StringComparison.Ordinal));
    }
}
/// <summary>绑定私有文件根目录，供本地存储按租户寻址。</summary>
/// <param name="root">私有文件或暂存数据的根目录。</param>
sealed class LocalStorage(string root):IFileStorageProvider {
    /// <summary>标识该存储实现，用于匹配文件元数据中的 provider。</summary>
    /// <value>本地文件存储的提供程序键 local。</value>
    public string Name=>"local";
    /// <summary>将受校验的租户与文件 ID 映射为私有根目录内的文件路径。</summary>
    /// <param name="asset">包含租户、文件 ID、存储后端、大小及状态的资产元数据。</param>
    /// <returns>通过名称和目录安全检查的本地资产路径。</returns>
    string GetPath(FileAsset asset){
        if(!FileRules.ValidTenant(asset.Tenant)||!FileRules.ValidId(asset.Id))
            throw new InvalidDataException("Invalid internal object key.");
        var current=Path.Combine(root,asset.Tenant);
        // Keep storage directory writable only by the app; reject direct symlink/reparse-point escape paths.
        NoLink(root);NoLink(current);
        var path=Path.Combine(current,asset.Id);
        NoLink(path);return path;
    }
    /// <summary>检查已有路径是否为重解析点；不存在的路径允许交给创建流程。</summary>
    /// <param name="path">待访问或校验的资源路径。</param>
    /// <exception cref="IOException">路径是重解析点。</exception>
    static void NoLink(string path){
        try{if(File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))throw new IOException("Invalid storage path.");}
        catch(FileNotFoundException){}catch(DirectoryNotFoundException){}
    }
    /// <summary>将输入流写入本地存储的租户文件路径。</summary>
    /// <param name="asset">包含租户、文件 ID、存储后端、大小及状态的资产元数据。</param>
    /// <param name="source">本次读取或传输使用的流。</param>
    /// <param name="ct">由调用方传入的取消信号，在等待或读写期间传递给底层操作。</param>
    /// <returns>文件内容复制到本地资产文件后结束的任务。</returns>
    public async Task Save(FileAsset asset,Stream source,CancellationToken ct){
        var path=GetPath(asset);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await using var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None,32768,
            FileOptions.Asynchronous);
        await source.CopyToAsync(output,ct);
        if(output.Length!=asset.Size)throw new IOException("Uploaded length changed.");
    }
    /// <summary>从本地私有目录打开文件，返回由下载方释放的流。</summary>
    /// <param name="asset">包含租户、文件 ID、存储后端、大小及状态的资产元数据。</param>
    /// <param name="ct">由调用方传入的取消信号，在等待或读写期间传递给底层操作。</param>
    /// <returns>由调用方负责关闭的本地文件流。</returns>
    public Task<Stream> Open(FileAsset asset,CancellationToken ct){
        ct.ThrowIfCancellationRequested();
        var read=new FileStream(GetPath(asset),FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete,32768,
            FileOptions.Asynchronous|FileOptions.SequentialScan);
        if(read.Length!=asset.Size){read.Dispose();throw new IOException("Stored size differs from declared length.");}
        return Task.FromResult<Stream>(read);
    }
    /// <summary>删除本地文件系统中的资产内容。</summary>
    /// <param name="asset">包含租户、文件 ID、存储后端、大小及状态的资产元数据。</param>
    /// <param name="ct">由调用方传入的取消信号，在等待或读写期间传递给底层操作。</param>
    /// <returns>完成本地文件删除调用的任务。</returns>
    public Task Remove(FileAsset asset,CancellationToken ct){ct.ThrowIfCancellationRequested();File.Delete(GetPath(asset));return Task.CompletedTask;}
}
/// <summary>初始化阿里云 OSS 适配器，绑定客户端、存储桶及下载暂存目录。</summary>
/// <param name="client">用于访问已配置远端服务的客户端。</param>
/// <param name="bucket">云端对象存储的桶名称。</param>
/// <param name="root">私有文件或暂存数据的根目录。</param>
sealed class AlibabaStorage(OssClient client,string bucket,string root):IFileStorageProvider {
    /// <summary>标识该存储实现，用于匹配文件元数据中的 provider。</summary>
    /// <value>阿里云对象存储提供程序键 oss。</value>
    public string Name=>"oss";
    /// <summary>使用 OSS 客户端将输入流上传到指定的资产对象键。</summary>
    /// <param name="a">包含租户、文件 ID、存储后端、大小及状态的资产元数据。</param>
    /// <param name="source">本次读取或传输使用的流。</param>
    /// <param name="ct">由调用方传入的取消信号，在等待或读写期间传递给底层操作。</param>
    /// <returns>OSS 上传请求完成时结束的任务。</returns>
    public Task Save(FileAsset a,Stream source,CancellationToken ct)=>Task.Run(()=>{
        var metadata=new ObjectMetadata{ContentType="application/octet-stream"};
        client.PutObject(bucket,a.ObjectKey,source,metadata);
    },ct);
    /// <summary>读取 OSS 对象并提供符合文件大小边界的下载流。</summary>
    /// <param name="a">包含租户、文件 ID、存储后端、大小及状态的资产元数据。</param>
    /// <param name="ct">由调用方传入的取消信号，在等待或读写期间传递给底层操作。</param>
    /// <returns>已限制大小的可读下载流，由调用方释放。</returns>
    public async Task<Stream> Open(FileAsset a,CancellationToken ct){
        using var obj=await Task.Run(()=>client.GetObject(bucket,a.ObjectKey),ct);
        if(obj.Metadata.ContentLength!=a.Size)throw new IOException("Stored size differs from declared length.");
        return await CloudBuffer.ReadBounded(obj.Content,a.Size,root,ct);
    }
    /// <summary>删除 OSS 存储桶内的指定资产对象。</summary>
    /// <param name="a">包含租户、文件 ID、存储后端、大小及状态的资产元数据。</param>
    /// <param name="ct">由调用方传入的取消信号，在等待或读写期间传递给底层操作。</param>
    /// <returns>OSS 删除请求完成时结束的任务。</returns>
    public Task Remove(FileAsset a,CancellationToken ct)=>Task.Run(()=>client.DeleteObject(bucket,a.ObjectKey),ct);
}
/// <summary>初始化腾讯 COS 适配器，绑定客户端、存储桶及下载暂存目录。</summary>
/// <param name="client">用于访问已配置远端服务的客户端。</param>
/// <param name="bucket">云端对象存储的桶名称。</param>
/// <param name="root">私有文件或暂存数据的根目录。</param>
sealed class TencentStorage(CosXmlServer client,string bucket,string root):IFileStorageProvider {
    /// <summary>标识该存储实现，用于匹配文件元数据中的 provider。</summary>
    /// <value>腾讯云对象存储提供程序键 cos。</value>
    public string Name=>"cos";
    /// <summary>将源流直接交给 COS SDK，按资产声明大小上传，并把取消请求传给 SDK。</summary>
    /// <param name="a">包含租户、文件 ID、存储后端、大小及状态的资产元数据。</param>
    /// <param name="source">本次读取或传输使用的流。</param>
    /// <param name="ct">由调用方传入的取消信号，在等待或读写期间传递给底层操作。</param>
    /// <returns>COS 上传请求完成时结束的任务。</returns>
    public async Task Save(FileAsset a,Stream source,CancellationToken ct){
        var request=new COSXML.Model.Object.PutObjectRequest(bucket,a.ObjectKey,source,0,a.Size);
        using var cancellation=ct.Register(request.Cancel);
        await Task.Run(()=>client.PutObject(request),ct);
    }
    /// <summary>下载 COS 对象并在校验大小后交付可读取的流。</summary>
    /// <param name="a">包含租户、文件 ID、存储后端、大小及状态的资产元数据。</param>
    /// <param name="ct">由调用方传入的取消信号，在等待或读写期间传递给底层操作。</param>
    /// <returns>可供调用方读取并释放的下载流。</returns>
    public async Task<Stream> Open(FileAsset a,CancellationToken ct){
        Directory.CreateDirectory(root);
        var stage=Directory.CreateTempSubdirectory("consolekit-cos-");
        try{
            var path=Path.Combine(stage.FullName,"object");
            var request=new COSXML.Model.Object.GetObjectRequest(bucket,a.ObjectKey,stage.FullName,"object");
            // An externally replaced larger object cannot consume unbounded temp storage.
            request.SetRange(0,a.Size);
            await Task.Run(()=>client.GetObject(request),ct);
            var read=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete,32768,FileOptions.Asynchronous);
            try{
                if(read.Length!=a.Size)throw new IOException("Stored size differs from declared length.");
                return await CloudBuffer.ReadBounded(read,a.Size,root,ct);
            }finally{await read.DisposeAsync();}
        }finally{try{stage.Delete(true);}catch(IOException){}}
    }
    /// <summary>使用 COS SDK 删除该资产对应的对象键。</summary>
    /// <param name="a">包含租户、文件 ID、存储后端、大小及状态的资产元数据。</param>
    /// <param name="ct">由调用方传入的取消信号，在等待或读写期间传递给底层操作。</param>
    /// <returns>COS 删除请求完成时结束的任务。</returns>
    public Task Remove(FileAsset a,CancellationToken ct)=>Task.Run(()=>client.DeleteObject(new COSXML.Model.Object.DeleteObjectRequest(bucket,a.ObjectKey)),ct);
}
static class CloudBuffer {
    /// <summary>将源流复制到大小受限的临时文件并定位到流首，失败时释放暂存资源。</summary>
    /// <param name="source">本次读取或传输使用的流。</param>
    /// <param name="required">元数据声明的精确长度，单位字节。</param>
    /// <param name="root">私有文件或暂存数据的根目录。</param>
    /// <param name="ct">由调用方传入的取消信号，在等待或读写期间传递给底层操作。</param>
    /// <returns>调用方应释放的暂存流。</returns>
    public static async Task<Stream> ReadBounded(Stream source,long required,string root,CancellationToken ct){
        Directory.CreateDirectory(root);
        var path=Path.Combine(root,"cloud-stage-"+Guid.NewGuid().ToString("N"));
        var result=new FileStream(path,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.Read,32768,
            FileOptions.Asynchronous|FileOptions.DeleteOnClose);
        try{
            var bytes=new byte[32768];long total=0;
            while(total<required){
                int n=await source.ReadAsync(bytes.AsMemory(0,(int)Math.Min(bytes.Length,required-total)),ct);
                if(n==0)throw new IOException("Stored object is shorter than recorded.");
                await result.WriteAsync(bytes.AsMemory(0,n),ct);total+=n;
            }
            if(await source.ReadAsync(bytes.AsMemory(0,1),ct)!=0)throw new IOException("Stored object is larger than recorded.");
            result.Position=0;return result;
        }catch{await result.DisposeAsync();throw;}
    }
}
