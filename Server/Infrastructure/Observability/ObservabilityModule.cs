using System.Security.Claims;
using ConsoleKit.Hosting;
using ConsoleKit.Identity;
using Serilog;
using Serilog.Events;

namespace ConsoleKit.Infrastructure.Observability;

// 注册诊断服务并提供失败日志查询入口，区分平台与租户可见范围。
static class ObservabilityModule
{
    internal static readonly ConsoleModuleDescriptor Descriptor = new(
        "Observability",
        Configure: (b, _, _) => Configure(b),
        Map: (app, _, _) => Map(app));

    /// <summary>从配置解析日志级别供诊断组件使用。</summary>
    /// <param name="c">已加载的应用配置。</param>
    /// <param name="key">配置、声明或资源命名空间内的键。</param>
    /// <returns>供 Serilog 配置使用的日志级别。</returns>
    static LogEventLevel Level(IConfiguration c, string key) => c.RequireValue<LogEventLevel>("Logging:" + key);

    /// <summary>配置结构化日志、失败记录和可选 Elasticsearch 转发。</summary>
    /// <param name="b">注册宿主服务并提供配置的应用构建器。</param>
    public static void Configure(WebApplicationBuilder b)
    {
        b.Services.AddSingleton<FailureLogRepository>();
        b.Services.AddSingleton<ElasticsearchFailureSink>();
        b.Services.AddHostedService<ElasticsearchFailureSink>(s => s.GetRequiredService<ElasticsearchFailureSink>());
        b.Logging.ClearProviders();
        b.Services.AddSerilog((s, setup) => setup.MinimumLevel.Is(Level(b.Configuration, "Level"))
            .MinimumLevel.Override("Microsoft.AspNetCore", Level(b.Configuration, "MicrosoftAspNetCoreLevel"))
            .MinimumLevel.Override("System.Net.Http", Level(b.Configuration, "SystemNetHttpLevel"))
            .MinimumLevel.Override("Microsoft.Hosting", Level(b.Configuration, "MicrosoftHostingLevel"))
            .Enrich.FromLogContext()
            .WriteTo.Console(new SafeDiagnosticFormatter())
            .WriteTo.Sink(s.GetRequiredService<ElasticsearchFailureSink>()));
    }


    /// <summary>注册分别面向租户和平台的失败事件查询端点。</summary>
    /// <param name="app">接收端点或中间件配置的应用实例。</param>
    public static void Map(WebApplication app)
    {
        // 核验租户访问权限后查询其可见的失败日志。
        app.MapGet("/api/t/{tenant}/audit/failures",
            (HttpContext h, string tenant, Store db, FailureLogRepository logs, [AsParameters] PageQuery query, string? category) =>
            {
                using (var c = db.Open())
                {
                    var access = Gate(c, null, tenant, UserId(h));
                    if (access is null) return Results.NotFound();
                    if (!access.Owner) return Results.StatusCode(403);
                }
                return List(logs, tenant, query, category);
            })
            .WithMetadata(ConsoleKit.Operations.OperationsSpecs.ListTenantFailures, new ConsoleKit.Tenancy.PermissionResourceMetadata("failures", "tenant-owner", "@tenant-owner")).RequireAuthorization();

        // 核验平台管理员权限后查询平台范围的失败日志。
        app.MapGet("/api/platform/audit/failures",
            (HttpContext h, Store db, FailureLogRepository logs, [AsParameters] PageQuery query, string? category) =>
            {
                using (var c = db.Open())
                {
                    if (!PlatformAdmin(c, null, UserId(h))) return Results.StatusCode(403);
                }
                return List(logs, null, query, category);
            })
            .WithMetadata(ConsoleKit.Operations.OperationsSpecs.ListPlatformFailures, new ConsoleKit.Tenancy.PermissionResourceMetadata("platform", "platform-admin", "@platform-admin")).RequireAuthorization();
    }

    /// <summary>校验分类和分页参数后，返回作用域内的失败事件分页结果。</summary>
    /// <param name="logs">提供按权限范围查询的失败事件仓储。</param>
    /// <param name="tenant">路由或已校验上下文中的租户标识，限定本次数据范围。</param>
    /// <param name="query">包含页码、每页数量与可选搜索词的查询参数。</param>
    /// <param name="category">诊断事件的分类；查询时用于限制返回范围。</param>
    /// <returns>有效请求返回可见事件分页，参数错误时返回验证响应。</returns>
    static IResult List(FailureLogRepository logs, string? tenant, PageQuery query, string? category)
    {
        if (ApiContract.ValidatePage(query) is { } invalid) return invalid;
        if ((category?.Length ?? 0) > 40) return ApiContract.Error(400, "日志筛选参数无效。", "operations.invalid_log_filter");
        var found = logs.List(tenant, query, string.IsNullOrWhiteSpace(category) ? null : category);
        return ApiContract.Page(found.Select(e => new { e.Id, e.At, e.Level, e.Category, e.Event, e.TraceId, e.Path, e.Status }),
            query);
    }
    /// <summary>从当前请求主体提取账号标识，用于授权及日志关联。</summary>
    /// <param name="h">当前 HTTP 请求的身份、请求数据和响应上下文。</param>
    /// <returns>当前账号标识；缺少声明时使用空串。</returns>
    static string UserId(HttpContext h) => h.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
}
