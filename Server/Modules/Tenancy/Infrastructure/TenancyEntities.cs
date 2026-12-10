using SqlSugar;

namespace ConsoleKit.Tenancy;

// 映射租户成员、角色和组织关联表，供管理及授权查询共用。
[SugarTable("tenants")]
internal sealed class TnTenant
{
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true)] public string Id { get; set; } = "";
    [SugarColumn(ColumnName = "name")] public string Name { get; set; } = "";
}
[SugarTable("platform_tenants")]
internal sealed class TnPlatformTenant
{
    [SugarColumn(ColumnName = "t", IsPrimaryKey = true)] public string Tenant { get; set; } = "";
    [SugarColumn(ColumnName = "enabled")] public int Enabled { get; set; }
}
[SugarTable("platform_admins")]
internal sealed class TnPlatformAdmin
{
    [SugarColumn(ColumnName = "u", IsPrimaryKey = true)] public string User { get; set; } = "";
}
[SugarTable("accounts")]
internal sealed class TnAccount
{
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true)] public string Id { get; set; } = "";
    [SugarColumn(ColumnName = "email")] public string Email { get; set; } = "";
    [SugarColumn(ColumnName = "hash")] public string Hash { get; set; } = "";
    [SugarColumn(ColumnName = "version")] public long Version { get; set; }
}
[SugarTable("mfa_factors")]
internal sealed class TnMfaFactor
{
    [SugarColumn(ColumnName = "u", IsPrimaryKey = true)] public string User { get; set; } = "";
}
[SugarTable("members")]
internal sealed class TnMember : ITenantRow
{
    [SugarColumn(ColumnName = "t", IsPrimaryKey = true)] public string Tenant { get; set; } = "";
    [SugarColumn(ColumnName = "u", IsPrimaryKey = true)] public string User { get; set; } = "";
    [SugarColumn(ColumnName = "owner")] public int Owner { get; set; }
    [SugarColumn(ColumnName = "active")] public int Active { get; set; } = 1;
    [SugarColumn(ColumnName = "department", IsNullable = true)] public string? Department { get; set; }
}
[SugarTable("roles")]
internal sealed class TnRole : ITenantRow
{
    [SugarColumn(ColumnName = "t", IsPrimaryKey = true)] public string Tenant { get; set; } = "";
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true)] public string Id { get; set; } = "";
    [SugarColumn(ColumnName = "name")] public string Name { get; set; } = "";
    [SugarColumn(ColumnName = "grants")] public string Grants { get; set; } = "[]";
}
[SugarTable("member_roles")]
internal sealed class TnMemberRole : ITenantRow
{
    [SugarColumn(ColumnName = "t", IsPrimaryKey = true)] public string Tenant { get; set; } = "";
    [SugarColumn(ColumnName = "u", IsPrimaryKey = true)] public string User { get; set; } = "";
    [SugarColumn(ColumnName = "r", IsPrimaryKey = true)] public string Role { get; set; } = "";
}
[SugarTable("role_menu_nodes")]
internal sealed class TnRoleMenuNode : ITenantRow
{
    [SugarColumn(ColumnName = "t", IsPrimaryKey = true, Length = 64)] public string Tenant { get; set; } = "";
    [SugarColumn(ColumnName = "r", IsPrimaryKey = true, Length = 64)] public string Role { get; set; } = "";
    [SugarColumn(ColumnName = "node_id", IsPrimaryKey = true, Length = 64)] public string NodeId { get; set; } = "";
}
[SugarTable("role_data_scopes")]
internal sealed class TnRoleScope
{
    [SugarColumn(ColumnName = "t", IsPrimaryKey = true)] public string Tenant { get; set; } = "";
    [SugarColumn(ColumnName = "r", IsPrimaryKey = true)] public string Role { get; set; } = "";
    [SugarColumn(ColumnName = "scope")] public string Scope { get; set; } = "own";
}
[SugarTable("role_scope_departments")]
internal sealed class TnRoleDepartment : ITenantRow
{
    [SugarColumn(ColumnName = "t", IsPrimaryKey = true)] public string Tenant { get; set; } = "";
    [SugarColumn(ColumnName = "r", IsPrimaryKey = true)] public string Role { get; set; } = "";
    [SugarColumn(ColumnName = "department", IsPrimaryKey = true)] public string Department { get; set; } = "";
}
[SugarTable("departments")]
internal sealed class TnDepartment : ITenantRow
{
    [SugarColumn(ColumnName = "t", IsPrimaryKey = true)] public string Tenant { get; set; } = "";
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true)] public string Id { get; set; } = "";
    [SugarColumn(ColumnName = "name")] public string Name { get; set; } = "";
    [SugarColumn(ColumnName = "parent_id", IsNullable = true)] public string? ParentId { get; set; }
}
[SugarTable("resource_revisions")]
internal sealed class TnRevision
{
    [SugarColumn(ColumnName = "tenant", IsPrimaryKey = true)] public string Tenant { get; set; } = "";
    [SugarColumn(ColumnName = "kind", IsPrimaryKey = true)] public string Kind { get; set; } = "";
    [SugarColumn(ColumnName = "resource_id", IsPrimaryKey = true)] public string ResourceId { get; set; } = "";
    [SugarColumn(ColumnName = "version")] public long Version { get; set; }
}
[SugarTable("positions")]
internal sealed class TnPosition : ITenantRow
{
    [SugarColumn(ColumnName = "t", IsPrimaryKey = true)] public string Tenant { get; set; } = "";
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true)] public string Id { get; set; } = "";
    [SugarColumn(ColumnName = "name")] public string Name { get; set; } = "";
    [SugarColumn(ColumnName = "code")] public string Code { get; set; } = "";
    [SugarColumn(ColumnName = "description")] public string Description { get; set; } = "";
    [SugarColumn(ColumnName = "active")] public int Active { get; set; } = 1;
}
[SugarTable("member_positions")]
internal sealed class TnMemberPosition : ITenantRow
{
    [SugarColumn(ColumnName = "t", IsPrimaryKey = true)] public string Tenant { get; set; } = "";
    [SugarColumn(ColumnName = "u", IsPrimaryKey = true)] public string User { get; set; } = "";
    [SugarColumn(ColumnName = "p", IsPrimaryKey = true)] public string Position { get; set; } = "";
}
[SugarTable("tokens")]
internal sealed class TnToken
{
    [SugarColumn(ColumnName = "digest", IsPrimaryKey = true)] public string Digest { get; set; } = "";
    [SugarColumn(ColumnName = "kind")] public string Kind { get; set; } = "";
    [SugarColumn(ColumnName = "t", IsNullable = true)] public string? Tenant { get; set; }
    [SugarColumn(ColumnName = "email")] public string Email { get; set; } = "";
    [SugarColumn(ColumnName = "u", IsNullable = true)] public string? User { get; set; }
    [SugarColumn(ColumnName = "expires")] public long Expires { get; set; }
}
[SugarTable("invitations")]
internal sealed class TnInvitation : ITenantRow
{
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true)] public string Id { get; set; } = "";
    [SugarColumn(ColumnName = "t")] public string Tenant { get; set; } = "";
    [SugarColumn(ColumnName = "email")] public string Email { get; set; } = "";
    [SugarColumn(ColumnName = "digest")] public string Digest { get; set; } = "";
    [SugarColumn(ColumnName = "created")] public long Created { get; set; }
    [SugarColumn(ColumnName = "expires")] public long Expires { get; set; }
    [SugarColumn(ColumnName = "status")] public string Status { get; set; } = "pending";
    [SugarColumn(ColumnName = "closed", IsNullable = true)] public long? Closed { get; set; }
}

internal static class TnOrm
{
    /// <summary>将一组命名字段组装为按键访问的结果行。</summary>
    /// <param name="values">参与构造结果行的命名字段集合。</param>
    /// <returns>按字段名映射的结果行。</returns>
    public static Dictionary<string, object?> Row(params (string Key, object? Value)[] values)
        => values.ToDictionary(x => x.Key, x => x.Value, StringComparer.Ordinal);
    /// <summary>用逗号拼接条目；结果为空时返回 null。</summary>
    /// <param name="items">当前页记录或待转换元素。</param>
    /// <returns>拼接结果，无条目或结果为空时为 null。</returns>
    public static string? Csv(IEnumerable<string> items)
    {
        var value = string.Join(',', items);
        return value.Length == 0 ? null : value;
    }
    /// <summary>新增或更新平台租户的启用标志。</summary>
    /// <param name="db">沿用当前操作所绑定连接的 SqlSugar 客户端。</param>
    /// <param name="tenant">路由或已校验上下文中的租户标识，限定本次数据范围。</param>
    /// <param name="enabled">功能或记录的启用标记。</param>
    public static void SetTenantEnabled(SqlSugarClient db, string tenant, int enabled)
    {
        if (db.Updateable<TnPlatformTenant>().SetColumns(x => x.Enabled == enabled).Where(x => x.Tenant == tenant).ExecuteCommand() == 0
            && !db.Queryable<TnPlatformTenant>().Any(x => x.Tenant == tenant))
            db.Insertable(new TnPlatformTenant { Tenant = tenant, Enabled = enabled }).ExecuteCommand();
    }
}
