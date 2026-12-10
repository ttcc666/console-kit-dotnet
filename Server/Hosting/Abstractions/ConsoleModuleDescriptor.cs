using ConsoleKit.Identity;

namespace ConsoleKit.Hosting;

/// <summary>描述单个业务或基础模块的生命周期钩子与可管理资源集合。</summary>
internal sealed record ConsoleModuleDescriptor(
    string Name,
    Action<WebApplicationBuilder, Store, OidcOptions>? Configure = null,
    Func<IReadOnlyList<MigrationSpec>>? Migrations = null,
    Action<WebApplication, Store, OidcOptions>? Map = null,
    IReadOnlyList<TenantRecordEndpoints.Collection>? Collections = null);
