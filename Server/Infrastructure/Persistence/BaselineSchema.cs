using System.Data.Common;
using System.Reflection;
using SqlSugar;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Infrastructure.Persistence;

// 按首版实体映射生成建表语句，并补上数据库特有的约束。
/// <summary>描述列级额外建表规则。</summary>
/// <param name="text">待输出、绑定或验证的文本。</param>
[AttributeUsage(AttributeTargets.Property)]
internal sealed class ColumnRuleAttribute(string text) : Attribute
{
    /// <summary>获取构造时传入的原始文本。</summary>
    /// <value>追加到列定义的 SQL 规则文本。</value>
    internal string Text => text;
}

/// <summary>描述表级额外建表规则。</summary>
/// <param name="text">待输出、绑定或验证的文本。</param>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
internal sealed class TableRuleAttribute(string text) : Attribute
{
    /// <summary>获取构造时传入的原始文本。</summary>
    /// <value>追加到建表定义的表级 SQL 约束文本。</value>
    internal string Text => text;
}

// CodeFirst cannot emit every historical constraint (such as the deferred menu
// self-reference on SQLite). Generate create-only DDL from immutable entity
// mappings instead of asking CodeFirst to reconcile an installed database.
internal static class BaselineSchema
{
    /// <summary>按已发布的版本一模型创建初始数据库表和约束。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">调用方已开启的事务，数据操作在同一事务内执行。</param>
    internal static void Apply(DbConnection c, DbTransaction tx)
    {
        Lock(c, tx, "consolekit-schema");
        Create<AccountsV1>(c, tx);
        Create<TenantsV1>(c, tx);
        Create<PlatformTenantsV1>(c, tx);
        Create<MembersV1>(c, tx);
        Create<RolesV1>(c, tx);
        Create<MemberRolesV1>(c, tx);
        Create<DepartmentsV1>(c, tx);
        Create<DictionaryEntriesV1>(c, tx);
        Create<ConfigEntriesV1>(c, tx);
        Create<InboxV1>(c, tx);
        Create<JobsV1>(c, tx);
        Run(c, tx, "CREATE INDEX IF NOT EXISTS jobs_due ON jobs(enabled,due)");
        Create<AuditV1>(c, tx);
        Run(c, tx, "CREATE INDEX IF NOT EXISTS audit_scope ON audit(t,seq DESC)");
        Create<TokensV1>(c, tx);
        Run(c, tx, "CREATE INDEX IF NOT EXISTS tokens_expiry ON tokens(expires)");
        Create<IdentitiesV1>(c, tx);
        Create<PlatformAdminsV1>(c, tx);
        Create<MfaFactorsV1>(c, tx);
        Create<MfaRecoveryV1>(c, tx);
        Create<MfaPendingV1>(c, tx);
        Create<MfaAttemptsV1>(c, tx);
        Create<AuthSessionsV1>(c, tx);
        Run(c, tx, "CREATE INDEX IF NOT EXISTS auth_sessions_account ON auth_sessions(u,version,expires_at,last_seen_at)");
        Create<AuditDetailsV1>(c, tx);
        Create<JobRunsV1>(c, tx);
        Run(c, tx, "CREATE INDEX IF NOT EXISTS job_runs_poll ON job_runs(status,created)");
        Run(c, tx, "CREATE INDEX IF NOT EXISTS job_runs_history ON job_runs(t,job,created DESC,id)");
        Create<JobAlertsV1>(c, tx);
        Create<PositionsV1>(c, tx);
        Create<MemberPositionsV1>(c, tx);
        Run(c, tx, "CREATE INDEX IF NOT EXISTS member_positions_by_position ON member_positions(t,p)");
        Create<RoleDataScopesV1>(c, tx);
        Create<RoleScopeDepartmentsV1>(c, tx);
        Create<InvitationsV1>(c, tx);
        Run(c, tx, "CREATE INDEX IF NOT EXISTS invitations_tenant_order ON invitations(t,created DESC,id)");
        Run(c, tx, "CREATE INDEX IF NOT EXISTS invitations_target_status ON invitations(t,email,status)");
        Create<ConfigVersionsV1>(c, tx);
        Create<MenuNodesV1>(c, tx);
        Run(c, tx, "CREATE INDEX IF NOT EXISTS menu_nodes_parent ON menu_nodes(t,parent_id)");
        Run(c, tx, "CREATE UNIQUE INDEX IF NOT EXISTS menu_nodes_one_route ON menu_nodes(t,route_key) WHERE kind='menu'");
        Create<FailureEventsV1>(c, tx);
        Run(c, tx, "CREATE INDEX IF NOT EXISTS failure_events_scope_time ON failure_events(t,occurred_at DESC,id DESC)");
        Run(c, tx, "CREATE INDEX IF NOT EXISTS failure_events_expiry ON failure_events(occurred_at)");
        Create<AnnouncementsV1>(c, tx);
        Run(c, tx, "CREATE INDEX IF NOT EXISTS announcements_recent ON announcements(t,at)");
        Create<FileAssetsV1>(c, tx);
        Run(c, tx, "CREATE INDEX IF NOT EXISTS file_assets_list ON file_assets(t,state,created,id)");
        Create<IntegrationDeliveriesV1>(c, tx);
        Create<WechatPayIntentsV1>(c, tx);
        Create<WechatPayCallbacksV1>(c, tx);
        if (IsPg(c)) Run(c, tx, "CREATE UNIQUE INDEX IF NOT EXISTS accounts_email_casefold ON accounts(lower(email));");
    }

    /// <summary>组合指定基线实体的映射及额外约束，向当前事务写入建表 DDL。</summary>
    /// <typeparam name="T">需要在当前事务中建表的实体类型。</typeparam>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">调用方已开启的事务，数据操作在同一事务内执行。</param>
    private static void Create<T>(DbConnection c, DbTransaction tx)
    {
        var model = typeof(T);
        var tableName = model.GetCustomAttribute<SugarTable>()!.TableName;
        MigrationRegistry.CheckIdentifier(tableName);
        var columns = model.GetProperties().OrderBy(p => p.MetadataToken).Select(p =>
        {
            var definition = p.GetCustomAttribute<SugarColumn>()!;
            MigrationRegistry.CheckIdentifier(definition.ColumnName);
            if (definition.ColumnDataType is not ("TEXT" or "BIGINT" or "INTEGER"))
                throw new InvalidOperationException("Unknown baseline column type.");
            var rule = p.GetCustomAttribute<ColumnRuleAttribute>()?.Text;
            return string.Join(" ", new[]{definition.ColumnName,definition.ColumnDataType,
                definition.IsNullable?null:"NOT NULL",rule}.Where(value => !string.IsNullOrEmpty(value)));
        });
        var constraints = model.GetCustomAttributes<TableRuleAttribute>().Select(rule => rule.Text);
        Run(c, tx, $"CREATE TABLE IF NOT EXISTS {tableName}({string.Join(",", columns.Concat(constraints))});");
    }
}
