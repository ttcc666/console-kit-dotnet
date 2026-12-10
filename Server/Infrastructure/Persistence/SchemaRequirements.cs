namespace ConsoleKit.Infrastructure.Persistence;

// 单独保存已发布迁移应具备的约束、默认值和索引，用于检测结构漂移。
// Validation contract for already published migrations. Deliberately separate
// from the version/checksum ledger and the creation path. Do not infer what
// should exist from the installed database itself.
internal static class SchemaRequirements
{
    /// <summary>描述外键及删除行为。</summary>
    /// <param name="Table">数据表名称或已登记的表结构。</param>
    /// <param name="Columns">按声明顺序排列的列定义或列名。</param>
    /// <param name="Target">当前操作所涉及的目标资源。</param>
    /// <param name="TargetColumns">外键引用的目标列。</param>
    /// <param name="Delete">外键的删除规则。</param>
    internal sealed record ForeignKey(string Table, string Columns, string Target, string TargetColumns, string Delete);
    /// <summary>描述唯一键与排序约定。</summary>
    /// <param name="Table">数据表名称或已登记的表结构。</param>
    /// <param name="Columns">按声明顺序排列的列定义或列名。</param>
    /// <param name="SqliteCollation">SQLite 唯一键预期的排序规则。</param>
    internal sealed record UniqueKey(string Table, string Columns, string? SqliteCollation = null);
    /// <summary>描述列默认值。</summary>
    /// <param name="Table">数据表名称或已登记的表结构。</param>
    /// <param name="Column">目标数据表的列名。</param>
    /// <param name="Value">调用者提供、需要读取或校验的值。</param>
    internal sealed record ColumnDefault(string Table, string Column, string Value);
    /// <summary>描述必需索引的结构。</summary>
    /// <param name="Name">对外显示名称或本次定位的键名。</param>
    /// <param name="Table">数据表名称或已登记的表结构。</param>
    /// <param name="Columns">按声明顺序排列的列定义或列名。</param>
    /// <param name="Unique">是否要求唯一索引。</param>
    /// <param name="Predicate">部分索引的筛选谓词。</param>
    /// <param name="PgOnly">此索引是否仅在 PostgreSQL 中要求。</param>
    internal sealed record RequiredIndex(string Name, string Table, string Columns, bool Unique = false, string? Predicate = null, bool PgOnly = false);

    internal static readonly ForeignKey[] ForeignKeys = [
        new("platform_tenants","t","tenants","id","NO ACTION"),
        new("members","t","tenants","id","NO ACTION"),
        new("members","u","accounts","id","NO ACTION"),
        new("roles","t","tenants","id","NO ACTION"),
        new("member_roles","t,u","members","t,u","NO ACTION"),
        new("member_roles","t,r","roles","t,id","CASCADE"),
        new("departments","t","tenants","id","NO ACTION"),
        new("dictionary_entries","t","tenants","id","NO ACTION"),
        new("config_entries","t","tenants","id","NO ACTION"),
        new("inbox","t,u","members","t,u","NO ACTION"),
        new("jobs","t,u","members","t,u","NO ACTION"),
        new("identities","u","accounts","id","NO ACTION"),
        new("platform_admins","u","accounts","id","NO ACTION"),
        new("mfa_factors","u","accounts","id","NO ACTION"),
        new("mfa_recovery","u","accounts","id","NO ACTION"),
        new("mfa_pending","u","accounts","id","NO ACTION"),
        new("mfa_attempts","u","accounts","id","NO ACTION"),
        new("auth_sessions","u","accounts","id","NO ACTION"),
        new("audit_details","seq","audit","seq","CASCADE"),
        new("job_runs","t,job","jobs","t,id","NO ACTION"),
        new("job_alerts","t,job,run","job_runs","t,job,id","NO ACTION"),
        new("positions","t","tenants","id","NO ACTION"),
        new("member_positions","t,u","members","t,u","CASCADE"),
        new("member_positions","t,p","positions","t,id","NO ACTION"),
        new("role_data_scopes","t,r","roles","t,id","CASCADE"),
        new("role_scope_departments","t,r","role_data_scopes","t,r","CASCADE"),
        new("invitations","t","tenants","id","NO ACTION"),
        new("config_versions","t,id","config_entries","t,id","CASCADE"),
        new("config_versions","actor","accounts","id","SET NULL"),
        new("menu_nodes","t,parent_id","menu_nodes","t,id","NO ACTION"),
        new("menu_nodes","t","tenants","id","NO ACTION"),
        new("failure_events","t","tenants","id","NO ACTION"),
        new("announcements","t","tenants","id","NO ACTION"),
        new("announcements","author","accounts","id","NO ACTION"),
        new("file_assets","t","tenants","id","NO ACTION"),
        new("file_assets","actor","accounts","id","NO ACTION"),
        new("integration_deliveries","t","tenants","id","NO ACTION"),
        new("integration_deliveries","actor","accounts","id","NO ACTION"),
        new("wechat_pay_callbacks","order_id","wechat_pay_intents","order_id","NO ACTION"),
    ];

    internal static readonly UniqueKey[] UniqueKeys = [
        new("accounts","email","nocase"),
        new("roles","t,name"),
        new("departments","t,name"),
        new("dictionary_entries","t,name"),
        new("config_entries","t,name"),
        new("identities","issuer,u"),
        new("job_runs","t,job,retry_of"),
        new("positions","t,code"),
        new("positions","t,name"),
        new("invitations","digest"),
        new("wechat_pay_intents","provider_id"),
    ];

    internal static readonly ColumnDefault[] Defaults = [
        new("accounts","version","0"),
        new("platform_tenants","enabled","1"),
        new("members","owner","0"),
        new("members","active","1"),
        new("inbox","seen","0"),
    ];

    internal static readonly RequiredIndex[] Indexes = [
        new("jobs_due","jobs","enabled,due"),
        new("audit_scope","audit","t,seq DESC"),
        new("tokens_expiry","tokens","expires"),
        new("auth_sessions_account","auth_sessions","u,version,expires_at,last_seen_at"),
        new("job_runs_poll","job_runs","status,created"),
        new("job_runs_history","job_runs","t,job,created DESC,id"),
        new("member_positions_by_position","member_positions","t,p"),
        new("invitations_tenant_order","invitations","t,created DESC,id"),
        new("invitations_target_status","invitations","t,email,status"),
        new("menu_nodes_parent","menu_nodes","t,parent_id"),
        new("menu_nodes_one_route","menu_nodes","t,route_key",true,Predicate:"kind='menu'"),
        new("failure_events_scope_time","failure_events","t,occurred_at DESC,id DESC"),
        new("failure_events_expiry","failure_events","occurred_at"),
        new("announcements_recent","announcements","t,at"),
        new("file_assets_list","file_assets","t,state,created,id"),
        new("accounts_email_casefold","accounts","lower(email)",true,PgOnly:true),
        new("tenant_lifecycle_tenant","tenant_lifecycle","t",true),
        new("tenant_lifecycle_invite","tenant_lifecycle","invite_digest",true),
        new("delivery_request_key","delivery_batches","tenant,submission_key",true),
        new("delivery_dispatch_due","delivery_batches","status,next_at"),
    ];
}
