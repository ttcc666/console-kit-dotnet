using System.Data.Common;
using System.Text.Json;
using SqlSugar;
using static ConsoleKit.Infrastructure.Persistence.Store;
using static ConsoleKit.Hosting.RequestJson;
using static ConsoleKit.Hosting.ConsoleResourceCatalog;

namespace ConsoleKit.Tenancy;

// 保存成员、角色和部门等资源，并校验组织关系。
static class MembershipResources
{
    /// <summary>校验并保存部门、角色或成员数据，把关联校验或保存冲突返回给调用方。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">调用方已开启的事务，数据操作在同一事务内执行。</param>
    /// <param name="t">要读写的租户标识。</param>
    /// <param name="kind">资源、记录或迁移对象的类别。</param>
    /// <param name="id">本次操作定位的业务标识。</param>
    /// <param name="name">对外显示名称或本次定位的键名。</param>
    /// <param name="data">请求输入的 JSON 字段或持久化资源数据。</param>
    /// <param name="fresh">是否要求近期完成 MFA 或是否正在新增记录，按操作确定。</param>
    /// <returns>通过校验或成功完成写入时返回 null；失败时返回应直接交给客户端的错误。</returns>
    public static IResult? Save(DbConnection c, DbTransaction tx, string t, string kind, string id, string name, JsonElement data, bool fresh)
    {
        var db = Orm(c, tx);
        if (kind == "departments")
        {
            var parent = Text(data, "parent");
            var normalizedParent = string.IsNullOrEmpty(parent) ? null : parent;
            if (ValidateParent(db, t, id, normalizedParent) is { } error) return error;
            if (MembershipRepository.SaveDepartment(db, t, id, name, normalizedParent, fresh) == 0 && !fresh) return Results.NotFound();
            return null;
        }
        if (kind == "members")
        {
            if (fresh) return Bad("请使用邀请创建成员。", "tenancy.use_invitation_to_create_member");
            var member = TenantAccessRepository.FindMember(db, t, id);
            if (member is null) return Results.NotFound();
            if (member.Owner == 1) return Results.StatusCode(403);
            var department = Text(data, "department");
            if (!string.IsNullOrEmpty(department) && !MembershipRepository.HasDepartment(db, t, department))
                return Bad("组织不属于当前租户。", "tenancy.department_not_in_tenant");
            var roleIds = Strings(data, "roleIds");
            if (roleIds is null || MembershipRepository.CountRoles(db, t, roleIds) != roleIds.Length)
                return Bad("角色无效或不属于当前租户。", "tenancy.role_not_in_tenant");
            if (OrganizationDirectory.SaveMemberPositions(c, tx, t, id, data) is { } error) return error;
            if (data.TryGetProperty("active", out var active))
            {
                if (active.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return Bad("active 必须是布尔值。", "tenancy.invalid_active_flag");
                member.Active = active.GetBoolean() ? 1 : 0;
            }
            member.Department = department;
            TenantAccessRepository.UpdateMemberRoles(db, t, id, member, roleIds);
            return null;
        }
        bool byNode = data.TryGetProperty("nodeIds", out _);
        string[]? permissions;
        string[]? selected;
        var choices = TenantNodeGrants.Choices(c, tx, t);
        if (byNode)
        {
            var previous = fresh ? [] : JsonSerializer.Deserialize<string[]>(db.Queryable<TnRole>().Where(r => r.Tenant == t && r.Id == id).Select(r => r.Grants).First()!)!;
            permissions = data.TryGetProperty("retainedGrants", out _) ? Strings(data, "retainedGrants", previous.Length) : previous;
            if (permissions is null || permissions.Except(previous).Any()) return Bad("仅可保留该角色已有的历史授权。", "tenancy.retained_grants_only");
            selected = Strings(data, "nodeIds", 550);
            if (selected is null) return Bad("菜单及按钮标识必须为数组。", "tenancy.menu_nodes_array_required");
        }
        else
        {
            var legacy = Strings(data, "grants");
            if (legacy is null || legacy.Except(Grantable).Any()) return Bad("存在未知权限。", "tenancy.unknown_permission");
            (permissions, selected) = TenantNodeGrants.MapLegacy(t, legacy, choices);
        }
        var encoded = JsonSerializer.Serialize(permissions);
        if (MembershipRepository.SaveRole(db, t, id, name, encoded, fresh) == 0 && !fresh) return Results.NotFound();
        if (TenantNodeGrants.ReplaceRoleNodes(c, tx, t, id, selected, choices) is { } assignmentError) return assignmentError;
        return OrganizationDirectory.SaveRoleScope(c, tx, t, id, data);
    }

    /// <summary>逐级检查上级部门归属和引用链，拒绝循环或不属于当前租户的上级。</summary>
    /// <param name="db">沿用当前操作所绑定连接的 SqlSugar 客户端。</param>
    /// <param name="t">要读写的租户标识。</param>
    /// <param name="id">本次操作定位的业务标识。</param>
    /// <param name="parent">待设置的上级部门或节点标识。</param>
    /// <returns>通过校验或成功完成写入时返回 null；失败时返回应直接交给客户端的错误。</returns>
    private static IResult? ValidateParent(SqlSugarClient db, string t, string id, string? parent)
    {
        var visited = new HashSet<string> { id };
        for (var p = parent; !string.IsNullOrEmpty(p);)
        {
            if (!visited.Add(p)) return Bad("组织结构不能循环。", "tenancy.department_cycle");
            var row = MembershipRepository.Department(db, t, p);
            if (row is null) return Bad("上级组织不属于当前租户。", "tenancy.parent_department_not_in_tenant");
            p = row.ParentId;
        }
        return null;
    }
}
