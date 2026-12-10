namespace ConsoleKit.Identity;

// 集中判断会话存活、续签和活动时间刷新，保留绝对过期边界。
static class SessionLifetime
{
    /// <summary>按给定小时数计算相对于当前 Unix 秒数的绝对到期时间。</summary>
    /// <param name="now">当前时刻的 Unix 秒数，供有效期比较。</param>
    /// <param name="hours">自当前时刻起的有效小时数。</param>
    /// <returns>在 Unix 秒数基础上加上有效期得到的截止时刻。</returns>
    public static long DefaultExpiry(long now, int hours) => now + hours * 3600L;
    /// <summary>仅在当前时间早于绝对到期时间时视为存活。</summary>
    /// <param name="expires">绝对失效时间，单位为 Unix 秒。</param>
    /// <param name="now">当前时刻的 Unix 秒数，供有效期比较。</param>
    /// <returns>尚未到达绝对过期时间时为 true。</returns>
    public static bool IsLive(long expires, long now) => expires > now;
    /// <summary>同时核对登记版本、旧票据版本和绝对有效期，决定能否续签。</summary>
    /// <param name="registeredVersion">服务端会话记录当前关联的账号版本。</param>
    /// <param name="previousTicketVersion">浏览器旧票据记录的账号版本。</param>
    /// <param name="expires">绝对失效时间，单位为 Unix 秒。</param>
    /// <param name="now">当前时刻的 Unix 秒数，供有效期比较。</param>
    /// <returns>版本匹配且会话仍存活时为 true。</returns>
    public static bool CanReissue(long registeredVersion, long previousTicketVersion, long expires, long now)
        => registeredVersion == previousTicketVersion && IsLive(expires, now);
    /// <summary>比较最后活动时间与刷新间隔，决定是否需要持久化本次访问。</summary>
    /// <param name="lastSeen">最近一次登记活动的 Unix 时间戳（秒）。</param>
    /// <param name="now">当前时刻的 Unix 秒数，供有效期比较。</param>
    /// <param name="interval">两次活动时间写入之间的最小秒数。</param>
    /// <returns>距离上一次写入已达到配置间隔时为 true。</returns>
    public static bool ShouldRefreshActivity(long lastSeen, long now, int interval) => now - lastSeen >= interval;
}
