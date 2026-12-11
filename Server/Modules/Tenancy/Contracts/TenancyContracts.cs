using System.Data.Common;

namespace ConsoleKit.Tenancy;

/// <summary>Reviewable inventory metadata, not the authorizer. Handler authorization remains mandatory.</summary>
public sealed record PermissionResourceMetadata(string Resource, string Security, params string[] Permissions);

/// <summary>描述会话可进入的租户及账号在其中的所有者身份。</summary>
public sealed record SessionTenant(string Id, string Name, int Owner);

/// <summary>描述可按角色授权的菜单节点或按钮选项。</summary>
public sealed record MenuChoiceDto(
    string Id,
    string Name,
    string Kind,
    string? ParentId,
    string Component,
    string[] Operations,
    bool Enabled,
    string? MenuRequirement,
    string? LabelKey = null,
    Dictionary<string, string>? Labels = null,
    string? MenuName = null,
    string? MenuLabelKey = null,
    Dictionary<string, string>? MenuLabels = null);

/// <summary>描述键值对显示选项。</summary>
public sealed record KeyLabelDto(string Key, string Label);

internal static class TenantOperationsRegistry
{
    internal static IReadOnlyDictionary<string, string[]> Rules { get; private set; } = new Dictionary<string, string[]>(StringComparer.Ordinal);
    internal static IReadOnlySet<string> MemberOperations { get; private set; } = new HashSet<string>(StringComparer.Ordinal);

    internal static void Set(IReadOnlyDictionary<string, string[]> rules, IReadOnlySet<string> memberOperations)
    {
        Rules = rules;
        MemberOperations = memberOperations;
    }
}

/// <summary>描述当前租户绑定套餐后生效的菜单节点、页面与接口权限上限。</summary>
public sealed record PackageAccess(
    HashSet<string> AllowedLocalNodeIds,
    HashSet<string> BoundLocalIds,
    HashSet<string> AllowedPageKeys,
    HashSet<string> AllowedModules,
    HashSet<string> AllowedOperations,
    Dictionary<string, HashSet<string>> AllowedActions,
    HashSet<string> EnforcedOperations,
    HashSet<string> EnforcedModules)
{
    public bool AllowsModuleOrOp(string module, string? operation)
    {
        if (operation is not null && EnforcedOperations.Contains(operation))
            return AllowedOperations.Contains(operation);
        if (EnforcedModules.Contains(module))
            return AllowedModules.Contains(module);
        return true;
    }

    public bool AllowsPage(string pageKey) => AllowedPageKeys.Contains(pageKey);

    public bool AllowsAction(string pageKey, string actionKey)
        => AllowedActions.TryGetValue(pageKey, out var actions) && actions.Contains(actionKey);

    public bool AllowsNode(string id, string kind, string? routeKey, string? permission)
    {
        if (BoundLocalIds.Contains(id)) return AllowedLocalNodeIds.Contains(id);
        return kind switch
        {
            "directory" => true,
            "menu" => routeKey is not null && AllowsPage(routeKey),
            "button" => routeKey is not null && AllowsPage(routeKey) && (permission is null || AllowsAction(routeKey, permission)),
            _ => false
        };
    }
}

/// <summary>汇总当前账号在一个租户内的所有者身份和有效角色权限。</summary>
public sealed record Access(string Tenant, string User, bool Owner, HashSet<string> Grants)
{
    public sealed record Role(string Id, string Scope, HashSet<string> Grants, HashSet<string> Operations);
    public Role[] Roles { get; init; } = [];
    public HashSet<string> NodeIds { get; init; } = new(StringComparer.Ordinal);
    public HashSet<string> OperationIds { get; init; } = new(StringComparer.Ordinal);
    public PackageAccess? Package { get; init; }
    public IEnumerable<string> LegacyOperationIds => Grants.Where(g => g.StartsWith("api/", StringComparison.Ordinal)).Select(g => g.Split('/')[1]).Distinct(StringComparer.Ordinal);
    public string? Operation { get; init; }
    public string[] Requirements { get; init; } = [];
    public Access ForOperation(string id) => this with { Operation = id, Requirements = TenantOperationsRegistry.Rules.GetValueOrDefault(id) ?? [] };

    public bool SummaryCan(string module, bool edit = false) => Can(module, edit) || OperationIds.Any(id => ForOperation(id).Can(module, edit));

    public static bool GrantsModule(IEnumerable<string> grants, string module, bool edit)
        => grants.Contains(module + ":write") || !edit && grants.Contains(module + ":read");

    public bool Allows(Role role, string module, bool edit)
        => GrantsModule(role.Grants, module, edit) ||
           Operation is not null && GrantsModule(Requirements, module, edit) &&
           (role.Operations.Contains(Operation) || role.Grants.Contains($"api/{Operation}/{module}:write") ||
             !edit && role.Grants.Contains($"api/{Operation}/{module}:read"));

    public bool Can(string module, bool edit = false) =>
        (Package is null || Package.AllowsModuleOrOp(module, Operation)) &&
        (Owner || module switch
        {
            "members" or "roles" or "audit" or "online" or "access-logs" or "failures" => false,
            "inbox" => !edit,
            "announcements" when !edit => true,
            _ => GrantsModule(Grants, module, edit) || Roles.Any(role => Allows(role, module, edit))
        });
}

internal interface ITenantAccessContract
{
    Access? Gate(DbConnection c, DbTransaction? tx, string tenant, string uid, HttpContext? request = null);
    IResult? PlatformGate(DbConnection c, DbTransaction? tx, HttpContext h, bool fresh = false);
    PackageAccess? ResolvePackageAccess(DbConnection c, DbTransaction? tx, string tenant);
    bool IsActiveOwner(DbConnection c, DbTransaction? tx, string user);
    bool IsActiveMember(DbConnection c, string tenant, string user);
    bool IsTenantOwner(DbConnection c, DbTransaction? tx, string tenant, string user);
    List<SessionTenant> ActiveTenants(DbConnection c, DbTransaction? tx, string uid, long now);
    string? TenantName(DbConnection c, string tenant);
    int ActiveMembers(DbConnection c, string tenant);
    int RoleCount(DbConnection c, string tenant);
    IReadOnlyList<object> RecipientOptions(DbConnection c, string tenant);
    string[] ActiveUsers(DbConnection c, DbTransaction tx, string tenant, string[] group);
    Dictionary<string, object> MemberOptions(DbConnection c, DbTransaction? tx, string tenant);
    void InitializeActive(DbConnection c, DbTransaction tx, string tenant);
    bool GrantPlatformAdmin(Store db, string email, bool revoke = false);
    string[] TenantIds(DbConnection c, DbTransaction? tx);
    ILookup<string, string> RoleAssignments(DbConnection c, DbTransaction? tx, string tenant);
    Dictionary<string, MenuChoiceDto> RoleChoices(DbConnection c, DbTransaction? tx, string tenant);
    KeyLabelDto[] Roles(DbConnection c, DbTransaction? tx, string tenant);
    string[] RoleIds(DbConnection c, DbTransaction? tx, string tenant, string nodeId);
    IResult? ReplaceNodeRoles(DbConnection c, DbTransaction tx, string tenant, string nodeId, string[] roleIds, string actor);
    void DeleteRoleMenuNode(DbConnection c, DbTransaction tx, string tenant, string nodeId);
    DataScope ResolveDataScope(DbConnection c, DbTransaction? tx, Access a, string resource, bool write = false);
}

// 向其他模块暴露租户鉴权、菜单授权目录与组织只读查询契约。
internal static class TenantAccessContract
{
    private static ITenantAccessContract? _current;
    private static ITenantAccessContract Current => _current ?? throw new InvalidOperationException("TenantAccessContract has not been registered.");

    internal static void Register(ITenantAccessContract contract) => _current = contract;

    public static Access? Gate(DbConnection c, DbTransaction? tx, string tenant, string uid, HttpContext? request = null)
        => Current.Gate(c, tx, tenant, uid, request);

    public static IResult? PlatformGate(DbConnection c, DbTransaction? tx, HttpContext h, bool fresh = false)
        => Current.PlatformGate(c, tx, h, fresh);

    public static PackageAccess? ResolvePackageAccess(DbConnection c, DbTransaction? tx, string tenant)
        => Current.ResolvePackageAccess(c, tx, tenant);

    public static bool IsActiveOwner(DbConnection c, DbTransaction? tx, string user)
        => Current.IsActiveOwner(c, tx, user);

    public static bool IsActiveMember(DbConnection c, string tenant, string user)
        => Current.IsActiveMember(c, tenant, user);

    public static bool IsTenantOwner(DbConnection c, DbTransaction? tx, string tenant, string user)
        => Current.IsTenantOwner(c, tx, tenant, user);

    public static List<SessionTenant> ActiveTenants(DbConnection c, DbTransaction? tx, string uid, long now)
        => Current.ActiveTenants(c, tx, uid, now);

    public static string? TenantName(DbConnection c, string tenant)
        => Current.TenantName(c, tenant);

    public static int ActiveMembers(DbConnection c, string tenant)
        => Current.ActiveMembers(c, tenant);

    public static int RoleCount(DbConnection c, string tenant)
        => Current.RoleCount(c, tenant);

    public static IReadOnlyList<object> RecipientOptions(DbConnection c, string tenant)
        => Current.RecipientOptions(c, tenant);

    public static string[] ActiveUsers(DbConnection c, DbTransaction tx, string tenant, string[] group)
        => Current.ActiveUsers(c, tx, tenant, group);

    public static Dictionary<string, object> MemberOptions(DbConnection c, DbTransaction? tx, string tenant)
        => Current.MemberOptions(c, tx, tenant);

    public static void InitializeActive(DbConnection c, DbTransaction tx, string tenant)
        => Current.InitializeActive(c, tx, tenant);

    public static bool GrantPlatformAdmin(Store db, string email, bool revoke = false)
        => Current.GrantPlatformAdmin(db, email, revoke);

    public static string[] TenantIds(DbConnection c, DbTransaction? tx)
        => Current.TenantIds(c, tx);

    public static ILookup<string, string> RoleAssignments(DbConnection c, DbTransaction? tx, string tenant)
        => Current.RoleAssignments(c, tx, tenant);

    public static Dictionary<string, MenuChoiceDto> RoleChoices(DbConnection c, DbTransaction? tx, string tenant)
        => Current.RoleChoices(c, tx, tenant);

    public static KeyLabelDto[] Roles(DbConnection c, DbTransaction? tx, string tenant)
        => Current.Roles(c, tx, tenant);

    public static string[] RoleIds(DbConnection c, DbTransaction? tx, string tenant, string nodeId)
        => Current.RoleIds(c, tx, tenant, nodeId);

    public static IResult? ReplaceNodeRoles(DbConnection c, DbTransaction tx, string tenant, string nodeId, string[] roleIds, string actor)
        => Current.ReplaceNodeRoles(c, tx, tenant, nodeId, roleIds, actor);

    public static void DeleteRoleMenuNode(DbConnection c, DbTransaction tx, string tenant, string nodeId)
        => Current.DeleteRoleMenuNode(c, tx, tenant, nodeId);

    public static DataScope ResolveDataScope(DbConnection c, DbTransaction? tx, Access a, string resource, bool write = false)
        => Current.ResolveDataScope(c, tx, a, resource, write);

    public static bool CanDelegateMenuPage(string scope, string policy)
        => scope == "tenant" && policy is not
            ("@owner" or "@admin" or "members" or "roles" or "audit" or "access-logs" or "failures" or "online");
}

/// <summary>描述成员关联岗位。</summary>
public sealed record MemberPosition(string Id, string Name, string Code, int Active);

/// <summary>保存某项资源操作的有效范围及用于逐行授权的租户和用户信息。</summary>
public sealed record DataScope(string Tenant, string User, bool Allowed, bool All, bool Own, HashSet<string> Departments, HashSet<string> Modes, string? ActorDepartment)
{
    public bool ForRow(string tenant, string? owner, string? department)
        => Allowed && string.Equals(Tenant, tenant, StringComparison.Ordinal) &&
           (All || Own && string.Equals(User, owner, StringComparison.Ordinal) || department is not null && Departments.Contains(department));
    public string Mode => All ? "all" : Modes.Count == 1 ? Modes.Single() : Modes.Count > 1 ? "union" : "none";
}

internal sealed class MemberPageQuery : PageQuery
{
    [Microsoft.AspNetCore.Mvc.FromQuery(Name = "status")] public string? Status { get; init; }
    [Microsoft.AspNetCore.Mvc.FromQuery(Name = "roles")] public string? Roles { get; init; }
    [Microsoft.AspNetCore.Mvc.FromQuery(Name = "sort")] public string? Sort { get; init; }
    internal string[] Statuses => (Status ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries);
    internal string[] RoleIds => (Roles ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries);
    internal object? Facets { get; set; }
}
