namespace ConsoleKit.Realtime;

// 维护进程内在线连接和租户计数，使并发进入与退出共用一致的接入限制。
/// <summary>保存一次实时连接的租户、账号、会话、建连时间和断开回调。</summary>
/// <param name="Connection">SignalR 分配的连接标识。</param>
/// <param name="Tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
/// <param name="User">当前账号标识。</param>
/// <param name="Session">服务端登录会话标识。</param>
/// <param name="Email">当前连接或账号的显示邮箱。</param>
/// <param name="Connected">记录对应事件的 Unix 时间戳，单位秒。</param>
/// <param name="Disconnect">撤销会话时主动关闭连接的回调。</param>
internal sealed record PresenceConnection(string Connection, string Tenant, string User, string Session, string Email, long Connected, Action Disconnect)
{
    public long LastSeenStorage = Connected;
    /// <summary>原子读取最近一次心跳的 Unix 秒数。</summary>
    /// <value>最近一次成功心跳的 Unix 时间戳，单位为秒。</value>
    public long LastSeen => Interlocked.Read(ref LastSeenStorage);
}

/// <summary>从配置读取总连接数与单会话连接数上限，初始化进程内在线目录。</summary>
/// <param name="config">当前应用配置，从对应模块配置节读取所需选项。</param>
internal sealed class PresenceDirectory(IConfiguration config)
{
    private readonly Dictionary<string, PresenceConnection> connections = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> sessionCounts = new(StringComparer.Ordinal);
    private readonly int maxConnections = Math.Clamp(config.RequireValue<int>("Realtime:MaxConnections"), 1, 50000);
    private readonly int maxPerSession = Math.Clamp(config.RequireValue<int>("Realtime:MaxSessionsPerBrowser"), 1, 100);
    private readonly object admission = new();
    /// <summary>在同一把锁内按连接上限及会话上限认领连接 ID。</summary>
    /// <param name="current">准备登记的实时连接及其会话信息。</param>
    /// <returns>登记成功为 true；超限或 ID 重复为 false。</returns>
    public bool Enter(PresenceConnection current)
    {
        lock (admission)
        {
            // Cap browser tabs per session and total instance footprint.
            int count = sessionCounts.GetValueOrDefault(current.Session);
            if (connections.Count >= maxConnections || count >= maxPerSession || !connections.TryAdd(current.Connection, current)) return false;
            sessionCounts[current.Session] = count + 1;
            return true;
        }
    }
    /// <summary>释放在线连接且仅在首次移除时扣减会话计数。</summary>
    /// <param name="connection">SignalR 分配的连接标识。</param>
    /// <returns>移除的连接；已离开或从未登记时为 null。</returns>
    public PresenceConnection? Leave(string connection)
    {
        lock (admission)
        {
            // 只有首次成功移除连接才扣减会话计数，重复断开通知不会多扣。
            if (!connections.Remove(connection, out var value)) return null;
            if (--sessionCounts[value.Session] == 0) sessionCounts.Remove(value.Session);
            return value;
        }
    }
    /// <summary>以连接 ID 查询当前登记项。</summary>
    /// <param name="connection">SignalR 分配的连接标识。</param>
    /// <returns>连接记录；不存在时为 null。</returns>
    public PresenceConnection? Find(string connection) { lock (admission) return connections.GetValueOrDefault(connection); }
    /// <summary>在锁内复制当前租户的连接，供调用方安全枚举。</summary>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <returns>当前租户连接的数组快照，后续登记或移除不改变该数组的成员。</returns>
    public PresenceConnection[] ForTenant(string tenant) { lock (admission) return connections.Values.Where(c => c.Tenant == tenant).ToArray(); }
    /// <summary>在锁内复制指定会话的所有连接，供撤销等操作使用。</summary>
    /// <param name="session">服务端登录会话标识。</param>
    /// <returns>指定登录会话关联的全部连接快照。</returns>
    public PresenceConnection[] ForSession(string session) { lock (admission) return connections.Values.Where(c => c.Session == session).ToArray(); }
}
