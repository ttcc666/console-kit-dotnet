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

// 对接微信身份信息，将外部身份映射到应用账号。
static partial class WeChatIdentity
{
    /// <summary>保存某种微信登录流程的应用凭据、回调和服务端点配置。</summary>
    /// <param name="AppId">微信应用标识。</param>
    /// <param name="Secret">微信应用密钥，限服务端使用。</param>
    /// <param name="Kind">配置节名称 Mini 或 OAuth，同时用于区分外部身份的颁发者。</param>
    /// <param name="RedirectUri">授权后浏览器返回的 HTTPS 回调地址，路径为 /auth/wechat/callback。小程序登录时为空。</param>
    /// <param name="Mode">Mini 表示小程序登录，Web 和 OfficialAccount 分别选择网站和公众号的授权流程。</param>
    /// <param name="ApiBase">服务端向微信提交授权码、换取用户标识时使用的 API 根地址。</param>
    /// <param name="AuthorizeUri">浏览器发起微信授权的入口地址。小程序直接提交授权码，此值为空。</param>
    internal record Profile(string AppId, string Secret, string Kind, Uri? RedirectUri, string Mode, Uri ApiBase, Uri? AuthorizeUri)
    {
        /// <summary>按登录类型和应用标识构造外部身份颁发者，隔离不同微信应用的绑定。</summary>
        /// <value>绑定数据中区分微信应用和授权流程的 issuer。</value>
        public string Issuer => "https://api.weixin.qq.com/consolekit/" + Kind.ToLowerInvariant() + "/" + AppId;
    }
    /// <summary>描述客户端授权码及绑定操作可能需要的当前密码。</summary>
    /// <param name="Code">客户端获得的一次性微信授权码。</param>
    /// <param name="Password">用以重新验证当前账号身份的密码。</param>
    record WeChatCodeInput(string? Code, string? Password);
    /// <summary>封装 OAuth 状态令牌、账号和应用标识，供回调验证。</summary>
    /// <param name="State">发起授权时生成的随机值，回调时与查询参数中的 state 比对。</param>
    /// <param name="Account">发起绑定的本地账号标识。为空时，回调进入已有绑定账号的登录流程。</param>
    /// <param name="AppId">微信应用标识。</param>
    record OAuthState(string State, string? Account, string AppId);
    static readonly PasswordHasher<string> Hasher = new();
    const string Callback = "/auth/wechat/callback";
    const string OAuthCookie = "__Secure-ConsoleWeChatState";

    /// <summary>解析并验证微信登录配置。</summary>
    /// <param name="cfg">当前应用配置，从对应模块配置节读取所需选项。</param>
    /// <param name="kind">微信流程名称，例如 Mini。</param>
    /// <returns>可用配置；功能关闭或配置不合法时为 null。</returns>
    public static Profile? Read(IConfiguration cfg, string kind)
    {
        string key = "WeChat:" + kind + ":";
        if (!cfg.RequireValue<bool>(key + "Enabled")) return null;
        var id = cfg[key + "AppId"];
        var secret = cfg[key + "AppSecret"];
        if (id is null || !Regex.IsMatch(id, "^wx[A-Za-z0-9]{8,62}$") || secret is not { Length: >= 16 and <= 128 }) return null;
        var api = ProviderEndpoint.Https(cfg.Require("WeChat:ApiBase"), "api.weixin.qq.com", requireRoot: true);
        if (kind == "Mini") return new(id, secret, kind, null, "Mini", api, null);
        if (!Uri.TryCreate(cfg[key + "RedirectUri"], UriKind.Absolute, out var uri) ||
            uri.Scheme != "https" || uri.AbsolutePath != Callback || uri.Query != "" || uri.Fragment != "" || uri.UserInfo != "") return null;
        string mode = cfg.Require(key + "Mode");
        if (mode is not ("Web" or "OfficialAccount")) return null;
        var authorize = ProviderEndpoint.Https(cfg.Require(mode == "Web" ? "WeChat:WebAuthorizeUrl" : "WeChat:OfficialAuthorizeUrl"), "open.weixin.qq.com", requireRoot: false);
        return new(id, secret, kind, uri, mode, api, authorize);
    }



    /// <summary>用一次性授权码向对应微信接口交换身份。</summary>
    /// <param name="client">创建配置好的外部服务 HTTP 客户端的工厂。</param>
    /// <param name="profile">已验证的渠道或任务配置。</param>
    /// <param name="code">客户端获得的一次性微信授权码。</param>
    /// <param name="cancel">由调用方传入的取消信号，在等待或读写期间传递给底层操作。</param>
    /// <returns>有效的 OpenID；网络失败、取消或无有效响应时返回 null。</returns>
    static async Task<string?> Exchange(IHttpClientFactory client, Profile profile, string code, CancellationToken cancel)
    {
        var mini = profile.Kind == "Mini";
        string path = mini ? "/sns/jscode2session" : "/sns/oauth2/access_token";
        var url = QueryHelpers.AddQueryString(new Uri(profile.ApiBase, path).AbsoluteUri, new Dictionary<string, string?>
        {
            ["appid"] = profile.AppId,
            ["secret"] = profile.Secret,
            [mini ? "js_code" : "code"] = code,
            ["grant_type"] = "authorization_code"
        });
        try
        {
            using var http = client.CreateClient("integrations-wechat");
            using var res = await http.GetAsync(url, cancel);
            if (!res.IsSuccessStatusCode) return null;
            using var doc = JsonDocument.Parse(await res.Content.ReadAsByteArrayAsync(cancel));
            if (doc.RootElement.ValueKind != JsonValueKind.Object ||
                doc.RootElement.TryGetProperty("errcode", out var e) && (e.ValueKind != JsonValueKind.Number || !e.TryGetInt32(out var n) || n != 0) ||
                !doc.RootElement.TryGetProperty("openid", out var id) || id.ValueKind != JsonValueKind.String) return null;
            string? value = id.GetString();
            // No session_key / access token is kept, logged, or returned to clients.
            return value is not null && Regex.IsMatch(value, "^[A-Za-z0-9_-]{8,128}$") ? value : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or OperationCanceledException) { return null; }
    }

    /// <summary>校验当前登录账号的密码，作为绑定外部身份前的确认。</summary>
    /// <param name="h">承载本次请求、响应和已认证主体的 HTTP 上下文。</param>
    /// <param name="store">提供应用数据库连接、事务相关配置和持久化服务。</param>
    /// <param name="password">当前账号的明文密码，仅用于本次确认。</param>
    /// <returns>当前用户存在且提交的密码通过哈希验证时为 true。</returns>
    static bool ConfirmPassword(HttpContext h, Store store, string? password)
    {
        if (password is not { Length: >= 1 and <= 128 }) return false;
        using var c = store.Open();
        var user = By(c, null, Uid(h));
        return user is not null && Hasher.VerifyHashedPassword(user.Email, user.Hash, password) != PasswordVerificationResult.Failed;
    }

    /// <summary>建立微信身份与本地账号的唯一关联，拒绝相冲突的绑定。</summary>
    /// <param name="db">账号和外部身份绑定的数据库入口。</param>
    /// <param name="profile">已验证的渠道或任务配置。</param>
    /// <param name="openId">相应微信应用下的用户标识。</param>
    /// <param name="uid">当前账号标识。</param>
    /// <returns>新绑定成功或绑定已属于该账号时为 true，绑定与其他账号冲突时为 false。</returns>
    static bool Bind(Store db, Profile profile, string openId, string uid)
    {
        using var c = db.Open(); using var tx = c.BeginTransaction();
        Lock(c, tx, "wechat:" + profile.Issuer);
        var identity = Digest(profile.Issuer + ":" + openId);
        var binding = BindIdentity(c, tx, profile.Issuer, identity, uid);
        if (binding is null) return false;
        if (binding.Value)
        {
            Audit(c, tx, null, uid, "auth.wechat_" + profile.Kind.ToLowerInvariant() + "_linked");
            tx.Commit();
        }
        return true;
    }

    /// <summary>使用已有绑定建立登录会话，未绑定或不可用时返回失败结果。</summary>
    /// <param name="h">承载本次请求、响应和已认证主体的 HTTP 上下文。</param>
    /// <param name="db">提供应用数据库连接、事务相关配置和持久化服务。</param>
    /// <param name="profile">已验证的渠道或任务配置。</param>
    /// <param name="openId">相应微信应用下的用户标识。</param>
    /// <returns>关联账号的登录结果；微信身份未关联可用账号时返回 401。</returns>
    static async Task<IResult> LoginBound(HttpContext h, Store db, Profile profile, string openId)
    {
        Account? user;
        using (var c = db.Open())
        {
            var id = Digest(profile.Issuer + ":" + openId);
            var uid = FederatedUserId(c, profile.Issuer, id);
            user = uid is null ? null : By(c, null, uid);
            if (user is null) return ApiContract.Error(401, "该微信身份未关联可用的后台账号。", "integrations.wechat_not_bound");
            Audit(c, null, null, user.Id, "auth.wechat_" + profile.Kind.ToLowerInvariant() + "_login");
        }
        // Existing cookie middleware registers the session; normal admin MFA still applies.
        await h.SignInAsync(Principal(user));
        return Results.NoContent();
    }

    /// <summary>为微信 OAuth 创建带有效期且用途隔离的数据保护器。</summary>
    /// <param name="p">用于保护与验证 OAuth 回调状态的数据保护服务。</param>
    /// <returns>针对本应用 OAuth 状态的限时保护器。</returns>
    static ITimeLimitedDataProtector Protector(IDataProtectionProvider p)
        => p.CreateProtector("ConsoleKit.WeChat.OAuth.v1").ToTimeLimitedDataProtector();
    /// <summary>创建 OAuth 状态并设置回调 Cookie，生成重定向到微信授权端点的地址。</summary>
    /// <param name="h">承载本次请求、响应和已认证主体的 HTTP 上下文。</param>
    /// <param name="p">用于保护与验证 OAuth 回调状态的数据保护服务。</param>
    /// <param name="profile">已验证的渠道或任务配置。</param>
    /// <param name="uid">当前账号标识。</param>
    /// <returns>携带应用标识、回调地址、授权范围与防伪状态的微信授权 URL。</returns>
    static string Start(HttpContext h, IDataProtectionProvider p, Profile profile, string? uid)
    {
        var state = Token();
        var payload = Protector(p).Protect(JsonSerializer.Serialize(new OAuthState(state, uid, profile.AppId)), TimeSpan.FromMinutes(5));
        h.Response.Cookies.Append(OAuthCookie, payload, new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Lax,
            Path = Callback,
            MaxAge = TimeSpan.FromMinutes(5),
            IsEssential = true
        });
        bool web = profile.Mode == "Web";
        return QueryHelpers.AddQueryString(profile.AuthorizeUri!.AbsoluteUri,
            new Dictionary<string, string?>
            {
                ["appid"] = profile.AppId,
                ["redirect_uri"] = profile.RedirectUri?.AbsoluteUri,
                ["response_type"] = "code",
                ["scope"] = web ? "snsapi_login" : "snsapi_base",
                ["state"] = state
            }) + "#wechat_redirect";
    }

    /// <summary>消费回调 Cookie，核对 query state 及保护载荷。</summary>
    /// <param name="h">承载本次请求、响应和已认证主体的 HTTP 上下文。</param>
    /// <param name="p">用于保护与验证 OAuth 回调状态的数据保护服务。</param>
    /// <param name="profile">已验证的渠道或任务配置。</param>
    /// <returns>经验证的 OAuth 状态；不匹配、无效或过期时为 null。</returns>
    static OAuthState? ResolveState(HttpContext h, IDataProtectionProvider p, Profile profile)
    {
        h.Response.Cookies.Delete(OAuthCookie, new CookieOptions { HttpOnly = true, Secure = true, SameSite = SameSiteMode.Lax, Path = Callback });
        var supplied = h.Request.Query["state"].ToString();
        if (supplied.Length != 64 || !h.Request.Cookies.TryGetValue(OAuthCookie, out var cookie)) return null;
        try
        {
            var state = JsonSerializer.Deserialize<OAuthState>(Protector(p).Unprotect(cookie));
            return state is not null && state.AppId == profile.AppId &&
                CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(state.State), Encoding.UTF8.GetBytes(supplied)) ? state : null;
        }
        catch (Exception ex) when (ex is CryptographicException or JsonException) { return null; }
    }
    /// <summary>检查微信授权码长度和允许字符。</summary>
    /// <param name="value">要校验或写入的字段值。</param>
    /// <returns>长度为 8 至 256 且仅含字母、数字、下划线或连字符时为 true。</returns>
    static bool Code(string? value) => value is { Length: >= 8 and <= 256 } && Regex.IsMatch(value, "^[A-Za-z0-9_-]+$");
    /// <summary>返回微信认证或密码确认失败的 HTTP 400。</summary>
    /// <returns>表示认证或密码确认失败的 HTTP 400 响应。</returns>
    static IResult Invalid() => ApiContract.Error(400, "微信授权失败，请重新获取授权码或确认当前密码。", "integrations.wechat_invalid_auth");
    /// <summary>返回外部身份绑定冲突的 HTTP 409。</summary>
    /// <returns>表示微信身份已绑定其他账号的 HTTP 409 响应。</returns>
    static IResult AlreadyBound() => ApiContract.Error(409, "存在另一个微信绑定，请联系管理员。", "integrations.wechat_already_bound");
    /// <summary>将浏览器重定向到带微信认证错误标记的首页。</summary>
    /// <returns>将用户引导回首页并携带错误标记的重定向响应。</returns>
    static IResult OAuthFailed() => Results.Redirect("/?authError=wechat");
}
