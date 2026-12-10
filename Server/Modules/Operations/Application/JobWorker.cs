using Sundial;
using ConsoleKit.Infrastructure.Foundation;

namespace ConsoleKit.Operations;

// 由调度器定期触发数据库中的任务扫描和运行处理。
// Sundial drives a serial poller on each replica. The database, not the in-process
// trigger, owns tenant schedules, due-slot claims and atomic notification delivery.
/// <summary>初始化调度轮询工作者及运行状态采集依赖。</summary>
/// <param name="db">提供应用数据库连接、事务相关配置和持久化服务。</param>
/// <param name="log">记录当前模块运行与异常信息的日志服务。</param>
/// <param name="telemetry">记录本轮调度起止状态的组件。</param>
/// <param name="ids">为新增记录分配全局业务标识的生成器。</param>
sealed class JobWorker(Store db, ILogger<JobWorker> log, SchedulerTelemetry telemetry, SnowflakeId ids) : IJob
{
    /// <summary>扫描到期任务和待运行记录，更新本次调度轮询的起止状态。</summary>
    /// <param name="context">调度器传入的任务执行上下文。</param>
    /// <param name="stoppingToken">由调用方传入的取消信号，在等待或读写期间传递给底层操作。</param>
    /// <returns>在调度循环结束后完成的任务。</returns>
    public Task ExecuteAsync(JobExecutingContext context, CancellationToken stoppingToken)
    {
        if (stoppingToken.IsCancellationRequested) return Task.CompletedTask;
        telemetry.Started();
        try
        {
            AuditJobs.PollSchedule(db, ids);
            AuditJobs.PollRuns(db, log, stoppingToken);
            telemetry.Finished(true);
        }
        catch
        {
            telemetry.Finished(false);
            throw;
        }
        return Task.CompletedTask;
    }
}

/// <summary>保存调度引擎的运行配置与最近一次轮询结果。</summary>
/// <param name="Engine">任务调度引擎名称。</param>
/// <param name="Enabled">配置的启用状态。</param>
/// <param name="PollSeconds">正常调度轮询周期，单位秒。</param>
/// <param name="Coordination">数据库对多实例任务认领的协调方式。</param>
/// <param name="LastStartedAt">最近一次调度轮询对应的时间。</param>
/// <param name="LastCompletedAt">最近一次调度轮询对应的时间。</param>
/// <param name="LastCompletedSuccessfully">最近一次轮询是否成功。</param>
sealed record SchedulerState(string Engine, bool Enabled, int PollSeconds, string Coordination,
    DateTimeOffset? LastStartedAt, DateTimeOffset? LastCompletedAt, bool? LastCompletedSuccessfully);

/// <summary>从配置初始化对调度状态的线程安全观测。</summary>
/// <param name="configuration">当前应用配置，从对应模块配置节读取所需选项。</param>
/// <param name="store">提供应用数据库连接、事务相关配置和持久化服务。</param>
sealed class SchedulerTelemetry(IConfiguration configuration, Store store)
{
    SchedulerState state = new("sundial", configuration.RequireValue<bool>("Console:JobsEnabled"),
        Math.Clamp(configuration.RequireValue<int>("Console:JobPollSeconds"), 1, 300),
        store.IsPostgres ? "postgresql-transaction-locks" : "sqlite-transactions", null, null, null);
    /// <summary>读取最近发布的调度状态快照。</summary>
    /// <value>最近一次发布的轮询状态。</value>
    public SchedulerState Snapshot => Volatile.Read(ref state);
    /// <summary>记录本轮调度的开始时间。</summary>
    public void Started() => Volatile.Write(ref state, Snapshot with { LastStartedAt = DateTimeOffset.UtcNow });
    /// <summary>记录本轮调度的结束时间和成功标记。</summary>
    /// <param name="successful">最近一次轮询是否成功。</param>
    public void Finished(bool successful) => Volatile.Write(ref state, Snapshot with
    {
        LastCompletedAt = DateTimeOffset.UtcNow,
        LastCompletedSuccessfully = successful
    });
}
