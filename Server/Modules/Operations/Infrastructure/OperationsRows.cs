using SqlSugar;

namespace ConsoleKit.Operations;

// 映射运营查询需要的任务、审计、成员和收件箱数据。
[SugarTable("audit")]
internal sealed class OpsAuditRow : ITenantRow
{
    [SugarColumn(ColumnName = "seq", IsPrimaryKey = true)] public long Id { get; set; }
    [SugarColumn(ColumnName = "t", IsNullable = true)] public string? Tenant { get; set; }
    [SugarColumn(ColumnName = "actor", IsNullable = true)] public string? Actor { get; set; }
    [SugarColumn(ColumnName = "action")] public string Action { get; set; } = "";
    [SugarColumn(ColumnName = "target", IsNullable = true)] public string? Target { get; set; }
    [SugarColumn(ColumnName = "at")] public long At { get; set; }
}
[SugarTable("audit_details")]
internal sealed class OpsAuditDetailRow
{
    [SugarColumn(ColumnName = "seq", IsPrimaryKey = true)] public long Id { get; set; }
    [SugarColumn(ColumnName = "before_json", IsNullable = true)] public string? Before { get; set; }
    [SugarColumn(ColumnName = "after_json", IsNullable = true)] public string? After { get; set; }
}
[SugarTable("audit_ip_meta")]
internal sealed class OpsAuditIpRow
{
    [SugarColumn(ColumnName = "seq", IsPrimaryKey = true)] public long Id { get; set; }
    [SugarColumn(ColumnName = "ip", IsNullable = true, Length = 64)] public string? Ip { get; set; }
    [SugarColumn(ColumnName = "ip_location", IsNullable = true, Length = 120)] public string? IpLocation { get; set; }
}
[SugarTable("jobs")]
internal sealed class OpsJobRow : ITenantRow
{
    [SugarColumn(ColumnName = "t", IsPrimaryKey = true)] public string Tenant { get; set; } = "";
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true)] public string Id { get; set; } = "";
    [SugarColumn(ColumnName = "u")] public string? Recipient { get; set; }
    [SugarColumn(ColumnName = "name")] public string Name { get; set; } = "";
    [SugarColumn(ColumnName = "body")] public string Body { get; set; } = "";
    [SugarColumn(ColumnName = "minutes")] public int Minutes { get; set; }
    [SugarColumn(ColumnName = "due")] public long Due { get; set; }
    [SugarColumn(ColumnName = "enabled")] public int Enabled { get; set; }
}
[SugarTable("job_runs")]
internal sealed class OpsJobRunRow : ITenantRow
{
    [SugarColumn(ColumnName = "t", IsPrimaryKey = true)] public string Tenant { get; set; } = "";
    [SugarColumn(ColumnName = "job", IsPrimaryKey = true)] public string Job { get; set; } = "";
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true)] public string Id { get; set; } = "";
    [SugarColumn(ColumnName = "source")] public string Source { get; set; } = "";
    [SugarColumn(ColumnName = "status")] public string Status { get; set; } = "";
    [SugarColumn(ColumnName = "created")] public long Created { get; set; }
    [SugarColumn(ColumnName = "started", IsNullable = true)] public long? Started { get; set; }
    [SugarColumn(ColumnName = "finished", IsNullable = true)] public long? Finished { get; set; }
    [SugarColumn(ColumnName = "error", IsNullable = true)] public string? Error { get; set; }
    [SugarColumn(ColumnName = "actor", IsNullable = true)] public string? Actor { get; set; }
    [SugarColumn(ColumnName = "retry_of", IsNullable = true)] public string? RetryOf { get; set; }
}
[SugarTable("job_alerts")]
internal sealed class OpsJobAlertRow
{
    [SugarColumn(ColumnName = "t", IsPrimaryKey = true)] public string Tenant { get; set; } = "";
    [SugarColumn(ColumnName = "job", IsPrimaryKey = true)] public string Job { get; set; } = "";
    [SugarColumn(ColumnName = "run", IsPrimaryKey = true)] public string Run { get; set; } = "";
    [SugarColumn(ColumnName = "created")] public long Created { get; set; }
    [SugarColumn(ColumnName = "message")] public string Message { get; set; } = "";
}
[SugarTable("inbox")]
internal sealed class OpsInboxRow : ITenantRow
{
    [SugarColumn(ColumnName = "t", IsPrimaryKey = true)] public string Tenant { get; set; } = "";
    [SugarColumn(ColumnName = "u", IsPrimaryKey = true)] public string User { get; set; } = "";
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true)] public string Id { get; set; } = "";
    [SugarColumn(ColumnName = "title")] public string Title { get; set; } = "";
    [SugarColumn(ColumnName = "body")] public string Body { get; set; } = "";
    [SugarColumn(ColumnName = "at")] public long At { get; set; }
    [SugarColumn(ColumnName = "seen")] public int Seen { get; set; }
}
[SugarTable("inbox_read_receipts")]
internal sealed class OpsInboxReadReceiptRow : ITenantRow
{
    [SugarColumn(ColumnName = "t", IsPrimaryKey = true, Length = 120)] public string Tenant { get; set; } = "";
    [SugarColumn(ColumnName = "u", IsPrimaryKey = true, Length = 80)] public string User { get; set; } = "";
    [SugarColumn(ColumnName = "inbox_id", IsPrimaryKey = true, Length = 64)] public string InboxId { get; set; } = "";
    [SugarColumn(ColumnName = "read_at")] public long ReadAt { get; set; }
}
[SugarTable("job_alert_configs")]
internal sealed class OpsJobAlertConfigRow : ITenantRow
{
    [SugarColumn(ColumnName = "t", IsPrimaryKey = true, Length = 120)] public string Tenant { get; set; } = "";
    [SugarColumn(ColumnName = "job", IsPrimaryKey = true, Length = 64)] public string Job { get; set; } = "";
    [SugarColumn(ColumnName = "alert_email", IsNullable = true, Length = 160)] public string? AlertEmail { get; set; }
}
[SugarTable("accounts")]
internal sealed class OpsAccountRow
{
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true)] public string Id { get; set; } = "";
    [SugarColumn(ColumnName = "email")] public string Email { get; set; } = "";
    [SugarColumn(ColumnName = "version")] public long Version { get; set; }
}
[SugarTable("members")]
internal sealed class OpsMemberRow : ITenantRow
{
    [SugarColumn(ColumnName = "t", IsPrimaryKey = true)] public string Tenant { get; set; } = "";
    [SugarColumn(ColumnName = "u", IsPrimaryKey = true)] public string User { get; set; } = "";
    [SugarColumn(ColumnName = "active")] public int Active { get; set; }
    [SugarColumn(ColumnName = "owner")] public int Owner { get; set; }
    [SugarColumn(ColumnName = "department", IsNullable = true)] public string? Department { get; set; }
}
[SugarTable("roles")]
internal sealed class OpsRoleRow : ITenantRow
{
    [SugarColumn(ColumnName = "t", IsPrimaryKey = true)] public string Tenant { get; set; } = "";
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true)] public string Id { get; set; } = "";
    [SugarColumn(ColumnName = "name")] public string Name { get; set; } = "";
    [SugarColumn(ColumnName = "grants")] public string Grants { get; set; } = "";
}
[SugarTable("role_data_scopes")]
internal sealed class OpsRoleScopeRow
{
    [SugarColumn(ColumnName = "t")] public string Tenant { get; set; } = "";
    [SugarColumn(ColumnName = "r")] public string Role { get; set; } = "";
    [SugarColumn(ColumnName = "scope")] public string Scope { get; set; } = "";
}
[SugarTable("role_scope_departments")]
internal sealed class OpsRoleScopeDepartmentRow : ITenantRow
{
    [SugarColumn(ColumnName = "t")] public string Tenant { get; set; } = "";
    [SugarColumn(ColumnName = "r")] public string Role { get; set; } = "";
    [SugarColumn(ColumnName = "department")] public string Department { get; set; } = "";
}
[SugarTable("member_roles")]
internal sealed class OpsMemberRoleRow : ITenantRow
{
    [SugarColumn(ColumnName = "t")] public string Tenant { get; set; } = "";
    [SugarColumn(ColumnName = "u")] public string User { get; set; } = "";
    [SugarColumn(ColumnName = "r")] public string Role { get; set; } = "";
}
[SugarTable("member_positions")]
internal sealed class OpsMemberPositionRow : ITenantRow
{
    [SugarColumn(ColumnName = "t")] public string Tenant { get; set; } = "";
    [SugarColumn(ColumnName = "u")] public string User { get; set; } = "";
    [SugarColumn(ColumnName = "p")] public string Position { get; set; } = "";
}
[SugarTable("platform_tenants")]
internal sealed class OpsPlatformTenantRow
{
    [SugarColumn(ColumnName = "t")] public string Tenant { get; set; } = "";
    [SugarColumn(ColumnName = "enabled")] public int Enabled { get; set; }
}
[SugarTable("tenant_lifecycle")]
internal sealed class OpsLifecycleRow
{
    [SugarColumn(ColumnName = "t")] public string Tenant { get; set; } = "";
    [SugarColumn(ColumnName = "state")] public string State { get; set; } = "";
    [SugarColumn(ColumnName = "expires_at", IsNullable = true)] public long? Expires { get; set; }
}
[SugarTable("tokens")]
internal sealed class OpsTokenRow
{
    [SugarColumn(ColumnName = "expires")] public long Expires { get; set; }
}
internal static class OpsRows
{
    /// <summary>将对象公开属性转换为按原属性名索引的字段字典。</summary>
    /// <param name="fields">需要投影为命名字段的对象。</param>
    /// <returns>按属性名索引的字段字典。</returns>
    public static Dictionary<string, object?> Dict(object fields)
        => fields.GetType().GetProperties().ToDictionary(x => x.Name, x => x.GetValue(fields), StringComparer.Ordinal);
}
