using SqlSugar;

namespace ConsoleKit.Identity;

// 映射身份模块使用的账号、会话及安全记录。
// Explicit column mapping preserves the existing SQLite / PostgreSQL schema.
[SugarTable("accounts")]
sealed class AccountRow
{
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true)] public string Id { get; set; } = "";
    [SugarColumn(ColumnName = "email")] public string Email { get; set; } = "";
    [SugarColumn(ColumnName = "hash")] public string Hash { get; set; } = "";
    [SugarColumn(ColumnName = "version")] public long Version { get; set; }
}

[SugarTable("identities")]
sealed class FederatedIdentityRow
{
    [SugarColumn(ColumnName = "issuer", IsPrimaryKey = true)] public string Issuer { get; set; } = "";
    [SugarColumn(ColumnName = "subject", IsPrimaryKey = true)] public string Subject { get; set; } = "";
    [SugarColumn(ColumnName = "u")] public string UserId { get; set; } = "";
}

[SugarTable("tokens")]
sealed class IdentityTokenRow
{
    [SugarColumn(ColumnName = "digest", IsPrimaryKey = true)] public string Digest { get; set; } = "";
    [SugarColumn(ColumnName = "kind")] public string Kind { get; set; } = "";
    [SugarColumn(ColumnName = "t", IsNullable = true)] public string? Tenant { get; set; }
    [SugarColumn(ColumnName = "email")] public string Email { get; set; } = "";
    [SugarColumn(ColumnName = "u", IsNullable = true)] public string? UserId { get; set; }
    [SugarColumn(ColumnName = "expires")] public long Expires { get; set; }
}

[SugarTable("auth_sessions")]
sealed class AuthSessionRow
{
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true)] public string Id { get; set; } = "";
    [SugarColumn(ColumnName = "u")] public string UserId { get; set; } = "";
    [SugarColumn(ColumnName = "version")] public long Version { get; set; }
    [SugarColumn(ColumnName = "client")] public string Client { get; set; } = "";
    [SugarColumn(ColumnName = "created_at")] public long CreatedAt { get; set; }
    [SugarColumn(ColumnName = "last_seen_at")] public long LastSeenAt { get; set; }
    [SugarColumn(ColumnName = "expires_at")] public long ExpiresAt { get; set; }
    [SugarColumn(ColumnName = "revoked_at", IsNullable = true)] public long? RevokedAt { get; set; }
}

[SugarTable("mfa_factors")]
sealed class MfaFactorRow
{
    [SugarColumn(ColumnName = "u", IsPrimaryKey = true)] public string UserId { get; set; } = "";
    [SugarColumn(ColumnName = "secret")] public string Secret { get; set; } = "";
    [SugarColumn(ColumnName = "last_step")] public long LastStep { get; set; }
}
[SugarTable("mfa_pending")]
sealed class MfaPendingRow
{
    [SugarColumn(ColumnName = "u", IsPrimaryKey = true)] public string UserId { get; set; } = "";
    [SugarColumn(ColumnName = "session_digest")] public string SessionDigest { get; set; } = "";
    [SugarColumn(ColumnName = "secret")] public string Secret { get; set; } = "";
    [SugarColumn(ColumnName = "expires")] public long Expires { get; set; }
}
[SugarTable("mfa_attempts")]
sealed class MfaAttemptRow
{
    [SugarColumn(ColumnName = "u", IsPrimaryKey = true)] public string UserId { get; set; } = "";
    [SugarColumn(ColumnName = "window_start")] public long WindowStart { get; set; }
    [SugarColumn(ColumnName = "attempts")] public int Attempts { get; set; }
}
[SugarTable("mfa_recovery")]
sealed class MfaRecoveryRow
{
    [SugarColumn(ColumnName = "u", IsPrimaryKey = true)] public string UserId { get; set; } = "";
    [SugarColumn(ColumnName = "digest", IsPrimaryKey = true)] public string Digest { get; set; } = "";
}

[SugarTable("members")]
sealed class TenantMembershipRow
{
    [SugarColumn(ColumnName = "t", IsPrimaryKey = true)] public string Tenant { get; set; } = "";
    [SugarColumn(ColumnName = "u", IsPrimaryKey = true)] public string UserId { get; set; } = "";
    [SugarColumn(ColumnName = "owner")] public int Owner { get; set; }
    [SugarColumn(ColumnName = "active")] public int Active { get; set; }
    [SugarColumn(ColumnName = "department", IsNullable = true)] public string? Department { get; set; }
}
[SugarTable("tenants")]
sealed class TenantRow
{
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true)] public string Id { get; set; } = "";
    [SugarColumn(ColumnName = "name")] public string Name { get; set; } = "";
}
[SugarTable("platform_tenants")]
sealed class PlatformTenantRow
{
    [SugarColumn(ColumnName = "t", IsPrimaryKey = true)] public string Tenant { get; set; } = "";
    [SugarColumn(ColumnName = "enabled")] public int Enabled { get; set; }
}
[SugarTable("platform_admins")]
sealed class PlatformAdminRow
{
    [SugarColumn(ColumnName = "u", IsPrimaryKey = true)] public string UserId { get; set; } = "";
}

[SugarTable("account_profiles")]
internal sealed class AccountProfileRow
{
    [SugarColumn(ColumnName = "u", IsPrimaryKey = true, Length = 80)] public string UserId { get; set; } = "";
    [SugarColumn(ColumnName = "display_name", IsNullable = true, Length = 80)] public string? DisplayName { get; set; }
    [SugarColumn(ColumnName = "phone", IsNullable = true, Length = 32)] public string? Phone { get; set; }
    [SugarColumn(ColumnName = "avatar_url", IsNullable = true, Length = 300)] public string? AvatarUrl { get; set; }
    [SugarColumn(ColumnName = "updated_at")] public long UpdatedAt { get; set; }
}

[SugarTable("platform_security_settings")]
sealed class PlatformSecuritySettingRow
{
    [SugarColumn(ColumnName = "setting_key", IsPrimaryKey = true, Length = 64)] public string SettingKey { get; set; } = "";
    [SugarColumn(ColumnName = "setting_value", Length = 256)] public string SettingValue { get; set; } = "";
    [SugarColumn(ColumnName = "updated_at")] public long UpdatedAt { get; set; }
    [SugarColumn(ColumnName = "updated_by", IsNullable = true, Length = 64)] public string? UpdatedBy { get; set; }
}
