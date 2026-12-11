using System.Data.Common;
using ConsoleKit.Configuration;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Tenancy;

internal static partial class TenantNodeGrants
{
    internal static IResult? ReplaceRoleNodes(DbConnection c, DbTransaction tx, string tenant, string role, string[] ids, Dictionary<string, MenuChoiceDto> choices, string? editedNode = null)
    {
        var db = Orm(c, tx);
        var changed = db.Queryable<TnRoleMenuNode>().Where(n => n.Tenant == tenant && n.Role == role)
            .Select(n => n.NodeId).ToList().ToHashSet(StringComparer.Ordinal);
        if (ids.Any(id => !choices.ContainsKey(id) && !changed.Contains(id))) return ApiContract.Error(400, "菜单或按钮不属于本租户的可授予范围。", "tenancy.node_not_grantable_in_tenant");
        var selected = ids.ToHashSet(StringComparer.Ordinal);
        foreach (var node in choices.Values.Where(n => n.Kind == "button" && selected.Contains(n.Id))) selected.Add(node.ParentId!);
        changed.SymmetricExceptWith(selected);
        if (editedNode is not null) changed.Remove(editedNode);
        if (changed.Count > 0) MenuContract.BumpNodeVersions(c, tx, tenant, changed);
        db.Deleteable<TnRoleMenuNode>().Where(n => n.Tenant == tenant && n.Role == role).ExecuteCommand();
        if (selected.Count > 0) db.Insertable(selected.Select(id => new TnRoleMenuNode { Tenant = tenant, Role = role, NodeId = id }).ToArray()).ExecuteCommand();
        return null;
    }

    internal static IResult? ReplaceNodeRoles(DbConnection c, DbTransaction tx, string tenant, string nodeId, string[] roleIds, string actor)
    {
        var db = Orm(c, tx);
        if (!TenantAccessRepository.ActiveMemberships(db, tenant).Any(m => m.User == actor && m.Owner == 1)) return Results.StatusCode(403);
        if (MembershipRepository.CountRoles(db, tenant, roleIds) != roleIds.Length) return ApiContract.Error(400, "角色无效或不属于当前租户。", "tenancy.role_not_in_tenant");
        var choices = Choices(c, tx, tenant);
        if (!choices.TryGetValue(nodeId, out var node) && roleIds.Length > 0) return ApiContract.Error(400, "该节点不可授予角色。", "tenancy.node_does_not_support_grants");
        var previous = RoleIds(c, tx, tenant, nodeId);
        foreach (var role in previous.Union(roleIds).Where(r => previous.Contains(r) != roleIds.Contains(r)))
        {
            var assigned = db.Queryable<TnRoleMenuNode>().Where(n => n.Tenant == tenant && n.Role == role)
                .Select(n => n.NodeId).ToList().ToHashSet(StringComparer.Ordinal);
            if (roleIds.Contains(role)) assigned.Add(nodeId);
            else
            {
                assigned.Remove(nodeId);
                if (node?.Kind == "menu") assigned.ExceptWith(choices.Values.Where(n => n.ParentId == nodeId).Select(n => n.Id));
            }
            if (ReplaceRoleNodes(c, tx, tenant, role, assigned.ToArray(), choices, nodeId) is { } error) return error;
            ResourceRevision.Advance(c, tx, tenant, "roles", role, actor);
        }
        return null;
    }
}
