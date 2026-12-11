using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ConsoleKit.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Integrations;

// 连接微信身份验证的 HTTP 入口与账号处理流程。
static partial class WeChatIdentity
{
    /// <summary>注册微信登录选项、身份绑定与授权回调端点。</summary>
    /// <param name="app">承载服务及 HTTP 路由注册的应用实例。</param>
    /// <param name="db">提供应用数据库连接、事务相关配置和持久化服务。</param>
    public static void Map(WebApplication app, Store db)
    {
        var cfg = app.Configuration;
        // GET /api/wechat/options：返回微信登录方式的可用状态。
        app.MapGet("/api/wechat/options", () => Results.Ok(new { mini = Read(cfg, "Mini") is not null, oauth = Read(cfg, "OAuth") is not null }))
            .WithMetadata(IntegrationsSpecs.GetWeChatFlags, new ConsoleKit.Tenancy.PermissionResourceMetadata("identity", "anonymous"))
            .WithTags("Integrations").WithSummary("Read the public availability of WeChat login methods.");
        // POST /api/wechat/mini/login：使用小程序授权码登录已绑定账号。
        // 处理器输入：h — 承载本次请求、响应和已认证主体的 HTTP 上下文；input — 本次操作需要解析的原始字段；client — 创建配置好的外部服务 HTTP 客户端的工厂。
        app.MapPost("/api/wechat/mini/login", async (HttpContext h, WeChatCodeInput input, IHttpClientFactory client) =>
        {
            var profile = Read(cfg, "Mini");
            if (profile is null) return Results.NotFound();
            if (!Code(input.Code) || input.Password is not null) return Invalid();
            if (h.User.Identity?.IsAuthenticated == true) return ApiContract.Error(409, "请先退出当前会话再登录。", "auth.sign_out_first");
            var openId = await Exchange(client, profile, input.Code!, h.RequestAborted);
            return openId is null ? Invalid() : await LoginBound(h, db, profile, openId);
        })
            .WithMetadata(IntegrationsSpecs.LoginWeChatMini, new ConsoleKit.Tenancy.PermissionResourceMetadata("identity", "anonymous")).RequireRateLimiting("credentials").WithTags("Integrations").WithSummary("Exchange wx.login code and sign into an already linked account.");

        // POST /api/wechat/mini/bind：验证当前账号后绑定小程序身份。
        // 处理器输入：h — 承载本次请求、响应和已认证主体的 HTTP 上下文；input — 本次操作需要解析的原始字段；client — 创建配置好的外部服务 HTTP 客户端的工厂。
        app.MapPost("/api/wechat/mini/bind", async (HttpContext h, WeChatCodeInput input, IHttpClientFactory client) =>
        {
            var profile = Read(cfg, "Mini");
            if (profile is null) return Results.NotFound();
            if (!Code(input.Code) || !ConfirmPassword(h, db, input.Password)) return Invalid();
            var openId = await Exchange(client, profile, input.Code!, h.RequestAborted);
            if (openId is null) return Invalid();
            return Bind(db, profile, openId, Uid(h)) ? Results.NoContent() : AlreadyBound();
        })
            .WithMetadata(IntegrationsSpecs.BindWeChatMini, new ConsoleKit.Tenancy.PermissionResourceMetadata("identity", "cookie", "@account")).RequireAuthorization().RequireRateLimiting("credentials").WithTags("Integrations")
            .WithSummary("Link a proven mini-program account to the currently authenticated account.");

        // GET /api/wechat/oauth/login：发起网页微信登录授权。
        // 处理器输入：h — 承载本次请求、响应和已认证主体的 HTTP 上下文；data — 用于保护与验证 OAuth 回调状态的数据保护服务。
        app.MapGet("/api/wechat/oauth/login", (HttpContext h, IDataProtectionProvider data) =>
        {
            var profile = Read(cfg, "OAuth");
            if (profile is null) return Results.NotFound();
            if (h.User.Identity?.IsAuthenticated == true) return ApiContract.Error(409, "请先退出当前会话再登录。", "auth.sign_out_first");
            return Results.Redirect(Start(h, data, profile, null));
        })
            .WithMetadata(IntegrationsSpecs.StartWeChatOAuth, new ConsoleKit.Tenancy.PermissionResourceMetadata("identity", "anonymous")).RequireRateLimiting("credentials").WithTags("Integrations").WithSummary("Start state-protected WeChat OAuth browser sign-in.");

        // POST /api/wechat/oauth/bind：发起当前账号的网页微信绑定授权。
        // 处理器输入：h — 承载本次请求、响应和已认证主体的 HTTP 上下文；input — 本次操作需要解析的原始字段；data — 用于保护与验证 OAuth 回调状态的数据保护服务。
        app.MapPost("/api/wechat/oauth/bind", (HttpContext h, WeChatCodeInput input, IDataProtectionProvider data) =>
        {
            var profile = Read(cfg, "OAuth");
            if (profile is null) return Results.NotFound();
            if (!ConfirmPassword(h, db, input.Password)) return Invalid();
            return Results.Ok(new { url = Start(h, data, profile, Uid(h)) });
        })
            .WithMetadata(IntegrationsSpecs.BindWeChatOAuth, new ConsoleKit.Tenancy.PermissionResourceMetadata("identity", "cookie", "@account")).RequireAuthorization().RequireRateLimiting("credentials").WithTags("Integrations")
            .WithSummary("Start WeChat OAuth identity linking with password confirmation.");

        // GET Callback：校验 OAuth 状态并完成登录或绑定。
        // 处理器输入：h — 承载本次请求、响应和已认证主体的 HTTP 上下文；client — 创建配置好的外部服务 HTTP 客户端的工厂；data — 用于保护与验证 OAuth 回调状态的数据保护服务。
        app.MapGet(Callback, async (HttpContext h, IHttpClientFactory client, IDataProtectionProvider data) =>
        {
            var profile = Read(cfg, "OAuth");
            if (profile is null) return Results.NotFound();
            var state = ResolveState(h, data, profile);
            if (state is null || !Code(h.Request.Query["code"].ToString())) return OAuthFailed();
            var openId = await Exchange(client, profile, h.Request.Query["code"].ToString(), h.RequestAborted);
            if (openId is null) return OAuthFailed();
            if (state.Account is null)
            {
                if (h.User.Identity?.IsAuthenticated == true) return OAuthFailed();
                var result = await LoginBound(h, db, profile, openId);
                return result is IStatusCodeHttpResult { StatusCode: 204 } ? Results.Redirect("/") : OAuthFailed();
            }
            if (h.User.Identity?.IsAuthenticated != true || Uid(h) != state.Account) return OAuthFailed();
            using (var c = db.Open()) if (Pending(h, c)) return OAuthFailed();
            return Bind(db, profile, openId, state.Account) ? Results.Redirect("/?integration=wechat-linked") : OAuthFailed();
        })
            .WithMetadata(IntegrationsSpecs.CallbackWeChatOAuth, new ConsoleKit.Tenancy.PermissionResourceMetadata("identity", "anonymous")).RequireRateLimiting("credentials").WithSummary("Receive the WeChat OAuth browser redirect.");
    }
}
