using System.Text.Json;

namespace ConsoleKit.Files;

// 维护命令核对未完成的文件状态，并协调数据库与存储对象的恢复处理。
internal static class FileRecovery
{
    /// <summary>获取文件维护锁。Web 主机共享持有，离线恢复需要独占。</summary>
    /// <param name="store">提供应用数据库连接、事务相关配置和持久化服务。</param>
    /// <param name="exclusive">为 true 时独占，供离线维护排除运行中的文件处理。</param>
    /// <returns>锁文件句柄，调用方释放时结束持有。</returns>
    internal static FileStream LockHost(Store store,bool exclusive){
        var path=store.Path+".files-lock";
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        // Shared web-host leases exclude offline recovery for the same installation.
        return new FileStream(path,FileMode.OpenOrCreate,FileAccess.ReadWrite,exclusive?FileShare.None:FileShare.ReadWrite);
    }

    /// <summary>处理待恢复文件查询及恢复命令，核对当前元数据状态再协调对象与数据库。</summary>
    /// <param name="args">维护命令名称及其位置参数。</param>
    /// <param name="app">承载服务及 HTTP 路由注册的应用实例。</param>
    /// <param name="store">提供应用数据库连接、事务相关配置和持久化服务。</param>
    /// <returns>在列出待恢复对象或完成指定对象的恢复后结束的任务。</returns>
    internal static async Task Execute(string[] args,WebApplication app,Store store){
        using var c=store.Open();
        if(args is ["files-pending"]){
            var pending=FileAssetRepository.Pending(c);
            Console.WriteLine(JsonSerializer.Serialize(pending));
            return;
        }
        if(args is not ["files-recover",var tenant,var id]||!FileRules.ValidTenant(tenant)||!FileRules.ValidId(id))
            throw new ArgumentException("Use files-pending or files-recover <tenant> <id>.");
        using var lease=LockHost(store,exclusive:true);
        using var tx=c.BeginTransaction();
        Store.Lock(c,tx,"tenant:"+tenant);
        var orm=Store.Orm(c,tx);
        var row=FileAssetRepository.Find(orm,tenant,id);
        if(row is null){Console.WriteLine("No pending metadata for this object.");return;}
        if(row.State is not ("uploading" or "failed" or "deleting"))
            throw new InvalidOperationException("Only unfinished operations can be recovered.");
        var providers=new StorageProviders(app.Configuration,app.Environment,app.Services.GetServices<IFileStorageProvider>());
        var provider=providers.Get(row.Provider)??throw new InvalidOperationException("Storage provider unavailable.");
        // Incomplete uploads never passed final authorization. Abandon them instead of publishing them.
        try{await provider.Remove(row.ToDomain(),CancellationToken.None);}
        catch(FileNotFoundException) when(row.Provider=="local"){}
        catch(DirectoryNotFoundException) when(row.Provider=="local"){}
        if(FileAssetRepository.Remove(orm,tenant,id,row.State)!=1)
            throw new InvalidOperationException("File state changed during recovery.");
        Audit(c,tx,tenant,null,"files.recovered",id);
        tx.Commit();
        Console.WriteLine("Pending file operation cleared.");
    }
}
