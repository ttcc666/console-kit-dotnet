using ConsoleKit.Identity;
using static ConsoleKit.Infrastructure.Foundation.ApiSpec;

namespace ConsoleKit.Tenancy;

internal static class TenancySpecs
{
    internal sealed record RoleGroupList(RoleGroupItem[] Items);
    internal sealed record SavedQueryList(SavedQueryItem[] Items);
    internal sealed record MemberOptionList(MemberSummaryItem[] Items);
    internal sealed record TenantPackageOptionList(TenantPackageOption[] Items);

    /// <summary>描述平台租户摘要。</summary>
    internal sealed record TenantItem(string Id, string Name, int Active, string State, string? Plan, int? Max_members, long? Expires_at, int Member_count, int Owner_count, int Occupied_seats);

    /// <summary>描述平台用户与成员关系。</summary>
    internal sealed record PlatformUser(string Id, string Email, int TenantCount, bool IsPlatformAdmin);

    /// <summary>描述租户生命周期详情。</summary>
    internal sealed record TenantLifecycleResult(string? Id, string Tenant, string Name, string Plan, long? MaxMembers, long MemberCount, long? ExpiresAt, string State, long? ArchivedAt, long? InviteExpiresAt);

    /// <summary>描述开户认领结果。</summary>
    internal sealed record TenantClaim(string Tenant, string State, bool MfaRequired);

    /// <summary>描述开户认领链接和失效时间。</summary>
    internal sealed record TenantLink(string Id, string LifecycleId, string Path, long InviteExpiresAt, string State);

    /// <summary>描述邀请链接。</summary>
    internal sealed record InviteLink(string Path);

    /// <summary>描述邀请签发参数。</summary>
    internal sealed record InviteInput(string Email);

    /// <summary>描述邀请消费状态。</summary>
    internal sealed record InviteItem(string Id, string Email, long Created, long Expires, string Status, long? Closed);

    /// <summary>描述所有者候选人。</summary>
    internal sealed record OwnerCandidate(string Id, string Email, bool Enrolled, bool Owner);

    /// <summary>描述所有权详情及候选分页。</summary>
    internal sealed record Ownership(string Current, OwnerCandidate[] Items, int Page, int PageSize, int Total, int TotalPages, bool HasNext);

    /// <summary>描述组织树和扁平部门列表。</summary>
    internal sealed record OrganizationTree(OrganizationDirectory.Branch[] Items, OrganizationDirectory.Department[] FlatItems);

    /// <summary>描述岗位详情。</summary>
    internal sealed record PositionItem(string Id, string Name, string Code, string Description, int Active);

    /// <summary>描述岗位编辑参数。</summary>
    internal sealed record PositionInput(string Name, string Code, string? Description = null, bool? Active = null);

    /// <summary>描述成员目录项。</summary>
    internal sealed record DirectoryItem(string Id, string Name, string Email, string Department, string? DepartmentName);

    /// <summary>描述可见成员目录分页。</summary>
    internal sealed record DirectoryPage(DirectoryItem[] Items, int Page, int PageSize, int Total, int TotalPages, bool HasNext, string Scope);

    /// <summary>描述成员编辑选项。</summary>
    internal sealed record MemberOptions(IdName[] Departments, IdName[] Roles, MemberPosition[] Positions);

    /// <summary>描述权限预览中的成员。</summary>
    internal sealed record PermissionUser(string Id, string Email, bool Active, bool Owner);

    /// <summary>描述角色的权限和数据范围。</summary>
    internal sealed record PermissionRole(string Id, string Name, string DataScope, string[] Grants);

    /// <summary>描述模块权限及其来源。</summary>
    internal sealed record PermissionModule(string Key, string Label, bool Read, bool Write, string[] ReadSources, string[] WriteSources, bool MenuVisible);

    /// <summary>描述解析后的行级权限。</summary>
    internal sealed record PermissionScope(bool Allowed, string Mode, bool IncludesSelf, string[] Departments);

    /// <summary>描述资源读取范围。</summary>
    internal sealed record ReadScope(PermissionScope Read);

    /// <summary>描述资源读写范围。</summary>
    internal sealed record ReadWriteScope(PermissionScope Read, PermissionScope Write, PermissionScope Upload, PermissionScope Delete, PermissionScope Download);

    /// <summary>描述目录及文件的数据范围。</summary>
    internal sealed record DataScopes(ReadScope Directory, ReadWriteScope Files);

    /// <summary>描述成员有效权限汇总。</summary>
    internal sealed record PermissionInspection(string Tenant, PermissionUser User, PermissionRole[] Roles, PermissionModule[] Modules, DataScopes DataScopes, string[] NodeIds, string[] OperationIds);

    /// <summary>描述权限目录及端点分类。</summary>
    internal sealed record PermissionInventory(PermissionCatalog.Resource[] Permissions, PermissionCatalog.EndpointItem[] Endpoints, int UnclassifiedCount, string Warning);

    internal static readonly Operation ListTenants = new("listTenants", "Tenancy", Json<PageResponse<TenantItem>>(200), null, LegalErrors);
    internal static readonly Operation ListAllTenants = new("listAllTenants", "Tenancy", Json<IdNameList>(200), null, LegalErrors);
    internal static readonly Operation ListPlatformUsers = new("listPlatformUsers", "Tenancy", Json<PageResponse<PlatformUser>>(200), null, LegalErrors);
    internal static readonly Operation CreateTenant = new("createTenant", "Tenancy", Json<IdResult>(201), null, LegalErrors);
    internal static readonly Operation UpdateTenant = new("updateTenant", "Tenancy", Empty(204), null, LegalErrors);
    internal static readonly Operation OnboardTenant = new("onboardTenant", "Tenancy", Json<TenantLink>(201), null, LegalErrors);
    internal static readonly Operation GetTenantLifecycle = new("getTenantLifecycle", "Tenancy", Json<TenantLifecycleResult>(200), null, LegalErrors);
    internal static readonly Operation SetTenantPlan = new("setTenantPlan", "Tenancy", Json<TenantLifecycleResult>(200), null, LegalErrors);
    internal static readonly Operation ReissueOnboarding = new("reissueOnboarding", "Tenancy", Json<TenantLink>(200), null, LegalErrors);
    internal static readonly Operation ArchiveTenant = new("archiveTenant", "Tenancy", Empty(204), null, LegalErrors);
    internal static readonly Operation RestoreTenant = new("restoreTenant", "Tenancy", Empty(204), null, LegalErrors);
    internal static readonly Operation ExportTenant = new("exportTenant", "Tenancy", File("application/json"), null, LegalErrors);
    internal static readonly Operation ClaimOnboarding = new("claimOnboarding", "Tenancy", Json<TenantClaim>(200), null, [.. LegalErrors, 429]);
    internal static readonly Operation CompleteOnboarding = new("completeOnboarding", "Tenancy", Json<Joined>(200), null, LegalErrors);
    internal static readonly Operation AcceptInvitation = new("acceptInvitation", "Tenancy", Json<Joined>(200), null, [.. LegalErrors, 429]);
    internal static readonly Operation CreateInvitation = new("createInvitation", "Tenancy", Json<InviteLink>(200), typeof(InviteInput), LegalErrors);
    internal static readonly Operation ListInvitations = new("listInvitations", "Tenancy", Json<PageResponse<InviteItem>>(200), null, LegalErrors);
    internal static readonly Operation RevokeInvitation = new("revokeInvitation", "Tenancy", Empty(204), null, LegalErrors);
    internal static readonly Operation GetTenantOwners = new("getTenantOwners", "Tenancy", Json<Ownership>(200), null, LegalErrors);
    internal static readonly Operation TransferOwnership = new("transferOwnership", "Tenancy", Empty(204), null, LegalErrors);
    internal static readonly Operation GetOrgTree = new("getOrgTree", "Tenancy", Json<OrganizationTree>(200), null, LegalErrors);
    internal static readonly Operation ListPositions = new("listPositions", "Tenancy", Json<PageResponse<PositionItem>>(200), null, LegalErrors);
    internal static readonly Operation SavePosition = new("savePosition", "Tenancy", Json<IdResult>(200), typeof(PositionInput), LegalErrors);
    internal static readonly Operation DeletePosition = new("deletePosition", "Tenancy", Empty(204), null, LegalErrors);
    internal static readonly Operation ListDirectoryMembers = new("listDirectoryMembers", "Tenancy", Json<DirectoryPage>(200), null, LegalErrors);
    internal static readonly Operation GetMemberEditOptions = new("getMemberEditOptions", "Tenancy", Json<MemberOptions>(200), null, LegalErrors);
    internal static readonly Operation InspectPermissions = new("inspectPermissions", "Tenancy", Json<PermissionInspection>(200), null, LegalErrors);
    internal static readonly Operation GetPermissionCatalog = new("getPermissionCatalog", "Tenancy", Json<PermissionInventory>(200), null, LegalErrors);
    internal static readonly Operation ListRoleGroups = new("listRoleGroups", "Tenancy", Json<RoleGroupList>(200), null, LegalErrors);
    internal static readonly Operation CreateRoleGroup = new("createRoleGroup", "Tenancy", Json<IdResult>(201), null, LegalErrors);
    internal static readonly Operation UpdateRoleGroup = new("updateRoleGroup", "Tenancy", Empty(204), null, LegalErrors);
    internal static readonly Operation DeleteRoleGroup = new("deleteRoleGroup", "Tenancy", Empty(204), null, LegalErrors);
    internal static readonly Operation AssignRoleGroup = new("assignRoleGroup", "Tenancy", Empty(204), null, LegalErrors);
    internal static readonly Operation ListRoleMembers = new("listRoleMembers", "Tenancy", Json<PageResponse<RoleMemberItem>>(200), null, LegalErrors);
    internal static readonly Operation BatchAddRoleMembers = new("batchAddRoleMembers", "Tenancy", Json<CountResult>(200), null, LegalErrors);
    internal static readonly Operation BatchRemoveRoleMembers = new("batchRemoveRoleMembers", "Tenancy", Json<CountResult>(200), null, LegalErrors);
    internal static readonly Operation ListEnhancedMembers = new("listEnhancedMembers", "Tenancy", Json<PageResponse<EnhancedMemberItem>>(200), null, LegalErrors);
    internal static readonly Operation SetMemberDepartments = new("setMemberDepartments", "Tenancy", Empty(204), null, LegalErrors);
    internal static readonly Operation SetMemberManager = new("setMemberManager", "Tenancy", Empty(204), null, LegalErrors);
    internal static readonly Operation TransferMembersDepartment = new("transferMembersDepartment", "Tenancy", Json<CountResult>(200), null, LegalErrors);
    internal static readonly Operation RecycleMember = new("recycleMember", "Tenancy", Empty(204), null, LegalErrors);
    internal static readonly Operation RestoreMember = new("restoreMember", "Tenancy", Empty(204), null, LegalErrors);
    internal static readonly Operation PurgeMember = new("purgeMember", "Tenancy", Empty(204), null, LegalErrors);
    internal static readonly Operation AdminResetMemberPassword = new("adminResetMemberPassword", "Tenancy", Empty(204), null, [.. LegalErrors, 428]);
    internal static readonly Operation ListSavedQueries = new("listSavedQueries", "Tenancy", Json<SavedQueryList>(200), null, LegalErrors);
    internal static readonly Operation CreateSavedQuery = new("createSavedQuery", "Tenancy", Json<IdResult>(201), null, LegalErrors);
    internal static readonly Operation DeleteSavedQuery = new("deleteSavedQuery", "Tenancy", Empty(204), null, LegalErrors);
    internal static readonly Operation ImpersonateMember = new("impersonateMember", "Tenancy", Json<ImpersonateResult>(200), null, [.. LegalErrors, 428]);
    internal static readonly Operation ExitImpersonation = new("exitImpersonation", "Identity", Json<ImpersonateResult>(200), null, LegalErrors);
    internal static readonly Operation ListAllRoles = new("listAllRoles", "Tenancy", Json<IdNameList>(200), null, LegalErrors);
    internal static readonly Operation ListAllMembers = new("listAllMembers", "Tenancy", Json<MemberOptionList>(200), null, LegalErrors);
    internal static readonly Operation ListTenantPackages = new("listTenantPackages", "Tenancy", Json<PageResponse<TenantPackageItem>>(200), null, LegalErrors);
    internal static readonly Operation ListAllTenantPackages = new("listAllTenantPackages", "Tenancy", Json<TenantPackageOptionList>(200), null, LegalErrors);
    internal static readonly Operation CreateTenantPackage = new("createTenantPackage", "Tenancy", Json<IdResult>(201), null, LegalErrors);
    internal static readonly Operation UpdateTenantPackage = new("updateTenantPackage", "Tenancy", Empty(204), null, LegalErrors);
    internal static readonly Operation DeleteTenantPackage = new("deleteTenantPackage", "Tenancy", Empty(204), null, LegalErrors);
    internal static readonly Operation BatchAddPackageTenants = new("batchAddPackageTenants", "Tenancy", Json<CountResult>(200), null, LegalErrors);
    internal static readonly Operation BatchRemovePackageTenants = new("batchRemovePackageTenants", "Tenancy", Json<CountResult>(200), null, LegalErrors);
    internal static readonly Operation ImpersonateTenantAdmin = new("impersonateTenantAdmin", "Tenancy", Json<ImpersonateResult>(200), null, [.. LegalErrors, 428]);
}
