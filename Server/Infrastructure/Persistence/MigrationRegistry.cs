using System.Reflection;
using System.Text.RegularExpressions;
using SqlSugar;

namespace ConsoleKit.Infrastructure.Persistence;

// 登记迁移版本、校验信息及执行方式，供迁移计划和应用流程共用。
[SugarTable("consolekit_schema_history")]
internal sealed class MigrationLedgerEntry
{
    [SugarColumn(ColumnName = "version", IsPrimaryKey = true)]
    public int Version { get; set; }
    [SugarColumn(ColumnName = "migration_key", Length = 120)]
    public string MigrationKey { get; set; } = "";
    [SugarColumn(ColumnName = "checksum", Length = 64)]
    public string Checksum { get; set; } = "";
    [SugarColumn(ColumnName = "applied_at")]
    public long AppliedAt { get; set; }
}

[SugarTable("consolekit_restore_checks")]
internal sealed class BackupVerificationRecord
{
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true, Length = 32)]
    public string Id { get; set; } = "";
    [SugarColumn(ColumnName = "manifest_sha", Length = 64)]
    public string ManifestHash { get; set; } = "";
    [SugarColumn(ColumnName = "checked_at")]
    public long CheckedAt { get; set; }
    [SugarColumn(ColumnName = "database_format", Length = 32)]
    public string Format { get; set; } = "";
    [SugarColumn(ColumnName = "local_count")]
    public int LocalCount { get; set; }
    [SugarColumn(ColumnName = "key_count")]
    public int KeyCount { get; set; }
    [SugarColumn(ColumnName = "remote_count")]
    public int RemoteCount { get; set; }
}

/// <summary>描述迁移拥有的表、列和主键。</summary>
/// <param name="Name">对外显示名称或本次定位的键名。</param>
/// <param name="Columns">按声明顺序排列的列定义或列名。</param>
/// <param name="Key">配置、声明或资源命名空间内的键。</param>
internal sealed record MigrationTable(string Name, string Columns, string Key)
{
    /// <summary>解析已登记的列名与类型，并生成使用序号比较的映射。</summary>
    /// <value>以列名为键、登记的类型名为值的只读映射，键按序号比较。</value>
    internal IReadOnlyDictionary<string, string> ExpectedColumns => Columns.Split(',')
        .Select(value => value.Split(':')).ToDictionary(p => p[0], p => p[1], StringComparer.Ordinal);
    /// <summary>按声明顺序返回主键列名，未登记主键时返回空数组。</summary>
    /// <value>组成主键的列名数组，未声明主键时为空。</value>
    internal string[] ExpectedKey => Key.Length == 0 ? [] : Key.Split(',');
}
/// <summary>描述编号迁移及其建表策略。</summary>
/// <param name="Version">记录或认证票据的版本号。</param>
/// <param name="Key">配置、声明或资源命名空间内的键。</param>
/// <param name="Mode">当前采用的范围模式或迁移执行方式。</param>
/// <param name="Tables">当前迁移需要创建或核验的表清单。</param>
/// <param name="Apply">执行当前迁移的委托。</param>
internal sealed record MigrationSpec(int Version, string Key, string Mode, IReadOnlyList<MigrationTable> Tables, Action<Store> Apply)
{
    internal MigrationTable? ExtendedTable { get; init; }
    internal IEnumerable<MigrationTable> ResultTables => ExtendedTable is null ? Tables : Tables.Append(ExtendedTable);
    /// <summary>根据版本、迁移键、执行模式与各表定义计算迁移摘要。</summary>
    /// <value>当前迁移声明的摘要字符串，用于核对安装历史。</value>
    internal string Checksum => Store.Digest(string.Join("|", Version, Key, Mode,
        string.Join(";", ResultTables.Select(x => $"{x.Name}/{x.Columns}/{x.Key}"))));
}
internal static partial class MigrationRegistry
{
    internal static readonly MigrationTable History = new("consolekit_schema_history", "version:int,migration_key:text,checksum:text,applied_at:int", "version");
    internal static readonly MigrationTable Verification = new("consolekit_restore_checks", "id:text,manifest_sha:text,checked_at:int,database_format:text,local_count:int,key_count:int,remote_count:int", "id");

    // The initial schema for this product line; version and checksum identify this installation.
    internal static readonly IReadOnlyList<MigrationTable> InitialTables = [
        new("tenants","id:text,name:text","id"),
        new("accounts","id:text,email:text,hash:text,version:int","id"),
        new("platform_tenants","t:text,enabled:int","t"),
        new("members","t:text,u:text,owner:int,active:int,department:text","t,u"),
        new("roles","t:text,id:text,name:text,grants:text","t,id"),
        new("member_roles","t:text,u:text,r:text","t,u,r"),
        new("departments","t:text,id:text,name:text,parent_id:text","t,id"),
        new("dictionary_entries","t:text,id:text,name:text,entry_group:text,entry_key:text,label:text,active:int","t,id"),
        new("config_entries","t:text,id:text,name:text,value:text","t,id"),
        new("inbox","t:text,u:text,id:text,title:text,body:text,at:int,seen:int","t,u,id"),
        new("jobs","t:text,id:text,u:text,name:text,body:text,minutes:int,due:int,enabled:int","t,id"),
        new("audit","seq:int,t:text,actor:text,action:text,target:text,at:int","seq"),
        new("audit_details","seq:int,before_json:text,after_json:text","seq"),
        new("job_runs","t:text,job:text,id:text,source:text,status:text,created:int,started:int,finished:int,error:text,actor:text,retry_of:text","t,job,id"),
        new("job_alerts","t:text,job:text,run:text,created:int,message:text","t,job,run"),
        new("tokens","digest:text,kind:text,t:text,email:text,u:text,expires:int","digest"),
        new("identities","issuer:text,subject:text,u:text","issuer,subject"),
        new("platform_admins","u:text","u"),
        new("mfa_factors","u:text,secret:text,last_step:int","u"),
        new("mfa_recovery","u:text,digest:text","u,digest"),
        new("mfa_pending","u:text,session_digest:text,secret:text,expires:int","u"),
        new("mfa_attempts","u:text,window_start:int,attempts:int","u"),
        new("auth_sessions","id:text,u:text,version:int,client:text,created_at:int,last_seen_at:int,expires_at:int,revoked_at:int","id"),
        new("config_versions","t:text,id:text,version:int,name:text,value:text,at:int,actor:text,action:text,source_version:int","t,id,version"),
        new("failure_events","id:text,t:text,occurred_at:int,event_name:text","id"),
        new("invitations","id:text,t:text,email:text,digest:text,created:int,expires:int,status:text,closed:int","id"),
        new("announcements","t:text,id:text,title:text,body:text,author:text,at:int","t,id"),
        new("file_assets","t:text,id:text,provider:text,name:text,bytes:int,created:int,actor:text,state:text","t,id"),
        new("positions","t:text,id:text,name:text,code:text,description:text,active:int","t,id"),
        new("member_positions","t:text,u:text,p:text","t,u,p"),
        new("role_data_scopes","t:text,r:text,scope:text","t,r"),
        new("role_scope_departments","t:text,r:text,department:text","t,r,department"),
        new("menu_nodes","t:text,id:text,kind:text,label:text,labels_json:text,parent_id:text,route_key:text,permission:text,sort_order:int,visible:int","t,id"),
        new("integration_deliveries","t:text,channel:text,request_id:text,actor:text,payload_hash:text,status:text,created:int,finished:int","t,channel,request_id"),
        new("wechat_pay_intents","order_id:text,app_id:text,merchant_id:text,total:int,currency:text,intent_hash:text,status:text,prepay_id:text,provider_id:text,created:int,confirmed:int","order_id"),
        new("wechat_pay_callbacks","event_id:text,order_id:text,provider_id:text,received:int","event_id")
    ];

    internal static readonly MigrationSpec Baseline = new(1, "initial-clean-install", "initialize-new-schema", InitialTables, SchemaMigrations.ApplyBaseline);

    /// <summary>合并已发布基础迁移与模块扩展，按版本排序并检查登记一致性。</summary>
    /// <param name="extension">基础迁移之外，由业务模块提供的迁移集合。</param>
    /// <returns>按版本排序的迁移定义列表。</returns>
    internal static IReadOnlyList<MigrationSpec> Build(IReadOnlyList<MigrationSpec>? extension)
    {
        var all = new List<MigrationSpec>{
            Baseline,
            NewTable<BackupVerificationRecord>(2,"restore-verification",Verification.Name,Verification.Columns,Verification.Key)
        };
        if (extension is not null) all.AddRange(extension);
        all.Sort((a, b) => a.Version.CompareTo(b.Version));
        if (all.Any(m => m.Version < 1) || all.Select(m => m.Version).Distinct().Count() != all.Count || all.Select(m => m.Key).Distinct(StringComparer.Ordinal).Count() != all.Count)
            throw new InvalidOperationException("Migration versions and names must be positive and unique.");
        var declared = all.SelectMany(m => m.Tables).Select(table => table.Name);
        if (declared.Distinct(StringComparer.Ordinal).Count() != declared.Count() || declared.Contains(History.Name))
            throw new InvalidOperationException("A table is declared more than once in the migration catalog.");
        return all;
    }

    /// <summary>从实体类的 [SugarTable] 与 [SugarColumn] 特性自动推导表结构并构造迁移定义。</summary>
    internal static MigrationSpec NewTable<T>(int version, string key) where T : class, new()
    {
        var tableAttr = typeof(T).GetCustomAttribute<SugarTable>()
            ?? throw new InvalidOperationException($"{typeof(T).Name} must declare [SugarTable].");
        var cols = new List<string>();
        var pks = new List<string>();
        foreach (var prop in typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            var col = prop.GetCustomAttribute<SugarColumn>();
            if (col?.IsIgnore == true) continue;
            var colName = col?.ColumnName ?? prop.Name;
            var underlying = Nullable.GetUnderlyingType(prop.PropertyType) ?? prop.PropertyType;
            var colType = underlying == typeof(string) ? "text"
                : underlying == typeof(int) || underlying == typeof(long) || underlying == typeof(short) || underlying == typeof(byte) ? "int"
                : underlying == typeof(bool) ? "bool"
                : underlying == typeof(double) || underlying == typeof(float) || underlying == typeof(decimal) ? "float"
                : underlying == typeof(byte[]) ? "blob"
                : throw new InvalidOperationException($"Unsupported column CLR type {underlying.Name} on {typeof(T).Name}.{prop.Name}.");
            cols.Add($"{colName}:{colType}");
            if (col?.IsPrimaryKey == true) pks.Add(colName);
        }
        return NewTable<T>(version, key, tableAttr.TableName, string.Join(',', cols), string.Join(',', pks));
    }

    /// <summary>根据类型映射和声明的键列构造单表迁移定义。</summary>
    /// <typeparam name="T">与目标表映射的实体类型。</typeparam>
    /// <param name="version">记录或认证票据的版本号。</param>
    /// <param name="key">配置、声明或资源命名空间内的键。</param>
    /// <param name="table">数据表名称或已登记的表结构。</param>
    /// <param name="columns">按声明顺序排列的列定义或列名。</param>
    /// <param name="primaryKey">按键顺序声明的主键列。</param>
    /// <returns>描述该表创建策略和校验结构的迁移记录。</returns>
    internal static MigrationSpec NewTable<T>(int version, string key, string table, string columns, string primaryKey) where T : class, new()
    {
        CheckIdentifier(table);
        var spec = new MigrationTable(table, columns, primaryKey);
        foreach (var column in spec.ExpectedColumns)
        {
            CheckIdentifier(column.Key);
            if (column.Value is not ("int" or "text" or "blob" or "float" or "bool"))
                throw new InvalidOperationException("Unsupported schema column type: " + column.Value);
        }
        if (spec.ExpectedKey.Length == 0 || spec.ExpectedKey.Except(spec.ExpectedColumns.Keys).Any())
            throw new InvalidOperationException("Migration table must have a declared primary key.");
        // Reject a model whose effective table differs from the named migration target: its
        // CodeFirst DDL would escape the startup-safe allow-list.
        CheckModel<T>(table);
        return new(version, key, "sqlsugar-codefirst-create-only", [spec], store => CreateMissing<T>(store, spec));
    }

    /// <summary>通过登记的模型创建缺少的表，已有结构由验证流程核对。</summary>
    /// <typeparam name="T">供 Code First 建表使用的实体类型。</typeparam>
    /// <param name="store">提供数据库连接和应用存储配置的服务。</param>
    /// <param name="spec">当前待检查、执行或登记的迁移定义。</param>
    internal static void CreateMissing<T>(Store store, MigrationTable spec) where T : class, new()
    {
        CheckModel<T>(spec.Name);
        // Never run CodeFirst against an existing table. It may rebuild SQLite tables or
        // rewrite columns on PostgreSQL. Named migration locks are held by the caller.
        using var orm = store.CreateOrmClient();
        if (!orm.DbMaintenance.IsAnyTable(spec.Name, false)) orm.CodeFirst.InitTables<T>();
    }

    /// <summary>对照迁移声明核查实体的表名、列映射和主键。</summary>
    /// <typeparam name="T">需要与登记表名比较的实体类型。</typeparam>
    /// <param name="table">数据表名称或已登记的表结构。</param>
    /// <exception cref="System.InvalidOperationException">实体与已登记的映射要求不符。</exception>
    static void CheckModel<T>(string table)
    {
        var attribute = typeof(T).GetCustomAttribute<SugarTable>();
        if (attribute?.TableName != table)
            throw new InvalidOperationException("CodeFirst target must be explicitly mapped to " + table + ".");
    }
    /// <summary>检查维护 DDL 使用的标识符是否符合固定字符和长度限制。</summary>
    /// <param name="value">调用者提供、需要读取或校验的值。</param>
    /// <exception cref="System.InvalidOperationException">标识符不符合迁移工具允许的格式。</exception>
    internal static void CheckIdentifier(string value)
    {
        if (!Identifier().IsMatch(value)) throw new InvalidOperationException("Invalid migration identifier.");
    }
    /// <summary>返回用于验证数据库标识符的编译期正则表达式。</summary>
    /// <returns>与当前维护格式匹配的正则表达式。</returns>
    [GeneratedRegex(@"^[a-z][a-z0-9_]{0,62}\z", RegexOptions.CultureInvariant)]
    private static partial Regex Identifier();
}
