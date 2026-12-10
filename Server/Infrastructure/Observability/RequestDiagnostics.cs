using System.Diagnostics;
using System.Text.RegularExpressions;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Infrastructure.Observability;

// 在请求结束时记录经过筛选的失败信息，匿名路由探测不会进入失败记录。
/// <summary>建立请求诊断中间件以调用后续处理并记录失败。</summary>
/// <param name="next">下游处理委托或条件更新后的目标值。</param>
/// <param name="logger">宿主注入的组件日志记录器。</param>
internal sealed class RequestDiagnostics(RequestDelegate next, ILogger<RequestDiagnostics> logger)
{
    /// <summary>调用下游请求管道并按结果记录脱敏失败事件；匿名 404 探测不会持久化。</summary>
    /// <param name="h">当前 HTTP 请求的身份、请求数据和响应上下文。</param>
    /// <param name="repository">请求诊断写入失败事件所使用的仓储。</param>
    /// <returns>下游处理及诊断收尾完成的任务。</returns>
    public async Task InvokeAsync(HttpContext h, FailureLogRepository repository)
    {
        long start = Stopwatch.GetTimestamp();
        bool unhandled = false;
        using var ipScope = RequestIpContext.Push(h.Connection.RemoteIpAddress?.ToString());
        try { await next(h); }
        catch (OperationCanceledException) when (h.RequestAborted.IsCancellationRequested) { return; }
        catch (BadHttpRequestException error) when (h.Request.Path.StartsWithSegments("/api") && !h.Response.HasStarted)
        {
            h.Response.Clear();
            h.Response.StatusCode = error.StatusCode;
            h.Response.Headers.CacheControl = "no-store";
            await h.Response.WriteAsJsonAsync(ApiContract.Make(error.StatusCode, ApiContract.Message(error.StatusCode)));
        }
        catch (Exception)
        {
            unhandled = true;
            if (h.Response.HasStarted) h.Abort();
            else
            {
                h.Response.Clear();
                h.Response.StatusCode = 500;
                h.Response.Headers["Cache-Control"] = "no-store";
                h.Response.Headers["X-Content-Type-Options"] = "nosniff";
                h.Response.Headers["Referrer-Policy"] = "no-referrer";
                h.Response.Headers["X-Frame-Options"] = "DENY";
                await h.Response.WriteAsJsonAsync(ConsoleKit.Infrastructure.Foundation.ApiContract.Make(500, "服务器暂时不可用。"));
            }
        }

        int status = unhandled ? 500 : h.Response.StatusCode;
        if (status < 400) return;
        if (!unhandled && !h.Request.Path.StartsWithSegments("/api") && status < 500) return;
        // Don't persist anonymous 404 routing probes.
        if (status == 404 && h.User.Identity?.IsAuthenticated != true) return;
        var (category, eventCode) = Classify(status, unhandled);
        var pattern = (h.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText;
        var doc = new FailureEvent
        {
            Id = Key(),
            At = Now(),
            Status = status,
            Category = category,
            Event = eventCode,
            Level = status >= 500 ? "Error" : "Warning",
            TraceId = Activity.Current?.TraceId.ToString() ?? "unavailable",
            Path = Safe(pattern, @"\A[A-Za-z0-9/{}:_*.?\-]{1,160}\z", "(unmatched)")
        };
        try { repository.Record(doc, h); }
        catch (Exception) { logger.LogWarning("Failure diagnostics persistence unavailable ({EventCode})", "observability.persistence_unavailable"); }
        logger.Log(status >= 500 ? LogLevel.Error : LogLevel.Warning,
            "Request failure {DiagnosticFailure} {FailureId} {EventCode} {FailureCategory} {TraceId} {RoutePattern} {StatusCode} {ElapsedMs}",
            true, doc.Id, eventCode, category, doc.TraceId, doc.Path, status, (long)Stopwatch.GetElapsedTime(start).TotalMilliseconds);
    }

    /// <summary>校验诊断字段文本，输入不可用或不符合模式时采用替代值。</summary>
    /// <param name="input">调用方提交的待处理数据。</param>
    /// <param name="regex">允许输入匹配的正则表达式。</param>
    /// <param name="fallback">字段缺失或解析无效时采用的替代值。</param>
    /// <returns>符合规则的输入文本，或调用方的替代值。</returns>
    static string Safe(string? input, string regex, string fallback)
        => input is not null && Regex.IsMatch(input, regex, RegexOptions.CultureInvariant) ? input : fallback;

    /// <summary>根据 HTTP 状态及是否有未处理异常确定失败分类和事件码。</summary>
    /// <param name="status">HTTP 状态码或记录的业务状态。</param>
    /// <param name="unhandled">是否有异常从下游请求管道抛出。</param>
    /// <returns>可持久化的诊断分类和稳定的事件代码。</returns>
    static (string Category, string Code) Classify(int status, bool unhandled) => status switch
    {
        400 => ("validation", "request.invalid"),
        401 => ("authentication", "request.unauthenticated"),
        403 => ("authorization", "request.forbidden"),
        404 => ("routing", "request.not_found"),
        409 => ("validation", "request.conflict"),
        428 when Activity.Current?.GetTagItem("consolekit.precondition") as string == "edit_version_required" => ("validation", "request.edit_version_required"),
        428 => ("authentication", "request.factor_required"),
        429 => ("rate_limit", "request.rate_limited"),
        503 => ("server", "request.unavailable"),
        >= 500 => ("server", unhandled ? "request.unhandled" : "request.server_error"),
        _ => ("request", "request.rejected")
    };
}
