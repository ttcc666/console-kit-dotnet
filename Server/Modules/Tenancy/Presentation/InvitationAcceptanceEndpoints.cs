using System.Net;
using System.Net.Mail;
using System.Security.Claims;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using System.Data.Common;
using Microsoft.AspNetCore.DataProtection;
using static ConsoleKit.Infrastructure.Persistence.Store;
using ConsoleKit.Identity;
using ConsoleKit.Tenancy;
using ConsoleKit.Hosting;
namespace ConsoleKit.Tenancy;

// 将接受邀请的请求连接到邀请消费和登录会话流程。
static class InvitationAcceptanceEndpoints
{
    /// <summary>注册公开的邀请消费流程。</summary>
    /// <param name="app">接收端点或中间件配置的应用实例。</param>
    /// <param name="store">提供数据库连接和应用存储配置的服务。</param>
    public static void Map(WebApplication app, Store store)
    {
        var hasher = new PasswordHasher<string>();
        // 验证一次性凭据并接受成员邀请，在数据库变更提交后建立相应会话。
        app.MapPost("/api/invite/accept", async (HttpContext h, InviteAcceptInput input) =>
        {
            if (!ValidToken(input.Token)) return Bad("邀请无效。");
            string tenant;
            Account? a;
            bool signed = h.User.Identity?.IsAuthenticated == true;
            using (var c = store.Open()) using (var tx = c.BeginTransaction())
            {
                var db = Orm(c, tx);
                var digest = Digest(input.Token!);
                Lock(c, tx, "consolekit-invite:" + digest);
                var item = InvitationRepository.Current(db, digest, Now());
                if (item?.Tenant is null) return Bad("邀请已过期或已使用。");
                var email = item.Email; tenant = item.Tenant;
                Lock(c, tx, "tenant:" + tenant);
                if (InvitationRepository.Current(db, digest, Now()) is null) return Bad("邀请已失效或租户暂停。");
                if (!TenantLifecycle.AllowsAccess(c, tx, tenant)) return Bad("租户已到期或不可用。");
                Lock(c, tx, "consolekit-account-email:" + email);
                a = By(c, tx, email, true);
                if (a is not null && (!signed || Uid(h) != a.Id)) return ApiContract.Error(409, "请先登录受邀邮箱对应的账号，再接受邀请。");
                if (a is null)
                {
                    if (signed || !Password(input.Password, store.Settings)) return Bad($"请退出其他账号，并设置 {PasswordMin(store.Settings)}–{PasswordMax(store.Settings)} 位密码。");
                    a = new(Key(), email, hasher.HashPassword(email, input.Password!), 0);
                    CreateAccount(c, tx, a);
                }
                var accountId = a.Id;
                var current = TenantAccessRepository.FindMember(db, tenant, accountId);
                if (current is not null && current.Active == 0) return Results.StatusCode(403);
                if (current is null)
                {
                    if (TenantLifecycle.CheckNewMembership(c, tx, tenant) is { } denied) return denied;
                    TenantAccessRepository.AddMember(db, tenant, accountId);
                }
                InvitationManagement.Accepted(c, tx, tenant, digest, accountId);
                ConsumeInviteToken(c, tx, digest); tx.Commit();
            }
            if (!signed) await h.SignInAsync(Principal(a)); return Results.Ok(new { tenant });
        })
            .WithMetadata(TenancySpecs.AcceptInvitation, new ConsoleKit.Tenancy.PermissionResourceMetadata("invitations", "manual-or-dynamic")).RequireRateLimiting("credentials");
    }
    /// <summary>携带邀请令牌及接受邀请时验证或设置的密码。</summary>
    /// <param name="Token">接受邀请所需的一次性凭据。</param>
    /// <param name="Password">用于本次登录、校验或重置的密码明文。</param>
    sealed record InviteAcceptInput(string? Token, string? Password);
}
