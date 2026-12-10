using static ConsoleKit.Infrastructure.Persistence.Store;
using System.Data.Common;
using System.Text.Json;
using SqlSugar;

namespace ConsoleKit.Tenancy;

// 核验请求者在目标租户中的有效成员资格，并汇总该租户内的角色授权。
static class TenantAccessRepository
{
    /// <summary>创建有效成员查询，并排除被平台禁用或生命周期无效的租户。</summary>
    /// <param name="db">沿用当前操作所绑定连接的 SqlSugar 客户端。</param>
    /// <param name="tenant">路由或已校验上下文中的租户标识，限定本次数据范围。</param>
    /// <returns>尚未执行的有效租户成员查询。</returns>
    internal static ISugarQueryable<TnMember> ActiveMemberships(SqlSugarClient db, string tenant)
    {
        var now = Now();
        return db.Queryable<TnMember>().Where(m => m.Tenant == tenant && m.Active == 1
            && !SqlFunc.Subqueryable<TnPlatformTenant>().Where(p => p.Tenant == m.Tenant && p.Enabled != 1).Any()
            && !SqlFunc.Subqueryable<TenantLifecycleRecord>().Where(l => l.Tenant == m.Tenant && (l.State != "active" || (l.ExpiresAt != null && l.ExpiresAt <= now))).Any());
    }
    /// <summary>在同一 ORM 工作单元内更新成员资料，替换该成员的角色分配。</summary>
    /// <param name="db">沿用当前操作所绑定连接的 SqlSugar 客户端。</param>
    /// <param name="t">要读写的租户标识。</param>
    /// <param name="id">本次操作定位的业务标识。</param>
    /// <param name="member">要更新的成员记录。</param>
    /// <param name="roleIds">当前租户内待关联的角色标识集合。</param>
    internal static void UpdateMemberRoles(SqlSugarClient db, string t, string id, TnMember member, string[] roleIds)
    {
        db.Updateable(member).Where(x => x.Tenant == t && x.User == id).ExecuteCommand();
        db.Deleteable<TnMemberRole>().Where(r => r.Tenant == t && r.User == id).ExecuteCommand();
        if (roleIds.Length > 0) db.Insertable(roleIds.Select(r => new TnMemberRole { Tenant = t, User = id, Role = r }).ToArray()).ExecuteCommand();
    }

    /// <summary>核验目标租户中的有效成员资格并合并其角色授权，失败时返回 null。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">可选的现有事务；为空时在当前连接上直接执行。</param>
    /// <param name="tenant">路由或已校验上下文中的租户标识，限定本次数据范围。</param>
    /// <param name="uid">当前或目标账号的内部标识。</param>
    /// <returns>含账号及有效授权的访问对象；不具备有效成员资格时为 null。</returns>
    public static Access? Gate(DbConnection c, DbTransaction? tx, string tenant, string uid, HttpContext? request = null)
    {
        var db = Orm(c, tx);
        var m = ActiveMemberships(db, tenant).Where(x => x.User == uid).First();
        if (m is null) return null;
        var roles = Permissions(db, tenant, uid);
        var grants = roles.SelectMany(r => r.grants).ToHashSet(StringComparer.Ordinal);
        var ids = roles.Select(r => r.id).ToArray();
        var assignments = ids.Length == 0 ? [] : db.Queryable<TnRoleMenuNode>()
            .Where(n => n.Tenant == tenant && ids.Contains(n.Role)).ToList();
        var choices = assignments.Count == 0 && !grants.Any(g => g.StartsWith("view/")) ? [] : TenantNodeGrants.Choices(c, tx, tenant);
        var byRole = assignments.ToLookup(n => n.Role, n => n.NodeId);
        var nodeIds = new HashSet<string>(StringComparer.Ordinal);
        var evidence = roles.Select(role =>
        {
            var selected = byRole[role.id].ToHashSet(StringComparer.Ordinal);
            foreach (var token in role.grants.Where(g => g.StartsWith("view/", StringComparison.Ordinal)))
                if (choices.TryGetValue(token[5..], out var view) && view.Enabled) nodeIds.Add(view.Id);
            var operations = new HashSet<string>(StringComparer.Ordinal);
            foreach (var id in selected)
            {
                if (!choices.TryGetValue(id, out var node) || !node.Enabled ||
                    node.Kind == "button" && !selected.Contains(node.ParentId!)) continue;
                nodeIds.Add(id);
                operations.UnionWith(node.Operations);
            }
            return new Access.Role(role.id, role.dataScope, role.grants.ToHashSet(StringComparer.Ordinal), operations);
        }).ToArray();
        var pkg = TenantPackageRepository.ResolveAccess(c, tx, tenant);
        var endpoint = request?.GetEndpoint();
        var rule = endpoint?.Metadata.GetMetadata<PermissionResourceMetadata>();
        var ops = evidence.SelectMany(r => r.Operations)
            .Concat(grants.Where(g => g.StartsWith("api/", StringComparison.Ordinal)).Select(g => g.Split('/')[1]))
            .Where(op => pkg is null || !pkg.EnforcedOperations.Contains(op) || pkg.AllowedOperations.Contains(op))
            .ToHashSet(StringComparer.Ordinal);
        return new(tenant, uid, m.Owner == 1, grants)
        {
            Roles = evidence,
            NodeIds = nodeIds,
            OperationIds = ops,
            Package = pkg,
            Operation = endpoint?.Metadata.GetMetadata<Operation>()?.Id,
            Requirements = rule?.Security == "tenant-permission" ? rule.Permissions : []
        };
    }

    /// <summary>在租户范围内按账号标识查找成员。</summary>
    /// <param name="db">沿用当前操作所绑定连接的 SqlSugar 客户端。</param>
    /// <param name="tenant">路由或已校验上下文中的租户标识，限定本次数据范围。</param>
    /// <param name="accountId">要定位的账号标识。</param>
    /// <returns>属于指定租户的成员资料，未找到时为 null。</returns>
    internal static TnMember? FindMember(SqlSugarClient db, string tenant, string accountId)
        => db.Queryable<TnMember>().Where(x => x.Tenant == tenant && x.User == accountId).First();

    /// <summary>新建指定账号的租户成员关系并设置初始所有者标志。</summary>
    /// <param name="db">沿用当前操作所绑定连接的 SqlSugar 客户端。</param>
    /// <param name="tenant">路由或已校验上下文中的租户标识，限定本次数据范围。</param>
    /// <param name="accountId">要定位的账号标识。</param>
    /// <param name="owner">所有者标记或记录的所属账号。</param>
    internal static void AddMember(SqlSugarClient db, string tenant, string accountId, int owner = 0)
        => db.Insertable(new TnMember { Tenant = tenant, User = accountId, Owner = owner }).ExecuteCommand();

    /// <summary>检查账号是否已有关联到此租户的成员记录。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">可选的现有事务；为空时在当前连接上直接执行。</param>
    /// <param name="tenant">路由或已校验上下文中的租户标识，限定本次数据范围。</param>
    /// <param name="uid">当前或目标账号的内部标识。</param>
    /// <returns>已存在成员关系时为 true，包括已停用的成员行。</returns>
    internal static bool HasMember(DbConnection c, DbTransaction? tx, string tenant, string uid)
        => Orm(c, tx).Queryable<TnMember>().Any(m => m.Tenant == tenant && m.User == uid);

    /// <summary>描述成员启用和所有者信息。</summary>
    /// <param name="Active">成员、岗位或租户的启用标志。</param>
    /// <param name="Owner">所有者标记或记录的所属账号。</param>
    /// <param name="Email">账号或邀请目标的邮箱。</param>
    internal sealed record MemberProfile(int Active, int Owner, string Email);
    /// <summary>描述含数据范围和授权项的角色。</summary>
    /// <param name="id">本次操作定位的业务标识。</param>
    /// <param name="name">对外显示名称或本次定位的键名。</param>
    /// <param name="dataScope">角色采用的数据范围模式。</param>
    /// <param name="grants">当前资源或角色登记的授权项。</param>
    internal sealed record RolePermissions(string id, string name, string dataScope, string[] grants);

    /// <summary>查询成员及关联账号的邮箱、启用和所有者信息。</summary>
    /// <param name="db">沿用当前操作所绑定连接的 SqlSugar 客户端。</param>
    /// <param name="tenant">路由或已校验上下文中的租户标识，限定本次数据范围。</param>
    /// <param name="memberId">待管理的租户成员账号标识。</param>
    /// <returns>属于指定租户的成员资料，未找到时为 null。</returns>
    internal static MemberProfile? Profile(SqlSugarClient db, string tenant, string memberId)
    {
        var row = db.Queryable<TnMember>().InnerJoin<TnAccount>((m, a) => a.Id == m.User)
                .Where((m, a) => m.Tenant == tenant && m.User == memberId).Select((m, a) => new { m.Active, m.Owner, a.Email }).First();
        return row is null ? null : new(row.Active, row.Owner, row.Email);
    }

    /// <summary>读取指定成员在目标租户中的角色授权及数据范围配置。</summary>
    /// <param name="db">沿用当前操作所绑定连接的 SqlSugar 客户端。</param>
    /// <param name="tenant">路由或已校验上下文中的租户标识，限定本次数据范围。</param>
    /// <param name="memberId">待管理的租户成员账号标识。</param>
    /// <returns>成员的角色、数据范围和各角色授权项。</returns>
    internal static RolePermissions[] Permissions(SqlSugarClient db, string tenant, string memberId)
        => db.Queryable<TnMemberRole>().InnerJoin<TnRole>((m, r) => r.Tenant == m.Tenant && r.Id == m.Role)
                .LeftJoin<TnRoleScope>((m, r, s) => s.Tenant == r.Tenant && s.Role == r.Id)
                .Where((m, r, s) => m.Tenant == tenant && m.User == memberId).OrderBy((m, r, s) => r.Name, OrderByType.Asc)
                .Select((m, r, s) => new { r.Id, r.Name, r.Grants, s.Scope }).ToList()
                .Select(r => new RolePermissions(r.Id, r.Name, r.Scope ?? "own",
                    JsonSerializer.Deserialize<string[]>(r.Grants) ?? [])).ToArray();
}
