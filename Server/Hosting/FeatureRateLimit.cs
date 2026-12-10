using AspNetCoreRateLimit;
using Microsoft.Extensions.Options;

namespace ConsoleKit.Hosting;

// 按解析后的客户端地址限流，拒绝请求时返回统一的重试信息。
internal static class FeatureRateLimit
{
    // Do not trust a caller's X-Forwarded-For. Trusted reverse proxies may update
    // RemoteIpAddress earlier via explicitly configured ForwardedHeaders middleware.
    private const string InternalAddressHeader="X-ConsoleKit-Resolved-Client";
    /// <summary>从配置建立 API 的 IP 限流规则并注册计数服务。</summary>
    /// <param name="b">注册宿主服务并提供配置的应用构建器。</param>
    internal static void Configure(WebApplicationBuilder b)
    {
        int perMinute=Math.Clamp(b.Configuration.RequireValue<int>("RateLimit:ApiPerMinute"),10,50_000);
        b.Services.AddOptions();
        b.Services.AddMemoryCache();
        b.Services.Configure<IpRateLimitOptions>(o=>{
            o.EnableEndpointRateLimiting=true;
            o.StackBlockedRequests=false;
            o.HttpStatusCode=429;
            o.RealIpHeader=InternalAddressHeader;
            o.GeneralRules=[
                new RateLimitRule{Endpoint="*:/api/*",Period="1m",Limit=perMinute},
                new RateLimitRule{Endpoint="*:/hubs/*",Period="1m",Limit=perMinute}
            ];
        });
        b.Services.AddInMemoryRateLimiting();
        b.Services.AddSingleton<IRateLimitConfiguration,RateLimitConfiguration>();
    }
    /// <summary>从连接的远端地址生成内部限流键，再执行 IP 限流中间件。</summary>
    /// <param name="app">接收端点或中间件配置的应用实例。</param>
    internal static void Use(WebApplication app)
    {
        app.Use((ctx,next)=>{
            ctx.Request.Headers[InternalAddressHeader]=ctx.Connection.RemoteIpAddress?.ToString()??"0.0.0.0";
            return next();
        });
        app.UseMiddleware<ContractIpRateLimit>();
    }
}

/// <summary>组合限流计数和策略存储，为 API 自定义超额响应。</summary>
/// <param name="next">下游处理委托或条件更新后的目标值。</param>
/// <param name="strategy">迁移登记的执行策略或限流处理策略。</param>
/// <param name="options">已解析的选项，或随业务列表返回的编辑元数据。</param>
/// <param name="policies">需用于路由匹配或限流的策略。</param>
/// <param name="rules">解析限流规则所需的配置服务。</param>
/// <param name="logger">宿主注入的组件日志记录器。</param>
internal sealed class ContractIpRateLimit(RequestDelegate next,IProcessingStrategy strategy,
    IOptions<IpRateLimitOptions> options,IIpPolicyStore policies,IRateLimitConfiguration rules,
    ILogger<IpRateLimitMiddleware> logger)
    :IpRateLimitMiddleware(next,strategy,options,policies,rules,logger)
{
    /// <summary>API 超限时写入 429 契约和可用的重试提示；其他路径沿用基础中间件。</summary>
    /// <param name="context">当前 HTTP 请求的身份、请求数据和响应上下文。</param>
    /// <param name="rule">命中的 IP 限流规则。</param>
    /// <param name="retryAfter">允许再次尝试前的等待信息。</param>
    /// <returns>响应正文写入完成的任务。</returns>
    public override Task ReturnQuotaExceededResponse(HttpContext context,RateLimitRule rule,string retryAfter)
    {
        if(!context.Request.Path.StartsWithSegments("/api"))
            return base.ReturnQuotaExceededResponse(context,rule,retryAfter);
        context.Response.StatusCode=429;
        if(int.TryParse(retryAfter,out var seconds)&&seconds>=0)
            context.Response.Headers.RetryAfter=retryAfter;
        return context.Response.WriteAsJsonAsync(ApiContract.Make(429,ApiContract.Message(429)));
    }
}
