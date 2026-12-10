using System.Text.Json;
using System.Text.RegularExpressions;
using Serilog.Events;
using Serilog.Formatting;

namespace ConsoleKit.Infrastructure.Observability;

// 从日志事件提取允许输出的诊断字段，避免序列化任意异常和作用域内容。
/// <summary>定义可写入日志或转发到索引的脱敏事件字段。</summary>
/// <param name="Timestamp">事件记录的时间戳。</param>
/// <param name="Level">诊断事件的日志级别。</param>
/// <param name="Event">脱敏后的日志事件名称。</param>
/// <param name="Component">产生事件的组件名称。</param>
/// <param name="Id">本次操作定位的业务标识。</param>
/// <param name="Category">诊断事件的分类；查询时用于限制返回范围。</param>
/// <param name="TraceId">本次请求的分布式追踪标识。</param>
/// <param name="Path">待匹配的路径或访问资源地址。</param>
/// <param name="Status">HTTP 状态码或记录的业务状态。</param>
/// <param name="ElapsedMs">请求耗时，单位为毫秒。</param>
internal sealed record DiagnosticDocument(
    DateTimeOffset Timestamp, string Level, string Event, string Component, string? Id,
    string? Category, string? TraceId, string? Path, long? Status, long? ElapsedMs);

internal sealed class SafeDiagnosticFormatter : ITextFormatter
{
    static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    /// <summary>将允许输出的诊断信封序列化到日志输出流。</summary>
    /// <param name="logEvent">Serilog 提供的原始结构化事件。</param>
    /// <param name="output">承接序列化结果的文本输出目标。</param>
    public void Format(LogEvent logEvent, TextWriter output)
        => output.WriteLine(JsonSerializer.Serialize(Envelope(logEvent), JsonOptions));

    /// <summary>判断事件是否具有可安全转发的诊断元数据。</summary>
    /// <param name="log">待筛选和脱敏的 Serilog 事件。</param>
    /// <returns>允许放入诊断转发队列时为 true。</returns>
    public static bool Forwardable(LogEvent log)
        => log.Properties.TryGetValue("DiagnosticFailure", out var value)
          && value is ScalarValue { Value: true };

    // Do not serialize MessageTemplate, exceptions or arbitrary logging scopes.
    // Only a short explicit transport-independent envelope is emitted.
    /// <summary>从结构化日志提取有限的诊断字段，避免泄露模板、异常和任意上下文。</summary>
    /// <param name="log">待筛选和脱敏的 Serilog 事件。</param>
    /// <returns>仅含已审核字段的诊断文档。</returns>
    public static DiagnosticDocument Envelope(LogEvent log)
        => new(log.Timestamp, log.Level.ToString(),
            Safe(String(log, "EventCode"), @"\A[A-Za-z0-9._-]{1,100}\z") ?? "application.log",
            Safe(String(log, "SourceContext"), @"\A[A-Za-z0-9._+\x60]{1,160}\z") ?? "ConsoleKit",
            Safe(String(log, "FailureId"), @"\A(?:[A-Fa-f0-9]{32}|[0-9]{1,19})\z"),
            Safe(String(log, "FailureCategory"), @"\A[A-Za-z0-9_-]{1,40}\z"),
            Safe(String(log, "TraceId"), @"\A[A-Za-z0-9:_-]{1,96}\z"),
            Safe(String(log, "RoutePattern"), @"\A[A-Za-z0-9/{}:_*.?()\-]{1,160}\z"),
            Number(log, "StatusCode"), Number(log, "ElapsedMs"));

    /// <summary>从指定日志属性中读取字符串，不是可用标量时返回 null。</summary>
    /// <param name="log">待筛选和脱敏的 Serilog 事件。</param>
    /// <param name="name">对外显示名称或本次定位的键名。</param>
    /// <returns>可用的字符串标量，缺失或类型不匹配时为 null。</returns>
    static string? String(LogEvent log, string name)
        => log.Properties.TryGetValue(name, out var item) && item is ScalarValue { Value: string text } ? text : null;

    /// <summary>从指定日志属性读取可表示的整数，不可用时返回 null。</summary>
    /// <param name="log">待筛选和脱敏的 Serilog 事件。</param>
    /// <param name="name">对外显示名称或本次定位的键名。</param>
    /// <returns>可作为数字处理的标量，缺失或类型不匹配时为 null。</returns>
    static long? Number(LogEvent log, string name)
        => log.Properties.TryGetValue(name, out var item) && item is ScalarValue s
            ? s.Value switch { int i => i, long l => l, _ => null }
            : null;

    /// <summary>对字段值应用允许格式，仅保留通过校验的文本。</summary>
    /// <param name="value">调用者提供、需要读取或校验的值。</param>
    /// <param name="pattern">路由或输入校验的匹配模式。</param>
    /// <returns>通过校验的文本，或 null。</returns>
    static string? Safe(string? value, string pattern)
        => value is not null && Regex.IsMatch(value, pattern, RegexOptions.CultureInvariant) ? value : null;
}
