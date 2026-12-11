using System.Data.Common;
using System.Net.Mail;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace ConsoleKit.Identity;

/// <summary>提供签发身份主体所需的账号标识、邮箱、密码哈希和版本。</summary>
public sealed record Account(string Id, string Email, string Hash, long Version);

/// <summary>封装 OIDC 颁发方、客户端标识及凭据供认证服务注册使用。</summary>
public sealed record OidcOptions(string? Issuer, string? ClientId, string? ClientSecret)
{
    /// <summary>只有颁发方使用绝对 HTTPS URI 且同时配置客户端标识与密钥时，才启用 OIDC。</summary>
    public bool Enabled => Uri.TryCreate(Issuer, UriKind.Absolute, out var uri) && uri.Scheme == "https"
        && !string.IsNullOrEmpty(ClientId) && !string.IsNullOrEmpty(ClientSecret);

    /// <summary>读取本地 OIDC 配置并生成外部登录选项。</summary>
    public static OidcOptions Read(IConfiguration c) => new(c["Oidc:Issuer"], c["Oidc:ClientId"], c["Oidc:ClientSecret"]);
}

internal interface IIdentityContract
{
    Account? By(DbConnection c, DbTransaction? tx, string value, bool email = false);
    void CreateAccount(DbConnection c, DbTransaction tx, Account account);
    void RevokeAccountVersion(DbConnection c, DbTransaction tx, string uid);
    Dictionary<string, string> ReadEmails(DbConnection c, DbTransaction? tx, string[] ids);
    List<string> ActiveSessionIds(DbConnection c, string[] sessions, long now);
    string? FederatedUserId(DbConnection c, string issuer, string subject);
    void InsertIdentity(DbConnection c, DbTransaction tx, string issuer, string subject, string user);
    bool PlatformAdmin(DbConnection c, DbTransaction? tx, string uid);
    void AddPlatformAdmin(DbConnection c, DbTransaction tx, string user);
    bool RemovePlatformAdmin(DbConnection c, DbTransaction tx, string user);
    bool Enrolled(DbConnection c, DbTransaction? tx, string uid);
    bool IsMfaRequired(DbConnection c, DbTransaction? tx);
    bool Pending(HttpContext h, DbConnection c);
    Task Enforce(HttpContext h, Func<Task> next, Store db);
    void IssueInviteToken(DbConnection c, DbTransaction tx, string tenant, string email, string digest, long expires);
    void RemoveInviteTokens(DbConnection c, DbTransaction tx, string tenant, string? email = null);
    bool RevokePendingInviteToken(DbConnection c, DbTransaction tx, string tenant, string digest, long now);
    void ConsumeInviteToken(DbConnection c, DbTransaction tx, string digest);
    int RemoveExpiredTokens(DbConnection c, long now);
    void ReplacePassword(DbConnection c, DbTransaction tx, string uid, string hash);
    bool? BindIdentity(DbConnection c, DbTransaction tx, string issuer, string subject, string user);
    bool IsActiveSession(DbConnection c, string session, string user, long now);
    bool RevokeSession(DbConnection c, DbTransaction tx, string session, string user, long at);
    void RevokeAllSessions(DbConnection c, DbTransaction tx, string uid);
    void LogoutSession(HttpContext h, Store db);
}

// 向其他模块及宿主暴露身份读取、会话校验、MFA 状态与凭据策略契约。
internal static class IdentityContract
{
    private const string SessionFactorClaim = "console_mfa_at";
    private static IIdentityContract? _current;
    private static IIdentityContract Current => _current ?? throw new InvalidOperationException("IdentityContract has not been registered.");

    internal static void Register(IIdentityContract contract) => _current = contract;

    public static string Uid(HttpContext h) => h.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
    public static string UserId(HttpContext h) => Uid(h);
    public static string Actor(HttpContext h) => Uid(h);

    public static ClaimsPrincipal Principal(Account a) => new(new ClaimsIdentity([
        new Claim(ClaimTypes.NameIdentifier, a.Id),
        new Claim(ClaimTypes.Email, a.Email),
        new Claim("rev", a.Version.ToString())
    ], CookieAuthenticationDefaults.AuthenticationScheme));

    public static bool Email(string? s)
        => s is { Length: > 3 and <= 254 } && MailAddress.TryCreate(s, out var address) && address.Address == s;

    public static int PasswordMin(IConfiguration c) => Math.Clamp(c.RequireValue<int>("Auth:PasswordMinLength"), 8, 128);
    public static int PasswordMax(IConfiguration c) => Math.Clamp(c.RequireValue<int>("Auth:PasswordMaxLength"), PasswordMin(c), 128);

    public static bool Password(string? s, IConfiguration c)
        => s is not null && s.Length >= PasswordMin(c) && s.Length <= PasswordMax(c) && !string.IsNullOrWhiteSpace(s);

    public static bool ValidToken(string? s) => s is { Length: 64 } && s.All(Uri.IsHexDigit);

    public static bool Verified(HttpContext h)
        => long.TryParse(h.User.FindFirstValue(SessionFactorClaim), out var n) && n > 0 && n <= Store.Now();

    public static bool Fresh(HttpContext h)
    {
        if (!long.TryParse(h.User.FindFirstValue(SessionFactorClaim), out var verifiedAt) || verifiedAt <= 0 || verifiedAt > Store.Now())
            return false;
        var minutes = Math.Clamp(h.RequestServices.GetRequiredService<IConfiguration>().RequireValue<int>("Auth:MfaFreshMinutes"), 1, 30);
        return Store.Now() - verifiedAt <= 60L * minutes;
    }

    public static IResult Challenge(bool enrolled) => ApiContract.Error(428,
        enrolled ? "请完成双因素验证。" : "管理员需要先开启双因素验证。",
        enrolled ? "mfa_verification_required" : "mfa_enrollment_required");

    public static IResult RecentRequired() => ApiContract.Error(428, "请重新完成双因素验证后再执行此操作。", code: "mfa_recent_required");

    public static Account? By(DbConnection c, DbTransaction? tx, string value, bool email = false) => Current.By(c, tx, value, email);
    public static void CreateAccount(DbConnection c, DbTransaction tx, Account account) => Current.CreateAccount(c, tx, account);
    public static void RevokeAccountVersion(DbConnection c, DbTransaction tx, string uid) => Current.RevokeAccountVersion(c, tx, uid);
    public static Dictionary<string, string> ReadEmails(DbConnection c, DbTransaction? tx, string[] ids) => Current.ReadEmails(c, tx, ids);
    public static List<string> ActiveSessionIds(DbConnection c, string[] sessions, long now) => Current.ActiveSessionIds(c, sessions, now);
    public static string? FederatedUserId(DbConnection c, string issuer, string subject) => Current.FederatedUserId(c, issuer, subject);
    public static void InsertIdentity(DbConnection c, DbTransaction tx, string issuer, string subject, string user) => Current.InsertIdentity(c, tx, issuer, subject, user);
    public static bool PlatformAdmin(DbConnection c, DbTransaction? tx, string uid) => Current.PlatformAdmin(c, tx, uid);
    public static void AddPlatformAdmin(DbConnection c, DbTransaction tx, string user) => Current.AddPlatformAdmin(c, tx, user);
    public static bool RemovePlatformAdmin(DbConnection c, DbTransaction tx, string user) => Current.RemovePlatformAdmin(c, tx, user);
    public static bool Enrolled(DbConnection c, DbTransaction? tx, string uid) => Current.Enrolled(c, tx, uid);
    public static bool IsMfaRequired(DbConnection c, DbTransaction? tx) => Current.IsMfaRequired(c, tx);
    public static bool Pending(HttpContext h, DbConnection c) => Current.Pending(h, c);
    public static Task Enforce(HttpContext h, Func<Task> next, Store db) => Current.Enforce(h, next, db);
    public static void IssueInviteToken(DbConnection c, DbTransaction tx, string tenant, string email, string digest, long expires) => Current.IssueInviteToken(c, tx, tenant, email, digest, expires);
    public static void RemoveInviteTokens(DbConnection c, DbTransaction tx, string tenant, string? email = null) => Current.RemoveInviteTokens(c, tx, tenant, email);
    public static bool RevokePendingInviteToken(DbConnection c, DbTransaction tx, string tenant, string digest, long now) => Current.RevokePendingInviteToken(c, tx, tenant, digest, now);
    public static void ConsumeInviteToken(DbConnection c, DbTransaction tx, string digest) => Current.ConsumeInviteToken(c, tx, digest);
    public static int RemoveExpiredTokens(DbConnection c, long now) => Current.RemoveExpiredTokens(c, now);
    public static void ReplacePassword(DbConnection c, DbTransaction tx, string uid, string hash) => Current.ReplacePassword(c, tx, uid, hash);
    public static bool? BindIdentity(DbConnection c, DbTransaction tx, string issuer, string subject, string user) => Current.BindIdentity(c, tx, issuer, subject, user);
    public static bool IsActiveSession(DbConnection c, string session, string user, long now) => Current.IsActiveSession(c, session, user, now);
    public static bool RevokeSession(DbConnection c, DbTransaction tx, string session, string user, long at) => Current.RevokeSession(c, tx, session, user, at);
    public static void RevokeAllSessions(DbConnection c, DbTransaction tx, string uid) => Current.RevokeAllSessions(c, tx, uid);
    public static void LogoutSession(HttpContext h, Store db) => Current.LogoutSession(h, db);
}

/// <summary>描述模拟登录及退出模拟的身份结果。</summary>
public sealed record ImpersonateResult(string Email, string? ImpersonatedBy = null);
