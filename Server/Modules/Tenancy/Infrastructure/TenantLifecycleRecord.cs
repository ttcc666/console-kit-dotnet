using SqlSugar;

namespace ConsoleKit.Tenancy;

// 映射租户生命周期记录，保存状态与访问限制所需的信息。
[SugarTable("tenant_lifecycle")]
internal sealed class TenantLifecycleRecord
{
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true)] public long Id { get; set; }
    [SugarColumn(ColumnName = "t", Length = 40)] public string Tenant { get; set; } = "";
    [SugarColumn(ColumnName = "state", Length = 12)] public string State { get; set; } = "";
    [SugarColumn(ColumnName = "plan", Length = 40)] public string Plan { get; set; } = "";
    [SugarColumn(ColumnName = "max_members", IsNullable = true)] public int? MaxMembers { get; set; }
    [SugarColumn(ColumnName = "expires_at", IsNullable = true)] public long? ExpiresAt { get; set; }
    [SugarColumn(ColumnName = "owner_email", Length = 254, IsNullable = true)] public string? OwnerEmail { get; set; }
    [SugarColumn(ColumnName = "invite_digest", Length = 64, IsNullable = true)] public string? InviteDigest { get; set; }
    [SugarColumn(ColumnName = "invite_expires_at", IsNullable = true)] public long? InviteExpiresAt { get; set; }
    [SugarColumn(ColumnName = "claimed_by", Length = 64, IsNullable = true)] public string? ClaimedBy { get; set; }
    [SugarColumn(ColumnName = "created_at")] public long CreatedAt { get; set; }
    [SugarColumn(ColumnName = "updated_at")] public long UpdatedAt { get; set; }
    [SugarColumn(ColumnName = "archived_at", IsNullable = true)] public long? ArchivedAt { get; set; }
    [SugarColumn(ColumnName = "archived_from", Length = 12, IsNullable = true)] public string? ArchivedFrom { get; set; }
    [SugarColumn(ColumnName = "resume_enabled", IsNullable = true)] public int? ResumeEnabled { get; set; }
}
