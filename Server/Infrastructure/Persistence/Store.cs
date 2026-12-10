using Microsoft.Extensions.Configuration;
using Microsoft.Data.Sqlite;
using Npgsql;
using System.Data.Common;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SqlSugar;

namespace ConsoleKit.Infrastructure.Persistence;

// 管理 SQLite 与 PostgreSQL 的连接和事务，并为单租户查询创建独立的过滤上下文。
internal interface ITenantRow
{
    string? Tenant { get; }
}

internal sealed class TenantQueries
{
    private readonly SqlSugarClient orm;

    /// <summary>创建借用当前事务的读取上下文，并把租户值绑定到该客户端的实体过滤器。</summary>
    /// <param name="connection">调用方已打开的数据库连接。</param>
    /// <param name="transaction">可选的现有事务；为空时在当前连接上直接执行。</param>
    /// <param name="tenant">路由或已校验上下文中的租户标识，限定本次数据范围。</param>
    internal TenantQueries(DbConnection connection, DbTransaction? transaction, string tenant)
    {
        orm = Store.Orm(connection, transaction);
        // 将租户值绑定到本次操作的客户端，避免并发请求共用可变过滤条件。
        orm.QueryFilter.AddTableFilter<ITenantRow>(row => row.Tenant == tenant);
    }

    /// <summary>为实现租户行约定的实体创建可继续组合的查询，执行由调用方触发。</summary>
    /// <typeparam name="T">实现租户行接口、用于构建查询的实体类型。</typeparam>
    /// <returns>延迟执行的租户范围查询。</returns>
    internal ISugarQueryable<T> Queryable<T>() where T : class, ITenantRow, new() => orm.Queryable<T>();
}

/// <summary>保存数据库配置及内容根目录，供 SQLite 路径解析和 PostgreSQL 连接选择使用。</summary>
/// <param name="cfg">已加载的应用配置。</param>
/// <param name="contentRoot">宿主内容目录，用于解析相对配置路径。</param>
sealed class Store(IConfiguration cfg, string contentRoot)
{
    /// <summary>获取此存储实例使用的应用配置。</summary>
    /// <value>构造存储实例时传入的配置对象。</value>
    internal IConfiguration Settings => cfg;
    /// <summary>获取解析相对存储路径的宿主内容根目录。</summary>
    /// <value>解析相对数据库路径时使用的基准目录。</value>
    internal string ContentRoot => contentRoot;
    public string Path { get; } = System.IO.Path.GetFullPath(cfg.Require("Console:Db"), contentRoot);
    private readonly string? postgres = cfg.GetConnectionString("Postgres");
    /// <summary>根据 PostgreSQL 连接字符串是否为非空白值判断后端类型。</summary>
    /// <value>已配置非空白 PostgreSQL 连接字符串时为 true。</value>
    public bool IsPostgres => !string.IsNullOrWhiteSpace(postgres);

    // Typed repositories use SqlSugar. The DbConnection boundary coordinates
    // transactions and retains explicit database-only maintenance primitives.
    /// <summary>按当前提供方创建独立 ORM 客户端；SQLite 模式先准备数据库目录。</summary>
    /// <returns>独立 ORM 客户端，由调用方负责生命周期。</returns>
    public SqlSugarClient CreateOrmClient()
    {
        if (!IsPostgres) Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
        var client = new SqlSugarClient(new ConnectionConfig
        {
            DbType = IsPostgres ? SqlSugar.DbType.PostgreSQL : SqlSugar.DbType.Sqlite,
            ConnectionString = IsPostgres ? postgres! :
                new SqliteConnectionStringBuilder { DataSource = Path, ForeignKeys = true, DefaultTimeout = Math.Clamp(cfg.RequireValue<int>("Console:SqliteTimeoutSeconds"), 1, 120) }.ToString(),
            IsAutoCloseConnection = true,
            InitKeyType = InitKeyType.Attribute
        });
        TraceOrm(client, IsPostgres);
        return client;
    }

    /// <summary>Bind SqlSugar to the existing unit of work; this wrapper must not dispose or close its borrowed connection.</summary>
    /// <remarks>将新 SqlSugar 客户端绑定到外部连接和可选事务；连接生命周期由调用方管理。</remarks>
    /// <param name="connection">调用方已打开的数据库连接。</param>
    /// <param name="transaction">可选的现有事务；为空时在当前连接上直接执行。</param>
    /// <returns>复用该连接与事务的 ORM 客户端，不应由此客户端关闭借入的连接。</returns>
    public static SqlSugarClient Orm(DbConnection connection, DbTransaction? transaction = null)
    {
        var model = new SqlSugarClient(new ConnectionConfig
        {
            DbType = IsPg(connection) ? SqlSugar.DbType.PostgreSQL : SqlSugar.DbType.Sqlite,
            ConnectionString = connection.ConnectionString,
            IsAutoCloseConnection = false,
            InitKeyType = InitKeyType.Attribute
        });
        model.Ado.Connection = connection;
        model.Ado.Transaction = transaction;
        TraceOrm(model, IsPg(connection));
        return model;
    }

    /// <summary>在给定连接和事务上创建只查询指定租户的访问入口。</summary>
    /// <param name="connection">调用方已打开的数据库连接。</param>
    /// <param name="transaction">可选的现有事务；为空时在当前连接上直接执行。</param>
    /// <param name="tenant">路由或已校验上下文中的租户标识，限定本次数据范围。</param>
    /// <returns>仅暴露租户实体查询的上下文。</returns>
    internal static TenantQueries TenantOrm(DbConnection connection, DbTransaction? transaction, string tenant)
        => new(connection, transaction, tenant);

    /// <summary>为 ORM 命令挂接耗时和提供方追踪，避免记录语句及绑定值。</summary>
    /// <param name="client">沿用当前操作所绑定连接的 SqlSugar 客户端。</param>
    /// <param name="pg">当前数据库是否使用 PostgreSQL。</param>
    private static void TraceOrm(SqlSugarClient client, bool pg)
    {
        // A borrowed ORM client belongs to one synchronous unit of work. Capture only
        // timing and provider; never raw statements, bind values, or provider exception text.
        var spans = new Stack<System.Diagnostics.Activity?>();
        client.Aop.OnLogExecuting = (_, _) =>
        {
            var span = ConsoleKit.Infrastructure.Foundation.FoundationModule.Activity.StartActivity("db.orm");
            span?.SetTag("db.system.name", pg ? "postgresql" : "sqlite");
            spans.Push(span);
        };
        client.Aop.OnLogExecuted = (_, _) => Finish(false);
        client.Aop.OnError = _ => Finish(true);
        // 从当前客户端的追踪栈弹出操作，按执行结果结束计时。
        // error：操作失败原因或对外错误说明。
        void Finish(bool error)
        {
            if (!spans.TryPop(out var span)) return;
            if (error) span?.SetStatus(System.Diagnostics.ActivityStatusCode.Error);
            span?.Dispose();
        }
    }

    /// <summary>打开已配置提供方的数据库连接，将释放责任交给调用方。</summary>
    /// <returns>已打开的具体数据库连接，由调用方释放。</returns>
    public DbConnection Open()
    {
        using var activity = ConsoleKit.Infrastructure.Foundation.FoundationModule.Activity.StartActivity("db.connect");
        activity?.SetTag("db.system.name", IsPostgres ? "postgresql" : "sqlite");
        var client = CreateOrmClient();
        try
        {
            if (client.Ado.Connection is not DbConnection c)
                throw new InvalidOperationException("SqlSugar provider must support DbConnection.");
            // The caller owns this concrete connection. Disposal in every existing
            // call site also covers the provider state and transaction resources.
            c.Open();
            return c;
        }
        catch { client.Dispose(); throw; }
    }
    /// <summary>判断连接是否为原生 PostgreSQL 连接。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <returns>连接类型为 NpgsqlConnection 时为 true。</returns>
    public static bool IsPg(DbConnection c) => c is NpgsqlConnection;
    /// <summary>识别 SQLite 或 PostgreSQL 返回的唯一性冲突代码。</summary>
    /// <param name="e">由数据库提供程序抛出的异常。</param>
    /// <returns>当前提供方的错误代码匹配该类约束冲突时为 true。</returns>
    public static bool IsUniqueConflict(DbException e) => e switch
    {
        SqliteException s => s.SqliteExtendedErrorCode is 1555 or 2067,
        PostgresException p => p.SqlState == PostgresErrorCodes.UniqueViolation,
        _ => false
    };
    /// <summary>识别数据库提供方报告的引用完整性冲突。</summary>
    /// <param name="e">由数据库提供程序抛出的异常。</param>
    /// <returns>当前提供方的错误代码匹配该类约束冲突时为 true。</returns>
    public static bool IsReferenceConflict(DbException e) => e switch
    {
        SqliteException s => s.SqliteExtendedErrorCode == 787,
        PostgresException p => p.SqlState == PostgresErrorCodes.ForeignKeyViolation,
        _ => false
    };
    // Serializes a named scope on PostgreSQL across replicas. A Sqlite write transaction already holds a write lock.
    /// <summary>PostgreSQL 在事务内取得指定范围的 advisory lock，SQLite 依赖原事务的写入互斥。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">调用方已开启的事务，数据操作在同一事务内执行。</param>
    /// <param name="scope">决定锁粒度的资源键；同一范围的操作共享该锁。</param>
    public static void Lock(DbConnection c, DbTransaction tx, string scope)
    {
        if (IsPg(c)) Run(c, tx, "SELECT pg_advisory_xact_lock(hashtextextended(CAST($0 AS text),0))", scope);
    }
    private static ConsoleKit.Infrastructure.Foundation.SnowflakeId? ids;
    /// <summary>安装应用共享的 Snowflake ID 生成器。</summary>
    /// <param name="generator">应用统一的 Snowflake 标识生成器。</param>
    internal static void UseIdGenerator(ConsoleKit.Infrastructure.Foundation.SnowflakeId generator) => ids = generator;
    /// <summary>从已配置的 ID 生成器取下一个十进制标识；未配置时抛出无效操作异常。</summary>
    /// <returns>使用固定区域表示的十进制标识。</returns>
    /// <exception cref="System.InvalidOperationException">标识生成器尚未配置。</exception>
    public static string Key() => (ids ?? throw new InvalidOperationException("ID generator not configured.")).NextString();
    /// <summary>获取当前 UTC 时间对应的 Unix 秒数。</summary>
    /// <returns>Unix epoch 至当前 UTC 时间的整秒数。</returns>
    public static long Now() => DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    /// <summary>生成 32 字节加密随机数据并输出为十六进制令牌。</summary>
    /// <returns>64 个十六进制字符组成的随机值。</returns>
    public static string Token() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    /// <summary>以 UTF-8 编码输入后计算 SHA-256，返回十六进制摘要。</summary>
    /// <param name="s">待校验或转换的文本。</param>
    /// <returns>输入文本的十六进制 SHA-256 摘要。</returns>
    public static string Digest(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)));
    /// <summary>绑定参数并执行维护命令，返回提供方报告的受影响行数。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="t">可选的现有事务；为空时在当前连接上直接执行。</param>
    /// <param name="sql">带位置参数的 SQL 命令文本。</param>
    /// <param name="args">按占位符顺序绑定的命令参数。</param>
    /// <returns>数据库报告的受影响行数。</returns>
    public static int Run(DbConnection c, DbTransaction? t, string sql, params object?[] args)
    {
        using var activity = ConsoleKit.Infrastructure.Foundation.FoundationModule.Activity.StartActivity("db.write");
        activity?.SetTag("db.system.name", IsPg(c) ? "postgresql" : "sqlite");
        try { using var cmd = Cmd(c, t, sql, args); return cmd.ExecuteNonQuery(); }
        catch (DbException) { activity?.SetStatus(System.Diagnostics.ActivityStatusCode.Error); throw; }
    }
    /// <summary>执行参数化维护查询，逐行转换为按列名索引的字典。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="t">可选的现有事务；为空时在当前连接上直接执行。</param>
    /// <param name="sql">带位置参数的 SQL 命令文本。</param>
    /// <param name="args">按占位符顺序绑定的命令参数。</param>
    /// <returns>按读取顺序排列的结果行；没有匹配记录时为空列表。</returns>
    public static List<Dictionary<string, object?>> Rows(DbConnection c, DbTransaction? t, string sql, params object?[] args)
    {
        using var activity = ConsoleKit.Infrastructure.Foundation.FoundationModule.Activity.StartActivity("db.read");
        activity?.SetTag("db.system.name", IsPg(c) ? "postgresql" : "sqlite");
        try
        {
            using var cmd = Cmd(c, t, sql, args); using var rd = cmd.ExecuteReader();
            List<Dictionary<string, object?>> result = [];
            while (rd.Read()) { var row = new Dictionary<string, object?>(); for (int i = 0; i < rd.FieldCount; i++) row[rd.GetName(i)] = rd.IsDBNull(i) ? null : rd.GetValue(i); result.Add(row); }
            return result;
        }
        catch (DbException) { activity?.SetStatus(System.Diagnostics.ActivityStatusCode.Error); throw; }
    }
    static readonly Regex SqlParam = new(@"\$(\d+)\b", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    /// <summary>构建当前提供方的数据库命令，将维护语句占位符与参数值绑定。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="t">可选的现有事务；为空时在当前连接上直接执行。</param>
    /// <param name="sql">带位置参数的 SQL 命令文本。</param>
    /// <param name="args">按占位符顺序绑定的命令参数。</param>
    /// <returns>可供执行的提供方命令，调用方负责释放。</returns>
    static DbCommand Cmd(DbConnection c, DbTransaction? t, string sql, object?[] args)
    {
        bool pg = IsPg(c);
        if (pg)
        {
            // Translate application-owned maintenance SQL forms. Request values always use parameters.
            sql = sql.Replace(" COLLATE NOCASE", "", StringComparison.OrdinalIgnoreCase);
            sql = SqlParam.Replace(sql, m => "@p" + m.Groups[1].Value);
        }
        var cmd = c.CreateCommand(); cmd.Transaction = t; cmd.CommandText = sql;
        for (int i = 0; i < args.Length; i++)
        {
            var p = cmd.CreateParameter();
            p.ParameterName = pg ? "p" + i : "$" + i;
            if (pg && args[i] is null && p is NpgsqlParameter np) np.NpgsqlDbType = NpgsqlTypes.NpgsqlDbType.Unknown;
            p.Value = args[i] ?? DBNull.Value;
            cmd.Parameters.Add(p);
        }
        return cmd;
    }
    /// <summary>读取结果行的指定列并转为字符串，缺失或空值按空字符串处理。</summary>
    /// <param name="row">当前读取或待持久化的记录。</param>
    /// <param name="key">配置、声明或资源命名空间内的键。</param>
    /// <returns>字段转换后的文本，或空串。</returns>
    public static string S(Dictionary<string, object?> row, string key) => Convert.ToString(row.GetValueOrDefault(key)) ?? "";
    /// <summary>读取结果行的指定列并转为 64 位整数，缺失或空值按零处理。</summary>
    /// <param name="row">当前读取或待持久化的记录。</param>
    /// <param name="key">配置、声明或资源命名空间内的键。</param>
    /// <returns>字段转换后的整数，或 0。</returns>
    public static long N(Dictionary<string, object?> row, string key) => Convert.ToInt64(row.GetValueOrDefault(key) ?? 0);
}
