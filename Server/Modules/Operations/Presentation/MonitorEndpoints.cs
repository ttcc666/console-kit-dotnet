using System.Security.Claims;
using ConsoleKit.Identity;

namespace ConsoleKit.Operations;

// 将监控请求连接到服务端采样数据。
static class MonitorEndpoints
{
    /// <summary>注册运维监控端点，提供进程、主机及调度器的最近状态。</summary>
    /// <param name="app">承载服务及 HTTP 路由注册的应用实例。</param>
    /// <param name="db">提供应用数据库连接、事务相关配置和持久化服务。</param>
    public static void Map(WebApplication app, Store db)
    {
        // GET /api/operations/monitor：读取服务器采样值和调度器最近的运行状态。
        // 处理器输入：h — 承载本次请求、响应和已认证主体的 HTTP 上下文；sampler — 提供最近一次服务器指标快照的采样器；scheduler — 提供调度引擎最近运行状态的服务。
        app.MapGet("/api/operations/monitor", (HttpContext h, MonitorSampler sampler, SchedulerTelemetry scheduler) =>
        {
            using var c = db.Open();
            var uid = h.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
            if (!PlatformAdmin(c, null, uid) || (IsMfaRequired(c, null) && !Verified(h)))
                return Results.StatusCode(403);
            h.Response.Headers.CacheControl = "no-store";
            var snapshot = sampler.Latest;
            return snapshot is null
                ? ApiContract.Error(503, "监控仍在初始化，请稍后刷新。", "operations.monitor_initializing")
                : Results.Ok(new
                {
                    snapshot.SampledAt,
                    snapshot.SampleSeconds,
                    snapshot.Os,
                    snapshot.Machine,
                    snapshot.Process,
                    snapshot.Host,
                    snapshot.Network,
                    scheduler = scheduler.Snapshot
                });
        })
            .WithMetadata(OperationsSpecs.GetMonitor, new ConsoleKit.Tenancy.PermissionResourceMetadata("platform", "platform-admin", "@platform-admin")).RequireAuthorization();
    }
}
