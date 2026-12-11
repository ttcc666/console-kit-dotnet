using System.Data.Common;
using System.Globalization;
using System.Text.Json;
using ConsoleKit.Infrastructure.Foundation;
using SqlSugar;
using static ConsoleKit.Infrastructure.Persistence.Store;


namespace ConsoleKit.Operations;

// 读取审计及任务历史，并在事务中认领到期任务和推进运行状态。
static class AuditJobs
{

    /// <summary>查找当前租户下属于指定任务的运行记录。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的当前事务，由外层提交或回滚。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="id">要操作的记录在当前资源范围内的标识。</param>
    /// <param name="runId">任务执行记录的标识。</param>
    /// <returns>对应任务的运行记录，未找到匹配的租户、任务或运行编号时为 null。</returns>
    internal static OpsJobRunRow? FindRun(DbConnection c, DbTransaction tx, string tenant, string id, string runId)
        => TenantOrm(c, tx, tenant).Queryable<OpsJobRunRow>().Where(r => r.Job == id && r.Id == runId).First();

    /// <summary>检查原运行是否已经派生出重试记录。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的当前事务，由外层提交或回滚。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="id">要操作的记录在当前资源范围内的标识。</param>
    /// <param name="runId">任务执行记录的标识。</param>
    /// <returns>已存在引用该运行编号的重试记录时为 true。</returns>
    internal static bool HasRetry(DbConnection c, DbTransaction tx, string tenant, string id, string runId)
        => TenantOrm(c, tx, tenant).Queryable<OpsJobRunRow>().Any(r => r.Job == id && r.RetryOf == runId);

    /// <summary>从资源当前值生成审计快照，按资源类型选择可公开的审计字段。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的当前事务，由外层提交或回滚。</param>
    /// <param name="t">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="kind">决定处理分支的资源类别。</param>
    /// <param name="id">要操作的记录在当前资源范围内的标识。</param>
    /// <returns>可用于审计比较的当前资源快照；找不到资源或没有可记录的快照时为 null。</returns>
    internal static object? Snapshot(DbConnection c, DbTransaction tx, string t, string kind, string id)
    {
        var orm = TenantOrm(c, tx, t);
        var row = orm.Queryable<OpsJobRow>().Where(j => j.Id == id).First();
        if (row is null) return null;
        var schedule = JobScheduleProfiles.Read(c, tx, t, id);
        var alertEmail = orm.Queryable<OpsJobAlertConfigRow>().Where(x => x.Job == id).Select(x => x.AlertEmail).First();
        return new
        {
            name = row.Name,
            recipient = row.Recipient,
            minutes = row.Minutes,
            nextExecution = row.Due,
            enabled = row.Enabled != 0,
            scheduleMode = schedule.Mode,
            cron = schedule.Cron,
            timeZone = schedule.TimeZone,
            misfirePolicy = schedule.MisfirePolicy,
            taskType = schedule.TaskType,
            alertEmail
        };
    }

    /// <summary>将资源变更及其前后快照写入同一事务的审计记录。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的当前事务，由外层提交或回滚。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="actor">触发操作的账号标识，供归属检查或审计记录使用。</param>
    /// <param name="action">持久化到审计或版本记录的动作标识。</param>
    /// <param name="target">本次操作指向的目标。</param>
    /// <param name="before">变更之前的快照，供比较和冲突判断。</param>
    /// <param name="after">变更之后要记录的快照。</param>
    public static void Track(DbConnection c, DbTransaction tx, string? tenant, string? actor, string action, string? target, object? before, object? after)
    {
        if (before is null && after is null) { Audit(c, tx, tenant, actor, action, target); return; }
        var seq = AuditLog.Insert(c, tx, tenant, actor, action, target);
        Orm(c, tx).Insertable(new OpsAuditDetailRow { Id = seq, Before = FieldAudit.SnapshotJson(before), After = FieldAudit.SnapshotJson(after) }).ExecuteCommand();
    }

    /// <summary>统一修剪搜索词并转换为小写，空值按空串处理。</summary>
    /// <param name="value">要校验或写入的字段值。</param>
    /// <returns>用于过滤的去空白小写搜索词；空值转换为空串。</returns>
    static string SearchTerm(string? value) => (value ?? "").Trim().ToLowerInvariant();
    /// <summary>判断动作名是否符合失败、拒绝或故障事件约定。</summary>
    /// <param name="value">要校验或写入的字段值。</param>
    /// <returns>动作名以 failed、denied 或 .failure 结尾时为 true，比较忽略大小写。</returns>
    static bool Failed(string value) => value.EndsWith("failed", StringComparison.OrdinalIgnoreCase) ||
        value.EndsWith("denied", StringComparison.OrdinalIgnoreCase) || value.EndsWith(".failure", StringComparison.OrdinalIgnoreCase);
    /// <summary>查询审计事件及详情并投影字段差异，按租户、时间、动作及结果过滤。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的可选事务；为空时通过连接直接读取。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="offset">排序后需要跳过的记录条数，从零开始。</param>
    /// <param name="actor">触发操作的账号标识，供归属检查或审计记录使用。</param>
    /// <param name="action">持久化到审计或版本记录的动作标识。</param>
    /// <param name="from">查询时间范围的 Unix 秒边界。</param>
    /// <param name="to">查询时间范围的 Unix 秒边界。</param>
    /// <param name="module">所属资源模块的标识；省略时为 null。</param>
    /// <param name="outcome">核对或筛选使用的业务结果；省略时为 null。</param>
    /// <param name="limit">本次允许读取的最大记录条数；省略时为 21。</param>
    /// <param name="q">可选的搜索文本；省略时为 null。</param>
    /// <returns>当前页审计事件字段及可展示的详情或差异。</returns>
    public static List<Dictionary<string, object?>> AuditRows(DbConnection c, DbTransaction? tx, string tenant, int offset, string? actor, string? action, long? from, long? to,
        string? module = null, string? outcome = null, int limit = 21, string? q = null, PageQuery? page = null)
    {
        var actorTerm = SearchTerm(actor); var actionTerm = SearchTerm(action); var prefix = SearchTerm(module) + ".";
        var first = from ?? 0; var last = to ?? long.MaxValue;
        var term = SearchTerm(q);
        var query = TenantOrm(c, tx, tenant).Queryable<OpsAuditRow>()
            .LeftJoin<OpsAccountRow>((x, a) => x.Actor == a.Id)
            .LeftJoin<OpsAuditDetailRow>((x, a, d) => d.Id == x.Id)
            .LeftJoin<OpsAuditIpRow>((x, a, d, ip) => ip.Id == x.Id)
            .Where((x, a, d, ip) => x.At >= first && x.At <= last)
            .WhereIF(actorTerm.Length != 0, (x, a, d, ip) => SqlFunc.CharIndexNew(SqlFunc.IsNull(a.Email, "系统").ToLower(), actorTerm) > 0)
            .WhereIF(actionTerm.Length != 0, (x, a, d, ip) => SqlFunc.CharIndexNew(x.Action.ToLower(), actionTerm) > 0)
            .WhereIF(term.Length > 0, (x, a, d, ip) => SqlFunc.CharIndexNew(x.Action.ToLower(), term) > 0 || SqlFunc.CharIndexNew(SqlFunc.IsNull(a.Email, "系统").ToLower(), term) > 0 || SqlFunc.CharIndexNew(SqlFunc.ToLower(SqlFunc.IsNull(ip.Ip, "")), term) > 0 || SqlFunc.CharIndexNew(SqlFunc.ToLower(SqlFunc.IsNull(ip.IpLocation, "")), term) > 0)
            .WhereIF(module is not null, (x, a, d, ip) => SqlFunc.CharIndexNew(x.Action.ToLower(), prefix) == 1)
            .WhereIF(outcome == "failure", (x, a, d, ip) => x.Action.ToLower().EndsWith("failed") || x.Action.ToLower().EndsWith("denied") || x.Action.ToLower().EndsWith(".failure"))
            .WhereIF(outcome == "recorded", (x, a, d, ip) => !x.Action.ToLower().EndsWith("failed") && !x.Action.ToLower().EndsWith("denied") && !x.Action.ToLower().EndsWith(".failure"));
        var projection = query.OrderBy((x, a, d, ip) => x.Id, OrderByType.Desc)
            .Select((x, a, d, ip) => new { id = x.Id, name = x.Action, actor = SqlFunc.IsNull(a.Email, "系统"), at = x.At, target = x.Target, before = d.Before, after = d.After, ip = ip.Ip, ipLocation = ip.IpLocation });
        var rows = (page is null ? projection.Skip(offset).Take(limit).ToList() : projection.ReadPage(page)).Select(OpsRows.Dict).ToList();
        foreach (var row in rows) { row["id"] = Convert.ToString(row["id"], System.Globalization.CultureInfo.InvariantCulture); row["outcome"] = Failed(S(row, "name")) ? "failure" : "recorded"; FieldAudit.Project(row); }
        return rows;
    }

    /// <summary>分页读取任务和调度规则，批量关联本页各任务最近一次执行结果。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的可选事务；为空时通过连接直接读取。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="page">当前查询的页码、页长及筛选范围。</param>
    /// <param name="q">可选的搜索文本；省略时为 null。</param>
    /// <returns>带调度信息与最近一次运行状态的当前页任务。</returns>
    public static List<Dictionary<string, object?>> JobRows(DbConnection c, DbTransaction? tx, string tenant, PageQuery page, string? q = null)
    {
        var orm = TenantOrm(c, tx, tenant); var term = SearchTerm(q);
        var jobs = orm.Queryable<OpsJobRow>().InnerJoin<JobScheduleSpec>((j, s) => j.Tenant == s.Tenant && j.Id == s.Job)
            .WhereIF(term.Length != 0, (j, s) => SqlFunc.CharIndexNew(j.Name.ToLower(), term) > 0)
            .OrderBy((j, s) => j.Name).OrderBy((j, s) => j.Id)
            .Select((j, s) => new { j.Id, j.Name, j.Recipient, j.Body, j.Minutes, j.Due, j.Enabled, s.TaskType, s.Mode, s.Cron, s.TimeZone, s.MisfirePolicy })
            .ReadPage(page);
        var jobIds = jobs.Select(j => j.Id).ToArray();
        var alertEmails = jobIds.Length == 0 ? new Dictionary<string, string?>() : orm.Queryable<OpsJobAlertConfigRow>().Where(a => jobIds.Contains(a.Job)).ToList().ToDictionary(a => a.Job, a => a.AlertEmail);
        var runs = orm.Queryable<OpsJobRunRow>().Where(r => jobIds.Contains(r.Job) &&
                r.Id == SqlFunc.Subqueryable<OpsJobRunRow>().Where(other => other.Tenant == r.Tenant && other.Job == r.Job)
                    .OrderByDesc(other => other.Created).OrderByDesc(other => other.Id).Select(other => other.Id))
            .ToList().ToDictionary(r => r.Job);
        return jobs.Select(j =>
        {
            var run = runs.GetValueOrDefault(j.Id);
            return OpsRows.Dict(new
            {
                id = j.Id,
                name = j.Name,
                recipient = j.Recipient,
                body = j.Body,
                minutes = j.Minutes,
                due = j.Due,
                enabled = j.Enabled,
                last_run = run?.Id,
                last_status = run?.Status,
                last_started = run?.Started,
                last_finished = run?.Finished,
                last_error = run?.Error,
                task_type = j.TaskType,
                schedule_mode = j.Mode,
                cron = j.Cron,
                time_zone = j.TimeZone,
                misfire_policy = j.MisfirePolicy,
                alert_email = alertEmails.GetValueOrDefault(j.Id)
            });
        }).ToList();
    }

    /// <summary>查询可用收件人并单独读取当前选项，避免翻页后丢失编辑值。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的可选事务；为空时通过连接直接读取。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="page">页码、每页条数、搜索词及适用的时间区间。</param>
    /// <param name="selected">编辑器已选的收件人标识，可用于分页外回显。</param>
    /// <returns>收件人候选分页及单独回显的当前已选收件人。</returns>
    public static IResult RecipientOptions(DbConnection c, DbTransaction? tx, string tenant, PageQuery page, string? selected)
    {
        var members = TenantOrm(c, tx, tenant).Queryable<OpsMemberRow>().InnerJoin<OpsAccountRow>((m, a) => m.User == a.Id);
        var current = string.IsNullOrEmpty(selected) ? null : members.Clone().Where((m, a) => m.User == selected)
            .Select((m, a) => new { id = m.User, name = a.Email, active = m.Active == 1 }).First();
        var term = page.Term;
        var rows = members.Where((m, a) => m.Active == 1)
            .WhereIF(term.Length > 0, (m, a) => SqlFunc.CharIndexNew(a.Email.ToLower(), term) > 0)
            .OrderBy((m, a) => a.Email).OrderBy((m, a) => m.User)
            .Select((m, a) => new { id = m.User, name = a.Email })
            .ReadPage(page);
        return ApiContract.Page(rows, page, new { selected = current });
    }

    /// <summary>判断指定任务是否存在于本次查询的租户。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的可选事务；为空时通过连接直接读取。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="id">要操作的记录在当前资源范围内的标识。</param>
    /// <returns>在该租户中存在指定任务时为 true。</returns>
    public static bool JobExists(DbConnection c, DbTransaction? tx, string tenant, string id)
        => TenantOrm(c, tx, tenant).Queryable<OpsJobRow>().Any(j => j.Id == id);

    /// <summary>保存或清除任务的告警邮箱配置。</summary>
    internal static void SaveAlertEmail(DbConnection c, DbTransaction tx, string tenant, string job, string? alertEmail)
    {
        var orm = Orm(c, tx);
        if (string.IsNullOrWhiteSpace(alertEmail))
        {
            orm.Deleteable<OpsJobAlertConfigRow>().Where(x => x.Tenant == tenant && x.Job == job).ExecuteCommand();
            return;
        }
        if (orm.Updateable<OpsJobAlertConfigRow>().SetColumns(x => x.AlertEmail == alertEmail)
            .Where(x => x.Tenant == tenant && x.Job == job).ExecuteCommand() == 0)
            orm.Insertable(new OpsJobAlertConfigRow { Tenant = tenant, Job = job, AlertEmail = alertEmail }).ExecuteCommand();
    }

    /// <summary>删除指定定时任务及其调度规则、告警配置与历史运行记录。</summary>
    internal static bool DeleteJob(DbConnection c, DbTransaction tx, string tenant, string id)
    {
        var orm = Orm(c, tx);
        if (orm.Deleteable<OpsJobRow>().Where(x => x.Tenant == tenant && x.Id == id).ExecuteCommand() == 0) return false;
        orm.Deleteable<JobScheduleSpec>().Where(x => x.Tenant == tenant && x.Job == id).ExecuteCommand();
        orm.Deleteable<OpsJobAlertConfigRow>().Where(x => x.Tenant == tenant && x.Job == id).ExecuteCommand();
        orm.Deleteable<OpsJobAlertRow>().Where(x => x.Tenant == tenant && x.Job == id).ExecuteCommand();
        orm.Deleteable<OpsJobRunRow>().Where(x => x.Tenant == tenant && x.Job == id).ExecuteCommand();
        return true;
    }

    /// <summary>分页查询任务的执行记录及发起人信息。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的可选事务；为空时通过连接直接读取。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="id">要操作的记录在当前资源范围内的标识。</param>
    /// <param name="query">页码、每页条数、搜索词及适用的时间区间。</param>
    /// <returns>分页后的运行记录字段及发起人信息。</returns>
    public static List<Dictionary<string, object?>> RunRows(DbConnection c, DbTransaction? tx, string tenant, string id, PageQuery query)
        => TenantOrm(c, tx, tenant).Queryable<OpsJobRunRow>().LeftJoin<OpsAccountRow>((r, a) => r.Actor == a.Id)
            .Where((r, a) => r.Job == id)
            .WhereIF(query.Term.Length > 0, (r, a) => SqlFunc.CharIndexNew(r.Status.ToLower(), query.Term) > 0 || SqlFunc.CharIndexNew(r.Source.ToLower(), query.Term) > 0 || SqlFunc.CharIndexNew(SqlFunc.IsNull(a.Email, "系统").ToLower(), query.Term) > 0)
            .WhereIF(query.From.HasValue, (r, a) => r.Created >= query.From!.Value).WhereIF(query.To.HasValue, (r, a) => r.Created <= query.To!.Value)
            .OrderBy((r, a) => r.Created, OrderByType.Desc)
            .OrderBy((r, a) => r.Id, OrderByType.Desc)
            .Select((r, a) => new
            {
                id = r.Id,
                trigger = r.Source,
                status = r.Status,
                created = r.Created,
                started = r.Started,
                finished = r.Finished,
                error = r.Error,
                actor = SqlFunc.IsNull(a.Email, "系统"),
                retry_of = r.RetryOf
            }).ReadPage(query).Select(OpsRows.Dict).ToList();

    /// <summary>为任务插入排队记录，关联来源、操作者和可选原始运行。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的当前事务，由外层提交或回滚。</param>
    /// <param name="ids">为新增记录分配全局业务标识的生成器。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="job">所属定时任务的标识。</param>
    /// <param name="source">源文本、源数据或该操作的发起来源。</param>
    /// <param name="actor">触发操作的账号标识，供归属检查或审计记录使用；省略时为 null。</param>
    /// <param name="retry">重试关联标识或下一次可重试时刻；省略时为 null。</param>
    /// <returns>新运行 ID。</returns>
    public static string Queue(DbConnection c, DbTransaction tx, SnowflakeId ids, string tenant, string job, string source, string? actor = null, string? retry = null)
    {
        var id = ids.Next().ToString(CultureInfo.InvariantCulture);
        Orm(c, tx).Insertable(new OpsJobRunRow { Tenant = tenant, Job = job, Id = id, Source = source, Status = "queued", Created = Now(), Actor = actor, RetryOf = retry }).ExecuteCommand();
        return id;
    }

    // Claim each logical time slot using a compare-and-swap in the same transaction as queue insertion.
    // Multiple workers may scan the same schedule, but only the winner inserts its run.
    /// <summary>跨租户扫描到期任务，在租户事务中复核到期值并按错过策略生成运行记录。</summary>
    /// <param name="store">提供应用数据库连接、事务相关配置和持久化服务。</param>
    /// <param name="ids">为新增记录分配全局业务标识的生成器。</param>
    public static void PollSchedule(Store store, SnowflakeId ids)
    {
        using var c = store.Open();
        var now = Now();
        var pollSeconds = Math.Clamp(store.Settings.RequireValue<int>("Console:JobPollSeconds"), 1, 300);
        var jobs = Orm(c).Queryable<OpsJobRow, OpsPlatformTenantRow, OpsLifecycleRow>((j, p, l) =>
            new JoinQueryInfos(JoinType.Left, p.Tenant == j.Tenant, JoinType.Left, l.Tenant == j.Tenant))
            .Where((j, p, l) => j.Enabled == 1 && j.Due <= now && (p.Tenant == null || p.Enabled == 1) &&
                (l.State == "active" && (l.Expires == null || l.Expires > now)))
            .OrderBy((j, p, l) => j.Due).Select((j, p, l) => new { j.Tenant, j.Id, j.Due }).Take(50).ToList();
        foreach (var job in jobs)
        {
            using var tx = c.BeginTransaction();
            var t = job.Tenant; var id = job.Id;
            Store.Lock(c, tx, "tenant:" + t);
            if (Paused(c, tx, t)) continue;
            var orm = Orm(c, tx);
            var current = orm.Queryable<OpsJobRow>().Where(x => x.Tenant == t && x.Id == id && x.Enabled == 1 && x.Due == job.Due).First();
            if (current is null) continue;
            var profile = JobScheduleProfiles.Read(c, tx, t, id);
            var oldDue = current.Due;
            long next;
            try { next = profile.Next(now, current.Minutes); }
            catch (Exception ex) when (ex is ArgumentException or TimeZoneNotFoundException or InvalidTimeZoneException or FormatException or InvalidOperationException or TimeCrontab.TimeCrontabException)
            {
                orm.Updateable<OpsJobRow>().SetColumns(j => j.Enabled == 0).Where(x => x.Tenant == t && x.Id == id && x.Due == oldDue).ExecuteCommand();
                Audit(c, tx, t, null, "job.schedule_failed", id);
                tx.Commit();
                continue;
            }
            if (orm.Updateable<OpsJobRow>().SetColumns(j => j.Due == next).Where(j => j.Tenant == t && j.Id == id && j.Enabled == 1 && j.Due == oldDue).ExecuteCommand() == 1)
            {
                if (profile.Skip(oldDue, now, pollSeconds))
                    Track(c, tx, t, null, "job.misfire_skipped", id, null, new { originalDue = oldDue, nextExecution = next });
                else Queue(c, tx, ids, t, id, "scheduled");
            }
            tx.Commit();
        }
    }

    /// <summary>认领并处理排队中的运行，按任务类型派发并持久化成功或失败结果。</summary>
    /// <param name="store">提供应用数据库连接、事务相关配置和持久化服务。</param>
    /// <param name="logger">记录当前模块运行与异常信息的日志服务。</param>
    /// <param name="stop">由调用方传入的取消信号，在等待或读写期间传递给底层操作。</param>
    public static void PollRuns(Store store, ILogger logger, CancellationToken stop)
    {
        using var c = store.Open();
        var now = Now();
        var pending = Orm(c).Queryable<OpsJobRunRow, OpsPlatformTenantRow, OpsLifecycleRow>((r, p, l) =>
            new JoinQueryInfos(JoinType.Left, p.Tenant == r.Tenant, JoinType.Left, l.Tenant == r.Tenant))
            .Where((r, p, l) => r.Status == "queued" && (p.Tenant == null || p.Enabled == 1) &&
                (l.State == "active" && (l.Expires == null || l.Expires > now)))
            .OrderBy((r, p, l) => r.Created).OrderBy((r, p, l) => r.Id)
            .Select((r, p, l) => new { r.Tenant, r.Job, r.Id, r.Source }).Take(50).ToList();
        foreach (var run in pending)
        {
            if (stop.IsCancellationRequested) return;
            string t = run.Tenant, job = run.Job, id = run.Id;
            long started = Now();
            string? alert = null;
            try
            {
                using var tx = c.BeginTransaction();
                Store.Lock(c, tx, "tenant:" + t);
                if (Paused(c, tx, t)) continue;
                var orm = Orm(c, tx);
                if (orm.Updateable<OpsJobRunRow>().SetColumns(r => new OpsJobRunRow { Status = "running", Started = started })
                    .Where(r => r.Tenant == t && r.Job == job && r.Id == id && r.Status == "queued").ExecuteCommand() != 1) continue;
                var row = orm.Queryable<OpsJobRow, OpsMemberRow>((j, m) => new JoinQueryInfos(JoinType.Left, j.Tenant == m.Tenant && j.Recipient == m.User))
                    .Where((j, m) => j.Tenant == t && j.Id == job).Select((j, m) => new { j.Name, j.Body, j.Recipient, Active = SqlFunc.IsNull(m.Active, 0) }).First();
                var profile = JobScheduleProfiles.Read(c, tx, t, job);
                var taskType = profile.TaskType;
                var zone = profile.TimeZone;
                var tenantLocale = LocaleLookup.Resolve(c, tx, t, null);
                if (!JobSchedule.TaskTypes.Contains(taskType))
                {
                    alert = SharedResource.Get(tenantLocale, "jobs.error.unsupported_task_type");
                    Fail(c, tx, t, job, id, alert, started, "running", zone);
                }
                else if (row is null || (taskType != "readiness_check" && (row.Active == 0 || row.Recipient == null)))
                {
                    alert = SharedResource.Get(tenantLocale, "jobs.error.recipient_unavailable");
                    if (row is not null && run.Source == "scheduled")
                        orm.Updateable<OpsJobRow>().SetColumns(j => j.Enabled == 0).Where(j => j.Tenant == t && j.Id == job && j.Recipient == row.Recipient).ExecuteCommand();
                    Fail(c, tx, t, job, id, alert, started, "running", zone);
                }
                else
                {
                    // Delivery & result are atomic. A crash before commit can only leave the run queued.
                    if (taskType == "readiness_check")
                    {
                        _ = orm.Queryable<OpsJobRow>().Any(j => j.Tenant == t && j.Id == job);
                        Track(c, tx, t, null, "job.readiness_ok", job, null, new { run = id, database = "ready" });
                    }
                    else
                    {
                        var targetLocale = LocaleLookup.Resolve(c, tx, t, row.Recipient);
                        var body = taskType switch
                        {
                            "tenant_summary" => TenantSummary(c, tx, t, targetLocale),
                            "notification" => row.Body,
                            _ => throw new InvalidOperationException("Unsupported job task: " + taskType)
                        };
                        orm.Insertable(new OpsInboxRow { Tenant = t, User = row.Recipient!, Id = Key(), Title = row.Name, Body = body, At = Now() }).ExecuteCommand();
                        Audit(c, tx, t, null, "job.delivered", job);
                    }
                    var finished = Now();
                    orm.Updateable<OpsJobRunRow>().SetColumns(r => new OpsJobRunRow { Status = "succeeded", Finished = finished })
                        .Where(r => r.Tenant == t && r.Job == job && r.Id == id).ExecuteCommand();
                }
                tx.Commit();
            }
            catch (DbException ex) when (!stop.IsCancellationRequested)
            {
                logger.LogError("Job execution rolled back. Run {Run}; DB error type {ErrorType}.", id, ex.GetType().Name);
                alert = null;
                try
                {
                    using var fallback = store.Open(); using var tx = fallback.BeginTransaction();
                    Store.Lock(fallback, tx, "tenant:" + t);
                    if (Paused(fallback, tx, t)) continue;
                    var zone = JobScheduleProfiles.Read(fallback, tx, t, job).TimeZone;
                    var tenantLocale = LocaleLookup.Resolve(fallback, tx, t, null);
                    var text = SharedResource.Get(tenantLocale, "jobs.error.execution_uncommitted");
                    if (Fail(fallback, tx, t, job, id, text, started, "queued", zone)) alert = text;
                    tx.Commit();
                }
                catch (DbException)
                {
                    logger.LogError("Unable to persist failure for run {Run}; the uncommitted run remains eligible for retry.", id);
                }
            }
            if (alert is not null)
            {
                logger.LogWarning("Scheduled job alert: tenant {Tenant}, job {Job}, run {Run}. {Description}", t, job, id, alert);
                SendJobAlertEmail(store, c, t, job, id, alert, logger);
            }
        }
    }

    static string FormatJobTime(long unixSeconds, string zone, string locale)
    {
        var tz = TimeZoneInfo.FindSystemTimeZoneById(string.IsNullOrWhiteSpace(zone) ? "UTC" : zone);
        var local = TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeSeconds(unixSeconds), tz);
        return local.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.GetCultureInfo(locale));
    }

    /// <summary>在配置了任务告警邮箱且已启用 SMTP 时，发送任务失败告警邮件。</summary>
    static void SendJobAlertEmail(Store store, DbConnection c, string tenant, string job, string runId, string alert, ILogger logger)
    {
        var alertEmail = Orm(c).Queryable<OpsJobAlertConfigRow>().Where(x => x.Tenant == tenant && x.Job == job).Select(x => x.AlertEmail).First();
        if (string.IsNullOrWhiteSpace(alertEmail)) return;
        var host = store.Settings["Mail:Host"]; var from = store.Settings["Mail:From"];
        if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(from)) return;
        var accountId = Orm(c).Queryable<OpsAccountRow>().Where(a => a.Email == alertEmail).Select(a => a.Id).First();
        var targetLocale = LocaleLookup.Resolve(c, null, tenant, accountId);
        var zone = JobScheduleProfiles.Read(c, null, tenant, job).TimeZone;
        var when = FormatJobTime(Now(), zone, targetLocale);
        try
        {
            var timeout = Math.Clamp(store.Settings.RequireValue<int>("Mail:TimeoutSeconds"), 1, 120);
            using var smtp = new System.Net.Mail.SmtpClient(host, store.Settings.RequireValue<int>("Mail:Port")) { EnableSsl = true, Timeout = 1000 * timeout };
            if (store.Settings["Mail:User"] is string user && !string.IsNullOrWhiteSpace(user))
                smtp.Credentials = new System.Net.NetworkCredential(user, store.Settings["Mail:Password"]);
            using var msg = new System.Net.Mail.MailMessage(
                from,
                alertEmail,
                SharedResource.Get(targetLocale, "jobs.alert.email_subject", job),
                SharedResource.Get(targetLocale, "jobs.alert.email_body", tenant, job, runId, zone, when, alert));
            smtp.Send(msg);
        }
        catch (Exception ex)
        {
            logger.LogWarning("Job failure alert email failed for tenant {Tenant}, job {Job} ({ErrorType})", tenant, job, ex.GetType().Name);
        }
    }

    /// <summary>检查租户是否已停用、到期或处于非活动生命周期。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的当前事务，由外层提交或回滚。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <returns>租户已停用、生命周期不是 active 或已过期时为 true。</returns>
    static bool Paused(DbConnection c, DbTransaction tx, string tenant)
    {
        var orm = Orm(c, tx); var now = Now();
        return orm.Queryable<OpsPlatformTenantRow>().Any(p => p.Tenant == tenant && p.Enabled == 0) ||
            orm.Queryable<OpsLifecycleRow>().Any(l => l.Tenant == tenant && (l.State != "active" || l.Expires <= now));
    }

    /// <summary>读取当前租户的活动成员、角色和启用任务数，格式化为摘要文本。</summary>
    static string TenantSummary(DbConnection c, DbTransaction tx, string tenant, string locale)
    {
        var orm = Orm(c, tx);
        var members = orm.Queryable<OpsMemberRow>().Where(x => x.Tenant == tenant && x.Active == 1).Count();
        var roles = orm.Queryable<OpsRoleRow>().Where(x => x.Tenant == tenant).Count();
        var jobs = orm.Queryable<OpsJobRow>().Where(x => x.Tenant == tenant && x.Enabled == 1).Count();
        return SharedResource.Get(locale, "jobs.summary.body", members, roles, jobs);
    }

    /// <summary>仅当运行仍为预期状态时记为失败，保存错误、结束时间及关联告警。</summary>
    static bool Fail(DbConnection c, DbTransaction tx, string t, string job, string id, string error, long started, string expected, string zone)
    {
        var orm = Orm(c, tx); var now = Now();
        if (orm.Updateable<OpsJobRunRow>().SetColumns(r => new OpsJobRunRow { Status = "failed", Started = started, Finished = now, Error = error })
            .Where(r => r.Tenant == t && r.Job == job && r.Id == id && r.Status == expected).ExecuteCommand() != 1) return false;
        orm.Insertable(new OpsJobAlertRow { Tenant = t, Job = job, Run = id, Created = now, Message = error }).ExecuteCommand();
        foreach (var owner in orm.Queryable<OpsMemberRow>().Where(x => x.Tenant == t && x.Owner == 1 && x.Active == 1).Select(x => x.User).ToList())
        {
            var ownerLocale = LocaleLookup.Resolve(c, tx, t, owner);
            var when = FormatJobTime(now, zone, ownerLocale);
            orm.Insertable(new OpsInboxRow
            {
                Tenant = t,
                User = owner,
                Id = Key(),
                Title = SharedResource.Get(ownerLocale, "jobs.alert.inbox_title"),
                Body = SharedResource.Get(ownerLocale, "jobs.alert.inbox_body", error, job, id, zone, when),
                At = now
            }).ExecuteCommand();
        }
        Audit(c, tx, t, null, "job.failed", job);
        return true;
    }
}
