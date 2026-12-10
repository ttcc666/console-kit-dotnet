using System.Data.Common;
using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using static ConsoleKit.Infrastructure.Persistence.Store;


namespace ConsoleKit.Identity;

// 提供当前账号的会话列表与撤销入口。
static partial class SessionRegistry
{
    /// <summary>注册当前账号查看和撤销会话的端点。</summary>
    /// <param name="app">接收端点或中间件配置的应用实例。</param>
    /// <param name="db">提供数据库连接和应用存储配置的服务。</param>
    public static void Map(WebApplication app, Store db)
    {
        var group = app.MapGroup("/api/security/sessions").RequireAuthorization();
        // 分页列出当前账号的活动会话，并标出本次使用的会话。
        group.MapGet("", (HttpContext h, [AsParameters] PageQuery query) =>
        {
            var uid = UserId(h.User);
            if (uid is null || !Version(h.User, out var version)) return Results.Unauthorized();
            using var c = db.Open();
            if (PlatformSecurity.Pending(h, c)) return RequireFactor();
            if (ApiContract.ValidatePage(query) is { } invalid) return invalid;
            var sid = Id(h.User);
            long now = Now();
            var rows = SessionRepository.ListActive(c, uid, version, sid, now, query);
            return ApiContract.Page(rows.Select(r => new
            {
                id = r.Id,
                current = r.Id == sid,
                client = r.Client,
                createdAt = DateTimeOffset.FromUnixTimeSeconds(r.CreatedAt),
                lastSeenAt = DateTimeOffset.FromUnixTimeSeconds(r.LastSeenAt),
                expiresAt = DateTimeOffset.FromUnixTimeSeconds(r.ExpiresAt)
            }), query);
        })
            .WithMetadata(IdentitySpecs.ListSessions, new ConsoleKit.Tenancy.PermissionResourceMetadata("identity", "cookie", "@account"));
        // 撤销路径指定的本账号会话，使用认证主体约束目标范围。
        group.MapDelete("/{id}", async (HttpContext h, string id) =>
        {
            var uid = UserId(h.User);
            if (uid is null || !Version(h.User, out var version)) return Results.Unauthorized();
            if (!IsId(id)) return Results.NotFound();
            using (var c = db.Open())
            {
                if (PlatformSecurity.Pending(h, c)) return RequireFactor();
                using var tx = c.BeginTransaction();
                Lock(c, tx, "account:" + uid);
                var now = Now();
                var sid = Id(h.User);
                if (By(c, tx, uid)?.Version != version || !SessionRepository.IsLive(c, tx, uid, sid, version, now))
                    return Results.Unauthorized();
                if (!SessionRepository.Revoke(c, tx, uid, id, version, now))
                    return Results.NotFound();
                Audit(c, tx, null, uid, "auth.session_revoked", id);
                tx.Commit();
            }
            if (id == Id(h.User)) await h.SignOutAsync();
            return Results.NoContent();
        })
            .WithMetadata(IdentitySpecs.RevokeSession, new ConsoleKit.Tenancy.PermissionResourceMetadata("identity", "cookie", "@account"));
    }
}
