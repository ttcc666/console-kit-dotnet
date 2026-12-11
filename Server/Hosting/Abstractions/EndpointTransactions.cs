using System.Data.Common;
using ConsoleKit.Tenancy;
using static ConsoleKit.Identity.IdentityContract;
using static ConsoleKit.Tenancy.TenantAccessContract;

namespace ConsoleKit.Hosting;

// 在同一连接上完成租户/平台鉴权、事务与锁控制，并统一映射数据库冲突响应。
static class EndpointTransactions
{
    /// <summary>验证当前账号在目标租户的成员资格与端点权限元数据，并在选定的事务范围内调用资源操作。</summary>
    public static IResult With(
        HttpContext h,
        string tenant,
        Func<DbConnection, DbTransaction?, Access, IResult> f,
        Store db,
        bool write = false,
        bool snapshot = false,
        string? lockScope = null,
        string? uniqueConflictMessage = null)
    {
        var meta = h.GetEndpoint()?.Metadata.GetMetadata<PermissionResourceMetadata>();
        using var c = db.Open();
        using var tx = write
            ? c.BeginTransaction()
            : !snapshot
                ? null
                : c is Microsoft.Data.Sqlite.SqliteConnection sqlite
                    ? sqlite.BeginTransaction(deferred: true)
                    : c.BeginTransaction(System.Data.IsolationLevel.RepeatableRead);
        if (write)
        {
            var lockKey = string.IsNullOrEmpty(lockScope) ? "tenant:" + tenant : $"tenant:{tenant}:{lockScope}";
            Store.Lock(c, tx!, lockKey);
        }
        var a = Gate(c, tx, tenant, Uid(h), h);
        if (a is null) return Results.NotFound();
        if (AuthorizeTenant(h, c, tx, a, meta) is { } denied) return denied;
        return Execute(c, tx, () => f(c, tx, a), uniqueConflictMessage);
    }

    /// <summary>在写事务与域写锁保护下执行租户操作，提供非空事务实例。</summary>
    public static IResult WithWrite(
        HttpContext h,
        string tenant,
        Func<DbConnection, DbTransaction, Access, IResult> f,
        Store db,
        string? lockScope = null,
        string? uniqueConflictMessage = null)
        => With(h, tenant, (c, tx, a) => f(c, tx!, a), db, write: true, lockScope: lockScope, uniqueConflictMessage: uniqueConflictMessage);

    /// <summary>验证当前账号的平台管理员资格、MFA 状态与可选近期 MFA 要求，并在事务内执行平台管理操作。</summary>
    public static IResult WithPlatform(
        HttpContext h,
        Func<DbConnection, DbTransaction?, string, IResult> f,
        Store db,
        bool write = false,
        string? lockKey = null,
        bool requireFreshMfa = false)
    {
        var meta = h.GetEndpoint()?.Metadata.GetMetadata<PermissionResourceMetadata>();
        var uid = Uid(h);
        using var c = db.Open();
        using var tx = write ? c.BeginTransaction() : null;
        if (write && !string.IsNullOrEmpty(lockKey)) Store.Lock(c, tx!, lockKey);
        if (!PlatformAdmin(c, tx, uid)) return Results.StatusCode(403);
        if (IsMfaRequired(c, tx))
        {
            var enrolled = Enrolled(c, tx, uid);
            if (!Verified(h) || !enrolled) return Challenge(enrolled);
            if ((requireFreshMfa || meta?.Permissions.Contains("@mfa-recent") == true) && !Fresh(h)) return RecentRequired();
        }
        return Execute(c, tx, () => f(c, tx, uid));
    }

    /// <summary>在写事务与锁保护下执行平台管理操作，提供非空事务实例。</summary>
    public static IResult WithPlatformWrite(
        HttpContext h,
        Func<DbConnection, DbTransaction, string, IResult> f,
        Store db,
        string? lockKey = null,
        bool requireFreshMfa = false)
        => WithPlatform(h, (c, tx, uid) => f(c, tx!, uid), db, write: true, lockKey: lockKey, requireFreshMfa: requireFreshMfa);

    private static IResult? AuthorizeTenant(HttpContext h, DbConnection c, DbTransaction? tx, Access a, PermissionResourceMetadata? meta)
    {
        if (meta is null) return null;
        if (meta.Security == "tenant-owner" && !a.Owner) return Results.StatusCode(403);
        if (meta.Security == "tenant-permission")
        {
            var required = meta.Permissions.Where(p => !p.StartsWith("@", StringComparison.Ordinal)).ToArray();
            if (required.Length > 0 && !required.Any(p => HasPermission(a, p))) return Results.StatusCode(403);
        }
        if (meta.Permissions.Contains("@mfa-recent") && IsMfaRequired(c, tx) && !Fresh(h)) return RecentRequired();
        return null;
    }

    private static bool HasPermission(Access a, string permission)
    {
        var idx = permission.IndexOf(':');
        if (idx <= 0) return false;
        return a.Can(permission[..idx], permission[(idx + 1)..] == "write");
    }

    private static IResult Execute(DbConnection c, DbTransaction? tx, Func<IResult> run, string? uniqueConflictMessage = null)
    {
        try
        {
            var result = run();
            if (result is IStatusCodeHttpResult { StatusCode: >= 400 }) return result;
            tx?.Commit();
            return result;
        }
        catch (DbException ex) when (Store.IsUniqueConflict(ex))
        {
            return ApiContract.Error(409, uniqueConflictMessage ?? "记录已存在，请刷新后重试。", "unique_conflict");
        }
        catch (DbException ex) when (Store.IsReferenceConflict(ex))
        {
            return ApiContract.Error(409, "关联记录已变更，请刷新后重试。", "reference_conflict");
        }
    }
}
