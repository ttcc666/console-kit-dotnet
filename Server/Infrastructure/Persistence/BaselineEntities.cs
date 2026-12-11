using SqlSugar;

namespace ConsoleKit.Infrastructure.Persistence;

// 这些实体描述已经发布的首版数据库结构，后续业务映射可以独立演进。
// Immutable entities for the first migration only. Application persistence rows
// can evolve without changing what the issued version-1 migration provisions.
// SQLSugar mapping drives table/column names and data types. Supplemental rules
// preserve historical FKs, CHECKs, defaults, and SQLite/PostgreSQL semantics.

[SugarTable("accounts")]
internal sealed class AccountsV1
{
    [SugarColumn(ColumnName = "id", ColumnDataType = "TEXT", IsNullable = true, IsPrimaryKey = true)]
    [ColumnRule("PRIMARY KEY")]
    public string? Id { get; set; }
    [SugarColumn(ColumnName = "email", ColumnDataType = "TEXT", IsNullable = false)]
    [ColumnRule("UNIQUE COLLATE NOCASE")]
    public string Email { get; set; } = "";
    [SugarColumn(ColumnName = "hash", ColumnDataType = "TEXT", IsNullable = false)]
    public string Hash { get; set; } = "";
    [SugarColumn(ColumnName = "version", ColumnDataType = "BIGINT", IsNullable = false)]
    [ColumnRule("DEFAULT 0")]
    public long Version { get; set; }
}

[SugarTable("tenants")]
internal sealed class TenantsV1
{
    [SugarColumn(ColumnName = "id", ColumnDataType = "TEXT", IsNullable = true, IsPrimaryKey = true)]
    [ColumnRule("PRIMARY KEY")]
    public string? Id { get; set; }
    [SugarColumn(ColumnName = "name", ColumnDataType = "TEXT", IsNullable = false)]
    public string Name { get; set; } = "";
}

[SugarTable("platform_tenants")]
internal sealed class PlatformTenantsV1
{
    [SugarColumn(ColumnName = "t", ColumnDataType = "TEXT", IsNullable = true, IsPrimaryKey = true)]
    [ColumnRule("PRIMARY KEY REFERENCES tenants(id)")]
    public string? T { get; set; }
    [SugarColumn(ColumnName = "enabled", ColumnDataType = "INTEGER", IsNullable = false)]
    [ColumnRule("DEFAULT 1")]
    public int Enabled { get; set; }
}

[SugarTable("members")]
[TableRule("PRIMARY KEY(t,u)")]
internal sealed class MembersV1
{
    [SugarColumn(ColumnName = "t", ColumnDataType = "TEXT", IsNullable = true)]
    [ColumnRule("REFERENCES tenants(id)")]
    public string? T { get; set; }
    [SugarColumn(ColumnName = "u", ColumnDataType = "TEXT", IsNullable = true)]
    [ColumnRule("REFERENCES accounts(id)")]
    public string? U { get; set; }
    [SugarColumn(ColumnName = "owner", ColumnDataType = "INTEGER", IsNullable = false)]
    [ColumnRule("DEFAULT 0")]
    public int Owner { get; set; }
    [SugarColumn(ColumnName = "active", ColumnDataType = "INTEGER", IsNullable = false)]
    [ColumnRule("DEFAULT 1")]
    public int Active { get; set; }
    [SugarColumn(ColumnName = "department", ColumnDataType = "TEXT", IsNullable = true)]
    public string? Department { get; set; }
}

[SugarTable("roles")]
[TableRule("PRIMARY KEY(t,id)")]
[TableRule("UNIQUE(t,name)")]
internal sealed class RolesV1
{
    [SugarColumn(ColumnName = "t", ColumnDataType = "TEXT", IsNullable = true)]
    [ColumnRule("REFERENCES tenants(id)")]
    public string? T { get; set; }
    [SugarColumn(ColumnName = "id", ColumnDataType = "TEXT", IsNullable = false)]
    public string Id { get; set; } = "";
    [SugarColumn(ColumnName = "name", ColumnDataType = "TEXT", IsNullable = false)]
    public string Name { get; set; } = "";
    [SugarColumn(ColumnName = "grants", ColumnDataType = "TEXT", IsNullable = false)]
    public string Grants { get; set; } = "";
}

[SugarTable("member_roles")]
[TableRule("PRIMARY KEY(t,u,r)")]
[TableRule("FOREIGN KEY(t,u) REFERENCES members(t,u)")]
[TableRule("FOREIGN KEY(t,r) REFERENCES roles(t,id) ON DELETE CASCADE")]
internal sealed class MemberRolesV1
{
    [SugarColumn(ColumnName = "t", ColumnDataType = "TEXT", IsNullable = false)]
    public string T { get; set; } = "";
    [SugarColumn(ColumnName = "u", ColumnDataType = "TEXT", IsNullable = false)]
    public string U { get; set; } = "";
    [SugarColumn(ColumnName = "r", ColumnDataType = "TEXT", IsNullable = false)]
    public string R { get; set; } = "";
}

[SugarTable("departments")]
[TableRule("PRIMARY KEY(t,id)")]
[TableRule("UNIQUE(t,name)")]
internal sealed class DepartmentsV1
{
    [SugarColumn(ColumnName = "t", ColumnDataType = "TEXT", IsNullable = false)]
    [ColumnRule("REFERENCES tenants(id)")]
    public string T { get; set; } = "";
    [SugarColumn(ColumnName = "id", ColumnDataType = "TEXT", IsNullable = false)]
    public string Id { get; set; } = "";
    [SugarColumn(ColumnName = "name", ColumnDataType = "TEXT", IsNullable = false)]
    public string Name { get; set; } = "";
    [SugarColumn(ColumnName = "parent_id", ColumnDataType = "TEXT", IsNullable = true)]
    public string? ParentId { get; set; }
}

[SugarTable("dictionary_entries")]
[TableRule("PRIMARY KEY(t,id)")]
[TableRule("UNIQUE(t,name)")]
internal sealed class DictionaryEntriesV1
{
    [SugarColumn(ColumnName = "t", ColumnDataType = "TEXT", IsNullable = false)]
    [ColumnRule("REFERENCES tenants(id)")]
    public string T { get; set; } = "";
    [SugarColumn(ColumnName = "id", ColumnDataType = "TEXT", IsNullable = false)]
    public string Id { get; set; } = "";
    [SugarColumn(ColumnName = "name", ColumnDataType = "TEXT", IsNullable = false)]
    public string Name { get; set; } = "";
    [SugarColumn(ColumnName = "entry_group", ColumnDataType = "TEXT", IsNullable = false)]
    public string EntryGroup { get; set; } = "";
    [SugarColumn(ColumnName = "entry_key", ColumnDataType = "TEXT", IsNullable = false)]
    public string EntryKey { get; set; } = "";
    [SugarColumn(ColumnName = "label", ColumnDataType = "TEXT", IsNullable = false)]
    public string Label { get; set; } = "";
    [SugarColumn(ColumnName = "active", ColumnDataType = "INTEGER", IsNullable = false)]
    public int Active { get; set; } = 1;
}

[SugarTable("config_entries")]
[TableRule("PRIMARY KEY(t,id)")]
[TableRule("UNIQUE(t,name)")]
internal sealed class ConfigEntriesV1
{
    [SugarColumn(ColumnName = "t", ColumnDataType = "TEXT", IsNullable = false)]
    [ColumnRule("REFERENCES tenants(id)")]
    public string T { get; set; } = "";
    [SugarColumn(ColumnName = "id", ColumnDataType = "TEXT", IsNullable = false)]
    public string Id { get; set; } = "";
    [SugarColumn(ColumnName = "name", ColumnDataType = "TEXT", IsNullable = false)]
    public string Name { get; set; } = "";
    [SugarColumn(ColumnName = "value", ColumnDataType = "TEXT", IsNullable = false)]
    public string Value { get; set; } = "";
}

[SugarTable("inbox")]
[TableRule("PRIMARY KEY(t,u,id)")]
[TableRule("FOREIGN KEY(t,u) REFERENCES members(t,u)")]
internal sealed class InboxV1
{
    [SugarColumn(ColumnName = "t", ColumnDataType = "TEXT", IsNullable = false)]
    public string T { get; set; } = "";
    [SugarColumn(ColumnName = "u", ColumnDataType = "TEXT", IsNullable = false)]
    public string U { get; set; } = "";
    [SugarColumn(ColumnName = "id", ColumnDataType = "TEXT", IsNullable = false)]
    public string Id { get; set; } = "";
    [SugarColumn(ColumnName = "title", ColumnDataType = "TEXT", IsNullable = false)]
    public string Title { get; set; } = "";
    [SugarColumn(ColumnName = "body", ColumnDataType = "TEXT", IsNullable = false)]
    public string Body { get; set; } = "";
    [SugarColumn(ColumnName = "at", ColumnDataType = "BIGINT", IsNullable = false)]
    public long At { get; set; }
    [SugarColumn(ColumnName = "seen", ColumnDataType = "INTEGER", IsNullable = false)]
    [ColumnRule("DEFAULT 0")]
    public int Seen { get; set; }
}

[SugarTable("jobs")]
[TableRule("PRIMARY KEY(t,id)")]
[TableRule("FOREIGN KEY(t,u) REFERENCES members(t,u)")]
internal sealed class JobsV1
{
    [SugarColumn(ColumnName = "t", ColumnDataType = "TEXT", IsNullable = false)]
    public string T { get; set; } = "";
    [SugarColumn(ColumnName = "id", ColumnDataType = "TEXT", IsNullable = false)]
    public string Id { get; set; } = "";
    [SugarColumn(ColumnName = "u", ColumnDataType = "TEXT", IsNullable = true)]
    public string? U { get; set; }
    [SugarColumn(ColumnName = "name", ColumnDataType = "TEXT", IsNullable = false)]
    public string Name { get; set; } = "";
    [SugarColumn(ColumnName = "body", ColumnDataType = "TEXT", IsNullable = false)]
    public string Body { get; set; } = "";
    [SugarColumn(ColumnName = "minutes", ColumnDataType = "INTEGER", IsNullable = false)]
    [ColumnRule("CHECK(minutes>0)")]
    public int Minutes { get; set; }
    [SugarColumn(ColumnName = "due", ColumnDataType = "BIGINT", IsNullable = false)]
    public long Due { get; set; }
    [SugarColumn(ColumnName = "enabled", ColumnDataType = "INTEGER", IsNullable = false)]
    public int Enabled { get; set; }
}

[SugarTable("audit")]
internal sealed class AuditV1
{
    [SugarColumn(ColumnName = "seq", ColumnDataType = "BIGINT", IsNullable = false, IsPrimaryKey = true)]
    [ColumnRule("PRIMARY KEY")]
    public long Seq { get; set; }
    [SugarColumn(ColumnName = "t", ColumnDataType = "TEXT", IsNullable = true)]
    public string? T { get; set; }
    [SugarColumn(ColumnName = "actor", ColumnDataType = "TEXT", IsNullable = true)]
    public string? Actor { get; set; }
    [SugarColumn(ColumnName = "action", ColumnDataType = "TEXT", IsNullable = false)]
    public string Action { get; set; } = "";
    [SugarColumn(ColumnName = "target", ColumnDataType = "TEXT", IsNullable = true)]
    public string? Target { get; set; }
    [SugarColumn(ColumnName = "at", ColumnDataType = "BIGINT", IsNullable = false)]
    public long At { get; set; }
}

[SugarTable("tokens")]
internal sealed class TokensV1
{
    [SugarColumn(ColumnName = "digest", ColumnDataType = "TEXT", IsNullable = true, IsPrimaryKey = true)]
    [ColumnRule("PRIMARY KEY")]
    public string? Digest { get; set; }
    [SugarColumn(ColumnName = "kind", ColumnDataType = "TEXT", IsNullable = false)]
    public string Kind { get; set; } = "";
    [SugarColumn(ColumnName = "t", ColumnDataType = "TEXT", IsNullable = true)]
    public string? T { get; set; }
    [SugarColumn(ColumnName = "email", ColumnDataType = "TEXT", IsNullable = false)]
    public string Email { get; set; } = "";
    [SugarColumn(ColumnName = "u", ColumnDataType = "TEXT", IsNullable = true)]
    public string? U { get; set; }
    [SugarColumn(ColumnName = "expires", ColumnDataType = "BIGINT", IsNullable = false)]
    public long Expires { get; set; }
}

[SugarTable("identities")]
[TableRule("PRIMARY KEY(issuer,subject)")]
[TableRule("UNIQUE(issuer,u)")]
internal sealed class IdentitiesV1
{
    [SugarColumn(ColumnName = "issuer", ColumnDataType = "TEXT", IsNullable = false)]
    public string Issuer { get; set; } = "";
    [SugarColumn(ColumnName = "subject", ColumnDataType = "TEXT", IsNullable = false)]
    public string Subject { get; set; } = "";
    [SugarColumn(ColumnName = "u", ColumnDataType = "TEXT", IsNullable = false)]
    [ColumnRule("REFERENCES accounts(id)")]
    public string U { get; set; } = "";
}

[SugarTable("platform_admins")]
internal sealed class PlatformAdminsV1
{
    [SugarColumn(ColumnName = "u", ColumnDataType = "TEXT", IsNullable = true, IsPrimaryKey = true)]
    [ColumnRule("PRIMARY KEY REFERENCES accounts(id)")]
    public string? U { get; set; }
}

[SugarTable("mfa_factors")]
internal sealed class MfaFactorsV1
{
    [SugarColumn(ColumnName = "u", ColumnDataType = "TEXT", IsNullable = true, IsPrimaryKey = true)]
    [ColumnRule("PRIMARY KEY REFERENCES accounts(id)")]
    public string? U { get; set; }
    [SugarColumn(ColumnName = "secret", ColumnDataType = "TEXT", IsNullable = false)]
    public string Secret { get; set; } = "";
    [SugarColumn(ColumnName = "last_step", ColumnDataType = "BIGINT", IsNullable = false)]
    public long LastStep { get; set; }
}

[SugarTable("mfa_recovery")]
[TableRule("PRIMARY KEY(u,digest)")]
internal sealed class MfaRecoveryV1
{
    [SugarColumn(ColumnName = "u", ColumnDataType = "TEXT", IsNullable = false)]
    [ColumnRule("REFERENCES accounts(id)")]
    public string U { get; set; } = "";
    [SugarColumn(ColumnName = "digest", ColumnDataType = "TEXT", IsNullable = false)]
    public string Digest { get; set; } = "";
}

[SugarTable("mfa_pending")]
internal sealed class MfaPendingV1
{
    [SugarColumn(ColumnName = "u", ColumnDataType = "TEXT", IsNullable = true, IsPrimaryKey = true)]
    [ColumnRule("PRIMARY KEY REFERENCES accounts(id)")]
    public string? U { get; set; }
    [SugarColumn(ColumnName = "session_digest", ColumnDataType = "TEXT", IsNullable = false)]
    public string SessionDigest { get; set; } = "";
    [SugarColumn(ColumnName = "secret", ColumnDataType = "TEXT", IsNullable = false)]
    public string Secret { get; set; } = "";
    [SugarColumn(ColumnName = "expires", ColumnDataType = "BIGINT", IsNullable = false)]
    public long Expires { get; set; }
}

[SugarTable("mfa_attempts")]
internal sealed class MfaAttemptsV1
{
    [SugarColumn(ColumnName = "u", ColumnDataType = "TEXT", IsNullable = true, IsPrimaryKey = true)]
    [ColumnRule("PRIMARY KEY REFERENCES accounts(id)")]
    public string? U { get; set; }
    [SugarColumn(ColumnName = "window_start", ColumnDataType = "BIGINT", IsNullable = false)]
    public long WindowStart { get; set; }
    [SugarColumn(ColumnName = "attempts", ColumnDataType = "INTEGER", IsNullable = false)]
    public int Attempts { get; set; }
}

[SugarTable("auth_sessions")]
internal sealed class AuthSessionsV1
{
    [SugarColumn(ColumnName = "id", ColumnDataType = "TEXT", IsNullable = false, IsPrimaryKey = true)]
    [ColumnRule("PRIMARY KEY")]
    public string Id { get; set; } = "";
    [SugarColumn(ColumnName = "u", ColumnDataType = "TEXT", IsNullable = false)]
    [ColumnRule("REFERENCES accounts(id)")]
    public string U { get; set; } = "";
    [SugarColumn(ColumnName = "version", ColumnDataType = "BIGINT", IsNullable = false)]
    public long Version { get; set; }
    [SugarColumn(ColumnName = "client", ColumnDataType = "TEXT", IsNullable = false)]
    public string Client { get; set; } = "";
    [SugarColumn(ColumnName = "created_at", ColumnDataType = "BIGINT", IsNullable = false)]
    public long CreatedAt { get; set; }
    [SugarColumn(ColumnName = "last_seen_at", ColumnDataType = "BIGINT", IsNullable = false)]
    public long LastSeenAt { get; set; }
    [SugarColumn(ColumnName = "expires_at", ColumnDataType = "BIGINT", IsNullable = false)]
    public long ExpiresAt { get; set; }
    [SugarColumn(ColumnName = "revoked_at", ColumnDataType = "BIGINT", IsNullable = true)]
    public long? RevokedAt { get; set; }
}

[SugarTable("audit_details")]
internal sealed class AuditDetailsV1
{
    [SugarColumn(ColumnName = "seq", ColumnDataType = "BIGINT", IsNullable = true, IsPrimaryKey = true)]
    [ColumnRule("PRIMARY KEY REFERENCES audit(seq) ON DELETE CASCADE")]
    public long? Seq { get; set; }
    [SugarColumn(ColumnName = "before_json", ColumnDataType = "TEXT", IsNullable = true)]
    public string? BeforeJson { get; set; }
    [SugarColumn(ColumnName = "after_json", ColumnDataType = "TEXT", IsNullable = true)]
    public string? AfterJson { get; set; }
}

[SugarTable("job_runs")]
[TableRule("PRIMARY KEY(t,job,id)")]
[TableRule("FOREIGN KEY(t,job) REFERENCES jobs(t,id)")]
[TableRule("UNIQUE(t,job,retry_of)")]
[TableRule("CHECK(source IN ('scheduled','manual','retry'))")]
[TableRule("CHECK(status IN ('queued','running','succeeded','failed'))")]
internal sealed class JobRunsV1
{
    [SugarColumn(ColumnName = "t", ColumnDataType = "TEXT", IsNullable = false)]
    public string T { get; set; } = "";
    [SugarColumn(ColumnName = "job", ColumnDataType = "TEXT", IsNullable = false)]
    public string Job { get; set; } = "";
    [SugarColumn(ColumnName = "id", ColumnDataType = "TEXT", IsNullable = false)]
    public string Id { get; set; } = "";
    [SugarColumn(ColumnName = "source", ColumnDataType = "TEXT", IsNullable = false)]
    public string Source { get; set; } = "";
    [SugarColumn(ColumnName = "status", ColumnDataType = "TEXT", IsNullable = false)]
    public string Status { get; set; } = "";
    [SugarColumn(ColumnName = "created", ColumnDataType = "BIGINT", IsNullable = false)]
    public long Created { get; set; }
    [SugarColumn(ColumnName = "started", ColumnDataType = "BIGINT", IsNullable = true)]
    public long? Started { get; set; }
    [SugarColumn(ColumnName = "finished", ColumnDataType = "BIGINT", IsNullable = true)]
    public long? Finished { get; set; }
    [SugarColumn(ColumnName = "error", ColumnDataType = "TEXT", IsNullable = true)]
    public string? Error { get; set; }
    [SugarColumn(ColumnName = "actor", ColumnDataType = "TEXT", IsNullable = true)]
    public string? Actor { get; set; }
    [SugarColumn(ColumnName = "retry_of", ColumnDataType = "TEXT", IsNullable = true)]
    public string? RetryOf { get; set; }
}

[SugarTable("job_alerts")]
[TableRule("PRIMARY KEY(t,job,run)")]
[TableRule("FOREIGN KEY(t,job,run) REFERENCES job_runs(t,job,id)")]
internal sealed class JobAlertsV1
{
    [SugarColumn(ColumnName = "t", ColumnDataType = "TEXT", IsNullable = false)]
    public string T { get; set; } = "";
    [SugarColumn(ColumnName = "job", ColumnDataType = "TEXT", IsNullable = false)]
    public string Job { get; set; } = "";
    [SugarColumn(ColumnName = "run", ColumnDataType = "TEXT", IsNullable = false)]
    public string Run { get; set; } = "";
    [SugarColumn(ColumnName = "created", ColumnDataType = "BIGINT", IsNullable = false)]
    public long Created { get; set; }
    [SugarColumn(ColumnName = "message", ColumnDataType = "TEXT", IsNullable = false)]
    public string Message { get; set; } = "";
}

[SugarTable("positions")]
[TableRule("PRIMARY KEY(t,id)")]
[TableRule("UNIQUE(t,code)")]
[TableRule("UNIQUE(t,name)")]
[TableRule("CHECK(active IN (0,1))")]
internal sealed class PositionsV1
{
    [SugarColumn(ColumnName = "t", ColumnDataType = "TEXT", IsNullable = false)]
    [ColumnRule("REFERENCES tenants(id)")]
    public string T { get; set; } = "";
    [SugarColumn(ColumnName = "id", ColumnDataType = "TEXT", IsNullable = false)]
    public string Id { get; set; } = "";
    [SugarColumn(ColumnName = "name", ColumnDataType = "TEXT", IsNullable = false)]
    public string Name { get; set; } = "";
    [SugarColumn(ColumnName = "code", ColumnDataType = "TEXT", IsNullable = false)]
    public string Code { get; set; } = "";
    [SugarColumn(ColumnName = "description", ColumnDataType = "TEXT", IsNullable = false)]
    public string Description { get; set; } = "";
    [SugarColumn(ColumnName = "active", ColumnDataType = "INTEGER", IsNullable = false)]
    public int Active { get; set; }
}

[SugarTable("member_positions")]
[TableRule("PRIMARY KEY(t,u,p)")]
[TableRule("FOREIGN KEY(t,u) REFERENCES members(t,u) ON DELETE CASCADE")]
[TableRule("FOREIGN KEY(t,p) REFERENCES positions(t,id)")]
internal sealed class MemberPositionsV1
{
    [SugarColumn(ColumnName = "t", ColumnDataType = "TEXT", IsNullable = false)]
    public string T { get; set; } = "";
    [SugarColumn(ColumnName = "u", ColumnDataType = "TEXT", IsNullable = false)]
    public string U { get; set; } = "";
    [SugarColumn(ColumnName = "p", ColumnDataType = "TEXT", IsNullable = false)]
    public string P { get; set; } = "";
}

[SugarTable("role_data_scopes")]
[TableRule("PRIMARY KEY(t,r)")]
[TableRule("FOREIGN KEY(t,r) REFERENCES roles(t,id) ON DELETE CASCADE")]
[TableRule("CHECK(scope IN ('all','own','department','subtree','custom'))")]
internal sealed class RoleDataScopesV1
{
    [SugarColumn(ColumnName = "t", ColumnDataType = "TEXT", IsNullable = false)]
    public string T { get; set; } = "";
    [SugarColumn(ColumnName = "r", ColumnDataType = "TEXT", IsNullable = false)]
    public string R { get; set; } = "";
    [SugarColumn(ColumnName = "scope", ColumnDataType = "TEXT", IsNullable = false)]
    public string Scope { get; set; } = "";
}

[SugarTable("role_scope_departments")]
[TableRule("PRIMARY KEY(t,r,department)")]
[TableRule("FOREIGN KEY(t,r) REFERENCES role_data_scopes(t,r) ON DELETE CASCADE")]
internal sealed class RoleScopeDepartmentsV1
{
    [SugarColumn(ColumnName = "t", ColumnDataType = "TEXT", IsNullable = false)]
    public string T { get; set; } = "";
    [SugarColumn(ColumnName = "r", ColumnDataType = "TEXT", IsNullable = false)]
    public string R { get; set; } = "";
    [SugarColumn(ColumnName = "department", ColumnDataType = "TEXT", IsNullable = false)]
    public string Department { get; set; } = "";
}

[SugarTable("invitations")]
internal sealed class InvitationsV1
{
    [SugarColumn(ColumnName = "id", ColumnDataType = "TEXT", IsNullable = true, IsPrimaryKey = true)]
    [ColumnRule("PRIMARY KEY")]
    public string? Id { get; set; }
    [SugarColumn(ColumnName = "t", ColumnDataType = "TEXT", IsNullable = false)]
    [ColumnRule("REFERENCES tenants(id)")]
    public string T { get; set; } = "";
    [SugarColumn(ColumnName = "email", ColumnDataType = "TEXT", IsNullable = false)]
    public string Email { get; set; } = "";
    [SugarColumn(ColumnName = "digest", ColumnDataType = "TEXT", IsNullable = false)]
    [ColumnRule("UNIQUE")]
    public string Digest { get; set; } = "";
    [SugarColumn(ColumnName = "created", ColumnDataType = "BIGINT", IsNullable = false)]
    public long Created { get; set; }
    [SugarColumn(ColumnName = "expires", ColumnDataType = "BIGINT", IsNullable = false)]
    public long Expires { get; set; }
    [SugarColumn(ColumnName = "status", ColumnDataType = "TEXT", IsNullable = false)]
    [ColumnRule("CHECK(status IN ('pending','accepted','revoked'))")]
    public string Status { get; set; } = "";
    [SugarColumn(ColumnName = "closed", ColumnDataType = "BIGINT", IsNullable = true)]
    public long? Closed { get; set; }
}

[SugarTable("config_versions")]
[TableRule("CHECK(action IN ('baseline','created','updated','rollback'))")]
[TableRule("PRIMARY KEY(t,id,version)")]
[TableRule("FOREIGN KEY(t,id) REFERENCES config_entries(t,id) ON DELETE CASCADE")]
internal sealed class ConfigVersionsV1
{
    [SugarColumn(ColumnName = "t", ColumnDataType = "TEXT", IsNullable = false)]
    public string T { get; set; } = "";
    [SugarColumn(ColumnName = "id", ColumnDataType = "TEXT", IsNullable = false)]
    public string Id { get; set; } = "";
    [SugarColumn(ColumnName = "version", ColumnDataType = "BIGINT", IsNullable = false)]
    [ColumnRule("CHECK(version>0)")]
    public long Version { get; set; }
    [SugarColumn(ColumnName = "name", ColumnDataType = "TEXT", IsNullable = false)]
    public string Name { get; set; } = "";
    [SugarColumn(ColumnName = "value", ColumnDataType = "TEXT", IsNullable = false)]
    public string Value { get; set; } = "";
    [SugarColumn(ColumnName = "at", ColumnDataType = "BIGINT", IsNullable = true)]
    public long? At { get; set; }
    [SugarColumn(ColumnName = "actor", ColumnDataType = "TEXT", IsNullable = true)]
    [ColumnRule("REFERENCES accounts(id) ON DELETE SET NULL")]
    public string? Actor { get; set; }
    [SugarColumn(ColumnName = "action", ColumnDataType = "TEXT", IsNullable = false)]
    public string Action { get; set; } = "";
    [SugarColumn(ColumnName = "source_version", ColumnDataType = "BIGINT", IsNullable = true)]
    public long? SourceVersion { get; set; }
}

[SugarTable("menu_nodes")]
[TableRule("PRIMARY KEY(t,id)")]
[TableRule("FOREIGN KEY(t,parent_id) REFERENCES menu_nodes(t,id) DEFERRABLE INITIALLY DEFERRED")]
[TableRule("CHECK(kind IN ('directory','menu','button'))")]
[TableRule("CHECK(visible IN (0,1))")]
[TableRule("CHECK((kind='directory' AND route_key IS NULL AND permission IS NULL) OR(kind='menu' AND route_key IS NOT NULL) OR(kind='button' AND parent_id IS NOT NULL AND route_key IS NOT NULL AND permission IS NOT NULL))")]
internal sealed class MenuNodesV1
{
    [SugarColumn(ColumnName = "t", ColumnDataType = "TEXT", IsNullable = false)]
    [ColumnRule("REFERENCES tenants(id)")]
    public string T { get; set; } = "";
    [SugarColumn(ColumnName = "id", ColumnDataType = "TEXT", IsNullable = false)]
    public string Id { get; set; } = "";
    [SugarColumn(ColumnName = "kind", ColumnDataType = "TEXT", IsNullable = false)]
    public string Kind { get; set; } = "";
    [SugarColumn(ColumnName = "label", ColumnDataType = "TEXT", IsNullable = false)]
    public string Label { get; set; } = "";
    [SugarColumn(ColumnName = "labels_json", ColumnDataType = "TEXT", IsNullable = true)]
    public string? LabelsJson { get; set; }
    [SugarColumn(ColumnName = "parent_id", ColumnDataType = "TEXT", IsNullable = true)]
    public string? ParentId { get; set; }
    [SugarColumn(ColumnName = "route_key", ColumnDataType = "TEXT", IsNullable = true)]
    public string? RouteKey { get; set; }
    [SugarColumn(ColumnName = "permission", ColumnDataType = "TEXT", IsNullable = true)]
    public string? Permission { get; set; }
    [SugarColumn(ColumnName = "sort_order", ColumnDataType = "INTEGER", IsNullable = false)]
    public int SortOrder { get; set; }
    [SugarColumn(ColumnName = "visible", ColumnDataType = "INTEGER", IsNullable = false)]
    public int Visible { get; set; }
}

[SugarTable("failure_events")]
internal sealed class FailureEventsV1
{
    [SugarColumn(ColumnName = "id", ColumnDataType = "TEXT", IsNullable = false, IsPrimaryKey = true)]
    [ColumnRule("PRIMARY KEY")]
    public string Id { get; set; } = "";
    [SugarColumn(ColumnName = "t", ColumnDataType = "TEXT", IsNullable = true)]
    [ColumnRule("REFERENCES tenants(id)")]
    public string? T { get; set; }
    [SugarColumn(ColumnName = "occurred_at", ColumnDataType = "BIGINT", IsNullable = false)]
    public long OccurredAt { get; set; }
    [SugarColumn(ColumnName = "level", ColumnDataType = "TEXT", IsNullable = false)]
    public string Level { get; set; } = "";
    [SugarColumn(ColumnName = "category", ColumnDataType = "TEXT", IsNullable = false)]
    public string Category { get; set; } = "";
    [SugarColumn(ColumnName = "event_name", ColumnDataType = "TEXT", IsNullable = false)]
    public string EventName { get; set; } = "";
    [SugarColumn(ColumnName = "trace_id", ColumnDataType = "TEXT", IsNullable = false)]
    public string TraceId { get; set; } = "";
    [SugarColumn(ColumnName = "route_pattern", ColumnDataType = "TEXT", IsNullable = false)]
    public string RoutePattern { get; set; } = "";
    [SugarColumn(ColumnName = "status_code", ColumnDataType = "INTEGER", IsNullable = false)]
    public int StatusCode { get; set; }
}

[SugarTable("announcements")]
[TableRule("PRIMARY KEY(t,id)")]
internal sealed class AnnouncementsV1
{
    [SugarColumn(ColumnName = "t", ColumnDataType = "TEXT", IsNullable = false)]
    [ColumnRule("REFERENCES tenants(id)")]
    public string T { get; set; } = "";
    [SugarColumn(ColumnName = "id", ColumnDataType = "TEXT", IsNullable = false)]
    public string Id { get; set; } = "";
    [SugarColumn(ColumnName = "title", ColumnDataType = "TEXT", IsNullable = false)]
    public string Title { get; set; } = "";
    [SugarColumn(ColumnName = "body", ColumnDataType = "TEXT", IsNullable = false)]
    public string Body { get; set; } = "";
    [SugarColumn(ColumnName = "author", ColumnDataType = "TEXT", IsNullable = true)]
    [ColumnRule("REFERENCES accounts(id)")]
    public string? Author { get; set; }
    [SugarColumn(ColumnName = "at", ColumnDataType = "BIGINT", IsNullable = false)]
    public long At { get; set; }
}

[SugarTable("file_assets")]
[TableRule("PRIMARY KEY(t,id)")]
internal sealed class FileAssetsV1
{
    [SugarColumn(ColumnName = "t", ColumnDataType = "TEXT", IsNullable = false)]
    [ColumnRule("REFERENCES tenants(id)")]
    public string T { get; set; } = "";
    [SugarColumn(ColumnName = "id", ColumnDataType = "TEXT", IsNullable = false)]
    public string Id { get; set; } = "";
    [SugarColumn(ColumnName = "provider", ColumnDataType = "TEXT", IsNullable = false)]
    public string Provider { get; set; } = "";
    [SugarColumn(ColumnName = "name", ColumnDataType = "TEXT", IsNullable = false)]
    public string Name { get; set; } = "";
    [SugarColumn(ColumnName = "bytes", ColumnDataType = "BIGINT", IsNullable = false)]
    [ColumnRule("CHECK(bytes>0)")]
    public long Bytes { get; set; }
    [SugarColumn(ColumnName = "created", ColumnDataType = "BIGINT", IsNullable = false)]
    public long Created { get; set; }
    [SugarColumn(ColumnName = "actor", ColumnDataType = "TEXT", IsNullable = false)]
    [ColumnRule("REFERENCES accounts(id)")]
    public string Actor { get; set; } = "";
    [SugarColumn(ColumnName = "state", ColumnDataType = "TEXT", IsNullable = false)]
    [ColumnRule("CHECK(state IN ('uploading','ready','deleting','failed'))")]
    public string State { get; set; } = "";
}

[SugarTable("integration_deliveries")]
[TableRule("PRIMARY KEY(t,channel,request_id)")]
internal sealed class IntegrationDeliveriesV1
{
    [SugarColumn(ColumnName = "t", ColumnDataType = "TEXT", IsNullable = false)]
    [ColumnRule("REFERENCES tenants(id)")]
    public string T { get; set; } = "";
    [SugarColumn(ColumnName = "channel", ColumnDataType = "TEXT", IsNullable = false)]
    public string Channel { get; set; } = "";
    [SugarColumn(ColumnName = "request_id", ColumnDataType = "TEXT", IsNullable = false)]
    public string RequestId { get; set; } = "";
    [SugarColumn(ColumnName = "actor", ColumnDataType = "TEXT", IsNullable = false)]
    [ColumnRule("REFERENCES accounts(id)")]
    public string Actor { get; set; } = "";
    [SugarColumn(ColumnName = "payload_hash", ColumnDataType = "TEXT", IsNullable = false)]
    public string PayloadHash { get; set; } = "";
    [SugarColumn(ColumnName = "status", ColumnDataType = "TEXT", IsNullable = false)]
    public string Status { get; set; } = "";
    [SugarColumn(ColumnName = "created", ColumnDataType = "BIGINT", IsNullable = false)]
    public long Created { get; set; }
    [SugarColumn(ColumnName = "finished", ColumnDataType = "BIGINT", IsNullable = true)]
    public long? Finished { get; set; }
}

[SugarTable("wechat_pay_intents")]
internal sealed class WechatPayIntentsV1
{
    [SugarColumn(ColumnName = "order_id", ColumnDataType = "TEXT", IsNullable = true, IsPrimaryKey = true)]
    [ColumnRule("PRIMARY KEY")]
    public string? OrderId { get; set; }
    [SugarColumn(ColumnName = "app_id", ColumnDataType = "TEXT", IsNullable = false)]
    public string AppId { get; set; } = "";
    [SugarColumn(ColumnName = "merchant_id", ColumnDataType = "TEXT", IsNullable = false)]
    public string MerchantId { get; set; } = "";
    [SugarColumn(ColumnName = "total", ColumnDataType = "BIGINT", IsNullable = false)]
    [ColumnRule("CHECK(total>0)")]
    public long Total { get; set; }
    [SugarColumn(ColumnName = "currency", ColumnDataType = "TEXT", IsNullable = false)]
    public string Currency { get; set; } = "";
    [SugarColumn(ColumnName = "intent_hash", ColumnDataType = "TEXT", IsNullable = false)]
    public string IntentHash { get; set; } = "";
    [SugarColumn(ColumnName = "status", ColumnDataType = "TEXT", IsNullable = false)]
    public string Status { get; set; } = "";
    [SugarColumn(ColumnName = "prepay_id", ColumnDataType = "TEXT", IsNullable = true)]
    public string? PrepayId { get; set; }
    [SugarColumn(ColumnName = "provider_id", ColumnDataType = "TEXT", IsNullable = true)]
    [ColumnRule("UNIQUE")]
    public string? ProviderId { get; set; }
    [SugarColumn(ColumnName = "created", ColumnDataType = "BIGINT", IsNullable = false)]
    public long Created { get; set; }
    [SugarColumn(ColumnName = "confirmed", ColumnDataType = "BIGINT", IsNullable = true)]
    public long? Confirmed { get; set; }
}

[SugarTable("wechat_pay_callbacks")]
internal sealed class WechatPayCallbacksV1
{
    [SugarColumn(ColumnName = "event_id", ColumnDataType = "TEXT", IsNullable = true, IsPrimaryKey = true)]
    [ColumnRule("PRIMARY KEY")]
    public string? EventId { get; set; }
    [SugarColumn(ColumnName = "order_id", ColumnDataType = "TEXT", IsNullable = false)]
    [ColumnRule("REFERENCES wechat_pay_intents(order_id)")]
    public string OrderId { get; set; } = "";
    [SugarColumn(ColumnName = "provider_id", ColumnDataType = "TEXT", IsNullable = false)]
    public string ProviderId { get; set; } = "";
    [SugarColumn(ColumnName = "received", ColumnDataType = "BIGINT", IsNullable = false)]
    public long Received { get; set; }
}
