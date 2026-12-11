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
using ConsoleKit.Operations;
using ConsoleKit.Hosting;
namespace ConsoleKit.Identity;

// 注册登录及账号相关请求，在认证成功后建立应用会话。
static class IdentityEndpoints
{
    /// <summary>注册 OIDC、本地登录、登出、凭据撤销及密码重置端点。</summary>
    /// <param name="app">接收端点或中间件配置的应用实例。</param>
    /// <param name="store">提供数据库连接和应用存储配置的服务。</param>
    /// <param name="oidc">外部身份提供方的配置或启用标志。</param>
    public static void Map(WebApplication app, Store store, OidcOptions oidc)
    {
        var hasher = new PasswordHasher<string>();
        var dummy = hasher.HashPassword("dummy", Token());
        var configuration = app.Configuration;
        // 根据 OIDC 配置发起外部身份挑战。
        app.MapGet("/api/oidc", () => oidc.Enabled ? Results.Challenge(new AuthenticationProperties { RedirectUri = "/" }, ["oidc"]) : Results.NotFound())
            .WithMetadata(IdentitySpecs.StartOidc, new ConsoleKit.Tenancy.PermissionResourceMetadata("identity", "anonymous")).RequireRateLimiting("credentials");
        // 校验账号凭据并签发 Cookie；哈希需升级时以原值为条件更新。
        app.MapPost("/api/login", async (HttpContext h, Login input) =>
        {
            var email = (input.Email ?? "").Trim();
            if (!Email(email) || input.Password is null || input.Password.Length < 1 || input.Password.Length > PasswordMax(store.Settings)) return Results.Unauthorized();
            Account? a;
            using (var c = store.Open()) a = By(c, null, email, true);
            var verification = hasher.VerifyHashedPassword(a?.Email ?? "dummy", a?.Hash ?? dummy, input.Password);
            if (verification == PasswordVerificationResult.Failed || a is null)
            {
                using var c = store.Open(); Audit(c, null, null, null, "auth.failed"); return Results.Unauthorized();
            }
            if (verification == PasswordVerificationResult.SuccessRehashNeeded)
            {
                var upgraded = hasher.HashPassword(a.Email, input.Password);
                using var c = store.Open(); AccountRepository.UpgradeHash(c, a, upgraded);
            }
            await h.SignInAsync(Principal(a));
            using (var c = store.Open()) Audit(c, null, null, a.Id, "auth.login");
            return Results.NoContent();
        })
            .WithMetadata(IdentitySpecs.Login, new ConsoleKit.Tenancy.PermissionResourceMetadata("identity", "anonymous")).RequireRateLimiting("credentials");
        // 撤销当前服务端会话并清除浏览器登录票据。
        app.MapPost("/api/logout", async (HttpContext h) =>
        {
            SessionRegistry.Logout(h, store); await h.SignOutAsync(); return Results.NoContent();
        })
            .WithMetadata(IdentitySpecs.Logout, new ConsoleKit.Tenancy.PermissionResourceMetadata("identity", "cookie", "@account")).RequireAuthorization();
        // 推进账号版本以撤销旧凭据，并退出当前登录。
        app.MapPost("/api/revoke", async (HttpContext h) =>
        {
            using var c = store.Open(); using var tx = c.BeginTransaction();
            var uid = Uid(h);
            Lock(c, tx, "account:" + uid);
            RevokeAccountVersion(c, tx, uid);
            SessionRepository.RevokeAll(c, tx, uid); Audit(c, tx, null, uid, "auth.revoke"); tx.Commit();
            await h.SignOutAsync(); return Results.NoContent();
        })
            .WithMetadata(IdentitySpecs.RevokeAllSessions, new ConsoleKit.Tenancy.PermissionResourceMetadata("identity", "cookie", "@account")).RequireAuthorization();
        // 查询当前账号邮箱、代登状态和可进入的租户列表。
        app.MapGet("/api/me", (HttpContext h) =>
        {
            using var c = store.Open();
            var impersonatedBy = h.User.FindFirstValue("impersonator_email");
            return Results.Ok(new
            {
                email = h.User.FindFirstValue(ClaimTypes.Email),
                impersonatedBy,
                tenants = PlatformSecurity.Pending(h, c) ? [] : ActiveTenants(c, null, Uid(h), Now())
            });
        })
            .WithMetadata(IdentitySpecs.GetCurrentUser, new ConsoleKit.Tenancy.PermissionResourceMetadata("identity", "cookie", "@account")).RequireAuthorization();
        // 接收密码重置申请，避免通过公开结果暴露账号是否存在。
        app.MapPost("/api/reset/request", async (HttpContext h, ResetRequestInput input) =>
        {
            var email = (input.Email ?? "").Trim();
            var host = configuration["Mail:Host"]; var from = configuration["Mail:From"]; var origin = configuration["Console:PublicUrl"];
            if (!Email(email) || string.IsNullOrWhiteSpace(host) || !Email(from) || !Uri.TryCreate(origin, UriKind.Absolute, out var root) || root.Scheme != "https") return Results.NoContent();
            Account? a;
            string token = Token();
            using (var c = store.Open())
            {
                a = By(c, null, email, true);
                if (a is not null)
                    AccountRepository.IssueResetToken(c, Digest(token), a, Now() + 60L * Math.Clamp(configuration.RequireValue<int>("Auth:ResetMinutes"), 1, 1440));
            }
            if (a is not null)
            {
                try
                {
                    using var smtp = new SmtpClient(host, configuration.RequireValue<int>("Mail:Port")) { EnableSsl = true, Timeout = 1000 * Math.Clamp(configuration.RequireValue<int>("Mail:TimeoutSeconds"), 1, 120) };
                    if (configuration["Mail:User"] is string user) smtp.Credentials = new NetworkCredential(user, configuration["Mail:Password"]);
                    var subject = h.RequestServices.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<SharedResource>>()["auth.reset_email.subject"].Value;
                    using var msg = new MailMessage(from!, a.Email, subject, new Uri(root, "/auth/reset#token=" + token).AbsoluteUri);
                    await smtp.SendMailAsync(msg).WaitAsync(TimeSpan.FromSeconds(Math.Clamp(configuration.RequireValue<int>("Mail:TimeoutSeconds"), 1, 120)));
                }
                catch (Exception) { app.Logger.LogWarning("Password reset delivery failed"); }
            }
            return Results.NoContent();
        })
            .WithMetadata(IdentitySpecs.RequestPasswordReset, new ConsoleKit.Tenancy.PermissionResourceMetadata("identity", "anonymous")).RequireRateLimiting("credentials");
        // 消费仍有效的重置凭据并更新密码及账号版本。
        app.MapPost("/api/reset/confirm", async (HttpContext h, ResetConfirmInput input) =>
        {
            var min = PasswordMin(store.Settings);
            var max = PasswordMax(store.Settings);
            if (!ValidToken(input.Token) || !Password(input.Password, store.Settings))
                return Bad($"链接或密码无效。密码须为 {min}–{max} 位。", "identity.reset_invalid_token_or_password", new Dictionary<string, object?> { ["min"] = min, ["max"] = max });
            using var c = store.Open(); using var tx = c.BeginTransaction();
            var digest = Digest(input.Token!);
            Lock(c, tx, "consolekit-reset:" + digest);
            var sql = Orm(c, tx);
            long now = Now();
            var item = AccountRepository.ResetToken(sql, digest, now);
            if (item?.UserId is not string uid) return Bad("重置链接失效。", "identity.reset_token_expired");
            Lock(c, tx, "consolekit-reset-account:" + uid);
            Lock(c, tx, "account:" + uid);
            now = Now();
            if (!AccountRepository.ConsumeResetToken(sql, digest, now)) return Bad("重置链接失效。", "identity.reset_token_expired");
            ReplacePassword(c, tx, uid, hasher.HashPassword(item.Email, input.Password!));
            SessionRepository.RevokeAll(c, tx, uid);
            AccountRepository.RemoveResetTokens(sql, uid);
            Audit(c, tx, null, uid, "auth.reset"); tx.Commit();
            await h.SignOutAsync(); return Results.NoContent();
        })
            .WithMetadata(IdentitySpecs.ConfirmPasswordReset, new ConsoleKit.Tenancy.PermissionResourceMetadata("identity", "anonymous")).RequireRateLimiting("credentials");
        // 读取当前账号个人资料（邮箱、昵称、手机号、头像地址）。
        app.MapGet("/api/profile", (HttpContext h) =>
        {
            var uid = Uid(h);
            using var c = store.Open();
            var acc = By(c, null, uid);
            if (acc is null) return Results.Unauthorized();
            var prof = AccountRepository.ReadProfile(c, null, uid);
            return Results.Ok(new { id = acc.Id, email = acc.Email, displayName = prof?.DisplayName ?? "", phone = prof?.Phone ?? "", avatarUrl = prof?.AvatarUrl ?? "" });
        })
            .WithMetadata(IdentitySpecs.GetProfile, new ConsoleKit.Tenancy.PermissionResourceMetadata("identity", "cookie", "@account")).RequireAuthorization();
        // 修改当前账号基本信息（昵称、头像地址）。
        app.MapPut("/api/profile", (HttpContext h, ProfileUpdateInput input) =>
        {
            var uid = Uid(h);
            var displayName = (input.DisplayName ?? "").Trim();
            var avatarUrl = (input.AvatarUrl ?? "").Trim();
            if (displayName.Length > 80) return Bad("昵称不能超过 80 个字符。", "identity.invalid_display_name");
            if (avatarUrl.Length > 300) return Bad("头像地址不能超过 300 个字符。", "identity.invalid_avatar_length");
            if (avatarUrl.Length > 0 && !(avatarUrl.StartsWith("/") || avatarUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || avatarUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase)))
                return Bad("头像地址必须为站内路径或 HTTP(S) 链接。", "identity.invalid_avatar_url");
            using var c = store.Open(); using var tx = c.BeginTransaction();
            Lock(c, tx, "account:" + uid);
            var acc = By(c, tx, uid); if (acc is null) return Results.Unauthorized();
            var existing = AccountRepository.ReadProfile(c, tx, uid);
            var row = new AccountProfileRow
            {
                UserId = uid,
                DisplayName = displayName.Length == 0 ? null : displayName,
                Phone = existing?.Phone,
                AvatarUrl = avatarUrl.Length == 0 ? null : avatarUrl,
                UpdatedAt = Now()
            };
            AccountRepository.SaveProfile(c, tx, row);
            Audit(c, tx, null, uid, "profile.updated"); tx.Commit();
            return Results.Ok(new { id = acc.Id, email = acc.Email, displayName = row.DisplayName ?? "", phone = row.Phone ?? "", avatarUrl = row.AvatarUrl ?? "" });
        })
            .WithMetadata(IdentitySpecs.UpdateProfile, new ConsoleKit.Tenancy.PermissionResourceMetadata("identity", "cookie", "@account")).RequireAuthorization();
        // 个人中心校验当前密码后直接修改密码并重新签发当前会话。
        app.MapPost("/api/profile/password", async (HttpContext h, ChangePasswordInput input) =>
        {
            var uid = Uid(h);
            var min = PasswordMin(store.Settings);
            var max = PasswordMax(store.Settings);
            if (string.IsNullOrEmpty(input.CurrentPassword) || !Password(input.NewPassword, store.Settings))
                return Bad($"新密码无效，长度须为 {min}–{max} 位。", "identity.invalid_new_password", new Dictionary<string, object?> { ["min"] = min, ["max"] = max });
            Account? updated;
            using (var c = store.Open()) using (var tx = c.BeginTransaction())
            {
                Lock(c, tx, "account:" + uid);
                var acc = By(c, tx, uid); if (acc is null) return Results.Unauthorized();
                if (hasher.VerifyHashedPassword(acc.Email, acc.Hash, input.CurrentPassword) == PasswordVerificationResult.Failed)
                    return Bad("当前密码不正确。", "identity.current_password_incorrect");
                ReplacePassword(c, tx, uid, hasher.HashPassword(acc.Email, input.NewPassword!));
                SessionRepository.RevokeAll(c, tx, uid);
                Audit(c, tx, null, uid, "profile.password_changed");
                updated = By(c, tx, uid);
                tx.Commit();
            }
            if (updated is not null) await h.SignInAsync(Principal(updated));
            return Results.NoContent();
        })
            .WithMetadata(IdentitySpecs.ChangePassword, new ConsoleKit.Tenancy.PermissionResourceMetadata("identity", "cookie", "@account")).RequireAuthorization().RequireRateLimiting("credentials");
        // 个人中心校验当前密码后修改手机号和/或邮箱。
        app.MapPut("/api/profile/contact", async (HttpContext h, ContactUpdateInput input) =>
        {
            var uid = Uid(h);
            if (string.IsNullOrEmpty(input.CurrentPassword)) return Bad("请输入当前密码以确认修改。", "identity.current_password_required");
            var phone = (input.Phone ?? "").Trim();
            var email = (input.Email ?? "").Trim();
            if (phone.Length > 32 || (phone.Length > 0 && !Regex.IsMatch(phone, @"^[0-9+\-\s]{5,32}$"))) return Bad("手机号格式无效。", "identity.invalid_phone");
            if (email.Length > 0 && !Email(email)) return Bad("邮箱格式无效。", "identity.invalid_email");
            Account? updated = null; bool emailChanged = false;
            string savedPhone = ""; string savedEmail = ""; string savedName = ""; string savedAvatar = "";
            using (var c = store.Open()) using (var tx = c.BeginTransaction())
            {
                Lock(c, tx, "account:" + uid);
                var acc = By(c, tx, uid); if (acc is null) return Results.Unauthorized();
                if (hasher.VerifyHashedPassword(acc.Email, acc.Hash, input.CurrentPassword) == PasswordVerificationResult.Failed)
                    return Bad("当前密码不正确。", "identity.current_password_incorrect");
                if (email.Length > 0 && !string.Equals(email, acc.Email, StringComparison.OrdinalIgnoreCase))
                {
                    if (!AccountRepository.ReplaceEmail(c, tx, uid, email)) return ApiContract.Error(409, "该邮箱已被其他账号使用。", "identity.email_in_use");
                    SessionRepository.RevokeAll(c, tx, uid);
                    emailChanged = true;
                    updated = By(c, tx, uid);
                }
                var existing = AccountRepository.ReadProfile(c, tx, uid);
                var row = new AccountProfileRow
                {
                    UserId = uid,
                    DisplayName = existing?.DisplayName,
                    Phone = phone.Length == 0 ? null : phone,
                    AvatarUrl = existing?.AvatarUrl,
                    UpdatedAt = Now()
                };
                AccountRepository.SaveProfile(c, tx, row);
                Audit(c, tx, null, uid, "profile.contact_updated");
                tx.Commit();
                savedPhone = row.Phone ?? ""; savedEmail = updated?.Email ?? acc.Email; savedName = row.DisplayName ?? ""; savedAvatar = row.AvatarUrl ?? "";
            }
            if (emailChanged && updated is not null) await h.SignInAsync(Principal(updated));
            return Results.Ok(new { id = uid, email = savedEmail, displayName = savedName, phone = savedPhone, avatarUrl = savedAvatar });
        })
            .WithMetadata(IdentitySpecs.UpdateProfileContact, new ConsoleKit.Tenancy.PermissionResourceMetadata("identity", "cookie", "@account")).RequireAuthorization().RequireRateLimiting("credentials");
    }
    /// <summary>描述申请密码重置时使用的邮箱。</summary>
    /// <param name="Email">账号或邀请目标的邮箱。</param>
    sealed record ResetRequestInput(string? Email);
    /// <summary>描述账号密码登录所需的身份字段。</summary>
    /// <param name="Email">账号或邀请目标的邮箱。</param>
    /// <param name="Password">用于本次登录、校验或重置的密码明文。</param>
    sealed record Login(string? Email, string? Password);
    /// <summary>携带一次性重置令牌和新密码。</summary>
    /// <param name="Token">密码重置请求签发的一次性令牌。</param>
    /// <param name="Password">用于本次登录、校验或重置的密码明文。</param>
    sealed record ResetConfirmInput(string? Token, string? Password);
    sealed record ProfileUpdateInput(string? DisplayName, string? AvatarUrl);
    sealed record ChangePasswordInput(string? CurrentPassword, string? NewPassword);
    sealed record ContactUpdateInput(string? CurrentPassword, string? Email, string? Phone);
}
