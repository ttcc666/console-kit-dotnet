using System.Data.Common;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Infrastructure.Persistence;

// 对比迁移账本与实际库结构，生成计划并控制待执行迁移的应用。
static class SchemaMigrations
{
    static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    /// <summary>描述数据库表的列与主键。</summary>
    /// <param name="Columns">按声明顺序排列的列定义或列名。</param>
    /// <param name="Key">配置、声明或资源命名空间内的键。</param>
    sealed record TableShape(Dictionary<string, string> Columns, string[] Key);
    /// <summary>描述迁移账本行。</summary>
    /// <param name="Version">记录或认证票据的版本号。</param>
    /// <param name="Key">配置、声明或资源命名空间内的键。</param>
    /// <param name="Checksum">由已登记迁移元数据计算的校验摘要。</param>
    /// <param name="AppliedAt">迁移完成时记录的 Unix 时间戳（秒）。</param>
    sealed record LedgerValue(int Version, string Key, string Checksum, long AppliedAt);
    /// <summary>描述单项迁移状态。</summary>
    /// <param name="Version">记录或认证票据的版本号。</param>
    /// <param name="Key">配置、声明或资源命名空间内的键。</param>
    /// <param name="Strategy">迁移登记的执行策略或限流处理策略。</param>
    /// <param name="State">资源当前所处的业务状态。</param>
    /// <param name="Checksum">由已登记迁移元数据计算的校验摘要。</param>
    /// <param name="TargetTables">迁移所涉及的数据库表名称。</param>
    sealed record MigrationStatus(int Version, string Key, string Strategy, string State, string Checksum, string[] TargetTables);
    /// <summary>描述整体迁移计划及检查结果。</summary>
    /// <param name="Provider">存储后端标识或注入的数据保护服务。</param>
    /// <param name="SafeToApply">当前迁移计划是否满足安全执行条件。</param>
    /// <param name="Pending">尚待应用的迁移数。</param>
    /// <param name="Migrations">各登记迁移的检查结果。</param>
    /// <param name="Errors">字段级错误或当前检查累计的诊断集合。</param>
    sealed record PlanResult(string Provider, bool SafeToApply, int Pending, MigrationStatus[] Migrations, string[] Errors);
    sealed class Catalog
    {
        public HashSet<string> Tables { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, TableShape> Shapes { get; } = new(StringComparer.Ordinal);
        public List<LedgerValue> Ledger { get; } = [];
        public SchemaIntegrity Integrity { get; set; } = new();
    }

    /// <summary>检查当前数据库并将迁移计划以 JSON 写入控制台；计划不安全时报告失败。</summary>
    /// <param name="store">提供数据库连接和应用存储配置的服务。</param>
    /// <param name="extra">追加到基础登记表的模块迁移，省略时只使用基础集合。</param>
    internal static void WritePlan(Store store, IReadOnlyList<MigrationSpec>? extra = null)
    {
        var registry = MigrationRegistry.Build(extra);
        var plan = Inspect(store, registry);
        Console.WriteLine(JsonSerializer.Serialize(plan, JsonOptions));
        if (!plan.SafeToApply) Environment.ExitCode = 2;
    }

    /// <summary>根据启动模式检查数据库，按配置决定应用迁移或只验证当前版本。</summary>
    /// <param name="store">提供数据库连接和应用存储配置的服务。</param>
    /// <param name="extra">追加到基础登记表的模块迁移，省略时只使用基础集合。</param>
    /// <exception cref="System.InvalidOperationException">迁移模式无效或当前模式要求先处理待执行迁移。</exception>
    internal static void EnsureAtStartup(Store store, IReadOnlyList<MigrationSpec>? extra = null)
    {
        var registry = MigrationRegistry.Build(extra);
        var mode = store.Settings["Migrations:Mode"]
            ?? throw new InvalidOperationException("Set Migrations:Mode in appsettings (StartupSafe or Explicit).");
        var plan = Inspect(store, registry);
        Check(plan);
        if (mode == "Explicit")
        {
            if (plan.Pending > 0) throw new InvalidOperationException("Schema migrations pending. Review schema-plan, back up, and run schema-apply before starting.");
            return;
        }
        if (mode != "StartupSafe") throw new InvalidOperationException("Migrations:Mode must be StartupSafe or Explicit.");
        if (plan.Pending > 0) ApplyPending(store, registry);
    }

    /// <summary>合并基础及模块迁移，并执行所有尚未应用的版本。</summary>
    /// <param name="store">提供数据库连接和应用存储配置的服务。</param>
    /// <param name="extra">追加到基础登记表的模块迁移，省略时只使用基础集合。</param>
    internal static void Apply(Store store, IReadOnlyList<MigrationSpec>? extra = null)
        => ApplyPending(store, MigrationRegistry.Build(extra));

    /// <summary>先检查迁移计划，取得排他租约后再读一次账本，避免并发实例重复应用版本。</summary>
    /// <param name="store">提供数据库连接和应用存储配置的服务。</param>
    /// <param name="registry">已按版本排列并通过基础校验的迁移登记表。</param>
    static void ApplyPending(Store store, IReadOnlyList<MigrationSpec> registry)
    {
        var plan = Inspect(store, registry);
        Check(plan);
        if (plan.Pending == 0) { Console.WriteLine("Schema already current."); return; }
        using var lease = Acquire(store);
        plan = Inspect(store, registry);
        Check(plan);
        if (plan.Pending == 0) { Console.WriteLine("Schema already current."); return; }
        MigrationRegistry.CreateMissing<MigrationLedgerEntry>(store, MigrationRegistry.History);
        var check = ReadCatalog(store, registry);
        var ledgerErrors = new List<string>();
        Validate(check, MigrationRegistry.History, ledgerErrors);
        if (ledgerErrors.Count > 0) throw new InvalidOperationException(string.Join("; ", ledgerErrors));
        foreach (var next in registry.Where(x => check.Ledger.All(l => l.Version != x.Version)))
        {
            next.Apply(store);
            if (next == MigrationRegistry.Baseline)
            {
                Console.WriteLine($"Applied migration {next.Version}: {next.Key}");
                continue;
            }
            var actual = ReadCatalog(store, registry);
            var errors = new List<string>();
            foreach (var table in next.ResultTables) Validate(actual, table, errors);
            if (errors.Count > 0)
                throw new InvalidOperationException($"Migration {next.Version} did not pass verification; not recorded: " + string.Join("; ", errors));
            using var c = store.Open(); using var tx = c.BeginTransaction();
            Record(c, tx, next);
            tx.Commit();
            Console.WriteLine($"Applied migration {next.Version}: {next.Key}");
        }
        // If initialization was interrupted, each published version is read and validated every time.
        Check(Inspect(store, registry));
    }

    /// <summary>检查计划是否允许应用，遇到结构或账本异常时阻止执行。</summary>
    /// <param name="plan">待判定的迁移计划与检查结果。</param>
    static void Check(PlanResult plan)
    {
        if (!plan.SafeToApply) throw new InvalidOperationException("Migration refused: " + string.Join("; ", plan.Errors));
    }

    /// <summary>将已应用版本及校验值写入迁移账本。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">调用方已开启的事务，数据操作在同一事务内执行。</param>
    /// <param name="spec">当前待检查、执行或登记的迁移定义。</param>
    static void Record(DbConnection c, DbTransaction tx, MigrationSpec spec) =>
        Run(c, tx, "INSERT INTO consolekit_schema_history(version,migration_key,checksum,applied_at) VALUES($0,$1,$2,$3)",
            spec.Version, spec.Key, spec.Checksum, Now());

    /// <summary>在初始迁移路径上创建基线数据库结构。</summary>
    /// <param name="store">提供数据库连接和应用存储配置的服务。</param>
    internal static void ApplyBaseline(Store store)
    {
        var spec = MigrationRegistry.Baseline;
        using var c = store.Open();
        if (!IsPg(c)) Run(c, null, "PRAGMA journal_mode=WAL;");
        using var tx = c.BeginTransaction();
        BaselineSchema.Apply(c, tx);
        var catalog = ReadCatalog(c, tx, [spec]);
        var errors = new List<string>();
        foreach (var table in spec.Tables) Validate(catalog, table, errors);
        if (errors.Count > 0) throw new InvalidOperationException(string.Join("; ", errors));
        Record(c, tx, spec);
        tx.Commit();
    }

    /// <summary>比对实际结构、账本和登记版本，计算待应用迁移及阻断错误。</summary>
    /// <param name="store">提供数据库连接和应用存储配置的服务。</param>
    /// <param name="registry">已按版本排列并通过基础校验的迁移登记表。</param>
    /// <returns>含安全性判断、待应用条数、版本明细及诊断的迁移计划。</returns>
    static PlanResult Inspect(Store store, IReadOnlyList<MigrationSpec> registry)
    {
        var catalog = ReadCatalog(store, registry);
        var errors = new List<string>();
        var ledgerExists = catalog.Tables.Contains(MigrationRegistry.History.Name);
        if (ledgerExists) Validate(catalog, MigrationRegistry.History, errors);
        if (catalog.Ledger.Count == 0 && catalog.Tables.Any(t => t != MigrationRegistry.History.Name))
            errors.Add("Fresh installation requires an empty database. Existing databases are not adopted or changed.");
        for (int i = 0; i < catalog.Ledger.Count; i++)
        {
            var applied = catalog.Ledger[i];
            if (i >= registry.Count || applied.Version != registry[i].Version) { errors.Add($"Unknown, missing or unordered migration {applied.Version}; the ledger must be a prefix of this release."); break; }
            var expected = registry.SingleOrDefault(x => x.Version == applied.Version);
            if (expected is null) { errors.Add($"Database requires unknown migration {applied.Version}. Use the matching release."); continue; }
            if (expected.Key != applied.Key || expected.Checksum != applied.Checksum)
                errors.Add($"Migration {applied.Version} has a checksum or name mismatch. This release does not adopt older installations.");
        }
        var statuses = new List<MigrationStatus>();
        var appliedSet = catalog.Ledger.Select(x => x.Version).ToHashSet();
        foreach (var spec in registry)
        {
            bool applied = appliedSet.Contains(spec.Version);
            foreach (var table in spec.Tables)
                if (applied || catalog.Tables.Contains(table.Name)) Validate(catalog, table, errors);
            if (applied && spec.ExtendedTable is { } extended) Validate(catalog, extended, errors);
            statuses.Add(new(spec.Version, spec.Key, spec.Mode, applied ? "applied" : "pending", spec.Checksum, spec.Tables.Select(x => x.Name).ToArray()));
        }
        return new(store.IsPostgres ? "postgresql" : "sqlite", errors.Count == 0, statuses.Count(x => x.State == "pending"), [.. statuses], [.. errors.Distinct()]);
    }

    /// <summary>将目标表缺失、类型及主键差异追加到检查结果。</summary>
    /// <param name="db">从目标数据库读取的实际结构与迁移元数据。</param>
    /// <param name="target">当前操作所涉及的目标资源。</param>
    /// <param name="errors">字段级错误或当前检查累计的诊断集合。</param>
    static void Validate(Catalog db, MigrationTable target, List<string> errors)
    {
        if (!db.Shapes.TryGetValue(target.Name, out var live)) { errors.Add("Expected table missing: " + target.Name); return; }
        foreach (var p in target.ExpectedColumns)
        {
            if (!live.Columns.TryGetValue(p.Key, out var type)) errors.Add($"Missing column {target.Name}.{p.Key}.");
            else if (type != p.Value) errors.Add($"Unexpected data type on {target.Name}.{p.Key}.");
        }
        if (!live.Key.SequenceEqual(target.ExpectedKey, StringComparer.Ordinal))
            errors.Add("Unexpected primary key on " + target.Name + ".");
        db.Integrity.Check(target.Name, errors);
    }

    /// <summary>打开数据库并读取已知表结构、迁移账本和完整性信息。</summary>
    /// <param name="store">提供数据库连接和应用存储配置的服务。</param>
    /// <param name="registry">已按版本排列并通过基础校验的迁移登记表。</param>
    /// <returns>含现有表、列、键、约束和迁移账本的目录快照。</returns>
    static Catalog ReadCatalog(Store store, IReadOnlyList<MigrationSpec> registry)
    {
        using var c = OpenReadOnly(store);
        if (c is null) return new Catalog();
        using var tx = c is SqliteConnection local ? local.BeginTransaction(deferred: true) : c.BeginTransaction();
        bool pg = IsPg(c);
        if (pg) Run(c, tx, "SET TRANSACTION ISOLATION LEVEL REPEATABLE READ, READ ONLY");
        var result = ReadCatalog(c, tx, registry);
        tx.Commit();
        return result;
    }
    /// <summary>在指定连接和事务中读取已安装结构与迁移账本。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">调用方已开启的事务，数据操作在同一事务内执行。</param>
    /// <param name="registry">已按版本排列并通过基础校验的迁移登记表。</param>
    /// <returns>含现有表、列、键、约束和迁移账本的目录快照。</returns>
    static Catalog ReadCatalog(DbConnection c, DbTransaction tx, IReadOnlyList<MigrationSpec> registry)
    {
        var result = new Catalog();
        var pg = IsPg(c);
        var tableRows = pg ? Rows(c, tx, "SELECT table_name AS name FROM information_schema.tables WHERE table_schema=current_schema() AND table_type='BASE TABLE'")
            : Rows(c, tx, "SELECT name FROM sqlite_master WHERE type='table' AND name NOT LIKE 'sqlite_%'");
        foreach (var row in tableRows) result.Tables.Add(S(row, "name"));
        var known = registry.SelectMany(x => x.Tables).Append(MigrationRegistry.History)
            .Where(x => result.Tables.Contains(x.Name)).Select(x => x.Name).Distinct(StringComparer.Ordinal).ToArray();
        foreach (var table in known)
        {
            MigrationRegistry.CheckIdentifier(table);
            var cols = pg ? Rows(c, tx, "SELECT column_name AS name,data_type AS type FROM information_schema.columns WHERE table_schema=current_schema() AND table_name=$0", table)
                : Rows(c, tx, "PRAGMA table_info(\"" + table + "\")");
            var key = pg ? Rows(c, tx, """
                SELECT k.column_name AS name FROM information_schema.table_constraints tc
                JOIN information_schema.key_column_usage k ON tc.constraint_catalog=k.constraint_catalog
                  AND tc.constraint_schema=k.constraint_schema AND tc.constraint_name=k.constraint_name
                  AND tc.table_schema=k.table_schema AND tc.table_name=k.table_name
                WHERE tc.table_schema=current_schema() AND tc.table_name=$0 AND tc.constraint_type='PRIMARY KEY'
                ORDER BY k.ordinal_position
                """, table).Select(r => S(r, "name")).ToArray()
                : cols.Where(r => N(r, "pk") > 0).OrderBy(r => N(r, "pk")).Select(r => S(r, "name")).ToArray();
            result.Shapes.Add(table, new(cols.ToDictionary(x => S(x, "name"), x => Normalize(S(x, "type")), StringComparer.Ordinal), key));
        }
        result.Integrity = SchemaIntegrity.Read(c, tx, pg, known);
        // Corrupted/mismatching ledger schema is reported by Inspect rather than querying unknown columns.
        var history = MigrationRegistry.History;
        if (result.Shapes.TryGetValue(history.Name, out var ledger) && history.ExpectedColumns.All(p => ledger.Columns.GetValueOrDefault(p.Key) == p.Value))
        {
            foreach (var row in Rows(c, tx, "SELECT version,migration_key,checksum,applied_at FROM consolekit_schema_history ORDER BY version"))
                result.Ledger.Add(new(checked((int)N(row, "version")), S(row, "migration_key"), S(row, "checksum"), N(row, "applied_at")));
        }
        return result;
    }

    /// <summary>尝试打开检查迁移状态用的连接，允许尚未创建的 SQLite 文件返回 null。</summary>
    /// <param name="store">提供数据库连接和应用存储配置的服务。</param>
    /// <returns>供检查使用的连接；尚无可读取的 SQLite 数据库时为 null。</returns>
    internal static DbConnection? OpenReadOnly(Store store)
    {
        if (store.IsPostgres) return store.Open();
        if (!File.Exists(store.Path)) return null;
        var c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = store.Path, Mode = SqliteOpenMode.ReadOnly, Pooling = false, DefaultTimeout = 10 }.ToString());
        try { c.Open(); return c; } catch { c.Dispose(); throw; }
    }

    /// <summary>将提供方返回的数据库列类型归一化为迁移检查使用的类型。</summary>
    /// <param name="type">需要描述或归一化的类型。</param>
    /// <returns>可用于跨提供方比较的规范类型名称。</returns>
    static string Normalize(string type)
    {
        var upper = type.Trim().ToUpperInvariant();
        if (upper.Contains("INT", StringComparison.Ordinal) || upper == "SERIAL") return "int";
        if (upper.Contains("CHAR", StringComparison.Ordinal) || upper is "TEXT" or "CLOB") return "text";
        if (upper is "BLOB" or "BYTEA") return "blob";
        if (upper is "REAL" or "DOUBLE PRECISION" or "FLOAT" or "NUMERIC" or "DECIMAL") return "float";
        if (upper is "BOOLEAN" or "BOOL") return "bool";
        return upper;
    }

    /// <summary>取得跨实例迁移排他租约；调用方释放返回对象时结束互斥。</summary>
    /// <param name="store">提供数据库连接和应用存储配置的服务。</param>
    /// <returns>持有迁移锁的可释放对象。</returns>
    static IDisposable Acquire(Store store)
    {
        if (store.IsPostgres)
        {
            var c = store.Open();
            try
            {
                if (S(Rows(c, null, "SELECT pg_try_advisory_lock(hashtextextended(CAST($0 AS text),0)) AS acquired", "consolekit-migrations-exclusive-v1").Single(), "acquired") != "True")
                    throw new InvalidOperationException("Another schema migration is running; retry after it finishes.");
                return new PgLease(c);
            }
            catch { c.Dispose(); throw; }
        }
        Directory.CreateDirectory(Path.GetDirectoryName(store.Path)!);
        string lockFile = store.Path + ".migration-lock";
        if (File.Exists(lockFile) && File.GetAttributes(lockFile).HasFlag(FileAttributes.ReparsePoint))
            throw new IOException("Migration lock file cannot be a symbolic link.");
        // Do not unlink a released lock: another process may already hold the same inode.
        try { return new FileStream(lockFile, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
        catch (IOException) { throw new InvalidOperationException("Could not acquire SQLite migration lock; ensure no other migration is running."); }
    }
    /// <summary>让独立 PostgreSQL 连接持有会话级迁移锁，直至现有租约释放。</summary>
    /// <param name="connection">调用方已打开的数据库连接。</param>
    sealed class PgLease(DbConnection connection) : IDisposable
    {
        /// <summary>释放 PostgreSQL 迁移租约及其连接。</summary>
        public void Dispose()
        {
            try { Run(connection, null, "SELECT pg_advisory_unlock(hashtextextended(CAST($0 AS text),0))", "consolekit-migrations-exclusive-v1"); }
            finally { connection.Dispose(); }
        }
    }
}
