
using System.Data.Common;
using System.Text.Json;
using ConsoleKit.Hosting;
using ConsoleKit.Tenancy;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Configuration;

// 注册配置模块的菜单、历史版本和内容端点，并提供模块迁移。
static class ConfigurationModule
{
    private sealed class MenuContractService : IMenuContract
    {
        public void InitializeTenant(DbConnection c, DbTransaction tx, string tenant)
            => MenuTemplates.Initialize(c, tx, tenant);

        public MenuNodeContract[] StoredNodes(DbConnection c, DbTransaction? tx, string scope)
            => MenuRepository.Stored(c, tx, scope);

        public MenuNodeContract[] PublishedAndDraftTemplateNodes(DbConnection c, DbTransaction? tx)
        {
            var nodes = MenuRepository.Stored(c, tx, SharedScopes.Draft).ToDictionary(n => n.Id, StringComparer.Ordinal);
            foreach (var pub in Orm(c, tx).Queryable<MenuTemplateBinding>().Where(b => b.scope == SharedScopes.Published).ToList())
            {
                if (!nodes.ContainsKey(pub.template_id) && pub.snapshot is not null &&
                    JsonSerializer.Deserialize<MenuNodeContract>(pub.snapshot) is { } node)
                    nodes[pub.template_id] = node;
            }
            return [.. nodes.Values];
        }

        public TenantMenuBindingContract[] TenantBindings(DbConnection c, DbTransaction? tx, string tenant)
            => Orm(c, tx).Queryable<MenuTemplateBinding>().Where(b => b.scope == tenant)
                .ToList().Select(b => new TenantMenuBindingContract(b.template_id, b.local_id)).ToArray();

        public IReadOnlyDictionary<string, string> RouteLabels(DbConnection c, string tenant)
            => MenuEndpoints.RouteLabels(c, tenant);

        public HashSet<string> VisibleRouteKeys(DbConnection c, DbTransaction? tx, Access access)
            => MenuEndpoints.VisibleRouteKeys(c, tx, access);

        public void BumpNodeVersions(DbConnection c, DbTransaction tx, string tenant, IReadOnlySet<string> nodeIds)
        {
            foreach (var node in MenuRepository.Stored(c, tx, tenant).Where(n => nodeIds.Contains(n.Id)))
                MenuRepository.SaveSettings(c, tx, new()
                {
                    t = tenant,
                    id = node.Id,
                    component_key = node.ComponentKey,
                    enabled = node.Enabled ? 1 : 0,
                    version = node.Version + 1
                });
        }
    }

    private static readonly TenantRecordEndpoints.ListRecords List=(c,tx,a,kind,page,options)=>
        ConfigurationRepository.List(c,tx,a.Tenant,kind,page,page.Q);
    internal static readonly TenantRecordEndpoints.Collection[] Collections=[
        new("dictionary",List,new(ConfigurationResources.Save,ConfigurationRepository.Snapshot)),
        new("config",List,new(ConfigurationResources.Save,ConfigurationRepository.Snapshot,History:ConfigHistory.PrepareSave))
    ];

    internal static readonly ConsoleModuleDescriptor Descriptor=new(
        "Configuration",
        Configure:(b,_,_)=>Configure(b),
        Migrations:Migrations,
        Map:(app,s,_)=>Map(app,s),
        Collections:Collections);

    internal static void Configure(WebApplicationBuilder builder)
    {
        builder.Services.AddSingleton<IProfileLocaleRepository, ProfileLocaleRepository>();
        builder.Services.AddSingleton<ProfileLocaleService>();
        var service = new MenuContractService();
        MenuContract.Register(service);
        builder.Services.AddSingleton<IMenuContract>(service);
        var exchange = new ConfigurationExchangeService();
        ConfigurationExchange.Register(exchange);
        LocaleLookup.Register(exchange.ResolveLocale);
        builder.Services.AddSingleton<IConfigurationExchangeService>(exchange);
    }

    /// <summary>注册字典与配置的集合操作、配置历史、内容管理和菜单端点。</summary>
    /// <param name="app">承载服务及 HTTP 路由注册的应用实例。</param>
    /// <param name="store">提供应用数据库连接、事务相关配置和持久化服务。</param>
    public static void Map(WebApplication app,Store store)
    {
        ProfileLocaleEndpoints.Map(app);
        foreach(var collection in Collections)TenantRecordEndpoints.MapCollection(app,store,"Configuration",collection);
        ConfigHistory.Map(app,store);
        DictionaryEndpoints.Map(app,store);
        RegionEndpoints.Map(app,store);
        ApiEndpointManagement.Map(app,store);
        MenuEndpoints.Map(app,store);
        MenuTemplateEndpoints.Map(app,store);
        ContentStudio.Map(app,store);
    }
    /// <summary>提供本模块拥有的版本化数据库迁移，供启动及维护工具统一登记。</summary>
    /// <returns>按模块声明的迁移定义。</returns>
    internal static IReadOnlyList<MigrationSpec> Migrations()=>[..ContentStudio.Migrations(),MenuDefaults.Migration(),
        MenuTemplates.Migration(),
        MenuDefaults.SettingsMigration(),
        MigrationRegistry.NewTable<DictionaryTypeRow>(56,"dictionary-types"),
        MigrationRegistry.NewTable<DictionaryItemRow>(57,"dictionary-items"),
        MigrationRegistry.NewTable<RegionRow>(58,"regions"),
        MigrationRegistry.NewTable<ApiEndpointRow>(66,"api-endpoints"),
        MigrationRegistry.NewTable<MenuNodeApiRow>(67,"menu-node-apis"),
        MenuDefaults.PlatformSecurityMenuMigration()];

}
