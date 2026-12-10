using SqlSugar;
using System.Data.Common;
using System.Text.Json;
using ConsoleKit.Infrastructure.Foundation;
using DotNetCore.CAP;
using FluentValidation;
using Microsoft.Extensions.Options;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Integrations.Delivery;

// 注册通知投递所需的服务，并维护批次查询使用的索引。
internal static partial class DeliveryModule
{
    internal const string Topic = "consolekit.notifications.dispatch.v1";
    /// <summary>注册投递后台服务与消息总线依赖。</summary>
    /// <param name="b">用于登记依赖和服务配置的宿主构建器。</param>
    /// <param name="store">提供应用数据库连接、事务相关配置和持久化服务。</param>
    public static void Configure(WebApplicationBuilder b, Store store)
    {
        var cap = b.Configuration.GetRequiredSection("Cap");
        var settings = cap.Get<CapSettings>() ?? new();
        b.Services.AddOptions<CapSettings>().Bind(cap).Validate(x => x.Valid() && (!x.Enabled || store.IsPostgres),
            "CAP requires PostgreSQL and valid RabbitMQ settings in appsettings.").ValidateOnStart();
        if (settings.Enabled && b.Configuration.RequireValue<bool>("Delivery:Enabled"))
        {
            if (!settings.Valid() || !store.IsPostgres) throw new InvalidOperationException("CAP requires PostgreSQL and valid RabbitMQ settings in appsettings.");
            b.Services.AddCap(x =>
            {
                x.UsePostgreSql(b.Configuration.GetConnectionString("Postgres")!);
                x.UseRabbitMQ(r =>
                {
                    r.HostName = settings.RabbitHost; r.Port = settings.RabbitPort; r.UserName = settings.RabbitUser;
                    r.Password = settings.RabbitPassword; r.VirtualHost = settings.RabbitVirtualHost;
                    if (settings.RabbitUseTls) r.ConnectionFactoryOptions = factory =>
                    {
                        factory.Ssl.Enabled = true; factory.Ssl.ServerName = settings.RabbitHost;
                    };
                });
                x.FailedRetryCount = settings.FailedRetryCount; x.FailedRetryInterval = settings.FailedRetryIntervalSeconds;
            });
            b.Services.AddScoped<CapDeliverySubscriber>();
        }
        b.Services.AddSingleton<DeliveryWorker>();
        b.Services.AddValidatorsFromAssemblyContaining<DeliveryInputValidator>(includeInternalTypes: true);
        b.Services.AddOptions<DeliverySettings>().Bind(b.Configuration.GetRequiredSection("Delivery"))
            .ValidateDataAnnotations().ValidateOnStart();
        if (b.Configuration.RequireValue<bool>("Delivery:Enabled"))
            b.Services.AddHostedService(sp => sp.GetRequiredService<DeliveryWorker>());
    }

    /// <summary>为通知投递表安装队列处理所需的索引。</summary>
    /// <param name="store">提供应用数据库连接、事务相关配置和持久化服务。</param>
    public static void CreateIndexes(Store store)
    {
        using var c = store.Open();
        MigrationIndexes.ApplyDeliveryIndexes(c);
    }


}
/// <summary>将总线订阅回调绑定到批次处理服务。</summary>
/// <param name="service">订阅消息到达时实际执行该批次的处理器。</param>
internal sealed class CapDeliverySubscriber(DeliveryWorker service) : ICapSubscribe
{
    /// <summary>将消息中的批次 ID 交给后台投递服务认领和处理。</summary>
    /// <param name="batchId">需要处理的投递或传输批次标识。</param>
    /// <returns>所订阅批次的处理任务，供消息消费者跟踪完成状态。</returns>
    [CapSubscribe(DeliveryModule.Topic, Group = "consolekit.delivery.v1")]
    public Task Dispatch(string batchId) => service.ProcessAsync(batchId);
}
