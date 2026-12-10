using System.Data.Common;
using System.Text.Json;
using ConsoleKit.Configuration;
using ConsoleKit.Hosting;
using SqlSugar;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Tenancy;

// 维护租户套餐、套餐菜单权限及套餐与租户的批量绑定关系。
[SugarTable("tenant_packages")]
internal sealed class TenantPackageRow
{
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true, Length = 64)] public string Id { get; set; } = "";
    [SugarColumn(ColumnName = "code", Length = 64)] public string Code { get; set; } = "";
    [SugarColumn(ColumnName = "name", Length = 100)] public string Name { get; set; } = "";
    [SugarColumn(ColumnName = "description", IsNullable = true, Length = 240)] public string? Description { get; set; }
    [SugarColumn(ColumnName = "max_members", IsNullable = true)] public int? MaxMembers { get; set; }
    [SugarColumn(ColumnName = "menu_node_ids_json", ColumnDataType = "TEXT")] public string MenuNodeIdsJson { get; set; } = "[]";
    [SugarColumn(ColumnName = "enabled")] public int Enabled { get; set; } = 1;
    [SugarColumn(ColumnName = "created_at")] public long CreatedAt { get; set; }
}

[SugarTable("tenant_package_bindings")]
internal sealed class TenantPackageBindingRow
{
    [SugarColumn(ColumnName = "package_id", IsPrimaryKey = true, Length = 64)] public string PackageId { get; set; } = "";
    [SugarColumn(ColumnName = "t", IsPrimaryKey = true, Length = 120)] public string Tenant { get; set; } = "";
    [SugarColumn(ColumnName = "bound_at")] public long BoundAt { get; set; }
}

internal sealed record TenantPackageItem(
    string Id, string Code, string Name, string? Description, int? MaxMembers, string[] MenuNodeIds, bool Enabled, long CreatedAt, string[] TenantIds);
internal sealed record TenantPackageOption(string Id, string Code, string Name, int? MaxMembers, bool Enabled);

internal static class TenantPackageRepository
{
    internal static List<TenantPackageItem> List(DbConnection c, PageQuery page)
    {
        var orm = Orm(c);
        var term = page.Term;
        var rows = orm.Queryable<TenantPackageRow>()
            .WhereIF(term.Length > 0, x => SqlFunc.CharIndexNew(x.Name.ToLower(), term) > 0 || SqlFunc.CharIndexNew(x.Code.ToLower(), term) > 0)
            .OrderByDescending(x => x.CreatedAt).OrderBy(x => x.Id)
            .ReadPage(page);
        var ids = rows.Select(x => x.Id).ToArray();
        var bindings = ids.Length == 0 ? new Dictionary<string, string[]>() :
            orm.Queryable<TenantPackageBindingRow>().Where(x => ids.Contains(x.PackageId)).ToList()
                .GroupBy(x => x.PackageId).ToDictionary(g => g.Key, g => g.Select(x => x.Tenant).ToArray());
        return rows.Select(r => new TenantPackageItem(
            r.Id, r.Code, r.Name, r.Description, r.MaxMembers,
            DeserializeIds(r.MenuNodeIdsJson), r.Enabled != 0, r.CreatedAt,
            bindings.GetValueOrDefault(r.Id, []))).ToList();
    }

    /// <summary>拉取全部租户套餐的轻量选项信息，供下拉选择使用。</summary>
    internal static List<TenantPackageOption> ListAll(DbConnection c, bool enabledOnly = false)
        => Orm(c).Queryable<TenantPackageRow>()
            .WhereIF(enabledOnly, x => x.Enabled != 0)
            .OrderByDescending(x => x.CreatedAt).OrderBy(x => x.Id)
            .Select(x => new { x.Id, x.Code, x.Name, x.MaxMembers, x.Enabled })
            .ToList()
            .Select(x => new TenantPackageOption(x.Id, x.Code, x.Name, x.MaxMembers, x.Enabled != 0))
            .ToList();

    static string[] DeserializeIds(string? json)
    {
        try { return string.IsNullOrWhiteSpace(json) ? [] : JsonSerializer.Deserialize<string[]>(json) ?? []; }
        catch { return []; }
    }

    internal static TenantPackageRow? Find(DbConnection c, DbTransaction? tx, string id)
        => Orm(c, tx).Queryable<TenantPackageRow>().Where(x => x.Id == id).First();

    /// <summary>按套餐编码（忽略大小写）查找租户套餐。</summary>
    internal static TenantPackageRow? FindByCode(DbConnection c, DbTransaction? tx, string code)
    {
        var normalized = code.Trim().ToLowerInvariant();
        if (normalized.Length == 0) return null;
        return Orm(c, tx).Queryable<TenantPackageRow>().Where(x => x.Code.ToLower() == normalized).First();
    }

    internal static bool CodeExists(DbConnection c, DbTransaction tx, string code, string? excludeId = null)
        => Orm(c, tx).Queryable<TenantPackageRow>()
            .Where(x => x.Code.ToLower() == code.ToLower())
            .WhereIF(excludeId is not null, x => x.Id != excludeId).Any();

    internal static void Insert(DbConnection c, DbTransaction tx, TenantPackageRow row)
        => Orm(c, tx).Insertable(row).ExecuteCommand();

    internal static bool Update(DbConnection c, DbTransaction tx, TenantPackageRow row)
        => Orm(c, tx).Updateable<TenantPackageRow>().SetColumns(x => new TenantPackageRow
        {
            Code = row.Code,
            Name = row.Name,
            Description = row.Description,
            MaxMembers = row.MaxMembers,
            MenuNodeIdsJson = row.MenuNodeIdsJson,
            Enabled = row.Enabled
        })
            .Where(x => x.Id == row.Id).ExecuteCommand() > 0;

    internal static bool Delete(DbConnection c, DbTransaction tx, string id)
    {
        var orm = Orm(c, tx);
        orm.Deleteable<TenantPackageBindingRow>().Where(x => x.PackageId == id).ExecuteCommand();
        return orm.Deleteable<TenantPackageRow>().Where(x => x.Id == id).ExecuteCommand() > 0;
    }

    /// <summary>为单个租户写入或替换套餐绑定关系。</summary>
    internal static void BindTenant(DbConnection c, DbTransaction tx, string packageId, string tenant, long now)
    {
        var orm = Orm(c, tx);
        orm.Deleteable<TenantPackageBindingRow>().Where(x => x.Tenant == tenant).ExecuteCommand();
        orm.Insertable(new TenantPackageBindingRow { PackageId = packageId, Tenant = tenant, BoundAt = now }).ExecuteCommand();
    }

    /// <summary>移除指定租户的套餐绑定关系。</summary>
    internal static void UnbindTenant(DbConnection c, DbTransaction tx, string tenant)
        => Orm(c, tx).Deleteable<TenantPackageBindingRow>().Where(x => x.Tenant == tenant).ExecuteCommand();

    internal static int BatchBindTenants(DbConnection c, DbTransaction tx, TenantPackageRow pkg, string[] tenantIds, long now)
    {
        var orm = Orm(c, tx);
        var valid = orm.Queryable<TnTenant>().Where(t => tenantIds.Contains(t.Id)).Select(t => t.Id).ToList();
        int count = 0;
        foreach (var tid in valid)
        {
            BindTenant(c, tx, pkg.Id, tid, now);
            orm.Updateable<TenantLifecycleRecord>()
                .SetColumns(l => new TenantLifecycleRecord { Plan = pkg.Code, MaxMembers = pkg.MaxMembers, UpdatedAt = now })
                .Where(l => l.Tenant == tid).ExecuteCommand();
            count++;
        }
        return count;
    }

    internal static int BatchUnbindTenants(DbConnection c, DbTransaction tx, string packageId, string[] tenantIds)
        => Orm(c, tx).Deleteable<TenantPackageBindingRow>().Where(x => x.PackageId == packageId && tenantIds.Contains(x.Tenant)).ExecuteCommand();

    /// <summary>同步已绑定套餐的租户编码与可选成员上限；成员数超限时返回冲突提示。</summary>
    internal static string? SyncBoundTenants(DbConnection c, DbTransaction tx, string packageId, string code, int? maxMembers, bool syncMaxMembers, long now)
    {
        var orm = Orm(c, tx);
        var bound = orm.Queryable<TenantPackageBindingRow>().Where(x => x.PackageId == packageId).Select(x => x.Tenant).ToList();
        if (bound.Count == 0) return null;
        if (syncMaxMembers && maxMembers is int cap)
        {
            var counts = orm.Queryable<TnMember>().Where(m => bound.Contains(m.Tenant))
                .GroupBy(m => m.Tenant).Select(m => new { m.Tenant, Count = SqlFunc.AggregateCount(m.User) }).ToList();
            if (counts.Any(x => x.Count > cap))
                return "部分已绑定企业的现有成员数超过新上限，无法同步。";
        }
        foreach (var tid in bound)
        {
            if (syncMaxMembers)
                orm.Updateable<TenantLifecycleRecord>()
                    .SetColumns(l => new TenantLifecycleRecord { Plan = code, MaxMembers = maxMembers, UpdatedAt = now })
                    .Where(l => l.Tenant == tid).ExecuteCommand();
            else
                orm.Updateable<TenantLifecycleRecord>()
                    .SetColumns(l => new TenantLifecycleRecord { Plan = code, UpdatedAt = now })
                    .Where(l => l.Tenant == tid).ExecuteCommand();
        }
        return null;
    }

    /// <summary>解析租户绑定套餐后允许的菜单节点、页面与接口权限上限；未绑定套餐时返回 null。</summary>
    internal static PackageAccess? ResolveAccess(DbConnection c, DbTransaction? tx, string tenant)
    {
        var orm = Orm(c, tx);
        var binding = orm.Queryable<TenantPackageBindingRow>().Where(x => x.Tenant == tenant).First();
        if (binding is null) return null;
        var pkg = Find(c, tx, binding.PackageId);
        if (pkg is null) return null;
        var allowedTemplateIds = DeserializeIds(pkg.MenuNodeIdsJson).ToHashSet(StringComparer.Ordinal);
        var draftNodes = MenuContract.PublishedAndDraftTemplateNodes(c, tx).ToDictionary(n => n.Id, StringComparer.Ordinal);
        var allowedPageKeys = new HashSet<string>(StringComparer.Ordinal);
        var allowedModules = new HashSet<string>(StringComparer.Ordinal);
        var allowedOperations = new HashSet<string>(StringComparer.Ordinal);
        var allowedActions = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        var enforcedOperations = new HashSet<string>(StringComparer.Ordinal);
        var enforcedModules = new HashSet<string>(StringComparer.Ordinal);
        foreach (var page in PublishedPages.Tenant.Values)
        {
            foreach (var op in page.ReadOperations) enforcedOperations.Add(op);
            foreach (var act in page.Actions)
                foreach (var op in act.OperationIds) enforcedOperations.Add(op);
            foreach (var mod in page.Policy.Split('|', StringSplitOptions.RemoveEmptyEntries))
                if (!mod.StartsWith('@')) enforcedModules.Add(mod);
        }
        var buttonsByMenu = draftNodes.Values.Where(n => n.Kind == "button" && n.ParentId is not null)
            .GroupBy(n => n.ParentId!, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.Ordinal);
        foreach (var tn in draftNodes.Values.Where(n => n.Kind == "menu" && allowedTemplateIds.Contains(n.Id) && n.ComponentKey is not null))
        {
            if (!PublishedPages.Tenant.TryGetValue(tn.ComponentKey!, out var page)) continue;
            allowedPageKeys.Add(page.Key);
            allowedOperations.UnionWith(page.ReadOperations);
            foreach (var mod in page.Policy.Split('|', StringSplitOptions.RemoveEmptyEntries))
                if (!mod.StartsWith('@')) allowedModules.Add(mod);
            var buttons = buttonsByMenu.GetValueOrDefault(tn.Id, []);
            var pageActions = allowedActions.TryGetValue(page.Key, out var existing) ? existing : allowedActions[page.Key] = new(StringComparer.Ordinal);
            foreach (var act in page.Actions)
            {
                var matched = buttons.Where(b => b.Permission == act.Key).ToArray();
                if (matched.Length == 0 || matched.Any(b => allowedTemplateIds.Contains(b.Id)))
                {
                    pageActions.Add(act.Key);
                    allowedOperations.UnionWith(act.OperationIds);
                }
            }
        }
        var tenantBindings = MenuContract.TenantBindings(c, tx, tenant);
        var boundLocalIds = tenantBindings.Select(b => b.LocalId).ToHashSet(StringComparer.Ordinal);
        var localNodes = MenuContract.StoredNodes(c, tx, tenant).ToDictionary(n => n.Id, StringComparer.Ordinal);
        var allowedLocalNodeIds = tenantBindings.Where(b => allowedTemplateIds.Contains(b.TemplateId))
            .Select(b => b.LocalId).ToHashSet(StringComparer.Ordinal);
        // 子菜单被套餐选中时自动保留其本地目录祖先，避免菜单树裁剪时孤立失效。
        foreach (var localId in allowedLocalNodeIds.ToArray())
        {
            if (!localNodes.TryGetValue(localId, out var node)) continue;
            if (node.Kind == "button" && (node.ParentId is null || !allowedLocalNodeIds.Contains(node.ParentId)))
            {
                allowedLocalNodeIds.Remove(localId);
                continue;
            }
            for (var pid = node.ParentId; pid is not null && localNodes.TryGetValue(pid, out var parent) && parent.Kind == "directory"; pid = parent.ParentId)
                allowedLocalNodeIds.Add(parent.Id);
        }
        return new PackageAccess(allowedLocalNodeIds, boundLocalIds, allowedPageKeys, allowedModules,
            allowedOperations, allowedActions, enforcedOperations, enforcedModules);
    }

    internal static string? FindFirstActiveOwner(DbConnection c, DbTransaction? tx, string tenant)
        => Orm(c, tx).Queryable<TnMember>().Where(m => m.Tenant == tenant && m.Owner == 1 && m.Active == 1).Select(m => m.User).First();

    internal static void InitializeDefaultOrgAndRoles(DbConnection c, DbTransaction tx, string tenant, string tenantName, string ownerId)
    {
        var orm = Orm(c, tx);
        var rootDeptId = Key();
        orm.Insertable(new TnDepartment { Tenant = tenant, Id = rootDeptId, Name = tenantName, ParentId = null }).ExecuteCommand();
        orm.Updateable<TnMember>().SetColumns(m => m.Department == rootDeptId).Where(m => m.Tenant == tenant && m.User == ownerId).ExecuteCommand();
        orm.Insertable(new MemberDepartmentRow { Tenant = tenant, User = ownerId, Department = rootDeptId, IsPrimary = 1 }).ExecuteCommand();
        var adminRoleId = Key();
        var memberRoleId = Key();
        orm.Insertable(new TnRole { Tenant = tenant, Id = adminRoleId, Name = "默认管理员", Grants = "[\"departments:read\",\"departments:write\",\"dictionary:read\",\"dictionary:write\",\"config:read\",\"config:write\",\"jobs:read\",\"jobs:write\",\"files:read\",\"files:write\",\"directory:read\",\"positions:read\",\"positions:write\",\"announcements:write\",\"notify:write\"]" }).ExecuteCommand();
        orm.Insertable(new TnRole { Tenant = tenant, Id = memberRoleId, Name = "普通成员", Grants = "[\"directory:read\",\"files:read\"]" }).ExecuteCommand();
        orm.Insertable(new TnRoleScope { Tenant = tenant, Role = adminRoleId, Scope = "all" }).ExecuteCommand();
        orm.Insertable(new TnRoleScope { Tenant = tenant, Role = memberRoleId, Scope = "own" }).ExecuteCommand();
    }
}
