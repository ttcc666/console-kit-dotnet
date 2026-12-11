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

// 装配身份验证服务及其端点，并读取外部登录配置。
static class IdentityModule
{
    private sealed class IdentityContractService : IIdentityContract
    {
        public Account? By(DbConnection c, DbTransaction? tx, string value, bool email = false) => AccountRepository.By(c, tx, value, email);
        public void CreateAccount(DbConnection c, DbTransaction tx, Account account) => AccountRepository.CreateAccount(c, tx, account);
        public void RevokeAccountVersion(DbConnection c, DbTransaction tx, string uid) => AccountRepository.RevokeAccountVersion(c, tx, uid);
        public Dictionary<string, string> ReadEmails(DbConnection c, DbTransaction? tx, string[] ids) => AccountRepository.ReadEmails(c, tx, ids);
        public List<string> ActiveSessionIds(DbConnection c, string[] sessions, long now) => AccountRepository.ActiveSessionIds(c, sessions, now);
        public string? FederatedUserId(DbConnection c, string issuer, string subject) => AccountRepository.FederatedUserId(c, issuer, subject);
        public void InsertIdentity(DbConnection c, DbTransaction tx, string issuer, string subject, string user) => AccountRepository.InsertIdentity(c, tx, issuer, subject, user);
        public bool PlatformAdmin(DbConnection c, DbTransaction? tx, string uid) => PlatformSecurity.PlatformAdmin(c, tx, uid);
        public void AddPlatformAdmin(DbConnection c, DbTransaction tx, string user) => AccountRepository.AddPlatformAdmin(c, tx, user);
        public bool RemovePlatformAdmin(DbConnection c, DbTransaction tx, string user) => AccountRepository.RemovePlatformAdmin(c, tx, user);
        public bool Enrolled(DbConnection c, DbTransaction? tx, string uid) => PlatformSecurity.Enrolled(c, tx, uid);
        public bool IsMfaRequired(DbConnection c, DbTransaction? tx) => PlatformSecurity.IsMfaRequired(c, tx);
        public bool Pending(HttpContext h, DbConnection c) => PlatformSecurity.Pending(h, c);
        public Task Enforce(HttpContext h, Func<Task> next, Store db) => PlatformSecurity.Enforce(h, next, db);
        public void IssueInviteToken(DbConnection c, DbTransaction tx, string tenant, string email, string digest, long expires) => AccountRepository.IssueInviteToken(c, tx, tenant, email, digest, expires);
        public void RemoveInviteTokens(DbConnection c, DbTransaction tx, string tenant, string? email = null) => AccountRepository.RemoveInviteTokens(c, tx, tenant, email);
        public bool RevokePendingInviteToken(DbConnection c, DbTransaction tx, string tenant, string digest, long now) => AccountRepository.RevokePendingInviteToken(c, tx, tenant, digest, now);
        public void ConsumeInviteToken(DbConnection c, DbTransaction tx, string digest) => AccountRepository.ConsumeInviteToken(c, tx, digest);
        public int RemoveExpiredTokens(DbConnection c, long now) => AccountRepository.RemoveExpiredTokens(c, now);
        public void ReplacePassword(DbConnection c, DbTransaction tx, string uid, string hash) => AccountRepository.ReplacePassword(c, tx, uid, hash);
        public bool? BindIdentity(DbConnection c, DbTransaction tx, string issuer, string subject, string user) => AccountRepository.BindIdentity(c, tx, issuer, subject, user);
        public bool IsActiveSession(DbConnection c, string session, string user, long now) => AccountRepository.IsActiveSession(c, session, user, now);
        public bool RevokeSession(DbConnection c, DbTransaction tx, string session, string user, long at) => AccountRepository.RevokeSession(c, tx, session, user, at);
        public void RevokeAllSessions(DbConnection c, DbTransaction tx, string uid) => SessionRepository.RevokeAll(c, tx, uid);
        public void LogoutSession(HttpContext h, Store db) => SessionRegistry.Logout(h, db);
    }

    internal static readonly ConsoleModuleDescriptor Descriptor = new(
        "Identity",
        Configure: Configure,
        Migrations: Migrations,
        Map: Map);

    /// <summary>注册 Cookie 验证和可选的 OIDC 联合登录，并接入会话注册表。</summary>
    /// <param name="b">注册宿主服务并提供配置的应用构建器。</param>
    /// <param name="store">提供数据库连接和应用存储配置的服务。</param>
    /// <param name="oidc">外部身份提供方的配置或启用标志。</param>
    public static void Configure(WebApplicationBuilder b, Store store, OidcOptions oidc)
    {
        var contractService = new IdentityContractService();
        IdentityContract.Register(contractService);
        b.Services.AddSingleton<IIdentityContract>(contractService);
        var dev = b.Environment.IsDevelopment();
        var auth = b.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(o =>
        {
            o.Cookie.Name = dev ? "ConsoleKit" : "__Host-ConsoleKit"; o.Cookie.HttpOnly = true; o.Cookie.Path = "/";
            o.Cookie.SameSite = SameSiteMode.Lax; o.Cookie.SecurePolicy = dev ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
            o.SlidingExpiration = false; o.ExpireTimeSpan = TimeSpan.FromHours(Math.Clamp(b.Configuration.RequireValue<int>("Auth:SessionHours"), 1, 168));
            o.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = 401; return Task.CompletedTask; };
            o.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = 403; return Task.CompletedTask; };
            o.Events.OnSigningIn = ctx => SessionRegistry.SignIn(ctx, store);
            o.Events.OnValidatePrincipal = ctx => SessionRegistry.Validate(ctx, store);
        });
        var issuer = oidc.Issuer;
        var clientId = oidc.ClientId;
        var clientSecret = oidc.ClientSecret;
        if (oidc.Enabled) auth.AddOpenIdConnect("oidc", o =>
        {
            o.Authority = issuer; o.ClientId = clientId; o.ClientSecret = clientSecret; o.ResponseType = "code"; o.UsePkce = true;
            o.CallbackPath = "/signin-oidc"; o.SaveTokens = false; o.MapInboundClaims = false; o.GetClaimsFromUserInfoEndpoint = false;
            o.Events.OnTokenValidated = ctx =>
            {
                var sub = ctx.Principal?.FindFirstValue("sub");
                if (string.IsNullOrEmpty(sub)) { ctx.Fail("Missing subject"); return Task.CompletedTask; }
                using var c = store.Open();
                var a = AccountRepository.ByIdentity(c, null, issuer!, sub);
                if (a is null) { ctx.Fail("Account not linked"); return Task.CompletedTask; }
                ctx.Principal = Principal(a); Audit(c, null, null, a.Id, "auth.oidc");
                return Task.CompletedTask;
            };
            o.Events.OnRemoteFailure = ctx => { ctx.HandleResponse(); ctx.Response.Redirect("/?authError=sso"); return Task.CompletedTask; };
        });
    }


    /// <summary>注册本地身份、平台安全和会话管理端点。</summary>
    /// <param name="app">接收端点或中间件配置的应用实例。</param>
    /// <param name="store">提供数据库连接和应用存储配置的服务。</param>
    /// <param name="oidc">外部身份提供方的配置或启用标志。</param>
    public static void Map(WebApplication app, Store store, OidcOptions oidc)
    {
        IdentityEndpoints.Map(app, store, oidc);
        PlatformSecurity.MapIdentity(app, store);
        SessionRegistry.Map(app, store);
    }

    internal static IReadOnlyList<MigrationSpec> Migrations() =>
    [
        MigrationRegistry.NewTable<AccountProfileRow>(52, "account-profiles"),
        SecuritySettingsMigration()
    ];

    static MigrationSpec SecuritySettingsMigration()
    {
        var schema = MigrationRegistry.NewTable<PlatformSecuritySettingRow>(68, "platform-security-settings");
        return schema with
        {
            Mode = "create-table-and-seed-defaults",
            Apply = store =>
            {
                schema.Apply(store);
                using var c = store.Open();
                using var tx = c.BeginTransaction();
                var orm = Orm(c, tx);
                if (!orm.Queryable<PlatformSecuritySettingRow>().Where(r => r.SettingKey == PlatformSecurity.MfaRequiredSettingKey).Any())
                    orm.Insertable(new PlatformSecuritySettingRow
                    {
                        SettingKey = PlatformSecurity.MfaRequiredSettingKey,
                        SettingValue = "true",
                        UpdatedAt = Now(),
                        UpdatedBy = null
                    }).ExecuteCommand();
                tx.Commit();
            }
        };
    }
}
