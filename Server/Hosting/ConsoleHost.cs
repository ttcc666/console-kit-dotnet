using Microsoft.Extensions.Caching.Memory;
using ConsoleKit.Infrastructure.Foundation;
using System.Net;
using System.Net.Mail;
using System.Security.Claims;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Localization;
using System.Globalization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using System.Data.Common;
using Microsoft.AspNetCore.DataProtection;
using static ConsoleKit.Infrastructure.Persistence.Store;
using ConsoleKit.Identity;
using ConsoleKit.Tenancy;
using ConsoleKit.Operations;
using ConsoleKit.Configuration;
using ConsoleKit.Hosting;
using ConsoleKit.Infrastructure.Observability;
using ConsoleKit.Integrations;
namespace ConsoleKit.Hosting;

// 组装 HTTP 管道、公共安全策略与前端入口，供不同业务模块共享。
// Cross-cutting HTTP policies live at the outer boundary, not in application services.
static class ConsoleHost
{
    /// <summary>注册 Cookie 身份、缓存、请求保护及 Web 服务所需的公共依赖。</summary>
    /// <param name="b">注册宿主服务并提供配置的应用构建器。</param>
    /// <param name="store">提供数据库连接和应用存储配置的服务。</param>
    /// <exception cref="System.InvalidOperationException">配置的可信转发代理地址无法解析为 IP 地址。</exception>
    public static void AddHostServices(WebApplicationBuilder b,Store store)
    {
        var dev=b.Environment.IsDevelopment();
        b.Services.AddSingleton(store);
        b.Services.AddSingleton<CacheRegistry>();
        b.Services.AddScoped<SqlSugar.ISqlSugarClient>(_=>store.CreateOrmClient());
        b.Services.AddAntiforgery(o=>{
            o.HeaderName="X-CSRF-TOKEN"; o.Cookie.HttpOnly=true;
            o.Cookie.SecurePolicy=dev?CookieSecurePolicy.SameAsRequest:CookieSecurePolicy.Always;
        });
        var dataProtection=b.Services.AddDataProtection().SetApplicationName("ConsoleKit");
        var keys=Path.GetFullPath(b.Configuration.Require("Console:KeyDirectory"),b.Environment.ContentRootPath);
        if(!string.IsNullOrWhiteSpace(keys)){
            Directory.CreateDirectory(keys);
            dataProtection.PersistKeysToFileSystem(new DirectoryInfo(keys));
        }
        if(b.Configuration.RequireValue<bool>("Hosting:ForwardedHeaders:Enabled")){
            var proxies=b.Configuration.GetSection("Hosting:ForwardedHeaders:KnownProxies").Get<string[]>()??[];
            if(proxies.Length==0||proxies.Any(p=>!IPAddress.TryParse(p,out _)))
                throw new InvalidOperationException("Configure explicit IP addresses in Hosting:ForwardedHeaders:KnownProxies.");
            b.Services.Configure<ForwardedHeadersOptions>(options=>{
                options.ForwardedHeaders=ForwardedHeaders.XForwardedFor|ForwardedHeaders.XForwardedProto;
                options.ForwardLimit=Math.Clamp(b.Configuration.RequireValue<int>("Hosting:ForwardedHeaders:ForwardLimit"),1,8);
                options.KnownProxies.Clear();options.KnownIPNetworks.Clear();
                foreach(var ip in proxies)options.KnownProxies.Add(IPAddress.Parse(ip));
            });
        }
        b.Services.AddAuthorization();
        b.Services.AddLocalization();
        var cultures = SharedResource.SupportedCultures.ToList();
        b.Services.Configure<RequestLocalizationOptions>(options =>
        {
            options.DefaultRequestCulture = new RequestCulture(SharedResource.DefaultLocale);
            options.SupportedCultures = cultures;
            options.SupportedUICultures = cultures;
            options.RequestCultureProviders = [new AcceptLanguageHeaderRequestCultureProvider()];
            options.ApplyCurrentCultureToResponseHeaders = true;
        });
        b.Services.ConfigureHttpJsonOptions(o=>o.SerializerOptions.NumberHandling=System.Text.Json.Serialization.JsonNumberHandling.Strict);
        OpenApiContract.Configure(b);
        b.Services.AddRateLimiter(x=>{
            x.RejectionStatusCode=429;
            x.AddPolicy("credentials",ctx=>RateLimitPartition.GetFixedWindowLimiter(ctx.Connection.RemoteIpAddress?.ToString()??"unknown",
                _=>new FixedWindowRateLimiterOptions{PermitLimit=Math.Clamp(b.Configuration.RequireValue<int>("RateLimit:CredentialPermitLimit"),1,10000),Window=TimeSpan.FromSeconds(Math.Clamp(b.Configuration.RequireValue<int>("RateLimit:CredentialWindowSeconds"),1,86400)),QueueLimit=0}));
        });
    }

    /// <summary>安装应用共用的 HTTP 中间件，按宿主规定的先后顺序处理请求。</summary>
    /// <param name="app">接收端点或中间件配置的应用实例。</param>
    /// <param name="store">提供数据库连接和应用存储配置的服务。</param>
    public static void UsePipeline(WebApplication app,Store store)
    {
        var dev=app.Environment.IsDevelopment();
        if(app.Configuration.RequireValue<bool>("Hosting:ForwardedHeaders:Enabled"))app.UseForwardedHeaders();
        app.UseHostFiltering();
        app.UseRequestLocalization();
        app.Use(async (ctx, next) =>
        {
            if (ctx.Request.Path.StartsWithSegments("/api")) ctx.Response.Headers.Append("Vary", "Accept-Language");
            await next();
        });
        app.UseMiddleware<RequestDiagnostics>();
        if(!dev && app.Configuration.RequireValue<bool>("Hosting:EnableHsts")) app.UseHsts();
        app.Use(async(ctx,next)=>{
            ctx.Response.Headers["Referrer-Policy"]="no-referrer";
            ctx.Response.Headers["X-Content-Type-Options"]="nosniff";
            ctx.Response.Headers["X-Frame-Options"]="DENY";
            if(ctx.Request.Path.StartsWithSegments("/api"))ctx.Response.Headers.CacheControl="no-store";
            await next();
        });
        app.Use(async(ctx,next)=>{
            var path=ctx.Request.Path.Value??"";
            if(path.Split('/').Any(segment=>segment.StartsWith("appsettings",StringComparison.OrdinalIgnoreCase)&&segment.EndsWith(".json",StringComparison.OrdinalIgnoreCase))){
                ctx.Response.StatusCode=404;return;
            }
            await next();
        });
        app.UseDefaultFiles();app.UseStaticFiles();
        app.UseRouting();
        FeatureRateLimit.Use(app);
        app.UseRateLimiter();app.UseAuthentication();app.UseAuthorization();
        app.Use((ctx,next)=>Enforce(ctx,next,store));
        app.Use(async(ctx,next)=>{
           if(ctx.Request.Path.StartsWithSegments("/api") && ctx.GetEndpoint()?.Metadata.GetMetadata<ApiRouteMiss>() is null && !HttpMethods.IsGet(ctx.Request.Method)
               && !HttpMethods.IsHead(ctx.Request.Method) && !HttpMethods.IsOptions(ctx.Request.Method)){
               try{await ctx.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(ctx);}
               catch(AntiforgeryValidationException){ctx.Response.StatusCode=400;await ctx.Response.WriteAsJsonAsync(ApiContract.Make(400,"请求验证失败，请刷新页面后重试。","csrf_invalid"));return;}
           }
           await next();
        });

    }

    /// <summary>提供浏览器初始化所需的 CSRF 凭据及公共界面能力。</summary>
    /// <param name="app">接收端点或中间件配置的应用实例。</param>
    /// <param name="oidc">外部身份提供方的配置或启用标志。</param>
    public static void MapShell(WebApplication app,OidcOptions oidc)
    {
        // 返回当前请求的防伪令牌与登录能力；只有公共能力部分由缓存复用。
        app.MapGet("/api/csrf",(HttpContext h,IAntiforgery a,CacheRegistry cache)=>{
            // Cache the public, read-only UI capability map; never cache antiforgery tokens, users or grants.
            var publicUi=cache.GetOrCreate("host:public-ui-policy","host",
                TimeSpan.FromSeconds(app.Configuration.RequireValue<int>("Foundation:HotCacheSeconds")),()=>{
                return new PublicUiPolicy(oidc.Enabled,PasswordMin(app.Configuration),
                    PasswordMax(app.Configuration),Realtime.PresencePolicy.HeartbeatSeconds(app.Configuration),
                    WeChatIdentity.Read(app.Configuration,"OAuth") is not null);
            })!;
            return Results.Ok(new{token=a.GetAndStoreTokens(h).RequestToken,publicUi.Oidc,
                publicUi.PasswordMinLength,publicUi.PasswordMaxLength,publicUi.HeartbeatSeconds,publicUi.WechatOAuth});
        })
            .WithMetadata(ApiSpec.GetCsrf, new ConsoleKit.Tenancy.PermissionResourceMetadata("identity","anonymous"));
        ApiRouteMiss.Map(app);
        app.MapFallbackToFile("index.html");
    }
    /// <summary>封装可缓存的公共界面策略，用户凭据和授权信息保留在各自请求内。</summary>
    /// <param name="Oidc">外部身份提供方的配置或启用标志。</param>
    /// <param name="PasswordMinLength">允许的最小密码长度。</param>
    /// <param name="PasswordMaxLength">允许的最大密码长度。</param>
    /// <param name="HeartbeatSeconds">客户端发送心跳的间隔，单位为秒。</param>
    /// <param name="WechatOAuth">微信网页授权是否启用。</param>
    private sealed record PublicUiPolicy(bool Oidc,int PasswordMinLength,int PasswordMaxLength,int HeartbeatSeconds,bool WechatOAuth);
}
