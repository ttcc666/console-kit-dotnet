using System.Data.Common;
using ConsoleKit.Hosting;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Tenancy;

// 登记租户模块的路由与数据库迁移。
static class TenancyModule
{
    private sealed class TenantAccessContractService : ITenantAccessContract
    {
        public Access? Gate(DbConnection c, DbTransaction? tx, string tenant, string uid, HttpContext? request = null)
            => TenantAccessRepository.Gate(c, tx, tenant, uid, request);
        public IResult? PlatformGate(DbConnection c, DbTransaction? tx, HttpContext h, bool fresh = false)
            => TenantAdministration.PlatformGate(c, tx, h, fresh);
        public PackageAccess? ResolvePackageAccess(DbConnection c, DbTransaction? tx, string tenant)
            => TenantPackageRepository.ResolveAccess(c, tx, tenant);
        public bool IsActiveOwner(DbConnection c, DbTransaction? tx, string user)
            => TenantDirectory.IsActiveOwner(c, tx, user);
        public bool IsActiveMember(DbConnection c, string tenant, string user)
            => TenantAccessRepository.ActiveMemberships(Orm(c), tenant).Any(m => m.User == user);
        public bool IsTenantOwner(DbConnection c, DbTransaction? tx, string tenant, string user)
            => TenantAccessRepository.ActiveMemberships(Orm(c, tx), tenant).Any(m => m.User == user && m.Owner == 1);
        public List<SessionTenant> ActiveTenants(DbConnection c, DbTransaction? tx, string uid, long now)
            => TenantDirectory.ActiveTenants(c, tx, uid, now);
        public string? TenantName(DbConnection c, string tenant) => TenantDirectory.Name(c, tenant);
        public int ActiveMembers(DbConnection c, string tenant) => TenantDirectory.ActiveMembers(c, tenant);
        public int RoleCount(DbConnection c, string tenant) => TenantDirectory.RoleCount(c, tenant);
        public IReadOnlyList<object> RecipientOptions(DbConnection c, string tenant) => TenantDirectory.RecipientOptions(c, tenant);
        public string[] ActiveUsers(DbConnection c, DbTransaction tx, string tenant, string[] group) => TenantDirectory.ActiveUsers(c, tx, tenant, group);
        public Dictionary<string, object> MemberOptions(DbConnection c, DbTransaction? tx, string tenant) => TenantDirectory.MemberOptions(c, tx, tenant);
        public void InitializeActive(DbConnection c, DbTransaction tx, string tenant) => TenantLifecycle.InitializeActive(c, tx, tenant);
        public bool GrantPlatformAdmin(Store db, string email, bool revoke = false) => TenantAdministration.Grant(db, email, revoke);
        public string[] TenantIds(DbConnection c, DbTransaction? tx) => Orm(c, tx).Queryable<TnTenant>().Select(t => t.Id).ToList().ToArray();
        public ILookup<string, string> RoleAssignments(DbConnection c, DbTransaction? tx, string tenant) => TenantNodeGrants.RoleAssignments(c, tx, tenant);
        public Dictionary<string, MenuChoiceDto> RoleChoices(DbConnection c, DbTransaction? tx, string tenant) => TenantNodeGrants.Choices(c, tx, tenant);
        public KeyLabelDto[] Roles(DbConnection c, DbTransaction? tx, string tenant) => TenantNodeGrants.Roles(c, tx, tenant);
        public string[] RoleIds(DbConnection c, DbTransaction? tx, string tenant, string nodeId) => TenantNodeGrants.RoleIds(c, tx, tenant, nodeId);
        public IResult? ReplaceNodeRoles(DbConnection c, DbTransaction tx, string tenant, string nodeId, string[] roleIds, string actor)
            => TenantNodeGrants.ReplaceNodeRoles(c, tx, tenant, nodeId, roleIds, actor);
        public void DeleteRoleMenuNode(DbConnection c, DbTransaction tx, string tenant, string nodeId)
            => TenantNodeGrants.DeleteRoleMenuNode(c, tx, tenant, nodeId);
        public DataScope ResolveDataScope(DbConnection c, DbTransaction? tx, Access a, string resource, bool write = false)
            => DataPermission.Resolve(c, tx, a, resource, write);
    }

    private static readonly TenantRecordEndpoints.ListRecords List = (c, tx, a, kind, page, options) =>
        MembershipRepository.List(c, tx, a.Tenant, kind, page, options, page.Q);
    internal static readonly TenantRecordEndpoints.Collection[] Collections = [
        new("members",List,new(MembershipResources.Save,MembershipRepository.Snapshot,Create:false,RequireName:false)),
        new("roles",List,new(MembershipResources.Save,MembershipRepository.Snapshot)),
        new("departments",List,new(MembershipResources.Save,MembershipRepository.Snapshot))
    ];

    internal static readonly ConsoleModuleDescriptor Descriptor = new(
        "Tenancy",
        Configure: (b, _, _) => Configure(b),
        Migrations: Migrations,
        Map: (app, s, _) => Map(app, s),
        Collections: Collections);

    internal static void Configure(WebApplicationBuilder builder)
    {
        var service = new TenantAccessContractService();
        TenantAccessContract.Register(service);
        builder.Services.AddSingleton<ITenantAccessContract>(service);
    }

    /// <summary>注册租户管理、成员权限、邀请和生命周期端点。</summary>
    /// <param name="app">接收端点或中间件配置的应用实例。</param>
    /// <param name="store">提供数据库连接和应用存储配置的服务。</param>
    public static void Map(WebApplication app, Store store)
    {
        TenantAdministration.Map(app, store);
        InvitationAcceptanceEndpoints.Map(app, store);
        InvitationManagement.Map(app, store);
        PermissionInspector.Map(app, store);
        OrganizationEndpoints.Map(app, store);
        MemberOptionsEndpoints.Map(app, store);
        TenantRecordEndpoints.MapContext(app, store);
        foreach (var collection in Collections) TenantRecordEndpoints.MapCollection(app, store, "Tenancy", collection);
        TenancyEnhancementEndpoints.Map(app, store);
        TenantPackageEndpoints.Map(app, store);
        PermissionCatalog.Map(app, store);
    }
    /// <summary>提供租户模块生命周期表的迁移定义。</summary>
    /// <returns>租户生命周期表的迁移定义。</returns>
    internal static IReadOnlyList<MigrationSpec> Migrations()
    {
        var schema = MigrationRegistry.NewTable<TenantLifecycleRecord>(3, "tenant-lifecycle");
        return [
            schema with {Apply=s=>{schema.Apply(s);TenantLifecycle.CreateIndexes(s);}},
            TenantNodeGrants.Migration(),
            MigrationRegistry.NewTable<RoleGroupRow>(59,"role-groups"),
            MigrationRegistry.NewTable<RoleGroupLinkRow>(60,"role-group-links"),
            MigrationRegistry.NewTable<MemberDepartmentRow>(61,"member-departments"),
            MigrationRegistry.NewTable<MemberMetaRow>(62,"member-meta"),
            MigrationRegistry.NewTable<SavedQueryRow>(63,"saved-queries"),
            MigrationRegistry.NewTable<TenantPackageRow>(64,"tenant-packages"),
            MigrationRegistry.NewTable<TenantPackageBindingRow>(65,"tenant-package-bindings")
        ];
    }

}
