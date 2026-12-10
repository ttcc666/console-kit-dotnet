using ConsoleKit.Files;
using ConsoleKit.Infrastructure.Observability;
using System.Data.Common;

namespace ConsoleKit.Hosting;

// 后台按保留策略定期清理过期数据，让长期无新事件的记录也能到期清除。
/// <summary>配置保留期清理任务，利用宿主取消令牌停止后台循环。</summary>
/// <param name="store">提供数据库连接和应用存储配置的服务。</param>
/// <param name="failures">负责写入和清理失败事件的仓储。</param>
/// <param name="logger">宿主注入的组件日志记录器。</param>
internal sealed class RetentionWorker(Store store,FailureLogRepository failures,ILogger<RetentionWorker> logger):BackgroundService
{
    /// <summary>按五分钟周期清理到期数据，记录清理结果和失败；宿主取消后结束等待。</summary>
    /// <param name="stop">通知异步操作取消的令牌。</param>
    /// <returns>表示清理循环生命周期的任务，宿主停止时结束。</returns>
    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        using var timer=new PeriodicTimer(TimeSpan.FromMinutes(5));
        do{
            try{
                long now=Store.Now();
                var expiredFailures=failures.Prune(now);
                if(expiredFailures>0)logger.LogInformation("Deleted {ExpiredFailures} expired failure records",expiredFailures);
                int tokens;
                using(var c=store.Open())tokens=RemoveExpiredTokens(c,now);
                if(tokens>0)logger.LogInformation("Deleted {ExpiredTokens} expired identity tokens",tokens);
                var (cleared,deleted)=TransferCenter.Prune(store,now);
                if(cleared>0||deleted>0)logger.LogInformation("Cleared {PreviewsCleared} transfer previews and deleted {HistoryDeleted} history rows",cleared,deleted);
                var stale=ConsoleKit.Integrations.NotificationIntegrations.StaleSubmissions(store,now-3600);
                if(stale>0)logger.LogWarning("External notification submissions awaiting reconciliation ({EventCode}, {Count})","integration.reconciliation_required",stale);
            }catch(DbException e){
                logger.LogWarning("Retention cleanup failed ({ProviderError})",e.GetType().Name);
            }
        }while(await timer.WaitForNextTickAsync(stop));
    }
}
