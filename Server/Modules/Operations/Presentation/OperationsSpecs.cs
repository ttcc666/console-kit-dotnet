using static ConsoleKit.Infrastructure.Foundation.ApiSpec;

namespace ConsoleKit.Operations;

internal static class OperationsSpecs
{
    /// <summary>描述审计记录。</summary>
    internal sealed record AuditLog(string Id, string Name, string Actor, string Outcome, long At, string? Target, string Module, string? Before, string? After, AuditChange[] Changes);

    /// <summary>描述计划任务执行记录。</summary>
    internal sealed record JobRun(string Id, string Status, string Trigger, long Created, long? Started, long? Finished, string? Error, string Actor, string? Retry_of);

    /// <summary>描述回显的任务收件人。</summary>
    internal sealed record SelectedJobRecipient(string Id, string Name, bool Active);

    /// <summary>描述任务收件人搜索结果。</summary>
    internal sealed record JobRecipientPage(IdName[] Items, int Page, int PageSize, int Total, int TotalPages, bool HasNext, SelectedJobRecipient? Selected);

    /// <summary>描述排队执行状态。</summary>
    internal sealed record QueuedRun(string Id, string Status);

    /// <summary>描述脱敏失败事件。</summary>
    internal sealed record FailureEvent(string Id, long At, string Level, string Category, string Event, string TraceId, string Path, int Status);

    /// <summary>描述服务端监控采样。</summary>
    internal sealed record MonitorResult(DateTimeOffset SampledAt, double? SampleSeconds, string Os, string Machine, ProcessMonitor Process, HostMonitor Host, NetworkMonitor Network, SchedulerState Scheduler);

    internal static readonly Operation JobRecipients = new("jobRecipients", "Operations", Json<JobRecipientPage>(), null, LegalErrors);
    internal static readonly Operation Health = new("health", "Operations", Json<StatusResult>(200), null, []);
    internal static readonly Operation GetMonitor = new("getMonitor", "Operations", Json<MonitorResult>(200), null, [.. LegalErrors, 503]);
    internal static readonly Operation MarkInboxRead = new("markInboxRead", "Operations", Empty(204), null, LegalErrors);
    internal static readonly Operation MarkAllInboxRead = new("markAllInboxRead", "Operations", Json<CountResult>(200), null, LegalErrors);
    internal static readonly Operation DeleteInbox = new("deleteInbox", "Operations", Empty(204), null, LegalErrors);
    internal static readonly Operation DeleteJob = new("deleteJob", "Operations", Empty(204), null, LegalErrors);
    internal static readonly Operation ListCacheKeys = new("listCacheKeys", "Operations", Json<PageResponse<CacheEntryInfo>>(200), null, LegalErrors);
    internal static readonly Operation ClearCacheKey = new("clearCacheKey", "Operations", Empty(204), null, LegalErrors);
    internal static readonly Operation ClearCacheByPrefix = new("clearCacheByPrefix", "Operations", Json<CountResult>(200), null, LegalErrors);
    internal static readonly Operation ListJobRuns = new("listJobRuns", "Operations", Json<PageResponse<JobRun>>(200), null, LegalErrors);
    internal static readonly Operation ListAuditEvents = new("listAuditEvents", "Operations", Json<PageResponse<AuditLog>>(200), null, LegalErrors);
    internal static readonly Operation ExportAudit = new("exportAudit", "Operations", File("text/csv"), null, LegalErrors);
    internal static readonly Operation RunJob = new("runJob", "Operations", Json<QueuedRun>(202), null, LegalErrors);
    internal static readonly Operation RetryJob = new("retryJob", "Operations", Json<QueuedRun>(202), null, LegalErrors);
    internal static readonly Operation ListTenantFailures = new("listTenantFailures", "Operations", Json<PageResponse<FailureEvent>>(200), null, LegalErrors);
    internal static readonly Operation ListPlatformFailures = new("listPlatformFailures", "Operations", Json<PageResponse<FailureEvent>>(200), null, LegalErrors);
}
