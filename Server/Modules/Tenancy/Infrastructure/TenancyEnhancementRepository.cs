using System.Data.Common;
using System.Text.Json;
using SqlSugar;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Tenancy;

// 维护角色分组、成员多部门、主管标记、回收站状态与高级查询方案。
[SugarTable("role_groups")]
internal sealed class RoleGroupRow : ITenantRow
{
    [SugarColumn(ColumnName = "t", IsPrimaryKey = true, Length = 120)] public string Tenant { get; set; } = "";
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true, Length = 64)] public string Id { get; set; } = "";
    [SugarColumn(ColumnName = "name", Length = 80)] public string Name { get; set; } = "";
    [SugarColumn(ColumnName = "sort_order")] public int SortOrder { get; set; }
}

[SugarTable("role_group_links")]
internal sealed class RoleGroupLinkRow : ITenantRow
{
    [SugarColumn(ColumnName = "t", IsPrimaryKey = true, Length = 120)] public string Tenant { get; set; } = "";
    [SugarColumn(ColumnName = "r", IsPrimaryKey = true, Length = 64)] public string Role { get; set; } = "";
    [SugarColumn(ColumnName = "group_id", Length = 64)] public string GroupId { get; set; } = "";
}

[SugarTable("member_departments")]
internal sealed class MemberDepartmentRow : ITenantRow
{
    [SugarColumn(ColumnName = "t", IsPrimaryKey = true, Length = 120)] public string Tenant { get; set; } = "";
    [SugarColumn(ColumnName = "u", IsPrimaryKey = true, Length = 80)] public string User { get; set; } = "";
    [SugarColumn(ColumnName = "department", IsPrimaryKey = true, Length = 64)] public string Department { get; set; } = "";
    [SugarColumn(ColumnName = "is_primary")] public int IsPrimary { get; set; }
}

[SugarTable("member_meta")]
internal sealed class MemberMetaRow : ITenantRow
{
    [SugarColumn(ColumnName = "t", IsPrimaryKey = true, Length = 120)] public string Tenant { get; set; } = "";
    [SugarColumn(ColumnName = "u", IsPrimaryKey = true, Length = 80)] public string User { get; set; } = "";
    [SugarColumn(ColumnName = "is_manager")] public int IsManager { get; set; }
    [SugarColumn(ColumnName = "deleted_at", IsNullable = true)] public long? DeletedAt { get; set; }
}

[SugarTable("saved_queries")]
internal sealed class SavedQueryRow : ITenantRow
{
    [SugarColumn(ColumnName = "t", IsPrimaryKey = true, Length = 120)] public string Tenant { get; set; } = "";
    [SugarColumn(ColumnName = "u", IsPrimaryKey = true, Length = 80)] public string User { get; set; } = "";
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true, Length = 64)] public string Id { get; set; } = "";
    [SugarColumn(ColumnName = "scope", Length = 40)] public string Scope { get; set; } = "members";
    [SugarColumn(ColumnName = "name", Length = 80)] public string Name { get; set; } = "";
    [SugarColumn(ColumnName = "filters_json", ColumnDataType = "TEXT")] public string FiltersJson { get; set; } = "{}";
    [SugarColumn(ColumnName = "created_at")] public long CreatedAt { get; set; }
}

internal sealed record RoleGroupItem(string Id, string Name, int SortOrder, string[] RoleIds);
internal sealed record RoleMemberItem(string Id, string Email, bool Active, bool Owner, string? DepartmentName);
internal sealed record MemberSummaryItem(string Id, string Email, bool Active, bool Owner);
internal sealed record SavedQueryItem(string Id, string Scope, string Name, string FiltersJson, long CreatedAt);
internal sealed record EnhancedMemberItem(
    string Id, string Email, bool Owner, bool Active, bool IsManager, bool Online, long? DeletedAt,
    string? Department, string? DepartmentName, string[] DepartmentIds, string[] DepartmentNames,
    IdName[] Roles);

internal static class TenancyEnhancementRepository
{
    internal static List<RoleGroupItem> ListRoleGroups(DbConnection c, string tenant)
    {
        var orm = TenantOrm(c, null, tenant);
        var groups = orm.Queryable<RoleGroupRow>().OrderBy(x => x.SortOrder).OrderBy(x => x.Name).ToList();
        var links = orm.Queryable<RoleGroupLinkRow>().ToList()
            .GroupBy(x => x.GroupId).ToDictionary(g => g.Key, g => g.Select(x => x.Role).ToArray());
        return groups.Select(g => new RoleGroupItem(g.Id, g.Name, g.SortOrder, links.GetValueOrDefault(g.Id, []))).ToList();
    }

    /// <summary>拉取当前租户的全部角色标识与名称。</summary>
    internal static List<IdName> ListAllRoles(DbConnection c, string tenant)
        => TenantOrm(c, null, tenant).Queryable<TnRole>().OrderBy(r => r.Name).OrderBy(r => r.Id)
            .Select(r => new { r.Id, r.Name }).ToList()
            .Select(r => new IdName(r.Id, r.Name)).ToList();

    /// <summary>拉取当前租户未进回收站的全部成员简要信息，供批量选择使用。</summary>
    internal static List<MemberSummaryItem> ListAllMembers(DbConnection c, string tenant)
        => Orm(c).Queryable<TnMember, TnAccount, MemberMetaRow>((m, a, meta) => new JoinQueryInfos(
                JoinType.Inner, m.User == a.Id,
                JoinType.Left, m.Tenant == meta.Tenant && m.User == meta.User))
            .Where((m, a, meta) => m.Tenant == tenant && meta.DeletedAt == null)
            .OrderBy((m, a, meta) => a.Email)
            .Select((m, a, meta) => new { m.User, a.Email, m.Active, m.Owner })
            .ToList()
            .Select(m => new MemberSummaryItem(m.User, m.Email, m.Active != 0, m.Owner != 0))
            .ToList();

    internal static void CreateRoleGroup(DbConnection c, DbTransaction tx, RoleGroupRow row)
        => Orm(c, tx).Insertable(row).ExecuteCommand();

    internal static bool UpdateRoleGroup(DbConnection c, DbTransaction tx, string tenant, string id, string name, int sortOrder)
        => Orm(c, tx).Updateable<RoleGroupRow>().SetColumns(x => new RoleGroupRow { Name = name, SortOrder = sortOrder })
            .Where(x => x.Tenant == tenant && x.Id == id).ExecuteCommand() > 0;

    internal static bool DeleteRoleGroup(DbConnection c, DbTransaction tx, string tenant, string id)
    {
        var orm = Orm(c, tx);
        if (orm.Deleteable<RoleGroupRow>().Where(x => x.Tenant == tenant && x.Id == id).ExecuteCommand() == 0) return false;
        orm.Deleteable<RoleGroupLinkRow>().Where(x => x.Tenant == tenant && x.GroupId == id).ExecuteCommand();
        return true;
    }

    internal static void AssignRoleGroup(DbConnection c, DbTransaction tx, string tenant, string roleId, string? groupId)
    {
        var orm = Orm(c, tx);
        orm.Deleteable<RoleGroupLinkRow>().Where(x => x.Tenant == tenant && x.Role == roleId).ExecuteCommand();
        if (!string.IsNullOrWhiteSpace(groupId))
            orm.Insertable(new RoleGroupLinkRow { Tenant = tenant, Role = roleId, GroupId = groupId }).ExecuteCommand();
    }

    internal static List<RoleMemberItem> ListRoleMembers(DbConnection c, string tenant, string roleId, PageQuery page)
    {
        var term = page.Term;
        return Orm(c).Queryable<TnMemberRole, TnMember, TnAccount, TnDepartment>((mr, m, a, d) => new JoinQueryInfos(
                JoinType.Inner, mr.Tenant == m.Tenant && mr.User == m.User,
                JoinType.Inner, m.User == a.Id,
                JoinType.Left, d.Tenant == m.Tenant && d.Id == m.Department))
            .Where((mr, m, a, d) => mr.Tenant == tenant && mr.Role == roleId)
            .WhereIF(term.Length > 0, (mr, m, a, d) => SqlFunc.CharIndexNew(a.Email.ToLower(), term) > 0)
            .OrderBy((mr, m, a, d) => a.Email)
            .Select((mr, m, a, d) => new { m.User, a.Email, m.Active, m.Owner, DepartmentName = d.Name })
            .ReadPage(page)
            .ConvertAll(x => new RoleMemberItem(x.User, x.Email, x.Active != 0, x.Owner != 0, x.DepartmentName));
    }

    internal static int BatchAddRoleMembers(DbConnection c, DbTransaction tx, string tenant, string roleId, string[] userIds)
    {
        var orm = Orm(c, tx);
        var valid = orm.Queryable<TnMember>().Where(m => m.Tenant == tenant && userIds.Contains(m.User)).Select(m => m.User).ToList();
        var existing = orm.Queryable<TnMemberRole>().Where(mr => mr.Tenant == tenant && mr.Role == roleId && valid.Contains(mr.User)).Select(mr => mr.User).ToList().ToHashSet();
        var toAdd = valid.Where(u => !existing.Contains(u)).Select(u => new TnMemberRole { Tenant = tenant, User = u, Role = roleId }).ToArray();
        return toAdd.Length == 0 ? 0 : orm.Insertable(toAdd).ExecuteCommand();
    }

    internal static int BatchRemoveRoleMembers(DbConnection c, DbTransaction tx, string tenant, string roleId, string[] userIds)
        => Orm(c, tx).Deleteable<TnMemberRole>().Where(mr => mr.Tenant == tenant && mr.Role == roleId && userIds.Contains(mr.User)).ExecuteCommand();

    internal static void SetMemberDepartments(DbConnection c, DbTransaction tx, string tenant, string userId, string[] departmentIds, string? primaryDepartmentId)
    {
        var orm = Orm(c, tx);
        orm.Deleteable<MemberDepartmentRow>().Where(x => x.Tenant == tenant && x.User == userId).ExecuteCommand();
        var distinct = departmentIds.Where(d => !string.IsNullOrWhiteSpace(d)).Distinct(StringComparer.Ordinal).ToArray();
        var primary = !string.IsNullOrWhiteSpace(primaryDepartmentId) && distinct.Contains(primaryDepartmentId) ? primaryDepartmentId : distinct.FirstOrDefault();
        if (distinct.Length > 0)
            orm.Insertable(distinct.Select(d => new MemberDepartmentRow { Tenant = tenant, User = userId, Department = d, IsPrimary = d == primary ? 1 : 0 }).ToArray()).ExecuteCommand();
        orm.Updateable<TnMember>().SetColumns(m => m.Department == primary).Where(m => m.Tenant == tenant && m.User == userId).ExecuteCommand();
    }

    internal static void SetMemberManager(DbConnection c, DbTransaction tx, string tenant, string userId, bool isManager)
    {
        var orm = Orm(c, tx);
        var existing = orm.Queryable<MemberMetaRow>().Where(x => x.Tenant == tenant && x.User == userId).First();
        if (existing is null)
            orm.Insertable(new MemberMetaRow { Tenant = tenant, User = userId, IsManager = isManager ? 1 : 0 }).ExecuteCommand();
        else
            orm.Updateable<MemberMetaRow>().SetColumns(x => x.IsManager == (isManager ? 1 : 0)).Where(x => x.Tenant == tenant && x.User == userId).ExecuteCommand();
    }

    internal static int TransferDepartment(DbConnection c, DbTransaction tx, string tenant, string[] userIds, string targetDepartmentId)
    {
        var orm = Orm(c, tx);
        var valid = orm.Queryable<TnMember>().Where(m => m.Tenant == tenant && m.Owner == 0 && userIds.Contains(m.User)).Select(m => m.User).ToList();
        foreach (var uid in valid)
        {
            orm.Updateable<TnMember>().SetColumns(m => m.Department == targetDepartmentId).Where(m => m.Tenant == tenant && m.User == uid).ExecuteCommand();
            orm.Deleteable<MemberDepartmentRow>().Where(x => x.Tenant == tenant && x.User == uid).ExecuteCommand();
            orm.Insertable(new MemberDepartmentRow { Tenant = tenant, User = uid, Department = targetDepartmentId, IsPrimary = 1 }).ExecuteCommand();
        }
        return valid.Count;
    }

    internal static bool RecycleMember(DbConnection c, DbTransaction tx, string tenant, string userId, long now)
    {
        var orm = Orm(c, tx);
        var m = orm.Queryable<TnMember>().Where(x => x.Tenant == tenant && x.User == userId && x.Owner == 0).First();
        if (m is null) return false;
        orm.Updateable<TnMember>().SetColumns(x => x.Active == 0).Where(x => x.Tenant == tenant && x.User == userId).ExecuteCommand();
        var meta = orm.Queryable<MemberMetaRow>().Where(x => x.Tenant == tenant && x.User == userId).First();
        if (meta is null) orm.Insertable(new MemberMetaRow { Tenant = tenant, User = userId, DeletedAt = now }).ExecuteCommand();
        else orm.Updateable<MemberMetaRow>().SetColumns(x => x.DeletedAt == now).Where(x => x.Tenant == tenant && x.User == userId).ExecuteCommand();
        return true;
    }

    internal static bool RestoreMember(DbConnection c, DbTransaction tx, string tenant, string userId)
    {
        var orm = Orm(c, tx);
        var updated = orm.Updateable<MemberMetaRow>().SetColumns(x => x.DeletedAt == null).Where(x => x.Tenant == tenant && x.User == userId && x.DeletedAt != null).ExecuteCommand() > 0;
        if (updated) orm.Updateable<TnMember>().SetColumns(x => x.Active == 1).Where(x => x.Tenant == tenant && x.User == userId).ExecuteCommand();
        return updated;
    }

    internal static bool PurgeMember(DbConnection c, DbTransaction tx, string tenant, string userId)
    {
        var orm = Orm(c, tx);
        var meta = orm.Queryable<MemberMetaRow>().Where(x => x.Tenant == tenant && x.User == userId && x.DeletedAt != null).First();
        if (meta is null) return false;
        orm.Deleteable<TnMemberRole>().Where(x => x.Tenant == tenant && x.User == userId).ExecuteCommand();
        orm.Deleteable<TnMemberPosition>().Where(x => x.Tenant == tenant && x.User == userId).ExecuteCommand();
        orm.Deleteable<MemberDepartmentRow>().Where(x => x.Tenant == tenant && x.User == userId).ExecuteCommand();
        orm.Deleteable<MemberMetaRow>().Where(x => x.Tenant == tenant && x.User == userId).ExecuteCommand();
        return orm.Deleteable<TnMember>().Where(x => x.Tenant == tenant && x.User == userId && x.Owner == 0).ExecuteCommand() > 0;
    }

    internal static List<SavedQueryItem> ListSavedQueries(DbConnection c, string tenant, string userId, string? scope)
        => TenantOrm(c, null, tenant).Queryable<SavedQueryRow>()
            .Where(x => x.User == userId)
            .WhereIF(!string.IsNullOrWhiteSpace(scope), x => x.Scope == scope)
            .OrderByDescending(x => x.CreatedAt)
            .Select(x => new SavedQueryItem(x.Id, x.Scope, x.Name, x.FiltersJson, x.CreatedAt)).ToList();

    internal static void SaveQuery(DbConnection c, DbTransaction tx, SavedQueryRow row)
        => Orm(c, tx).Insertable(row).ExecuteCommand();

    internal static bool DeleteSavedQuery(DbConnection c, DbTransaction tx, string tenant, string userId, string id)
        => Orm(c, tx).Deleteable<SavedQueryRow>().Where(x => x.Tenant == tenant && x.User == userId && x.Id == id).ExecuteCommand() > 0;

    internal static List<EnhancedMemberItem> ListEnhancedMembers(
        DbConnection c, string tenant, string? departmentId, string? roleId, bool? activeOnly, bool? managerOnly, bool recycled,
        IReadOnlySet<string> onlineUsers, PageQuery page)
    {
        var orm = TenantOrm(c, null, tenant);
        var allMembers = Orm(c).Queryable<TnMember, TnAccount, MemberMetaRow>((m, a, meta) => new JoinQueryInfos(
                JoinType.Inner, m.User == a.Id,
                JoinType.Left, m.Tenant == meta.Tenant && m.User == meta.User))
            .Where((m, a, meta) => m.Tenant == tenant)
            .Select((m, a, meta) => new { m.User, a.Email, m.Owner, m.Active, m.Department, IsManager = SqlFunc.IsNull(meta.IsManager, 0), meta.DeletedAt })
            .ToList();
        var deptMap = orm.Queryable<TnDepartment>().ToList().ToDictionary(r => r.Id, r => r.Name);
        var multiDepts = orm.Queryable<MemberDepartmentRow>().ToList()
            .GroupBy(x => x.User).ToDictionary(g => g.Key, g => g.Select(x => x.Department).ToArray());
        var roleNames = orm.Queryable<TnRole>().ToList().ToDictionary(r => r.Id, r => r.Name);
        var memberRoles = orm.Queryable<TnMemberRole>().ToList()
            .GroupBy(x => x.User).ToDictionary(g => g.Key, g => g.Select(x => new IdName(x.Role, roleNames.GetValueOrDefault(x.Role, x.Role))).ToArray());

        // 若按部门筛选，包含所有下级子部门
        HashSet<string>? deptFilter = null;
        if (!string.IsNullOrWhiteSpace(departmentId))
        {
            var allDepts = orm.Queryable<TnDepartment>().ToList();
            var byParent = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (var d in allDepts)
            {
                if (!string.IsNullOrWhiteSpace(d.ParentId))
                {
                    if (!byParent.TryGetValue(d.ParentId!, out var children)) byParent[d.ParentId!] = children = [];
                    children.Add(d.Id);
                }
            }
            deptFilter = new HashSet<string>(StringComparer.Ordinal) { departmentId };
            var q = new Queue<string>(); q.Enqueue(departmentId);
            while (q.Count > 0)
            {
                var cur = q.Dequeue();
                if (byParent.TryGetValue(cur, out var kids))
                    foreach (var k in kids) if (deptFilter.Add(k)) q.Enqueue(k);
            }
        }

        var term = page.Term;
        var filtered = allMembers.Where(m =>
        {
            var isDeleted = m.DeletedAt.HasValue;
            if (recycled != isDeleted) return false;
            if (activeOnly.HasValue && (m.Active != 0) != activeOnly.Value) return false;
            if (managerOnly == true && m.IsManager == 0) return false;
            if (term.Length > 0 && !m.Email.Contains(term, StringComparison.OrdinalIgnoreCase)) return false;
            var depts = multiDepts.GetValueOrDefault(m.User, []);
            if (depts.Length == 0 && !string.IsNullOrEmpty(m.Department)) depts = [m.Department];
            if (deptFilter is not null && !depts.Any(deptFilter.Contains)) return false;
            if (!string.IsNullOrWhiteSpace(roleId) && !(memberRoles.GetValueOrDefault(m.User, []).Any(r => r.Id == roleId))) return false;
            return true;
        }).OrderBy(m => m.Email, StringComparer.OrdinalIgnoreCase).ToList();

        page.Total = filtered.Count;
        return filtered.Skip(page.Offset).Take(page.Size).Select(m =>
        {
            var depts = multiDepts.GetValueOrDefault(m.User, []);
            if (depts.Length == 0 && !string.IsNullOrEmpty(m.Department)) depts = [m.Department];
            var dNames = depts.Select(d => deptMap.GetValueOrDefault(d, d)).ToArray();
            return new EnhancedMemberItem(
                m.User, m.Email, m.Owner != 0, m.Active != 0, m.IsManager != 0, onlineUsers.Contains(m.User), m.DeletedAt,
                m.Department, m.Department is null ? null : deptMap.GetValueOrDefault(m.Department),
                depts, dNames, memberRoles.GetValueOrDefault(m.User, []));
        }).ToList();
    }
}
