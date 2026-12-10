using ConsoleKit.Operations;
using System.Globalization;
using System.Text.Json;
using DotNetCore.CAP;
using Microsoft.Extensions.Options;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Integrations.Delivery;

// 推进待投递批次，将收件箱写入和完成状态更新放在同一处理流程中。
/// <summary>初始化投递轮询服务，关联数据库、服务作用域、消息总线和日志。</summary>
/// <param name="store">提供应用数据库连接、事务相关配置和持久化服务。</param>
/// <param name="scopes">为后台分派创建独立依赖注入作用域的工厂。</param>
/// <param name="cap">发送批次处理消息的发布器。</param>
/// <param name="logger">记录当前模块运行与异常信息的日志服务。</param>
internal sealed class DeliveryWorker(Store store, IServiceScopeFactory scopes, IOptions<CapSettings> cap, ILogger<DeliveryWorker> logger) : BackgroundService
{
    private readonly string node = Guid.NewGuid().ToString("N");
    /// <summary>在后台扫描到期待投递批次并发布分派消息，响应停止信号。</summary>
    /// <param name="ct">由调用方传入的取消信号，在等待或读写期间传递给底层操作。</param>
    /// <returns>随宿主停止信号结束的批次分派循环任务。</returns>
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        int period = store.Settings.RequireValue<int>("Delivery:DispatchIntervalSeconds");
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(period));
        while (await timer.WaitForNextTickAsync(ct))
        {
            try
            {
                var now = Now();
                using var sql = store.CreateOrmClient();
                var due = DeliveryRepository.Due(sql, now);
                foreach (var row in due)
                {
                    if (ct.IsCancellationRequested) break;
                    if (!cap.Value.Enabled) { await ProcessAsync(row.Id.ToString(CultureInfo.InvariantCulture)); continue; }
                    // Leave the transactionally persisted batch pending until a CAP subscriber completes it.
                    // The poller owns a time-limited dispatch reservation. Crash before publishing is safe:
                    // the row becomes due again, and consumers dedupe by the stable delivery ID.
                    var next = now + cap.Value.FailedRetryIntervalSeconds;
                    if (DeliveryRepository.ReserveDispatch(sql, row.Id, now, next) != 1) continue;
                    using var scope = scopes.CreateScope();
                    await scope.ServiceProvider.GetRequiredService<ICapPublisher>()
                        .PublishAsync(DeliveryModule.Topic, row.Id.ToString(CultureInfo.InvariantCulture), cancellationToken: ct);
                }
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                logger.LogWarning("Durable notification poll failed ({Type})", e.GetType().Name);
            }
        }
    }

    /// <summary>通过版本和租约认领批次；在同一事务内补投有效收件人、累计回执并推进批次状态。</summary>
    /// <param name="batchId">需要处理的投递或传输批次标识。</param>
    /// <returns>表示这一批次处理已结束的任务；无法认领或无需处理时直接结束。</returns>
    public Task ProcessAsync(string batchId)
    {
        if (!long.TryParse(batchId, NumberStyles.None, CultureInfo.InvariantCulture, out var id)) return Task.CompletedTask;
        using var sql = store.CreateOrmClient();
        var row = DeliveryRepository.FindForProcessing(sql, id);
        if (row is null || row.Status is not ("queued" or "processing")) return Task.CompletedTask;
        var now = Now();
        var version = row.Version + 1;
        var leaseSeconds = store.Settings.RequireValue<int>("Delivery:ProcessingLeaseSeconds");
        var maxAttempts = store.Settings.RequireValue<int>("Delivery:MaxAttempts");
        if (row.Status == "processing" && row.NextAt > now && row.UpdatedAt + leaseSeconds > now) return Task.CompletedTask;
        int claimed = DeliveryRepository.Claim(sql, id, row.Version, node, now, leaseSeconds);
        if (claimed != 1) return Task.CompletedTask;
        try
        {
            var users = JsonSerializer.Deserialize<string[]>(row.Recipients) ?? [];
            var inserted = 0;
            using var c = store.Open(); using var tx = c.BeginTransaction();
            Lock(c, tx, "tenant:" + row.Tenant);
            foreach (var group in users.Chunk(100))
            {
                var active = ActiveUsers(c, tx, row.Tenant, group);
                if (active.Length > 0) inserted += Inbox.DeliverOnce(c, tx, row.Tenant, active, batchId, row.Title, row.Body, row.CreatedAt);
            }
            if (inserted > 0) Audit(c, tx, row.Tenant, row.CreatedBy, "delivery.inbox_processed", batchId);
            // 按批次累计的收件记录判断完成状态，包含较早尝试已送达的用户。
            var count = Inbox.DeliveredCount(c, tx, row.Tenant, batchId);
            var status = count == users.Length ? "complete" : "partial";
            if (DeliveryRepository.Complete(c, tx, id, version, status, count, users.Length - count, now) != 1)
                throw new System.Data.DBConcurrencyException("Delivery completion did not update the claimed batch.");
            tx.Commit();
        }
        catch (Exception e)
        {
            var status = row.Attempts + 1 >= maxAttempts ? "failed" : "queued";
            var retry = store.Settings.RequireValue<int>("Delivery:RetryDelaySeconds");
            DeliveryRepository.FailAttempt(sql, id, version, status, now, retry);
            logger.LogWarning("Durable notification {DeliveryId} processing failed ({Type})", batchId, e.GetType().Name);
        }
        return Task.CompletedTask;
    }
}
