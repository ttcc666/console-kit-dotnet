using System.Data.Common;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Tenancy;

// 先按资源操作筛选授权角色，再合并本人及部门范围；每条记录仍须属于当前租户。
/// <summary>Resource scope after module authorization. A role contributes only to actions it grants.</summary>
static class DataPermission
{
    /// <summary>仅合并授予当前操作的角色范围；所有者获得租户内全范围，其他成员合并本人及授权部门集合。</summary>
    public static DataScope Resolve(DbConnection c, DbTransaction? tx, Access a, string resource, bool write = false)
    {
        // Only apply this policy to resources whose row has a meaningful owner or department.
        // Authorization permission is still mandatory, even if an imported role has broad scope metadata.
        if (!a.Can(resource, write)) return new(a.Tenant, a.User, false, false, false, [], [], null);
        string tenant = a.Tenant, user = a.User;
        var db = Orm(c, tx);
        string department = db.Queryable<TnMember>().Where(m => m.Tenant == tenant && m.User == user && m.Active == 1)
            .Select(m => m.Department).First() ?? "";
        if (a.Owner) return new(a.Tenant, a.User, true, true, false, [], ["all"], string.IsNullOrEmpty(department) ? null : department);

        var roles = a.Roles.Where(r => a.Allows(r, resource, write)).ToArray();
        // 只合并授予本次读写操作的角色范围，其他角色的部门权限不参与。
        var modes = roles.Select(r => r.Scope).Where(DirectoryPolicy.Valid).ToHashSet(StringComparer.Ordinal);
        if (modes.Contains("all")) return new(a.Tenant, a.User, true, true, false, [], modes, string.IsNullOrEmpty(department) ? null : department);
        bool own = modes.Contains("own");
        var selected = new HashSet<string>(StringComparer.Ordinal);
        if (modes.Contains("department") || modes.Contains("subtree") || modes.Contains("custom"))
        {
            var departments = OrganizationRepository.Departments(c, tx, a.Tenant);
            var ids = departments.Select(x => x.Id).ToHashSet(StringComparer.Ordinal);
            if (modes.Contains("department") || modes.Contains("subtree"))
            {
                if (!ids.Contains(department)) own = true; // Previous semantics: department-based unassigned members can see self.
                else if (modes.Contains("subtree")) selected.UnionWith(DirectoryPolicy.Descendants(department, departments.Select(x => (x.Id, x.ParentId))));
                else selected.Add(department);
            }
            if (modes.Contains("custom"))
            {
                var customRoleIds = roles.Where(r => r.Scope == "custom").Select(r => r.Id).ToArray();
                var customRows = db.Queryable<TnRoleDepartment>().Where(d => d.Tenant == tenant && customRoleIds.Contains(d.Role)).ToList();
                foreach (var row in customRows)
                {
                    if (ids.Contains(row.Department)) selected.Add(row.Department);
                }
            }
        }
        return new(a.Tenant, a.User, true, false, own, selected, modes, string.IsNullOrEmpty(department) ? null : department);
    }
}
