using Microsoft.AspNetCore.Mvc;
using SqlSugar;
using System.ComponentModel.DataAnnotations;
using System.Diagnostics;
using FluentValidation;
namespace ConsoleKit.Infrastructure.Foundation;

// 定义分页查询、验证结果和错误响应的公共格式，供端点与客户端对齐。
internal class PageQuery
{
    internal int Total { get; set; }
    internal int TotalPages => Total / Size + (Total % Size == 0 ? 0 : 1);
    [FromQuery(Name = "page")] public int? Page { get; init; }
    [FromQuery(Name = "pageSize")] public int? PageSize { get; init; }
    [FromQuery(Name = "q")][StringLength(120)] public string? Q { get; init; }
    /// <summary>获取修剪两端空白并按固定区域规则转换为小写的搜索词，未提交时返回空串。</summary>
    /// <value>首尾去空白的小写关键字，未提供 q 时为空字符串。</value>
    public string Term => (Q ?? "").Trim().ToLowerInvariant();
    [FromQuery(Name = "from")] public long? From { get; init; }
    [FromQuery(Name = "to")] public long? To { get; init; }
    /// <summary>获取从 1 开始的页码，省略时返回 1。</summary>
    /// <value>调用方指定的页码或默认值 1。</value>
    public int Number => Page ?? 1;
    /// <summary>获取请求的每页条数，省略时返回 20。</summary>
    /// <value>当前页允许取得的记录数，未指定时为 20。</value>
    public int Size => PageSize ?? 20;
    /// <summary>根据页码和每页条数计算应跳过的记录数。</summary>
    /// <value>按当前页码和大小计算的零基记录偏移量。</value>
    public int Offset => (Number - 1) * Size;
    /// <summary>转义搜索词中的通配符并构造 LIKE 包含匹配模式。</summary>
    /// <param name="q">用于筛选结果的可选搜索词。</param>
    /// <returns>已转义且两端带有包含匹配通配符的搜索参数。</returns>
    public static string SearchPattern(string? q) => "%" + (q ?? "").Trim().ToLowerInvariant().Replace("!", "!!").Replace("%", "!%").Replace("_", "!_") + "%";
}

internal sealed class PageQueryValidator : AbstractValidator<PageQuery>
{
    /// <summary>注册页码、每页大小、搜索条件及时间范围的校验规则。</summary>
    public PageQueryValidator()
    {
        RuleFor(x => x.Number).Must((q, n) => n >= 1 && (long)(n - 1) * q.Size <= int.MaxValue).WithMessage("页码超出可查询范围。").OverridePropertyName("page");
        RuleFor(x => x.Size).InclusiveBetween(1, 100).WithMessage("每页条数必须在 1 到 100 之间。").OverridePropertyName("pageSize");
        RuleFor(x => x.Q).MaximumLength(120).WithMessage("关键词最多 120 个字符。").OverridePropertyName("q");
        RuleFor(x => x.From).GreaterThanOrEqualTo(0).WithMessage("开始时间不能小于 0。").OverridePropertyName("from");
        RuleFor(x => x.To).GreaterThanOrEqualTo(0).WithMessage("结束时间不能小于 0。").OverridePropertyName("to");
        RuleFor(x => x.To).Must((q, to) => !q.From.HasValue || !to.HasValue || q.From <= to)
            .WithMessage("结束时间不能早于开始时间。").OverridePropertyName("to");
    }
}

internal static class PagedQuery
{
    /// <summary>使用同一过滤查询统计记录数，仅取当前页的数据。</summary>
    internal static List<T> ReadPage<T>(this ISugarQueryable<T> source, PageQuery page)
    {
        page.Total = source.Clone().Count();
        return page.Offset >= page.Total ? [] : source.Skip(page.Offset).Take(page.Size).ToList();
    }
}

internal sealed record PageResponse<T>(IReadOnlyList<T> Items, int Page, int PageSize, int Total, int TotalPages, bool HasNext);

/// <summary>描述统一 API 问题响应、字段错误和可选的并发版本信息。</summary>
/// <param name="Type">需要描述或归一化的类型。</param>
/// <param name="Title">显示给客户端的标题。</param>
/// <param name="Status">HTTP 状态码或记录的业务状态。</param>
/// <param name="Error">操作失败原因或对外错误说明。</param>
/// <param name="Code">稳定的业务代码或待校验的验证码。</param>
/// <param name="TraceId">本次请求的分布式追踪标识。</param>
/// <param name="Errors">字段级错误或当前检查累计的诊断集合。</param>
/// <param name="Details">附加的结构化诊断信息。</param>
/// <param name="CurrentVersion">服务端已知的最新版本，供客户端处理并发冲突。</param>
/// <param name="Args">由客户端按当前语言插值的稳定错误参数。</param>
internal sealed record ApiProblem(string Type, string Title, int Status, string Error, string Code, string TraceId,
    IDictionary<string, string[]> Errors, object? Details, long? CurrentVersion, IDictionary<string, object?> Args);

internal static class ApiContract
{
    private static readonly PageQueryValidator PaginationValidator = new();
    /// <summary>对分页及筛选参数执行公共校验，成功返回 null，失败返回字段级 400 响应。</summary>
    /// <param name="query">包含页码、每页数量与可选搜索词的查询参数。</param>
    /// <returns>参数有效返回 null；否则返回包含字段错误的 400 响应。</returns>
    public static IResult? ValidatePage(PageQuery query)
    {
        var result = PaginationValidator.Validate(query);
        return result.IsValid ? null : Error(400, "分页或筛选参数无效。", errors: result.ToDictionary());
    }

    /// <summary>将当前页记录、分页标志和可选元数据组合为 HTTP 成功响应。</summary>
    /// <typeparam name="T">当前页中每个元素的类型。</typeparam>
    /// <param name="items">当前页记录或待转换元素。</param>
    /// <param name="query">包含页码、每页数量与可选搜索词的查询参数。</param>
    /// <param name="metadata">附加到响应或权限目录的结构化元数据。</param>
    /// <returns>包含当前页数据、真实总数、页数和后续页标志的成功响应。</returns>
    public static IResult Page<T>(IEnumerable<T> items, PageQuery query, object? metadata = null)
    {
        var result = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["items"] = items.ToArray(),
            ["page"] = query.Number,
            ["pageSize"] = query.Size,
            ["total"] = query.Total,
            ["totalPages"] = query.TotalPages,
            ["hasNext"] = query.Number < query.TotalPages
        };
        if (metadata is not null)
            foreach (var property in metadata.GetType().GetProperties())
                result.TryAdd(property.Name, property.GetValue(metadata));
        return Results.Ok(result);
    }

    /// <summary>建立标准问题响应；前置条件失败时追加遥测标记。</summary>
    /// <param name="status">HTTP 状态码或记录的业务状态。</param>
    /// <param name="message">供调用者或最终用户阅读的错误说明。</param>
    /// <param name="code">稳定的业务代码或待校验的验证码。</param>
    /// <param name="errors">字段级错误或当前检查累计的诊断集合。</param>
    /// <param name="details">附加的结构化诊断信息。</param>
    /// <param name="currentVersion">服务端已知的最新版本，供客户端处理并发冲突。</param>
    /// <returns>可直接交给端点框架执行的问题响应。</returns>
    public static IResult Error(int status, string message, string? code = null, IDictionary<string, string[]>? errors = null, object? details = null, long? currentVersion = null, IDictionary<string, object?>? args = null)
    {
        if (status == 428) Activity.Current?.SetTag("consolekit.precondition", code);
        return Results.Json(Make(status, message, code, errors, details, currentVersion, args), statusCode: status);
    }
    /// <summary>组合错误码、状态、追踪标识、字段错误及并发信息。</summary>
    /// <param name="status">HTTP 状态码或记录的业务状态。</param>
    /// <param name="message">供调用者或最终用户阅读的错误说明。</param>
    /// <param name="code">稳定的业务代码或待校验的验证码。</param>
    /// <param name="errors">字段级错误或当前检查累计的诊断集合。</param>
    /// <param name="details">附加的结构化诊断信息。</param>
    /// <param name="currentVersion">服务端已知的最新版本，供客户端处理并发冲突。</param>
    /// <returns>尚未写入 HTTP 响应的问题模型。</returns>
    public static ApiProblem Make(int status, string message, string? code = null, IDictionary<string, string[]>? errors = null, object? details = null, long? currentVersion = null, IDictionary<string, object?>? args = null)
        => new("about:blank", message, status, message, code ?? Code(status),
            Activity.Current?.TraceId.ToString() ?? "unavailable", errors ?? new Dictionary<string, string[]>(), details, currentVersion, args ?? new Dictionary<string, object?>());
    /// <summary>将 HTTP 状态码映射为稳定的客户端问题代码。</summary>
    /// <param name="status">HTTP 状态码或记录的业务状态。</param>
    /// <returns>程序可比较的稳定问题代码。</returns>
    public static string Code(int status) => status switch
    {
        400 => "validation_failed",
        401 => "unauthenticated",
        403 => "forbidden",
        404 => "not_found",
        405 => "method_not_allowed",
        409 => "conflict",
        412 => "version_conflict",
        413 => "payload_too_large",
        415 => "unsupported_media_type",
        422 => "unprocessable_entity",
        428 => "precondition_required",
        429 => "rate_limit",
        500 => "internal_error",
        503 => "unavailable",
        _ => "request_failed"
    };
    /// <summary>根据 HTTP 状态返回可公开的默认错误说明。</summary>
    /// <param name="status">HTTP 状态码或记录的业务状态。</param>
    /// <returns>该状态码适用的公开错误说明。</returns>
    public static string Message(int status) => status switch
    {
        400 => "请求参数无效。",
        401 => "请先登录。",
        403 => "没有访问权限。",
        404 => "资源不存在。",
        405 => "此接口不支持该请求方法。",
        409 or 412 => "数据已变更，请刷新后重试。",
        429 => "请求太频繁，请稍后重试。",
        >= 500 => "服务器暂时不可用。",
        _ => "请求未完成。"
    };
    /// <summary>安装状态码响应中间件，为缺少正文的 API 错误附加统一问题模型。</summary>
    /// <param name="app">接收端点或中间件配置的应用实例。</param>
    public static void Use(WebApplication app) => app.UseStatusCodePages(async context =>
    {
        var h = context.HttpContext;
        if (h.Request.Path.StartsWithSegments("/api"))
            await h.Response.WriteAsJsonAsync(Make(h.Response.StatusCode, Message(h.Response.StatusCode)));
    });
}

internal static class SharedLocks
{
    internal const string MenuPublication = "menu:publication";
}

internal static class SharedScopes
{
    internal const string Platform = ":platform";
    internal const string Draft = ":template";
    internal const string Published = ":published";
}
