using System.Data.Common;
using ConsoleKit.Identity;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Realtime;

// 核实在线连接所对应的身份与会话仍然有效。
internal static class PresenceRepository
{
    /// <summary>核对连接对应的租户成员资格及登录会话在指定时间仍有效。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="row">当前正在处理的持久化记录。</param>
    /// <param name="now">执行判断时的 Unix 时间戳，单位秒。</param>
    /// <returns>成员资格有效、会话未撤销或过期且账号版本与会话一致时为 true。</returns>
    internal static bool IsActive(DbConnection c, PresenceConnection row, long now)
        => IsActiveMember(c, row.Tenant, row.User) && IsActiveSession(c, row.Session, row.User, now);
}
