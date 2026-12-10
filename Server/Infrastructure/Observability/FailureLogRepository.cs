using System.Security.Claims;
using ConsoleKit.Identity;
using SqlSugar;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Infrastructure.Observability;

// 保存、分页查询和清理失败事件，查询时也应用保留期限。
[SugarTable("failure_events")]
internal sealed class FailureEvent
{
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true)] public string Id { get; set; } = "";
    [SugarColumn(ColumnName = "t", IsNullable = true)] public string? Tenant { get; set; }
    [SugarColumn(ColumnName = "occurred_at")] public long At { get; set; }
    [SugarColumn(ColumnName = "level")] public string Level { get; set; } = "";
    [SugarColumn(ColumnName = "category")] public string Category { get; set; } = "";
    [SugarColumn(ColumnName = "event_name")] public string Event { get; set; } = "";
    [SugarColumn(ColumnName = "trace_id")] public string TraceId { get; set; } = "";
    [SugarColumn(ColumnName = "route_pattern")] public string Path { get; set; } = "";
    [SugarColumn(ColumnName = "status_code")] public int Status { get; set; }
}

/// <summary>将失败事件仓储连接到应用数据库和保留期配置。</summary>
/// <param name="store">提供数据库连接和应用存储配置的服务。</param>
/// <param name="settings">已加载的应用配置。</param>
internal sealed class FailureLogRepository(Store store, IConfiguration settings)
{
    private readonly long retentionSeconds = Math.Clamp(settings.RequireValue<int>("Logging:Failures:RetentionDays"), 1, 365) * 86400L;
    /// <summary>写入脱敏失败事件并关联请求信息。</summary>
    /// <param name="item">本次处理的记录。</param>
    /// <param name="h">当前 HTTP 请求的身份、请求数据和响应上下文。</param>
    public void Record(FailureEvent item, HttpContext h)
    {
        // A guessed path, spoofed headers, or unauthenticated request cannot
        // plant a record in someone else's tenant log.
        var uid = h.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (h.User.Identity?.IsAuthenticated == true && uid is not null &&
           h.Request.RouteValues.TryGetValue("tenant", out var id) && id is string tenant)
        {
            using var c = store.Open();
            if (Gate(c, null, tenant, uid) is not null && !Pending(h, c))
                item.Tenant = tenant;
        }
        using var orm = store.CreateOrmClient();
        orm.Insertable(item).ExecuteCommand();
    }

    /// <summary>删除超过配置保留期限的失败事件，返回删除数量。</summary>
    /// <param name="now">当前时刻的 Unix 秒数，供有效期比较。</param>
    /// <returns>删除的过期事件行数。</returns>
    internal int Prune(long now)
    {
        using var orm = store.CreateOrmClient();
        var cutoff = now - retentionSeconds;
        return orm.Deleteable<FailureEvent>().Where(e => e.At < cutoff).ExecuteCommand();
    }

    /// <summary>按租户、分类和时间条件分页读取仍在保留期限内的事件。</summary>
    /// <param name="tenant">路由或已校验上下文中的租户标识，限定本次数据范围。</param>
    /// <param name="page">包含页码、每页数量与可选搜索词的查询参数。</param>
    /// <param name="category">诊断事件的分类；查询时用于限制返回范围。</param>
    /// <returns>当前范围符合筛选条件的一页事件，包含用于判断下一页的预读项。</returns>
    public FailureEvent[] List(string? tenant, PageQuery page, string? category)
    {
        using var orm = store.CreateOrmClient();
        long cutoff = Now() - retentionSeconds;
        var q = orm.Queryable<FailureEvent>().Where(e => e.At >= cutoff);
        if (tenant is null) q = q.Where(e => e.Tenant == null);
        else q = q.Where(e => e.Tenant == tenant);
        if (category is not null) q = q.Where(e => e.Category == category);
        if (page.From is long start) q = q.Where(e => e.At >= start);
        if (page.To is long end) q = q.Where(e => e.At <= end);
        var term = page.Term;
        q = q.WhereIF(term.Length > 0, e => SqlFunc.CharIndexNew(e.Event.ToLower(), term) > 0 || SqlFunc.CharIndexNew(e.Category.ToLower(), term) > 0 || SqlFunc.CharIndexNew(e.Path.ToLower(), term) > 0 || SqlFunc.CharIndexNew(e.TraceId.ToLower(), term) > 0);
        return q.OrderBy(e => e.At, OrderByType.Desc).OrderBy(e => e.Id, OrderByType.Desc)
            .ReadPage(page).ToArray();
    }
}
