using System.Data.Common;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Operations;

// 公开健康探测端点，供部署和外部维护脚本检查服务状态。
internal static class HealthEndpoints
{
    /// <summary>注册读取数据库可用性等健康状态的探测端点。</summary>
    /// <param name="app">承载服务及 HTTP 路由注册的应用实例。</param>
    /// <param name="store">提供应用数据库连接、事务相关配置和持久化服务。</param>
    internal static void Map(WebApplication app, Store store)
    {
        // GET /healthz：打开数据库并执行就绪探测，按数据库是否可用返回状态。
        app.MapGet("/healthz", () =>
        {
            try { using var c = store.Open(); _ = Orm(c).Queryable<OpsJobRow>().Any(); return Results.Ok(new { status = "ok" }); }
            catch (DbException) { return Results.Json(new { status = "unavailable" }, statusCode: 503); }
        })
            .WithMetadata(OperationsSpecs.Health, new ConsoleKit.Tenancy.PermissionResourceMetadata("identity", "anonymous"));
    }
}
