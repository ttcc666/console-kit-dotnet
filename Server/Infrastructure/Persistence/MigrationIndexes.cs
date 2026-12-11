using System.Data.Common;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Infrastructure.Persistence;

// 将数据库特有的索引创建逻辑归入对应迁移，保留各版本的执行边界。
// Provider-specific indexes are owned by their numbered migrations.
internal static class MigrationIndexes
{
    internal static void ExtendMenuNodes(DbConnection c, DbTransaction tx, IReadOnlySet<string> columns)
    {
        if (!columns.Contains("label_key")) Run(c, tx, "ALTER TABLE menu_nodes ADD COLUMN label_key TEXT NULL");
        if (!columns.Contains("labels_json")) Run(c, tx, "ALTER TABLE menu_nodes ADD COLUMN labels_json TEXT NULL");
        if (!columns.Contains("icon")) Run(c, tx, "ALTER TABLE menu_nodes ADD COLUMN icon TEXT NULL");
        Run(c, tx, "CREATE UNIQUE INDEX IF NOT EXISTS platform_menu_one_route ON platform_menu_nodes(route_key) WHERE kind='menu'");
    }

    /// <summary>在生命周期迁移的事务中创建所需索引。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">调用方已开启的事务，数据操作在同一事务内执行。</param>
    internal static void ApplyTenantLifecycleIndexes(DbConnection c, DbTransaction tx)
    {
        Run(c, tx, """
            CREATE UNIQUE INDEX IF NOT EXISTS tenant_lifecycle_tenant ON tenant_lifecycle(t);
            CREATE UNIQUE INDEX IF NOT EXISTS tenant_lifecycle_invite ON tenant_lifecycle(invite_digest);
            """);
    }
    /// <summary>为投递相关表创建提供方适配的索引。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    internal static void ApplyDeliveryIndexes(DbConnection c)
    {
        Run(c, null, "CREATE UNIQUE INDEX IF NOT EXISTS delivery_request_key ON delivery_batches(tenant,submission_key)");
        Run(c, null, "CREATE INDEX IF NOT EXISTS delivery_dispatch_due ON delivery_batches(status,next_at)");
    }
}
