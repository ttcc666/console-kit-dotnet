using System.ComponentModel.DataAnnotations;
using System.Diagnostics;
using FluentValidation;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace ConsoleKit.Infrastructure.Foundation;

// 注册基础服务、配置校验和遥测，让业务模块共用 ID、缓存及诊断能力。
internal sealed class FoundationOptions
{
    [Range(0, 1023)] public int SnowflakeNode { get; set; } = -1;
    [Range(1, 600)] public int HotCacheSeconds { get; set; }
}
internal sealed class TelemetryOptions
{
    [Required, StringLength(80)] public string ServiceName { get; set; } = "";
    public string OtlpEndpoint { get; set; } = "";
}

internal static class FoundationModule
{
    /// <summary>返回创建资源版本表的迁移定义。</summary>
    /// <returns>可登记到版本账本的资源修订表迁移。</returns>
    internal static MigrationSpec Migration() => MigrationRegistry.NewTable<ResourceRevision>(32, "resource-revisions");

    public static readonly ActivitySource Activity = new("ConsoleKit");
    /// <summary>注册基础服务及其配置校验，并安装 ID 生成器、缓存与遥测。</summary>
    /// <param name="b">注册宿主服务并提供配置的应用构建器。</param>
    /// <param name="store">提供数据库连接和应用存储配置的服务。</param>
    public static void Configure(WebApplicationBuilder b, Store store)
    {
        var configuration = b.Configuration;
        var sec = configuration.GetRequiredSection("Foundation");
        var ids = new SnowflakeId(configuration.RequireValue<int>("Foundation:SnowflakeNode"));
        b.Services.AddSingleton(ids);
        Store.UseIdGenerator(ids);
        b.Services.AddMemoryCache();
        b.Services.AddValidatorsFromAssemblyContaining<PageQueryValidator>(includeInternalTypes: true);
        b.Services.AddOptions<FoundationOptions>().Bind(sec).ValidateDataAnnotations().ValidateOnStart();
        var telemetry = configuration.GetRequiredSection("Telemetry");
        b.Services.AddOptions<TelemetryOptions>().Bind(telemetry).ValidateDataAnnotations().Validate(x =>
            x.OtlpEndpoint.Length == 0 || Uri.TryCreate(x.OtlpEndpoint, UriKind.Absolute, out var u) &&
            (u.Scheme is "https" or "http") && u.UserInfo.Length == 0 && u.Query.Length == 0 && u.Fragment.Length == 0,
            "Telemetry:OtlpEndpoint must be an HTTP(S) URL without credentials, query or fragment.").ValidateOnStart();
        var collector = telemetry["OtlpEndpoint"];
        b.Services.AddOpenTelemetry()
            .ConfigureResource(r => r.AddService(configuration.Require("Telemetry:ServiceName")))
            .WithTracing(t =>
            {
                t.AddProcessor(new PrivateTraceAttributes()).AddSource(Activity.Name).AddAspNetCoreInstrumentation(o =>
                {
                    o.RecordException = false;
                    o.Filter = ctx => !ctx.Request.Path.StartsWithSegments("/healthz");
                    o.EnrichWithHttpRequest = (a, _) => a.SetTag("url.query", null);
                    o.EnrichWithHttpResponse = (a, _) =>
                    {
                        a.SetTag("url.path", null); a.SetTag("url.query", null);
                    };
                }).AddHttpClientInstrumentation(o =>
                {
                    o.RecordException = false;
                    o.EnrichWithException = (a, _) => a.SetTag("exception.message", null);
                });
                if (Uri.TryCreate(collector, UriKind.Absolute, out var uri)) t.AddOtlpExporter(o => o.Endpoint = uri);
            }).WithMetrics(m =>
            {
                m.AddAspNetCoreInstrumentation().AddHttpClientInstrumentation();
                if (Uri.TryCreate(collector, UriKind.Absolute, out var uri)) m.AddOtlpExporter(o => o.Endpoint = uri);
            });
        b.Services.AddHealthChecks().AddCheck("database", () =>
        {
            try { using var db = store.CreateOrmClient(); return db.Ado.IsValidConnection() ? HealthCheckResult.Healthy() : HealthCheckResult.Unhealthy(); }
            catch (Exception) { return HealthCheckResult.Unhealthy(); }
        }, tags: ["ready"]);
    }

    /// <summary>分别注册存活和可用性探测端点。</summary>
    /// <param name="app">接收端点或中间件配置的应用实例。</param>
    public static void Map(WebApplication app)
    {
        app.MapHealthChecks("/healthz/live", new HealthCheckOptions { Predicate = _ => false, ResponseWriter = Write });
        app.MapHealthChecks("/healthz/ready", new HealthCheckOptions { Predicate = r => r.Tags.Contains("ready"), ResponseWriter = Write });
        // 将健康报告转换为仅包含公开状态的 JSON 响应。
        // c：当前 HTTP 请求的身份、请求数据和响应上下文。
        // report：本次健康探测的汇总报告。
        // 返回值：健康 JSON 状态写入响应的任务。
        static Task Write(HttpContext c, HealthReport report) => c.Response.WriteAsJsonAsync(new { status = report.Status == HealthStatus.Healthy ? "ok" : "unavailable" });
    }
}

internal sealed class PrivateTraceAttributes : OpenTelemetry.BaseProcessor<Activity>
{
    /// <summary>在追踪结束前移除 URL、SQL 和异常文本等可能含敏感数据的标签。</summary>
    /// <param name="activity">已结束的分布式追踪活动。</param>
    public override void OnEnd(Activity activity)
    {
        foreach (var key in new[] { "url.full", "url.path", "url.query", "http.url", "http.target", "db.statement", "db.query.text", "exception.message", "exception.stacktrace" })
            activity.SetTag(key, null);
    }
}
