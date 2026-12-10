using ConsoleKit.Hosting;
using ConsoleKit.Integrations.Delivery;
using IGeekFan.AspNetCore.Knife4jUI;
using Microsoft.Extensions.Http;
using Swashbuckle.AspNetCore.SwaggerUI;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Integrations;

// 装配外部集成服务、HTTP 端点和相关数据库迁移。
static class IntegrationsModule
{
    internal static readonly ConsoleModuleDescriptor Descriptor = new(
        "Integrations",
        Configure: (b, s, _) => Configure(b, s),
        Migrations: Migrations,
        Map: (app, s, _) => Map(app, s));

    /// <summary>注册外部服务客户端及微信身份、支付与通知所需的依赖。</summary>
    /// <param name="b">用于登记依赖和服务配置的宿主构建器。</param>
    /// <param name="store">提供应用数据库连接、事务相关配置和持久化服务。</param>
    public static void Configure(WebApplicationBuilder b, Store store)
    {
        // ASP.NET Core request-start logs may include OAuth callback codes in query strings.
        if (WeChatIdentity.Read(b.Configuration, "OAuth") is not null)
            b.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);
        // Provider errors and URLs may contain credentials or one-time codes. Do not use
        // HttpClientFactory request/response logging for these separately scoped clients.
        foreach (var name in new[] { "integrations-wechat", "integrations-wechat-pay", "integrations-tencent-sms" })
            b.Services.AddHttpClient(name, c => c.Timeout = TimeSpan.FromSeconds(Math.Clamp(b.Configuration.RequireValue<int>("Integrations:HttpTimeoutSeconds"), 1, 120)))
                .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false })
                .RemoveAllLoggers();
        b.Services.AddSingleton<WeChatPayAdapter>();
        DeliveryModule.Configure(b, store);
    }


    /// <summary>注册外部集成端点及已启用的投递批次端点。</summary>
    /// <param name="app">承载服务及 HTTP 路由注册的应用实例。</param>
    /// <param name="store">提供应用数据库连接、事务相关配置和持久化服务。</param>
    internal static void Map(WebApplication app, Store store)
    {
        IntegrationEndpoints.Map(app, store);
        DeliveryModule.Map(app, store);
        MessageCategoryEndpoints.Map(app, store);
    }

    /// <summary>描述集成模块数据结构的版本化迁移。</summary>
    /// <returns>供迁移注册表使用的结构定义及版本信息。</returns>
    internal static IReadOnlyList<MigrationSpec> Migrations()
    {
        var schema = MigrationRegistry.NewTable<DeliveryBatch>(31, "delivery-batches");
        return [
            schema with {Apply=s=>{schema.Apply(s);DeliveryModule.CreateIndexes(s);}},
            MigrationRegistry.NewTable<DeliveryRequest>(33,"delivery-request-target"),
            MigrationRegistry.NewTable<MessageCategoryRow>(53,"message-categories"),
            MigrationRegistry.NewTable<DeliveryBatchCategoryRow>(54,"delivery-batch-categories")
        ];
    }
}
