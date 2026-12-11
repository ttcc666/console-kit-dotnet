using System.Data.Common;
using System.Text.Json;
using static ConsoleKit.Infrastructure.Persistence.Store;
using ConsoleKit.Hosting;
using static ConsoleKit.Hosting.RequestJson;
using static ConsoleKit.Hosting.EndpointTransactions;
using static ConsoleKit.Hosting.ConsoleResourceCatalog;

namespace ConsoleKit.Operations;

// 注册审计、任务及收件箱操作，验证分页和时间范围等查询参数。
static class OperationEndpoints
{
    /// <summary>注册任务运行与重试、收件人选择、审计查询和导出端点。</summary>
    /// <param name="app">承载服务及 HTTP 路由注册的应用实例。</param>
    /// <param name="db">提供应用数据库连接、事务相关配置和持久化服务。</param>
    public static void Map(WebApplication app, Store db)
    {
        var group = app.MapGroup("/api/t/{tenant}").RequireAuthorization();
        // GET /jobs/recipients：按搜索条件分页查询任务收件人并回显已选项。
        // 处理器输入：h — 承载本次请求、响应和已认证主体的 HTTP 上下文；tenant — 操作所属租户的标识，也是读取和写入时的数据隔离键；query — 页码、每页条数、搜索词及适用的时间区间；selected — 编辑器已选的收件人标识，可用于分页外回显。
        group.MapGet("/jobs/recipients", (HttpContext h, string tenant, [AsParameters] PageQuery query, string? selected) => With(h, tenant, (c, tx, a) =>
        {
            if (!a.Can("jobs", true)) return Results.StatusCode(403);
            if (ApiContract.ValidatePage(query) is { } invalid) return invalid;
            if (selected is not null && !SnowflakeId.IsEntityId(selected)) return Bad("收件成员编号无效。", "operations.invalid_recipient_id");
            return AuditJobs.RecipientOptions(c, tx, tenant, query, selected);
        }, db))
            .WithMetadata(OperationsSpecs.JobRecipients, new ConsoleKit.Tenancy.PermissionResourceMetadata("jobs", "tenant-permission", "jobs:write"));
        // POST /inbox/{id}/read：将本人的指定通知标记为已读。
        group.MapPost("/inbox/{id}/read", (HttpContext h, string tenant, string id) => With(h, tenant, (c, tx, a) =>
            Inbox.MarkRead(c, tx!, tenant, a.User, id) ? Results.NoContent() : Results.NotFound(), db, true))
            .WithMetadata(OperationsSpecs.MarkInboxRead, new ConsoleKit.Tenancy.PermissionResourceMetadata("inbox", "tenant-member", "@tenant-member"));
        // POST /inbox/read-all：将本人在当前租户下的全部未读通知标记为已读。
        group.MapPost("/inbox/read-all", (HttpContext h, string tenant) => With(h, tenant, (c, tx, a) =>
        {
            var count = Inbox.MarkAllRead(c, tx!, tenant, a.User);
            return Results.Ok(new { updated = count });
        }, db, true))
            .WithMetadata(OperationsSpecs.MarkAllInboxRead, new ConsoleKit.Tenancy.PermissionResourceMetadata("inbox", "tenant-member", "@tenant-member"));
        // DELETE /inbox/{id}：删除本人的指定站内信。
        group.MapDelete("/inbox/{id}", (HttpContext h, string tenant, string id) => With(h, tenant, (c, tx, a) =>
            Inbox.Delete(c, tx!, tenant, a.User, id) ? Results.NoContent() : Results.NotFound(), db, true))
            .WithMetadata(OperationsSpecs.DeleteInbox, new ConsoleKit.Tenancy.PermissionResourceMetadata("inbox", "tenant-member", "@tenant-member"));
        // GET /jobs/{id}/runs：分页读取任务的执行历史。
        // 处理器输入：h — 承载本次请求、响应和已认证主体的 HTTP 上下文；tenant — 操作所属租户的标识，也是读取和写入时的数据隔离键；id — 要操作的记录在当前资源范围内的标识；query — 页码、每页条数、搜索词及适用的时间区间。
        group.MapGet("/jobs/{id}/runs", (HttpContext h, string tenant, string id, [AsParameters] PageQuery query) => With(h, tenant, (c, tx, a) =>
        {
            if (!a.Can("jobs")) return Results.StatusCode(403);
            if (!AuditJobs.JobExists(c, tx, tenant, id)) return Results.NotFound();
            if (ApiContract.ValidatePage(query) is { } invalid) return invalid;
            var rows = AuditJobs.RunRows(c, tx, tenant, id, query);
            return ApiContract.Page(rows, query);
        }, db))
            .WithMetadata(OperationsSpecs.ListJobRuns, new ConsoleKit.Tenancy.PermissionResourceMetadata("jobs", "tenant-permission", "jobs:read"));
        // GET /audit/events：按过滤条件查询审计事件。
        // 处理器输入：h — 承载本次请求、响应和已认证主体的 HTTP 上下文；tenant — 操作所属租户的标识，也是读取和写入时的数据隔离键；query — 页码、每页条数、搜索词及适用的时间区间；actor — 触发操作的账号标识，供归属检查或审计记录使用；action — 持久化到审计或版本记录的动作标识；module — 所属资源模块的标识；outcome — 核对或筛选使用的业务结果。
        group.MapGet("/audit/events", (HttpContext h, string tenant, [AsParameters] PageQuery query, string? actor, string? action, string? module, string? outcome) =>
            With(h, tenant, (c, tx, a) =>
            {
                if (!a.Can("audit")) return Results.StatusCode(403);
                if (ApiContract.ValidatePage(query) is { } invalid) return invalid;
                if (!ValidAuditQuery(actor, action, query.From, query.To, module, outcome)) return Bad("审计筛选参数无效。", "operations.invalid_audit_filter");
                var rows = AuditJobs.AuditRows(c, tx, tenant, query.Offset, actor, action, query.From, query.To, module, outcome, query.Size, query.Q, query);
                return ApiContract.Page(rows, query);
            }, db))
            .WithMetadata(OperationsSpecs.ListAuditEvents, new ConsoleKit.Tenancy.PermissionResourceMetadata("audit", "tenant-permission", "audit:read"));
        // GET /audit/export.csv：将匹配的审计记录作为 CSV 下载。
        // 处理器输入：h — 承载本次请求、响应和已认证主体的 HTTP 上下文；tenant — 操作所属租户的标识，也是读取和写入时的数据隔离键；actor — 触发操作的账号标识，供归属检查或审计记录使用；action — 持久化到审计或版本记录的动作标识；from — 查询时间范围的 Unix 秒边界；to — 查询时间范围的 Unix 秒边界；module — 所属资源模块的标识；outcome — 核对或筛选使用的业务结果；q — 可选的搜索文本。
        group.MapGet("/audit/export.csv", (HttpContext h, string tenant, string? actor, string? action, long? from, long? to, string? module, string? outcome, string? q) =>
            With(h, tenant, (c, tx, a) =>
            {
                if (!a.Can("audit")) return Results.StatusCode(403);
                if (!ValidAuditQuery(actor, action, from, to, module, outcome) || (q?.Length ?? 0) > 120) return Bad("审计筛选参数无效。", "operations.invalid_audit_filter");
                var rows = AuditJobs.AuditRows(c, tx, tenant, 0, actor, action, from, to, module, outcome, 1001, q);
                if (rows.Count > 1000) return Bad("筛选结果超过 1,000 条，请缩小日期或其他筛选范围后导出。", "operations.audit_export_limit");
                h.Response.Headers.CacheControl = "no-store";
                var text = h.RequestServices.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<SharedResource>>();
                return Results.File(FieldAudit.Csv(rows, text), "text/csv; charset=utf-8", "audit-" + DateTime.UtcNow.ToString("yyyyMMdd") + ".csv");
            }, db))
            .WithMetadata(OperationsSpecs.ExportAudit, new ConsoleKit.Tenancy.PermissionResourceMetadata("audit", "tenant-permission", "audit:read"));
        // POST /jobs/{id}/run：手动为任务新建运行记录。
        // 处理器输入：h — 承载本次请求、响应和已认证主体的 HTTP 上下文；tenant — 操作所属租户的标识，也是读取和写入时的数据隔离键；id — 要操作的记录在当前资源范围内的标识；ids — 为新增记录分配全局业务标识的生成器。
        group.MapPost("/jobs/{id}/run", (HttpContext h, string tenant, string id, SnowflakeId ids) => With(h, tenant, (c, tx, a) =>
        {
            if (!a.Can("jobs", true)) return Results.StatusCode(403);
            if (!AuditJobs.JobExists(c, tx, tenant, id)) return Results.NotFound();
            var run = AuditJobs.Queue(c, tx!, ids, tenant, id, "manual", a.User);
            AuditJobs.Track(c, tx!, tenant, a.User, "job.manual_queued", id, null, new { run });
            return Results.Accepted(value: new { id = run, status = "queued" });
        }, db, true))
            .WithMetadata(OperationsSpecs.RunJob, new ConsoleKit.Tenancy.PermissionResourceMetadata("jobs", "tenant-permission", "jobs:write"));
        // POST /jobs/{id}/runs/{runId}/retry：基于指定失败记录安排重试。
        // 处理器输入：h — 承载本次请求、响应和已认证主体的 HTTP 上下文；tenant — 操作所属租户的标识，也是读取和写入时的数据隔离键；id — 要操作的记录在当前资源范围内的标识；runId — 任务执行记录的标识；ids — 为新增记录分配全局业务标识的生成器。
        group.MapPost("/jobs/{id}/runs/{runId}/retry", (HttpContext h, string tenant, string id, string runId, SnowflakeId ids) => With(h, tenant, (c, tx, a) =>
        {
            if (!a.Can("jobs", true)) return Results.StatusCode(403);
            var previous = AuditJobs.FindRun(c, tx!, tenant, id, runId);
            if (previous is null) return Results.NotFound();
            if (!OperationRules.CanRetry(previous.Status)) return Bad("只能重试已失败的运行。", "operations.job_retry_requires_failed");
            if (AuditJobs.HasRetry(c, tx!, tenant, id, runId))
                return ApiContract.Error(409, "这次失败已创建重试。请查看重试记录。", "operations.job_retry_already_exists");
            var run = AuditJobs.Queue(c, tx!, ids, tenant, id, "retry", a.User, runId);
            AuditJobs.Track(c, tx!, tenant, a.User, "job.retry_queued", id, null, new { run, retryOf = runId });
            return Results.Accepted(value: new { id = run, status = "queued" });
        }, db, true))
            .WithMetadata(OperationsSpecs.RetryJob, new ConsoleKit.Tenancy.PermissionResourceMetadata("jobs", "tenant-permission", "jobs:write"));
        // DELETE /jobs/{id}：删除指定定时任务及其调度配置和历史记录。
        group.MapDelete("/jobs/{id}", (HttpContext h, string tenant, string id) => With(h, tenant, (c, tx, a) =>
        {
            if (!a.Can("jobs", true)) return Results.StatusCode(403);
            var before = AuditJobs.Snapshot(c, tx!, tenant, "jobs", id);
            if (before is null || !AuditJobs.DeleteJob(c, tx!, tenant, id)) return Results.NotFound();
            AuditJobs.Track(c, tx!, tenant, a.User, "job.deleted", id, before, null);
            return Results.NoContent();
        }, db, true))
            .WithMetadata(OperationsSpecs.DeleteJob, new ConsoleKit.Tenancy.PermissionResourceMetadata("jobs", "tenant-permission", "jobs:write"));
    }
    /// <summary>同时验证审计时间区间、文本过滤和枚举结果。</summary>
    /// <param name="actor">触发操作的账号标识，供归属检查或审计记录使用。</param>
    /// <param name="action">持久化到审计或版本记录的动作标识。</param>
    /// <param name="from">查询时间范围的 Unix 秒边界。</param>
    /// <param name="to">查询时间范围的 Unix 秒边界。</param>
    /// <param name="module">所属资源模块的标识。</param>
    /// <param name="outcome">核对或筛选使用的业务结果。</param>
    /// <returns>时间、文本和结果筛选全部有效时为 true。</returns>
    static bool ValidAuditQuery(string? actor, string? action, long? from, long? to, string? module, string? outcome)
        => OperationRules.ValidAuditRange(actor, action, from, to) && FieldAudit.ValidFilters(module, outcome);
}
