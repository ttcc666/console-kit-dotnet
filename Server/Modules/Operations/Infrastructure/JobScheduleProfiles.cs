using System.Data.Common;
using SqlSugar;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Operations;

// 按租户和任务的复合键读取或保存调度规则。
// Schedule details share the job composite key and are created in the same transaction.
[SugarTable("job_schedule_specs")]
internal sealed class JobScheduleSpec : ITenantRow
{
    [SugarColumn(ColumnName = "t", IsPrimaryKey = true, Length = 120)] public string Tenant { get; set; } = "";
    [SugarColumn(ColumnName = "job", IsPrimaryKey = true, Length = 40)] public string Job { get; set; } = "";
    [SugarColumn(ColumnName = "task_type", Length = 32)] public string TaskType { get; set; } = "notification";
    [SugarColumn(ColumnName = "schedule_mode", Length = 16)] public string Mode { get; set; } = "interval";
    [SugarColumn(ColumnName = "cron", IsNullable = true, Length = 100)] public string? Cron { get; set; }
    [SugarColumn(ColumnName = "time_zone", Length = 120)] public string TimeZone { get; set; } = "UTC";
    [SugarColumn(ColumnName = "misfire_policy", Length = 16)] public string MisfirePolicy { get; set; } = "coalesce";
}

static class JobScheduleProfiles
{
    /// <summary>按租户和任务键读取调度规则；缺失记录表示持久化状态不完整。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的可选事务；为空时通过连接直接读取。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="job">所属定时任务的标识。</param>
    /// <returns>持久化的调度模式、Cron、时区、错过策略和任务类型。</returns>
    /// <exception cref="InvalidOperationException">任务缺少与之配套的调度规则。</exception>
    public static JobSchedule Read(DbConnection c, DbTransaction? tx, string tenant, string job)
    {
        var row = TenantOrm(c, tx, tenant).Queryable<JobScheduleSpec>().Where(x => x.Job == job).First();
        return row is null ? throw new InvalidOperationException("A job is missing its schedule profile.") : new(row.Mode, row.Cron, row.TimeZone, row.MisfirePolicy, row.TaskType);
    }

    /// <summary>保存任务的调度配置，使其与任务定义共用调用方事务。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的当前事务，由外层提交或回滚。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="job">所属定时任务的标识。</param>
    /// <param name="profile">已验证的渠道或任务配置。</param>
    public static void Save(DbConnection c, DbTransaction tx, string tenant, string job, JobSchedule profile)
    {
        // The surrounding unit of work already holds this tenant's write lock.
        var orm = Orm(c, tx);
        if (orm.Updateable<JobScheduleSpec>().SetColumns(x => new JobScheduleSpec
        {
            TaskType = profile.TaskType,
            Mode = profile.Mode,
            Cron = profile.Cron,
            TimeZone = profile.TimeZone,
            MisfirePolicy = profile.MisfirePolicy
        })
            .Where(x => x.Tenant == tenant && x.Job == job).ExecuteCommand() == 0)
            orm.Insertable(new JobScheduleSpec
            {
                Tenant = tenant,
                Job = job,
                TaskType = profile.TaskType,
                Mode = profile.Mode,
                Cron = profile.Cron,
                TimeZone = profile.TimeZone,
                MisfirePolicy = profile.MisfirePolicy
            }).ExecuteCommand();
    }
}
