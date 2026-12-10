using System.Data.Common;
using SqlSugar;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Identity;

// 读取账号及关联身份，更新密码哈希或账号版本时使用对应的并发条件。
static class AccountRepository
{
    /// <summary>按账号 ID 或邮箱读取认证所需的账号数据，未找到返回 null。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">可选的现有事务；为空时在当前连接上直接执行。</param>
    /// <param name="value">调用者提供、需要读取或校验的值。</param>
    /// <param name="email">账号或邀请目标的邮箱。</param>
    /// <returns>能通过相应标识定位的账号，否则为 null。</returns>
    public static Account? By(DbConnection c, DbTransaction? tx, string value, bool email = false)
    {
        var rows = Orm(c, tx).Queryable<AccountRow>();
        var row = (email ? rows.Where(r => r.Email.ToLower() == value.ToLower()) : rows.Where(r => r.Id == value))
            .Take(2).ToList().SingleOrDefault();
        return row is null ? null : new(row.Id, row.Email, row.Hash, row.Version);
    }

    /// <summary>根据外部身份颁发方和主体关联读取本地账号。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">可选的现有事务；为空时在当前连接上直接执行。</param>
    /// <param name="issuer">联合身份的颁发方标识。</param>
    /// <param name="subject">身份提供方分配的外部主体标识或模板主题。</param>
    /// <returns>能通过相应标识定位的账号，否则为 null。</returns>
    public static Account? ByIdentity(DbConnection c, DbTransaction? tx, string issuer, string subject)
    {
        var row = Orm(c, tx).Queryable<FederatedIdentityRow>()
            .InnerJoin<AccountRow>((i, a) => i.UserId == a.Id)
            .Where((i, a) => i.Issuer == issuer && i.Subject == subject)
            .Select((i, a) => new AccountRow { Id = a.Id, Email = a.Email, Hash = a.Hash, Version = a.Version })
            .Take(2).ToList().SingleOrDefault();
        return row is null ? null : new(row.Id, row.Email, row.Hash, row.Version);
    }

    /// <summary>推进账号版本，使旧版本的登录票据失效。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">调用方已开启的事务，数据操作在同一事务内执行。</param>
    /// <param name="uid">当前或目标账号的内部标识。</param>
    public static void RevokeAccountVersion(DbConnection c, DbTransaction tx, string uid)
        => Orm(c, tx).Updateable<AccountRow>()
            .SetColumns(a => new AccountRow { Version = a.Version + 1 })
            .Where(a => a.Id == uid).ExecuteCommand();

    /// <summary>仅当原哈希和账号版本都匹配时保存升级哈希，避免覆盖并发重置的新密码。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="account">参与当前身份操作的账号记录。</param>
    /// <param name="hash">已生成的密码哈希。</param>
    internal static void UpgradeHash(DbConnection c, Account account, string hash)
        => Orm(c).Updateable<AccountRow>().SetColumns(a => a.Hash == hash)
            // 同时匹配旧哈希和账号版本，避免登录期间的自动升级覆盖并发密码重置。
            .Where(a => a.Id == account.Id && a.Hash == account.Hash && a.Version == account.Version).ExecuteCommand();

    /// <summary>更新密码哈希并推进账号版本，使旧凭据失效。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">调用方已开启的事务，数据操作在同一事务内执行。</param>
    /// <param name="uid">当前或目标账号的内部标识。</param>
    /// <param name="hash">已生成的密码哈希。</param>
    public static void ReplacePassword(DbConnection c, DbTransaction tx, string uid, string hash)
        => Orm(c, tx).Updateable<AccountRow>()
            .SetColumns(a => new AccountRow { Hash = hash, Version = a.Version + 1 })
            .Where(a => a.Id == uid).ExecuteCommand();

    /// <summary>更新账号邮箱并推进账号版本；若邮箱已被其他账号占用则返回 false。</summary>
    internal static bool ReplaceEmail(DbConnection c, DbTransaction tx, string uid, string email)
    {
        var orm = Orm(c, tx);
        if (orm.Queryable<AccountRow>().Any(a => a.Email.ToLower() == email.ToLower() && a.Id != uid)) return false;
        return orm.Updateable<AccountRow>()
            .SetColumns(a => new AccountRow { Email = email, Version = a.Version + 1 })
            .Where(a => a.Id == uid).ExecuteCommand() > 0;
    }

    /// <summary>读取账号扩展资料（昵称、手机号、头像地址）。</summary>
    internal static AccountProfileRow? ReadProfile(DbConnection c, DbTransaction? tx, string uid)
        => Orm(c, tx).Queryable<AccountProfileRow>().Where(x => x.UserId == uid).First();

    /// <summary>保存或更新账号扩展资料。</summary>
    internal static void SaveProfile(DbConnection c, DbTransaction tx, AccountProfileRow row)
    {
        var orm = Orm(c, tx);
        if (orm.Updateable<AccountProfileRow>().SetColumns(x => new AccountProfileRow
        {
            DisplayName = row.DisplayName,
            Phone = row.Phone,
            AvatarUrl = row.AvatarUrl,
            UpdatedAt = row.UpdatedAt
        })
            .Where(x => x.UserId == row.UserId).ExecuteCommand() == 0)
            orm.Insertable(row).ExecuteCommand();
    }

    /// <summary>批量读取给定账号的邮箱，按账号 ID 建立索引。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">可选的现有事务；为空时在当前连接上直接执行。</param>
    /// <param name="ids">要查询邮箱的账号标识集合。</param>
    /// <returns>以账号标识为键、邮箱为值的字典。</returns>
    internal static Dictionary<string, string> ReadEmails(DbConnection c, DbTransaction? tx, string[] ids)
        => Orm(c, tx).Queryable<AccountRow>().Where(row => ids.Contains(row.Id))
            .Select(row => new { row.Id, row.Email }).ToList().ToDictionary(row => row.Id, row => row.Email);

    /// <summary>核对会话与账号当前版本、撤销状态和到期时间。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="session">本次操作定位的服务端会话标识。</param>
    /// <param name="user">业务记录关联的账号标识。</param>
    /// <param name="now">当前时刻的 Unix 秒数，供有效期比较。</param>
    /// <returns>服务端记录满足账号、状态及有效期要求时为 true。</returns>
    internal static bool IsActiveSession(DbConnection c, string session, string user, long now)
        => Orm(c).Queryable<AuthSessionRow, AccountRow>((s, a) => new JoinQueryInfos(JoinType.Inner, s.UserId == a.Id))
            .Where((s, a) => s.Id == session && s.UserId == user && s.RevokedAt == null && s.ExpiresAt > now && s.Version == a.Version).Any();

    /// <summary>从候选会话中筛出当前仍有效的会话标识。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="sessions">候选服务端会话标识集合。</param>
    /// <param name="now">当前时刻的 Unix 秒数，供有效期比较。</param>
    /// <returns>候选集合中仍有效的会话标识。</returns>
    internal static List<string> ActiveSessionIds(DbConnection c, string[] sessions, long now)
        => Orm(c).Queryable<AuthSessionRow, AccountRow>((s, a) => new JoinQueryInfos(JoinType.Inner, s.UserId == a.Id))
            .Where((s, a) => sessions.Contains(s.Id) && s.RevokedAt == null && s.ExpiresAt > now && s.Version == a.Version)
            .Select((s, a) => s.Id).ToList();

    /// <summary>在账号与会话匹配且尚未撤销时记录撤销时间，并返回是否成功。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">调用方已开启的事务，数据操作在同一事务内执行。</param>
    /// <param name="session">本次操作定位的服务端会话标识。</param>
    /// <param name="user">业务记录关联的账号标识。</param>
    /// <param name="at">事件发生时间，使用 Unix 秒数。</param>
    /// <returns>此次更新实际撤销会话时为 true。</returns>
    internal static bool RevokeSession(DbConnection c, DbTransaction tx, string session, string user, long at)
        => Orm(c, tx).Updateable<AuthSessionRow>().SetColumns(x => new AuthSessionRow { RevokedAt = at })
            .Where(x => x.Id == session && x.UserId == user && x.RevokedAt == null).ExecuteCommand() != 0;

    /// <summary>创建本地认证账号并持久化已计算的密码哈希。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">调用方已开启的事务，数据操作在同一事务内执行。</param>
    /// <param name="account">参与当前身份操作的账号记录。</param>
    internal static void CreateAccount(DbConnection c, DbTransaction tx, Account account)
        => Orm(c, tx).Insertable(new AccountRow { Id = account.Id, Email = account.Email, Hash = account.Hash }).ExecuteCommand();

    /// <summary>查询与外部颁发方及主体关联的本地账号 ID。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="issuer">联合身份的颁发方标识。</param>
    /// <param name="subject">身份提供方分配的外部主体标识或模板主题。</param>
    /// <returns>对应的本地账号，尚未绑定该身份时为 null。</returns>
    internal static string? FederatedUserId(DbConnection c, string issuer, string subject)
        => Orm(c).Queryable<FederatedIdentityRow>().Where(x => x.Issuer == issuer && x.Subject == subject)
            .Select(x => x.UserId).First();

    /// <summary>核对同一颁发方内账号与外部主体的已有绑定，响应一致、冲突及新绑定情形。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">调用方已开启的事务，数据操作在同一事务内执行。</param>
    /// <param name="issuer">联合身份的颁发方标识。</param>
    /// <param name="subject">身份提供方分配的外部主体标识或模板主题。</param>
    /// <param name="user">业务记录关联的账号标识。</param>
    /// <returns>新建绑定为 true，原有绑定完全一致为 false，已被不同主体或账号占用为 null。</returns>
    internal static bool? BindIdentity(DbConnection c, DbTransaction tx, string issuer, string subject, string user)
    {
        var orm = Orm(c, tx);
        var existing = orm.Queryable<FederatedIdentityRow>()
            .Where(x => x.Issuer == issuer && (x.Subject == subject || x.UserId == user)).ToList();
        if (existing.Count > 0) return existing.Any(x => x.Subject == subject && x.UserId == user) ? false : null;
        InsertIdentity(c, tx, issuer, subject, user);
        return true;
    }

    /// <summary>删除指定账号的平台管理员授权，返回是否确有记录被删除。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">调用方已开启的事务，数据操作在同一事务内执行。</param>
    /// <param name="user">业务记录关联的账号标识。</param>
    /// <returns>实际移除管理员授权时为 true。</returns>
    internal static bool RemovePlatformAdmin(DbConnection c, DbTransaction tx, string user)
        => Orm(c, tx).Deleteable<PlatformAdminRow>().Where(x => x.UserId == user).ExecuteCommand() != 0;

    /// <summary>新增账号的平台管理员授权记录。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">调用方已开启的事务，数据操作在同一事务内执行。</param>
    /// <param name="user">业务记录关联的账号标识。</param>
    internal static void AddPlatformAdmin(DbConnection c, DbTransaction tx, string user)
        => Orm(c, tx).Insertable(new PlatformAdminRow { UserId = user }).ExecuteCommand();

    /// <summary>删除到期时间早于或等于指定时刻的一次性令牌，并返回删除数量。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="now">当前时刻的 Unix 秒数，供有效期比较。</param>
    /// <returns>本次清除的令牌记录数量。</returns>
    internal static int RemoveExpiredTokens(DbConnection c, long now)
        => Orm(c).Deleteable<IdentityTokenRow>().Where(t => t.Expires <= now).ExecuteCommand();

    /// <summary>记录邀请令牌的摘要、目标租户、邮箱及到期时间。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">调用方已开启的事务，数据操作在同一事务内执行。</param>
    /// <param name="tenant">路由或已校验上下文中的租户标识，限定本次数据范围。</param>
    /// <param name="email">账号或邀请目标的邮箱。</param>
    /// <param name="digest">一次性凭据的摘要，以持久化摘要匹配原始令牌。</param>
    /// <param name="expires">绝对失效时间，单位为 Unix 秒。</param>
    internal static void IssueInviteToken(DbConnection c, DbTransaction tx, string tenant, string email, string digest, long expires)
        => Orm(c, tx).Insertable(new IdentityTokenRow { Digest = digest, Kind = "invite", Tenant = tenant, Email = email, Expires = expires }).ExecuteCommand();

    /// <summary>删除租户邀请凭据；指定邮箱时仅处理该收件人。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">调用方已开启的事务，数据操作在同一事务内执行。</param>
    /// <param name="tenant">路由或已校验上下文中的租户标识，限定本次数据范围。</param>
    /// <param name="email">账号或邀请目标的邮箱。</param>
    internal static void RemoveInviteTokens(DbConnection c, DbTransaction tx, string tenant, string? email = null)
        => Orm(c, tx).Deleteable<IdentityTokenRow>().Where(x => x.Tenant == tenant && x.Kind == "invite")
            .WhereIF(email is not null, x => x.Email == email).ExecuteCommand();

    /// <summary>以租户、用途、摘要和有效期匹配并删除仍可撤销的待处理邀请令牌。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">调用方已开启的事务，数据操作在同一事务内执行。</param>
    /// <param name="tenant">路由或已校验上下文中的租户标识，限定本次数据范围。</param>
    /// <param name="digest">一次性凭据的摘要，以持久化摘要匹配原始令牌。</param>
    /// <param name="now">当前时刻的 Unix 秒数，供有效期比较。</param>
    /// <returns>本次成功删除一个仍有效的目标令牌时为 true。</returns>
    internal static bool RevokePendingInviteToken(DbConnection c, DbTransaction tx, string tenant, string digest, long now)
        => Orm(c, tx).Deleteable<IdentityTokenRow>()
            .Where(x => x.Tenant == tenant && x.Digest == digest && x.Kind == "invite" && x.Expires > now).ExecuteCommand() == 1;

    /// <summary>删除已消费邀请对应的凭据，防止同一令牌再次使用。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">调用方已开启的事务，数据操作在同一事务内执行。</param>
    /// <param name="digest">一次性凭据的摘要，以持久化摘要匹配原始令牌。</param>
    internal static void ConsumeInviteToken(DbConnection c, DbTransaction tx, string digest)
        => Orm(c, tx).Deleteable<IdentityTokenRow>().Where(x => x.Digest == digest).ExecuteCommand();

    /// <summary>创建外部颁发方和主体到本地账号的身份映射。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">调用方已开启的事务，数据操作在同一事务内执行。</param>
    /// <param name="issuer">联合身份的颁发方标识。</param>
    /// <param name="subject">身份提供方分配的外部主体标识或模板主题。</param>
    /// <param name="user">业务记录关联的账号标识。</param>
    internal static void InsertIdentity(DbConnection c, DbTransaction tx, string issuer, string subject, string user)
        => Orm(c, tx).Insertable(new FederatedIdentityRow { Issuer = issuer, Subject = subject, UserId = user }).ExecuteCommand();

    /// <summary>保存密码重置令牌的摘要、账号及有效期。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="digest">一次性凭据的摘要，以持久化摘要匹配原始令牌。</param>
    /// <param name="account">参与当前身份操作的账号记录。</param>
    /// <param name="expires">绝对失效时间，单位为 Unix 秒。</param>
    internal static void IssueResetToken(DbConnection c, string digest, Account account, long expires)
        => Orm(c).Insertable(new IdentityTokenRow { Digest = digest, Kind = "reset", Email = account.Email, UserId = account.Id, Expires = expires }).ExecuteCommand();

    /// <summary>读取仍有效的密码重置令牌，未知或过期时返回 null。</summary>
    /// <param name="sql">沿用当前操作所绑定连接的 SqlSugar 客户端。</param>
    /// <param name="digest">一次性凭据的摘要，以持久化摘要匹配原始令牌。</param>
    /// <param name="now">当前时刻的 Unix 秒数，供有效期比较。</param>
    /// <returns>有效的重置凭据行，否则为 null。</returns>
    internal static IdentityTokenRow? ResetToken(SqlSugarClient sql, string digest, long now)
        => sql.Queryable<IdentityTokenRow>().Where(x => x.Digest == digest && x.Kind == "reset" && x.Expires > now)
            .Take(1).ToList().SingleOrDefault();

    /// <summary>仅允许消费尚未过期的重置令牌，依据删除行数确定是否成功。</summary>
    /// <param name="sql">沿用当前操作所绑定连接的 SqlSugar 客户端。</param>
    /// <param name="digest">一次性凭据的摘要，以持久化摘要匹配原始令牌。</param>
    /// <param name="now">当前时刻的 Unix 秒数，供有效期比较。</param>
    /// <returns>本次成功删除一个仍有效的目标令牌时为 true。</returns>
    internal static bool ConsumeResetToken(SqlSugarClient sql, string digest, long now)
        => sql.Deleteable<IdentityTokenRow>().Where(x => x.Digest == digest && x.Kind == "reset" && x.Expires > now).ExecuteCommand() == 1;

    /// <summary>清理指定账号的其余重置令牌。</summary>
    /// <param name="sql">沿用当前操作所绑定连接的 SqlSugar 客户端。</param>
    /// <param name="uid">当前或目标账号的内部标识。</param>
    internal static void RemoveResetTokens(SqlSugarClient sql, string uid)
        => sql.Deleteable<IdentityTokenRow>().Where(x => x.Kind == "reset" && x.UserId == uid).ExecuteCommand();
}
