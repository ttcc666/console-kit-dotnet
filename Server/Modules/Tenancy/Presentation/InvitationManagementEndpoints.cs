using System.Net.Mail;
using ConsoleKit.Hosting;
using static ConsoleKit.Hosting.EndpointTransactions;
using static ConsoleKit.Hosting.RequestJson;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Tenancy;

// 为租户管理员提供邀请签发、列表和撤销入口。
static partial class InvitationManagement
{
    internal sealed record InviteBody(string? Email);

    /// <summary>注册签发、分页查看和撤销成员邀请的端点。</summary>
    /// <param name="app">接收端点或中间件配置的应用实例。</param>
    /// <param name="store">提供数据库连接和应用存储配置的服务。</param>
    public static void Map(WebApplication app, Store store)
    {
        // 核对租户所有者权限后签发目标邮箱的邀请。
        app.MapPost("/api/t/{tenant}/invite", (HttpContext h, string tenant, InviteBody data) => WithWrite(h, tenant, (c, tx, a) =>
        {
            var address = (data.Email ?? "").Trim().ToLowerInvariant();
            if (address is not { Length: > 3 and <= 254 } || !MailAddress.TryCreate(address, out var mail) || mail.Address != address)
                return Bad("邮箱格式无效。", "tenancy.invalid_email");
            var existing = By(c, tx, address, true);
            if ((existing is null || !TenantAccessRepository.HasMember(c, tx, tenant, existing.Id))
                && TenantLifecycle.CheckNewMembership(c, tx, tenant) is { } denied) return denied;
            var token = Issue(c, tx, tenant, a.User, address, Math.Clamp(store.Settings.RequireValue<int>("Auth:InviteHours"), 1, 168));
            return Results.Ok(new { path = "/auth/invite#token=" + token });
        }, store, lockScope: "invitations"))
            .WithMetadata(TenancySpecs.CreateInvitation, new PermissionResourceMetadata("invitations", "tenant-owner", "@tenant-owner")).RequireAuthorization();

        var routes = app.MapGroup("/api/t/{tenant}/invitations").RequireAuthorization();
        // 返回当前租户的邀请历史和分页信息。
        routes.MapGet("", (HttpContext h, string tenant, [AsParameters] PageQuery query) =>
            With(h, tenant, (c, _, _) =>
            {
                if (ApiContract.ValidatePage(query) is { } invalid) return invalid;
                var now = Now();
                var items = InvitationRepository.List(c, tenant, query);
                return ApiContract.Page(items.Select(i =>
                {
                    var expired = i.Status == "pending" && i.Expires <= now;
                    return new { id = i.Id, email = i.Email, created = i.Created, expires = i.Expires, status = expired ? "expired" : i.Status, closed = expired ? (long?)i.Expires : i.Closed };
                }), query);
            }, store))
            .WithMetadata(TenancySpecs.ListInvitations, new PermissionResourceMetadata("invitations", "tenant-owner", "@tenant-owner"));

        // 撤销指定邀请，并使仍有效的关联凭据失效。
        routes.MapDelete("/{id}", (HttpContext h, string tenant, string id) =>
        {
            if (!ConsoleKit.Infrastructure.Foundation.SnowflakeId.IsEntityId(id)) return Results.NotFound();
            return WithWrite(h, tenant, (c, tx, a) =>
            {
                var db = Orm(c, tx);
                var entry = InvitationRepository.Find(db, tenant, id);
                if (entry is null) return Results.NotFound();
                var now = Now();
                var revocation = TenantInvitation.DecideRevocation(entry.Status, entry.Expires, now);
                if (revocation == InvitationRevocation.AlreadyRevoked) return Results.NoContent();
                if (revocation != InvitationRevocation.Revoke) return Conflict();
                if (!RevokePendingInviteToken(c, tx, tenant, entry.Digest, now))
                    return Conflict();
                InvitationRepository.Revoke(db, tenant, id, now);
                Audit(c, tx, tenant, a.User, "invite.revoke", id);
                return Results.NoContent();
            }, store, lockScope: "invitations");
        })
            .WithMetadata(TenancySpecs.RevokeInvitation, new PermissionResourceMetadata("invitations", "tenant-owner", "@tenant-owner"));
    }
}
