using System.Data.Common;
using Sundial;
using ConsoleKit.Hosting;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Operations;

// 注册运营模块的监控、任务调度和 HTTP 入口。
static class OperationsModule
{
    private static readonly TenantRecordEndpoints.ListRecords List=(c,tx,a,kind,page,options)=>
        OperationsResources.List(c,tx,a,kind,page,options,null,null,page.From,page.To,page.Q);
    internal static readonly TenantRecordEndpoints.Collection[] Collections=[
        new("jobs",List,new(OperationsResources.Save,AuditJobs.Snapshot)),
        new("inbox",List)
    ];

    internal static readonly ConsoleModuleDescriptor Descriptor=new(
        "Operations",
        Configure:(b,_,_)=>Configure(b),
        Migrations:Migrations,
        Map:(app,s,_)=>Map(app,s),
        Collections:Collections);

    /// <summary>注册监控采样与任务调度服务。</summary>
    /// <param name="builder">用于登记依赖和服务配置的宿主构建器。</param>
    private sealed class AuditWriterService : IAuditWriter
    {
        public void Track(DbConnection connection, DbTransaction transaction, string? tenant, string? actor,
            string action, string? target, object? before, object? after)
            => AuditJobs.Track(connection, transaction, tenant, actor, action, target, before, after);

        public void Log(DbConnection connection, DbTransaction? transaction, string? tenant, string? actor,
            string action, string? target)
            => AuditLog.Audit(connection, transaction, tenant, actor, action, target);
    }

    private sealed class InboxService : IInboxService
    {
        public bool MarkRead(DbConnection c, DbTransaction tx, string tenant, string user, string id) => InboxRepository.MarkRead(c, tx, tenant, user, id);
        public int MarkAllRead(DbConnection c, DbTransaction tx, string tenant, string user) => InboxRepository.MarkAllRead(c, tx, tenant, user);
        public bool Delete(DbConnection c, DbTransaction tx, string tenant, string user, string id) => InboxRepository.Delete(c, tx, tenant, user, id);
        public int DeliverOnce(DbConnection c, DbTransaction tx, string tenant, string[] users, string id, string title, string body, long created)
            => InboxRepository.DeliverOnce(c, tx, tenant, users, id, title, body, created);
        public int DeliveredCount(DbConnection c, DbTransaction tx, string tenant, string id) => InboxRepository.DeliveredCount(c, tx, tenant, id);
        public int ReadReceipts(DbConnection c, string tenant, string id) => InboxRepository.ReadReceipts(c, tenant, id);
        public int Unread(DbConnection c, string tenant, string user) => InboxRepository.Unread(c, tenant, user);
        public List<Inbox.RecipientReadItem> BatchRecipients(DbConnection c, string tenant, string id, PageQuery query)
            => InboxRepository.BatchRecipients(c, tenant, id, query);
    }

    private sealed class ActivityLogService : IActivityLogService
    {
        public int Count(DbConnection c, string tenant, long from, long until) => ActivityLogRepository.Count(c, tenant, from, until);
        public List<ActivityLog.AccessItem> AccessRows(DbConnection c, string? tenant, string[] events, PageQuery query) => ActivityLogRepository.AccessRows(c, tenant, events, query);
    }

    public static void Configure(WebApplicationBuilder builder)
    {
        var writer = new AuditWriterService();
        AuditContract.Register(writer);
        builder.Services.AddSingleton<IAuditWriter>(writer);
        var inbox = new InboxService();
        Inbox.Register(inbox);
        builder.Services.AddSingleton<IInboxService>(inbox);
        var activity = new ActivityLogService();
        ActivityLog.Register(activity);
        builder.Services.AddSingleton<IActivityLogService>(activity);
        builder.Services.AddSingleton<MonitorSampler>();
        builder.Services.AddHostedService(sp=>sp.GetRequiredService<MonitorSampler>());
        builder.Services.AddSingleton<SchedulerTelemetry>();
        if(builder.Configuration.RequireValue<bool>("Console:JobsEnabled")){
            var seconds=Math.Clamp(builder.Configuration.RequireValue<int>("Console:JobPollSeconds"),1,300);
            builder.Services.AddSchedule(options=>options.AddJob<JobWorker>("consolekit-persisted-jobs",false,Triggers.PeriodSeconds(seconds)));
        }
    }
    /// <summary>注册任务与收件箱资源，并挂载健康、监控和运行审计端点。</summary>
    /// <param name="app">承载服务及 HTTP 路由注册的应用实例。</param>
    /// <param name="store">提供应用数据库连接、事务相关配置和持久化服务。</param>
    public static void Map(WebApplication app,Store store)
    {
        foreach(var collection in Collections)TenantRecordEndpoints.MapCollection(app,store,"Operations",collection);
        OperationEndpoints.Map(app,store);
        CacheEndpoints.Map(app,store);
        MonitorEndpoints.Map(app,store);
        HealthEndpoints.Map(app,store);
    }
    /// <summary>注册运营模块持久化结构的版本化迁移。</summary>
    /// <returns>供迁移注册表使用的结构定义及版本信息。</returns>
    internal static IReadOnlyList<MigrationSpec> Migrations()=>[
        MigrationRegistry.NewTable<JobScheduleSpec>(4,"job-schedule-specs"),
        MigrationRegistry.NewTable<OpsInboxReadReceiptRow>(50,"inbox-read-receipts"),
        MigrationRegistry.NewTable<OpsJobAlertConfigRow>(51,"job-alert-configs"),
        MigrationRegistry.NewTable<OpsAuditIpRow>(55,"audit-ip-meta")
    ];

}
