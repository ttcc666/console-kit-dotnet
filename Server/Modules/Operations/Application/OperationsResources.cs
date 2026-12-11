using ConsoleKit.Infrastructure.Foundation;
using System.Data.Common;
using System.Text.Json;
using static ConsoleKit.Infrastructure.Persistence.Store;
using ConsoleKit.Hosting;
using static ConsoleKit.Hosting.RequestJson;
using static ConsoleKit.Hosting.EndpointTransactions;
using static ConsoleKit.Hosting.ConsoleResourceCatalog;
using ConsoleKit.Tenancy;
using SqlSugar;

namespace ConsoleKit.Operations;

// 组装任务和收件箱列表，保存任务时分别处理收件人和调度参数。
static class OperationsResources
{
    /// <summary>按资源种类分派任务或收件箱分页查询，并补充编辑所需选项。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的可选事务；为空时通过连接直接读取。</param>
    /// <param name="a">成员资格校验所得的租户、账号及资源授权。</param>
    /// <param name="kind">决定处理分支的资源类别。</param>
    /// <param name="page">当前查询的页码、页长及筛选范围。</param>
    /// <param name="options">随列表响应返回的编辑选项。</param>
    /// <param name="actor">触发操作的账号标识，供归属检查或审计记录使用。</param>
    /// <param name="action">持久化到审计或版本记录的动作标识。</param>
    /// <param name="from">查询时间范围的 Unix 秒边界。</param>
    /// <param name="to">查询时间范围的 Unix 秒边界。</param>
    /// <param name="q">可选的搜索文本；省略时为 null。</param>
    /// <returns>资源列表当前页的 API 字段字典。</returns>
    public static List<Dictionary<string, object?>> List(DbConnection c, DbTransaction? tx, Access a, string kind, PageQuery page,
        Dictionary<string, object> options, string? actor, string? action, long? from, long? to, string? q = null)
    {
        var tenant = a.Tenant;
        var orm = TenantOrm(c, tx, tenant);
        if (kind == "jobs")
            options["recipients"] = orm.Queryable<OpsMemberRow>().InnerJoin<OpsAccountRow>((m, u) => m.User == u.Id)
                .Where((m, u) => m.Active == 1).OrderBy((m, u) => u.Email)
                .Select((m, u) => new { id = m.User, name = u.Email }).Take(500).ToList();
        if (kind == "jobs")
        {
            options["taskTypes"] = JobSchedule.TaskTypes;
            options["scheduleModes"] = JobSchedule.Modes;
            options["misfirePolicies"] = JobSchedule.Policies;
            options["timeZones"] = JobSchedule.TimeZones.Value;
        }
        return kind switch
        {
            "inbox" => Inbox(c, tx, tenant, a.User, page, q, from, to),
            "jobs" => AuditJobs.JobRows(c, tx, tenant, page, q),
            _ => []
        };
    }

    /// <summary>创建或更新任务，验证有效收件人；只有调度行为变化时重新计算到期时刻。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的当前事务，由外层提交或回滚。</param>
    /// <param name="t">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="kind">决定处理分支的资源类别。</param>
    /// <param name="id">要操作的记录在当前资源范围内的标识。</param>
    /// <param name="name">供存储或展示的名称。</param>
    /// <param name="data">本次操作需要解析的原始字段。</param>
    /// <param name="fresh">为 true 时创建新记录，为 false 时按已有标识更新。</param>
    /// <returns>写入任务与调度配置成功时为 null，验证失败或更新目标不存在时为错误响应。</returns>
    public static IResult? Save(DbConnection c, DbTransaction tx, string t, string kind, string id, string name, JsonElement data, bool fresh)
    {
        string? recipient = Text(data, "recipient");
        var body = Text(data, "body") ?? "";
        var orm = Orm(c, tx);
        var saved = fresh ? null : orm.Queryable<OpsJobRow>().Where(r => r.Tenant == t && r.Id == id).First();
        if (!fresh && saved is null) return Results.NotFound();
        var prior = fresh ? JobSchedule.Default : JobScheduleProfiles.Read(c, tx, t, id);
        var type = Text(data, "taskType") ?? prior.TaskType;
        var mode = Text(data, "scheduleMode") ?? prior.Mode;
        var policy = Text(data, "misfirePolicy") ?? prior.MisfirePolicy;
        string zone = Text(data, "timeZone") ?? prior.TimeZone;
        string? cron = mode == "cron" ? Text(data, "cron") ?? prior.Cron : null;
        if (!JobSchedule.TaskTypes.Contains(type) || !JobSchedule.Modes.Contains(mode) || !JobSchedule.Policies.Contains(policy))
            return Bad("任务类型、调度方式或补偿策略不受支持。", "operations.invalid_job_schedule_type");
        if (zone.Length > 120 || (!zone.Contains('/') && zone != "UTC"))
            return Bad("请选择 IANA 时区或 UTC。", "operations.invalid_timezone");
        if (type == "readiness_check") recipient = null;
        else if (recipient is null || !ActiveRecipient(c, tx, t, recipient))
            return Bad("必须选择当前租户的已启用成员。", "operations.invalid_recipient");
        if (type == "notification" && (body.Length is < 1 or > 2000))
            return Bad("通知正文应为 1–2000 字符。", "operations.invalid_notification_body");
        if (type != "notification") body = "";
        int minutes = Int(data, "minutes", saved?.Minutes ?? 60);
        if (!OperationRules.ValidInterval(minutes))
            return Bad("任务间隔应为 1–43200 分钟。", "operations.invalid_interval");
        var profile = new JobSchedule(mode, cron, zone, policy, type);
        var enabled = Flag(data, "enabled", saved is null || saved.Enabled == 1) ? 1 : 0;
        long due;
        try
        {
            // Also validate the stored time zone for an interval-only job.
            _ = TimeZoneInfo.FindSystemTimeZoneById(zone);
            bool timingChanged = mode != prior.Mode || (mode == "interval"
                ? minutes != saved?.Minutes
                : cron != prior.Cron || zone != prior.TimeZone);
            due = saved is null || timingChanged || (saved.Enabled == 0 && enabled == 1)
                ? profile.Next(Now(), minutes) : saved.Due;
        }
        catch (Exception ex) when (ex is ArgumentException or TimeZoneNotFoundException or InvalidTimeZoneException or FormatException or InvalidOperationException or TimeCrontab.TimeCrontabException)
        {
            return Bad("Cron 或时区无效，或未来五年内没有可执行时间。", "operations.invalid_cron_or_timezone");
        }
        if (fresh) orm.Insertable(new OpsJobRow { Tenant = t, Id = id, Recipient = recipient, Name = name, Body = body, Minutes = minutes, Due = due, Enabled = enabled }).ExecuteCommand();
        else if (orm.Updateable<OpsJobRow>().SetColumns(x => new OpsJobRow
        {
            Recipient = recipient,
            Name = name,
            Body = body,
            Minutes = minutes,
            Due = due,
            Enabled = enabled
        })
            .Where(x => x.Tenant == t && x.Id == id).ExecuteCommand() == 0) return Results.NotFound();
        JobScheduleProfiles.Save(c, tx, t, id, profile);
        var alertEmail = (Text(data, "alertEmail") ?? "").Trim();
        if (alertEmail.Length > 0 && !Email(alertEmail))
            return Bad("告警邮箱格式无效。", "operations.invalid_alert_email");
        AuditJobs.SaveAlertEmail(c, tx, t, id, alertEmail.Length == 0 ? null : alertEmail);
        return null;
    }

    /// <summary>判断账号是否为当前租户的有效收件成员。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的当前事务，由外层提交或回滚。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="user">当前账号标识。</param>
    /// <returns>目标账号具有该租户的有效成员资格时为 true。</returns>
    static bool ActiveRecipient(DbConnection c, DbTransaction tx, string tenant, string user)
        => user.Length is > 0 and <= 80 && TenantOrm(c, tx, tenant).Queryable<OpsMemberRow>().Any(m => m.User == user && m.Active == 1);

    /// <summary>按用户、时间范围及搜索词过滤收件箱并分页。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的可选事务；为空时通过连接直接读取。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="user">当前账号标识。</param>
    /// <param name="page">当前查询的页码、页长及筛选范围。</param>
    /// <param name="q">可选的搜索文本。</param>
    /// <param name="from">查询时间范围的 Unix 秒边界。</param>
    /// <param name="to">查询时间范围的 Unix 秒边界。</param>
    /// <returns>用户收件箱中符合搜索和时间条件的消息字段列表。</returns>
    static List<Dictionary<string, object?>> Inbox(DbConnection c, DbTransaction? tx, string tenant, string user, PageQuery page, string? q, long? from, long? to)
    {
        var search = (q ?? "").Trim().ToLowerInvariant();
        var first = from ?? 0; var last = to ?? long.MaxValue;
        return TenantOrm(c, tx, tenant).Queryable<OpsInboxRow>().Where(x => x.User == user && x.At >= first && x.At <= last)
            .WhereIF(search.Length != 0, x => SqlFunc.CharIndexNew(x.Title.ToLower(), search) > 0)
            .OrderBy(x => x.At, OrderByType.Desc).OrderBy(x => x.Id)
            .Select(x => new { id = x.Id, name = x.Title, body = x.Body, at = x.At, seen = x.Seen }).ReadPage(page).Select(OpsRows.Dict).ToList();
    }
}
