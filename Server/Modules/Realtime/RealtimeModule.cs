using System.Data.Common;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.SignalR;
using ConsoleKit.Hosting;
using ConsoleKit.Identity;
using ConsoleKit.Tenancy;
using ConsoleKit.Infrastructure.Persistence;
using ConsoleKit.Operations;
using SqlSugar;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Realtime;

// 注册实时通信所需服务并映射 Hub 和 HTTP 路由。
internal static class RealtimeModule
{
    internal static readonly ConsoleModuleDescriptor Descriptor = new(
        "Realtime",
        Configure: (b, _, _) => Configure(b),
        Map: (app, s, _) => Map(app, s));

    private sealed class TenantPresenceReader(PresenceDirectory directory, IConfiguration config) : ITenantPresenceReader
    {
        public IReadOnlySet<string> ActiveUserIds(string tenant)
        {
            var cutoff = Now() - PresencePolicy.OnlineWindowSeconds(config);
            return directory.ForTenant(tenant).Where(x => x.LastSeen >= cutoff).Select(x => x.User).ToHashSet(StringComparer.Ordinal);
        }
    }

    /// <summary>注册 SignalR 服务、在线目录及其实时配置。</summary>
    /// <param name="b">用于登记依赖和服务配置的宿主构建器。</param>
    internal static void Configure(WebApplicationBuilder b)
    {
        b.Services.AddSingleton<PresenceDirectory>();
        b.Services.AddSingleton<ITenantPresenceReader, TenantPresenceReader>();
        b.Services.AddSignalR(o =>
        {
            o.MaximumReceiveMessageSize = Math.Clamp(b.Configuration.RequireValue<int>("Realtime:MaxMessageBytes"), 1024, 65536);
            o.MaximumParallelInvocationsPerClient = 1;
            o.EnableDetailedErrors = false;
            o.ClientTimeoutInterval = TimeSpan.FromSeconds(Math.Clamp(b.Configuration.RequireValue<int>("Realtime:ClientTimeoutSeconds"), PresencePolicy.HeartbeatSeconds(b.Configuration) + 5, 180));
        });
    }



    /// <summary>将实时模块的 Hub 和 HTTP 端点挂载到应用。</summary>
    /// <param name="app">承载服务及 HTTP 路由注册的应用实例。</param>
    /// <param name="store">提供应用数据库连接、事务相关配置和持久化服务。</param>
    internal static void Map(WebApplication app, Store store) => RealtimeEndpoints.Map(app, store);
}
