using ConsoleKit.Configuration;
using ConsoleKit.Files;
using ConsoleKit.Identity;
using ConsoleKit.Operations;
using ConsoleKit.Realtime;
using ConsoleKit.Tenancy;
using ConsoleKit.Integrations;
using ConsoleKit.Infrastructure.Observability;

namespace ConsoleKit.Hosting;

// 集中登记各模块的服务、迁移和 HTTP 路由，启动入口按此顺序装配。
internal static class ModuleComposition
{
    internal static readonly ConsoleModuleDescriptor[] Modules=[
        new(
            "Foundation",
            Configure:(b,s,_)=>FoundationModule.Configure(b,s),
            Migrations:()=>[FoundationModule.Migration()],
            Map:(app,_,_)=>FoundationModule.Map(app)),
        IdentityModule.Descriptor,
        TenancyModule.Descriptor,
        ConfigurationModule.Descriptor,
        OperationsModule.Descriptor,
        ObservabilityModule.Descriptor,
        RealtimeModule.Descriptor,
        FilesModule.Descriptor,
        IntegrationsModule.Descriptor
    ];

    /// <summary>按宿主依赖注册各模块服务，并传入共享数据库与身份选项。</summary>
    /// <param name="builder">注册宿主服务并提供配置的应用构建器。</param>
    /// <param name="store">提供数据库连接和应用存储配置的服务。</param>
    /// <param name="oidc">外部身份提供方的配置或启用标志。</param>
    internal static void Configure(WebApplicationBuilder builder,Store store,OidcOptions oidc)
    {
        ConsoleResourceCatalog.RegisterCollections(Modules.SelectMany(module => module.Collections ?? []));
        foreach(var module in Modules)module.Configure?.Invoke(builder,store,oidc);
        builder.Services.AddHostedService<RetentionWorker>();
        FeatureRateLimit.Configure(builder);
    }

    /// <summary>汇集各模块的扩展迁移，供启动校验及维护命令统一使用。</summary>
    /// <returns>供迁移计划及应用流程使用的模块迁移集合。</returns>
    internal static IReadOnlyList<MigrationSpec> Migrations()
        =>Modules.SelectMany(module=>module.Migrations?.Invoke()??[]).ToArray();

    /// <summary>将各模块 HTTP 端点映射到已构建的应用。</summary>
    /// <param name="app">接收端点或中间件配置的应用实例。</param>
    /// <param name="store">提供数据库连接和应用存储配置的服务。</param>
    /// <param name="oidc">外部身份提供方的配置或启用标志。</param>
    internal static void Map(WebApplication app,Store store,OidcOptions oidc)
    {
        foreach(var module in Modules)module.Map?.Invoke(app,store,oidc);
    }
}
