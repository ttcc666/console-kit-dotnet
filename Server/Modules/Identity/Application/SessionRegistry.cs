using System.Data.Common;
using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using static ConsoleKit.Infrastructure.Persistence.Store;


namespace ConsoleKit.Identity;

// 把浏览器登录票据与服务端会话关联，使撤销和账号版本变更能够生效。
static partial class SessionRegistry
{
    const string SessionClaim = "console_session_id";
    const string VersionClaim = "rev";


    /// <summary>Cookie 签发时建立或续用服务端会话；续用必须匹配有效期与账号版本。</summary>
    /// <param name="ctx">Cookie 签入上下文，包含即将签发的声明和票据属性。</param>
    /// <param name="db">提供数据库连接和应用存储配置的服务。</param>
    /// <returns>表示 Cookie 签发或验证回调完成的任务，票据有效性由上下文更新体现。</returns>
    public static Task SignIn(CookieSigningInContext ctx, Store db)
    {
        var uid = UserId(ctx.Principal);
        if (uid is null || ctx.Principal?.Identity is not ClaimsIdentity identity ||
            !Version(ctx.Principal, out var version))
            return Task.CompletedTask;

        var now = Now();
        string? claimed = Id(ctx.Principal);
        using var c = db.Open();
        using var tx = c.BeginTransaction();
        Lock(c, tx, "account:" + uid);
        if (By(c, tx, uid)?.Version != version) return Invalidate(identity);

        if (claimed is not null)
        {
            // MFA upgrades the already-authenticated cookie, not the device session.
            // Only a locally authenticated request can carry its existing registry identifier
            // and switch from its previous account version during initial MFA enrollment.
            if (!IsId(claimed) || UserId(ctx.HttpContext.User) != uid ||
                Id(ctx.HttpContext.User) != claimed ||
                !Version(ctx.HttpContext.User, out var priorVersion)) return Invalidate(identity);

            var sql = Orm(c, tx);
            var existing = SessionRepository.Renewable(sql, claimed, uid, now);
            if (existing is null || !SessionLifetime.CanReissue(existing.Version, priorVersion, existing.ExpiresAt, now))
                return Invalidate(identity);
            if (priorVersion != version && SessionRepository.AdvanceVersion(sql, claimed, uid, priorVersion, version, now) != 1) return Invalidate(identity);

            // Signing the replacement cannot extend the original absolute lifetime.
            ctx.Properties.ExpiresUtc = DateTimeOffset.FromUnixTimeSeconds(existing.ExpiresAt);
            tx.Commit();
            return Task.CompletedTask;
        }

        var expires = ctx.Properties.ExpiresUtc?.ToUnixTimeSeconds() ?? SessionLifetime.DefaultExpiry(now, Math.Clamp(db.Settings.RequireValue<int>("Auth:SessionHours"), 1, 168));
        if (!SessionLifetime.IsLive(expires, now)) return Invalidate(identity);
        var sid = Guid.NewGuid().ToString("N"); // Opaque security handle, not a business ID.
        var storage = Orm(c, tx);
        SessionRepository.Insert(storage, new AuthSessionRow
        {
            Id = sid,
            UserId = uid,
            Version = version,
            Client = Client(ctx.Request.Headers.UserAgent.ToString()),
            CreatedAt = now,
            LastSeenAt = now,
            ExpiresAt = expires
        });
        // Keep just a short grace period of expired rows for accounts that log in again;
        // account audit entries are independent of registry retention.
        var historyCutoff = now - Math.Clamp(db.Settings.RequireValue<int>("Auth:SessionHistoryDays"), 1, 365) * 86_400L;
        SessionRepository.Prune(storage, uid, historyCutoff);
        tx.Commit();
        identity.AddClaim(new Claim(SessionClaim, sid));
        ctx.Properties.ExpiresUtc = DateTimeOffset.FromUnixTimeSeconds(expires);
        return Task.CompletedTask;
    }

    /// <summary>移除票据和服务端会话之间的声明，使竞态中失效的票据在后续认证时被拒绝。</summary>
    /// <param name="identity">本次签发或验证中的账号声明身份。</param>
    /// <returns>表示 Cookie 签发或验证回调完成的任务，票据有效性由上下文更新体现。</returns>
    static Task Invalidate(ClaimsIdentity identity)
    {
        // CookieSigningInContext cannot reject a ticket. Remove the local linkage so
        // the next authentication rejects a raced issue/renewal instead of resurrecting it.
        foreach (var claim in identity.FindAll(SessionClaim).ToArray()) identity.RemoveClaim(claim);
        return Task.CompletedTask;
    }

    /// <summary>校验会话注册、账号版本及绝对有效期；有效时按间隔刷新活动时间，失效时拒绝票据。</summary>
    /// <param name="ctx">待验证的 Cookie 票据及其请求上下文。</param>
    /// <param name="db">提供数据库连接和应用存储配置的服务。</param>
    /// <returns>表示 Cookie 签发或验证回调完成的任务，票据有效性由上下文更新体现。</returns>
    public static async Task Validate(CookieValidatePrincipalContext ctx, Store db)
    {
        var sid = Id(ctx.Principal);
        var uid = UserId(ctx.Principal);
        var now = Now();
        bool valid = false;
        if (IsId(sid) && uid is not null && Version(ctx.Principal, out var version))
        {
            using var c = db.Open();
            var sql = Orm(c);
            var row = SessionRepository.Activity(sql, sid, uid, version, now);
            if (row is not null)
            {
                valid = true;
                var interval = Math.Clamp(db.Settings.RequireValue<int>("Auth:SessionUpdateSeconds"), 1, 3600);
                if (SessionLifetime.ShouldRefreshActivity(row.LastSeenAt, now, interval))
                {
                    var lastCutoff = now - interval;
                    SessionRepository.Touch(sql, sid, uid, version, now, lastCutoff);
                }
            }
        }
        if (!valid)
        {
            ctx.RejectPrincipal();
            await ctx.HttpContext.SignOutAsync();
        }
    }

    /// <summary>在账号事务锁内撤销本次浏览器对应的会话。</summary>
    /// <param name="h">当前 HTTP 请求的身份、请求数据和响应上下文。</param>
    /// <param name="db">提供数据库连接和应用存储配置的服务。</param>
    public static void Logout(HttpContext h, Store db)
    {
        var uid = UserId(h.User);
        if (uid is null) return;
        using var c = db.Open(); using var tx = c.BeginTransaction();
        Lock(c, tx, "account:" + uid);
        if (Id(h.User) is string sid)
        {
            long now = Now();
            SessionRepository.Logout(c, tx, uid, sid, now);
        }
        Audit(c, tx, null, uid, "auth.logout");
        tx.Commit();
    }

    /// <summary>构建要求先通过双因素验证的 HTTP 428 响应。</summary>
    /// <returns>带有下一步 MFA 要求的问题响应，HTTP 状态为 428。</returns>
    static IResult RequireFactor() => ApiContract.Error(428, "请先完成双因素验证。", code: "mfa_verification_required");
    /// <summary>从认证主体中取出服务端会话标识；没有对应声明时返回 null。</summary>
    /// <param name="p">从登录票据恢复的身份声明集合。</param>
    /// <returns>声明中的会话标识；声明缺失时为 null。</returns>
    static string? Id(ClaimsPrincipal? p) => p?.FindFirstValue(SessionClaim);
    /// <summary>读取账号标识声明；未认证或缺少声明时返回 null。</summary>
    /// <param name="p">从登录票据恢复的身份声明集合。</param>
    /// <returns>声明中的账号标识；声明缺失时为 null。</returns>
    static string? UserId(ClaimsPrincipal? p) => p?.FindFirstValue(ClaimTypes.NameIdentifier);
    /// <summary>将票据中的账号版本按固定区域解析为整数，通过输出参数交给调用方。</summary>
    /// <param name="p">从登录票据恢复的身份声明集合。</param>
    /// <param name="v">成功时写入解析后的账号版本。</param>
    /// <returns>成功解析时为 true 并写入 v，否则为 false。</returns>
    static bool Version(ClaimsPrincipal? p, out long v)
        => long.TryParse(p?.FindFirstValue(VersionClaim), NumberStyles.None, CultureInfo.InvariantCulture, out v);
    /// <summary>验证是否为无分隔符的 32 字符会话 GUID。</summary>
    /// <param name="id">本次操作定位的业务标识。</param>
    /// <returns>能按指定格式解析为 GUID 时为 true。</returns>
    static bool IsId(string? id) => id is { Length: 32 } && Guid.TryParseExact(id, "N", out _);

    // Keep only broad labels, never persist the raw User-Agent or IP.
    /// <summary>从 User-Agent 提取有限的浏览器和平台标签，不直接保存完整客户端字符串。</summary>
    /// <param name="raw">客户端原始文本，供有限格式解析。</param>
    /// <returns>浏览器和系统的简短分类标签。</returns>
    static string Client(string raw)
    {
        // 忽略大小写匹配当前 User-Agent 中的浏览器或平台片段。
        // s：待校验或转换的文本。
        // 返回值：原始客户端文本包含指定标记时为 true。
        bool Has(string s) => raw.Contains(s, StringComparison.OrdinalIgnoreCase);
        var browser = Has("Edg") ? "Edge" : Has("Firefox") || Has("FxiOS") ? "Firefox" :
            Has("Chrome") || Has("CriOS") ? "Chrome" : Has("Safari") ? "Safari" : null;
        var os = Has("Android") ? "Android" : Has("iPhone") || Has("iPad") ? "iOS" :
            Has("Windows") ? "Windows" : Has("Macintosh") ? "macOS" : Has("Linux") ? "Linux" : null;
        return (browser, os) switch
        {
            (not null, not null) => browser + " · " + os,
            _ => browser ?? os ?? "未知客户端"
        };
    }
}
