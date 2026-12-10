namespace ConsoleKit.Realtime;

// 向其他模块暴露只读在线成员查询与配置契约，避免跨模块直接依赖内部连接目录与配置。
internal interface ITenantPresenceReader
{
    IReadOnlySet<string> ActiveUserIds(string tenant);
}

internal static class PresencePolicy
{
    /// <summary>读取心跳周期并将其限制在 5 至 60 秒。</summary>
    internal static int HeartbeatSeconds(IConfiguration config) => Math.Clamp(config.RequireValue<int>("Realtime:HeartbeatSeconds"), 5, 60);

    /// <summary>读取在线判定窗口，下限为心跳周期，上限为 600 秒。</summary>
    internal static int OnlineWindowSeconds(IConfiguration config) => Math.Clamp(config.RequireValue<int>("Realtime:OnlineWindowSeconds"), HeartbeatSeconds(config), 600);
}
