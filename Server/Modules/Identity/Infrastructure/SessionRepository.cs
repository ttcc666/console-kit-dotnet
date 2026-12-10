using System.Data.Common;
using SqlSugar;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Identity;

// 查询和撤销服务端会话，并为票据续签判断会话是否仍然有效。
static class SessionRepository
{
    /// <summary>分页读取账号当前版本的活动会话，并按当前会话信息定位列表。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="uid">当前或目标账号的内部标识。</param>
    /// <param name="version">记录或认证票据的版本号。</param>
    /// <param name="sid">浏览器票据关联的服务端会话标识。</param>
    /// <param name="now">当前时刻的 Unix 秒数，供有效期比较。</param>
    /// <param name="query">包含页码、每页数量与可选搜索词的查询参数。</param>
    /// <returns>属于此账号和当前版本的活动会话页。</returns>
    internal static List<AuthSessionRow> ListActive(DbConnection c, string uid, long version, string? sid, long now, PageQuery query)
    {
        var term = query.Term;
        return Orm(c).Queryable<AuthSessionRow>()
            .InnerJoin<AccountRow>((s, a) => s.UserId == a.Id)
            .Where((s, a) => s.UserId == uid && s.Version == version && a.Version == version && s.RevokedAt == null && s.ExpiresAt > now)
            .WhereIF(term.Length > 0, (s, a) => SqlFunc.CharIndexNew(s.Client.ToLower(), term) > 0)
            .WhereIF(query.From.HasValue, (s, a) => s.LastSeenAt >= query.From!.Value)
            .WhereIF(query.To.HasValue, (s, a) => s.LastSeenAt <= query.To!.Value)
            .OrderBy((s, a) => SqlFunc.IIF(s.Id == sid, 0, 1))
            .OrderBy((s, a) => s.LastSeenAt, OrderByType.Desc).OrderBy((s, a) => s.Id)
            .Select((s, a) => new AuthSessionRow { Id = s.Id, Client = s.Client, CreatedAt = s.CreatedAt, LastSeenAt = s.LastSeenAt, ExpiresAt = s.ExpiresAt })
            .ReadPage(query);
    }

    /// <summary>按账号、会话 ID、版本和绝对过期时间判断服务端登记是否有效。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">调用方已开启的事务，数据操作在同一事务内执行。</param>
    /// <param name="uid">当前或目标账号的内部标识。</param>
    /// <param name="id">本次操作定位的业务标识。</param>
    /// <param name="version">记录或认证票据的版本号。</param>
    /// <param name="now">当前时刻的 Unix 秒数，供有效期比较。</param>
    /// <returns>服务端记录满足账号、状态及有效期要求时为 true。</returns>
    internal static bool IsLive(DbConnection c, DbTransaction tx, string uid, string? id, long version, long now)
        => Orm(c, tx).Queryable<AuthSessionRow>().Any(s => s.Id == id && s.UserId == uid && s.Version == version && s.RevokedAt == null && s.ExpiresAt > now);

    /// <summary>将符合账号、版本及有效性条件的会话标记为已撤销，并报告是否更新成功。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">调用方已开启的事务，数据操作在同一事务内执行。</param>
    /// <param name="uid">当前或目标账号的内部标识。</param>
    /// <param name="id">本次操作定位的业务标识。</param>
    /// <param name="version">记录或认证票据的版本号。</param>
    /// <param name="now">当前时刻的 Unix 秒数，供有效期比较。</param>
    /// <returns>此次更新实际撤销会话时为 true。</returns>
    internal static bool Revoke(DbConnection c, DbTransaction tx, string uid, string id, long version, long now)
        => Orm(c, tx).Updateable<AuthSessionRow>().SetColumns(s => new AuthSessionRow { RevokedAt = now })
            .Where(s => s.Id == id && s.UserId == uid && s.Version == version && s.RevokedAt == null && s.ExpiresAt > now).ExecuteCommand() == 1;

    /// <summary>查找属于账号且可续用的旧会话，失效或不匹配时返回 null。</summary>
    /// <param name="sql">沿用当前操作所绑定连接的 SqlSugar 客户端。</param>
    /// <param name="claimed">旧票据声称持有的会话标识。</param>
    /// <param name="uid">当前或目标账号的内部标识。</param>
    /// <param name="now">当前时刻的 Unix 秒数，供有效期比较。</param>
    /// <returns>满足全部匹配条件的会话记录，否则为 null。</returns>
    internal static AuthSessionRow? Renewable(SqlSugarClient sql, string claimed, string uid, long now)
        => sql.Queryable<AuthSessionRow>()
            .Where(s => s.Id == claimed && s.UserId == uid && s.RevokedAt == null && s.ExpiresAt > now)
            .Take(1).ToList().SingleOrDefault();

    /// <summary>只有原登记版本和有效期仍匹配时才推进会话版本，返回更新行数。</summary>
    /// <param name="sql">沿用当前操作所绑定连接的 SqlSugar 客户端。</param>
    /// <param name="claimed">旧票据声称持有的会话标识。</param>
    /// <param name="uid">当前或目标账号的内部标识。</param>
    /// <param name="priorVersion">条件更新前登记的账号版本。</param>
    /// <param name="version">记录或认证票据的版本号。</param>
    /// <param name="now">当前时刻的 Unix 秒数，供有效期比较。</param>
    /// <returns>实际推进版本的会话行数。</returns>
    internal static int AdvanceVersion(SqlSugarClient sql, string claimed, string uid, long priorVersion, long version, long now)
        => sql.Updateable<AuthSessionRow>()
            .SetColumns(s => new AuthSessionRow { Version = version })
            .Where(s => s.Id == claimed && s.UserId == uid && s.Version == priorVersion && s.RevokedAt == null && s.ExpiresAt > now)
            .ExecuteCommand();

    /// <summary>按会话、账号、版本及有效时间读取活动记录。</summary>
    /// <param name="sql">沿用当前操作所绑定连接的 SqlSugar 客户端。</param>
    /// <param name="sid">浏览器票据关联的服务端会话标识。</param>
    /// <param name="uid">当前或目标账号的内部标识。</param>
    /// <param name="version">记录或认证票据的版本号。</param>
    /// <param name="now">当前时刻的 Unix 秒数，供有效期比较。</param>
    /// <returns>满足全部匹配条件的会话记录，否则为 null。</returns>
    internal static AuthSessionRow? Activity(SqlSugarClient sql, string? sid, string uid, long version, long now)
        => sql.Queryable<AuthSessionRow>()
            .InnerJoin<AccountRow>((s, a) => s.UserId == a.Id)
            .Where((s, a) => s.Id == sid && s.UserId == uid && s.Version == version && a.Version == version && s.ExpiresAt > now && s.RevokedAt == null)
            .Select((s, a) => new AuthSessionRow { LastSeenAt = s.LastSeenAt })
            .Take(1).ToList().SingleOrDefault();

    /// <summary>超过刷新间隔后按原有效性条件更新最后活动时间。</summary>
    /// <param name="sql">沿用当前操作所绑定连接的 SqlSugar 客户端。</param>
    /// <param name="sid">浏览器票据关联的服务端会话标识。</param>
    /// <param name="uid">当前或目标账号的内部标识。</param>
    /// <param name="version">记录或认证票据的版本号。</param>
    /// <param name="now">当前时刻的 Unix 秒数，供有效期比较。</param>
    /// <param name="lastCutoff">上一次活动时间早于此阈值时才更新。</param>
    internal static void Touch(SqlSugarClient sql, string? sid, string uid, long version, long now, long lastCutoff)
        => sql.Updateable<AuthSessionRow>().SetColumns(s => new AuthSessionRow { LastSeenAt = now })
            .Where(s => s.Id == sid && s.UserId == uid && s.Version == version && s.RevokedAt == null && s.LastSeenAt <= lastCutoff && s.ExpiresAt > now)
            .ExecuteCommand();

    /// <summary>持久化新签发的服务端会话登记。</summary>
    /// <param name="sql">沿用当前操作所绑定连接的 SqlSugar 客户端。</param>
    /// <param name="row">当前读取或待持久化的记录。</param>
    internal static void Insert(SqlSugarClient sql, AuthSessionRow row)
        => sql.Insertable(row).ExecuteCommand();

    /// <summary>清理账号会话历史，限制陈旧会话的保留规模。</summary>
    /// <param name="storage">沿用当前操作所绑定连接的 SqlSugar 客户端。</param>
    /// <param name="uid">当前或目标账号的内部标识。</param>
    /// <param name="historyCutoff">历史记录可保留的最早 Unix 时间戳（秒）。</param>
    internal static void Prune(SqlSugarClient storage, string uid, long historyCutoff)
        => storage.Deleteable<AuthSessionRow>().Where(s => s.UserId == uid && s.ExpiresAt <= historyCutoff).ExecuteCommand();

    /// <summary>将本次登出的账号会话标记为已撤销。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">调用方已开启的事务，数据操作在同一事务内执行。</param>
    /// <param name="uid">当前或目标账号的内部标识。</param>
    /// <param name="sid">浏览器票据关联的服务端会话标识。</param>
    /// <param name="now">当前时刻的 Unix 秒数，供有效期比较。</param>
    internal static void Logout(DbConnection c, DbTransaction tx, string uid, string sid, long now)
        => Orm(c, tx).Updateable<AuthSessionRow>().SetColumns(s => new AuthSessionRow { RevokedAt = now })
            .Where(s => s.Id == sid && s.UserId == uid && s.RevokedAt == null).ExecuteCommand();

    /// <summary>撤销指定账号仍关联的会话。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">调用方已开启的事务，数据操作在同一事务内执行。</param>
    /// <param name="uid">当前或目标账号的内部标识。</param>
    public static void RevokeAll(DbConnection c, DbTransaction tx, string uid)
    {
        long now = Now();
        Orm(c, tx).Updateable<AuthSessionRow>().SetColumns(s => new AuthSessionRow { RevokedAt = now })
            .Where(s => s.UserId == uid && s.RevokedAt == null).ExecuteCommand();
    }
}
