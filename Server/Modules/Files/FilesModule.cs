
using ConsoleKit.Hosting;

namespace ConsoleKit.Files;

// 注册文件管理、报表及数据传输端点，并登记文件模块迁移。
static class FilesModule {

    internal static readonly ConsoleModuleDescriptor Descriptor=new(
        "Files",
        Migrations:Migrations,
        Map:(app,s,_)=>Map(app,s));

    /// <summary>注册租户文件资产和数据传输批次端点。</summary>
    /// <param name="app">承载服务及 HTTP 路由注册的应用实例。</param>
    /// <param name="store">提供应用数据库连接、事务相关配置和持久化服务。</param>
    public static void Map(WebApplication app,Store store){
        TransferEndpoints.Map(app,store);
        FileEndpoints.Map(app,store);
    }
    /// <summary>提供本模块拥有的版本化数据库迁移，供启动及维护工具统一登记。</summary>
    /// <returns>按模块声明的迁移定义。</returns>
    internal static IReadOnlyList<MigrationSpec> Migrations()=>TransferCenter.Migrations();
}
