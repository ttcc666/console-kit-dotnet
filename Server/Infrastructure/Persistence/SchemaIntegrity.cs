using System.Data.Common;
using System.Text.RegularExpressions;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Infrastructure.Persistence;

// 从数据库元数据读取实际约束和索引，与已发布的结构要求逐项核对。
// Database metadata only. This validator never generates a repair statement.
internal sealed class SchemaIntegrity
{
    /// <summary>描述实际索引的列、排序和谓词。</summary>
    /// <param name="Table">数据表名称或已登记的表结构。</param>
    /// <param name="Name">对外显示名称或本次定位的键名。</param>
    /// <param name="Keys">按索引定义排序的键列名称。</param>
    /// <param name="Collations">索引各列使用的排序规则。</param>
    /// <param name="Unique">是否要求唯一索引。</param>
    /// <param name="Predicate">部分索引的筛选谓词。</param>
    /// <param name="IsBtree">索引访问方法是否为 B-tree。</param>
    readonly record struct Index(string Table, string Name, string[] Keys, string[] Collations, bool Unique, string Predicate, bool IsBtree);
    /// <summary>描述实际外键的目标与删除行为。</summary>
    /// <param name="Table">数据表名称或已登记的表结构。</param>
    /// <param name="Columns">按声明顺序排列的列定义或列名。</param>
    /// <param name="Target">当前操作所涉及的目标资源。</param>
    /// <param name="TargetColumns">外键引用的目标列。</param>
    /// <param name="Delete">外键的删除规则。</param>
    readonly record struct ForeignKey(string Table, string Columns, string Target, string TargetColumns, string Delete);
    readonly HashSet<ForeignKey> foreignKeys = [];
    readonly Dictionary<string, List<Index>> indexes = new(StringComparer.Ordinal);
    readonly Dictionary<(string Table, string Column), string> defaults = [];
    readonly bool pg;

    /// <summary>建立与目标数据库提供方对应的结构完整性检查器。</summary>
    /// <param name="postgres">是否采用 PostgreSQL 的元数据及约束语义。</param>
    internal SchemaIntegrity(bool postgres = false) => pg = postgres;

    /// <summary>将目标表的约束、默认值及索引差异收集到错误列表中。</summary>
    /// <param name="table">数据表名称或已登记的表结构。</param>
    /// <param name="errors">字段级错误或当前检查累计的诊断集合。</param>
    internal void Check(string table, List<string> errors)
    {
        foreach (var expected in SchemaRequirements.ForeignKeys.Where(x => x.Table == table))
            if (!foreignKeys.Contains(new(table, expected.Columns, expected.Target, expected.TargetColumns, expected.Delete)))
                errors.Add($"Missing or mismatched foreign key on {table}({expected.Columns}) -> {expected.Target}({expected.TargetColumns}), ON DELETE {expected.Delete}.");

        var available = indexes.GetValueOrDefault(table) ?? [];
        foreach (var expected in SchemaRequirements.UniqueKeys.Where(x => x.Table == table))
        {
            var keys = expected.Columns.Split(',');
            if (!available.Any(x => x.Unique && x.Predicate.Length == 0 && x.IsBtree &&
                x.Keys.Length == keys.Length && x.Keys.Select(k => k.Replace(" desc", "", StringComparison.Ordinal)).ToHashSet(StringComparer.Ordinal).SetEquals(keys) &&
                (pg || expected.SqliteCollation is null || x.Collations.SequenceEqual([expected.SqliteCollation], StringComparer.Ordinal))))
                errors.Add($"Missing or mismatched unique key on {table}({expected.Columns}).");
        }
        foreach (var expected in SchemaRequirements.Indexes.Where(x => x.Table == table && (!x.PgOnly || pg)))
        {
            var keys = expected.Columns.ToLowerInvariant().Split(',');
            if (!available.Any(x => x.Name == expected.Name && x.Unique == expected.Unique && x.IsBtree &&
                CanonicalPredicate(x.Predicate) == CanonicalPredicate(expected.Predicate ?? "") &&
                x.Keys.SequenceEqual(keys, StringComparer.Ordinal)))
                errors.Add($"Missing or mismatched index {expected.Name} on {table}.");
        }
        foreach (var expected in SchemaRequirements.Defaults.Where(x => x.Table == table))
            if (CanonicalPredicate(defaults.GetValueOrDefault((table, expected.Column), "")) != CanonicalPredicate(expected.Value))
                errors.Add($"Missing or mismatched default on {table}.{expected.Column}.");
    }

    /// <summary>读取提供方系统目录，建立可与结构契约比较的元数据快照。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">调用方已开启的事务，数据操作在同一事务内执行。</param>
    /// <param name="pg">当前数据库是否使用 PostgreSQL。</param>
    /// <param name="known">允许检查的已知数据库表名。</param>
    /// <returns>已知表的实际数据库约束、默认值及索引信息。</returns>
    internal static SchemaIntegrity Read(DbConnection c, DbTransaction tx, bool pg, IReadOnlyCollection<string> known)
    {
        var result = new SchemaIntegrity(pg);
        if (known.Count == 0) return result;
        var allowed = known.ToHashSet(StringComparer.Ordinal);
        var foreign = pg ? Rows(c, tx, """
            SELECT src.relname AS table_name,k.oid::text AS object_id,src_col.attname AS source_column,
                tgt.relname AS target_table,tgt_col.attname AS target_column,col.ord AS position,
                CASE k.confdeltype WHEN 'a' THEN 'NO ACTION' WHEN 'c' THEN 'CASCADE'
                    WHEN 'n' THEN 'SET NULL' WHEN 'r' THEN 'RESTRICT' WHEN 'd' THEN 'SET DEFAULT' END AS on_delete
            FROM pg_catalog.pg_constraint k
            JOIN pg_catalog.pg_class src ON src.oid=k.conrelid
            JOIN pg_catalog.pg_namespace ns ON ns.oid=src.relnamespace
            JOIN pg_catalog.pg_class tgt ON tgt.oid=k.confrelid AND tgt.relnamespace=ns.oid
            CROSS JOIN LATERAL unnest(k.conkey,k.confkey) WITH ORDINALITY col(src_att,tgt_att,ord)
            JOIN pg_catalog.pg_attribute src_col ON src_col.attrelid=src.oid AND src_col.attnum=col.src_att
            JOIN pg_catalog.pg_attribute tgt_col ON tgt_col.attrelid=tgt.oid AND tgt_col.attnum=col.tgt_att
            WHERE ns.nspname=current_schema() AND k.contype='f' AND k.convalidated
            """) : Rows(c, tx, """
            SELECT t.name AS table_name,CAST(f.id AS TEXT) AS object_id,f."from" AS source_column,
                f."table" AS target_table,f."to" AS target_column,f.seq AS position,f.on_delete
            FROM sqlite_master t JOIN pragma_foreign_key_list(t.name) f
            WHERE t.type='table' AND t.name NOT LIKE 'sqlite_%'
            """);
        foreach (var group in foreign.Where(r => allowed.Contains(S(r, "table_name"))).GroupBy(r => (S(r, "table_name"), S(r, "object_id"))))
        {
            var parts = group.OrderBy(r => N(r, "position")).ToArray();
            result.foreignKeys.Add(new(group.Key.Item1, string.Join(",", parts.Select(r => S(r, "source_column"))),
                S(parts[0], "target_table"), string.Join(",", parts.Select(r => S(r, "target_column"))), S(parts[0], "on_delete")));
        }

        var indexRows = pg ? Rows(c, tx, """
            SELECT t.relname AS table_name,idx.relname AS index_name,p.n AS position,
                pg_get_indexdef(i.indexrelid,p.n,true) AS column_key,
                '' AS collation_name,(i.indoption[p.n-1] & 1) AS is_desc,
                i.indisunique::int AS is_unique,COALESCE(pg_get_expr(i.indpred,i.indrelid),'') AS predicate,
                (a.amname='btree')::int AS is_btree
            FROM pg_catalog.pg_index i
            JOIN pg_catalog.pg_class t ON t.oid=i.indrelid
            JOIN pg_catalog.pg_namespace ns ON ns.oid=t.relnamespace
            JOIN pg_catalog.pg_class idx ON idx.oid=i.indexrelid
            JOIN pg_catalog.pg_am a ON a.oid=idx.relam
            CROSS JOIN LATERAL generate_series(1,i.indnkeyatts) p(n)
            WHERE ns.nspname=current_schema() AND i.indisvalid AND i.indisready AND i.indislive
            """) : Rows(c, tx, """
            SELECT t.name AS table_name,i.name AS index_name,x.seqno AS position,
                x.name AS column_key,x.coll AS collation_name,x."desc" AS is_desc,
                i."unique" AS is_unique,CASE WHEN i.partial=1 THEN COALESCE(ddl.sql,'<partial>') ELSE '' END AS predicate,
                1 AS is_btree
            FROM sqlite_master t JOIN pragma_index_list(t.name) i
            JOIN pragma_index_xinfo(i.name) x
            LEFT JOIN sqlite_master ddl ON ddl.type='index' AND ddl.name=i.name
            WHERE t.type='table' AND t.name NOT LIKE 'sqlite_%' AND x."key"=1
            """);
        foreach (var group in indexRows.Where(r => allowed.Contains(S(r, "table_name"))).GroupBy(r => (S(r, "table_name"), S(r, "index_name"))))
        {
            var parts = group.OrderBy(r => N(r, "position")).ToArray();
            var first = parts[0];
            var predicate = S(first, "predicate");
            if (!pg && predicate.Length > 0)
            {
                var where = Regex.Match(predicate, @"\bWHERE\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                if (where.Success) predicate = predicate[(where.Index + where.Length)..].Trim().TrimEnd(';');
            }
            var row = new Index(group.Key.Item1, group.Key.Item2,
                parts.Select(r => CanonicalColumn(S(r, "column_key"), N(r, "is_desc") != 0)).ToArray(),
                parts.Select(r => S(r, "collation_name").ToLowerInvariant()).ToArray(),
                N(first, "is_unique") == 1, predicate, N(first, "is_btree") == 1);
            if (!result.indexes.TryGetValue(row.Table, out var entries)) result.indexes[row.Table] = entries = [];
            entries.Add(row);
        }

        var defaultRows = pg ? Rows(c, tx, """
            SELECT table_name,column_name,column_default AS default_value
            FROM information_schema.columns WHERE table_schema=current_schema() AND column_default IS NOT NULL
            """) : Rows(c, tx, """
            SELECT t.name AS table_name,p.name AS column_name,p.dflt_value AS default_value
            FROM sqlite_master t JOIN pragma_table_info(t.name) p
            WHERE t.type='table' AND t.name NOT LIKE 'sqlite_%' AND p.dflt_value IS NOT NULL
            """);
        foreach (var r in defaultRows.Where(r => allowed.Contains(S(r, "table_name"))))
            result.defaults[(S(r, "table_name"), S(r, "column_name"))] = S(r, "default_value");
        return result;
    }

    /// <summary>归一化索引列、表达式和排序方向，消除提供方的表示差异。</summary>
    /// <param name="input">调用方提交的待处理数据。</param>
    /// <param name="desc">是否按降序解释索引列。</param>
    /// <returns>用于与已发布结构要求比较的规范字符串。</returns>
    static string CanonicalColumn(string input, bool desc)
    {
        // The contract uses simple identifiers and lower(email), plus sort
        // direction. PostgreSQL may spell lower((email)::text) in its catalog.
        var s = Regex.Replace(input, @"\s+(?:ASC|DESC)(?:\s+NULLS\s+(?:FIRST|LAST))?$", "", RegexOptions.IgnoreCase)
            .Trim().Replace("\"", "", StringComparison.Ordinal).ToLowerInvariant();
        if (s is "lower((email)::text)" or "lower(email::text)") s = "lower(email)";
        return s + (desc ? " desc" : "");
    }

    /// <summary>归一化部分索引谓词，保留字符串常量供精确比较。</summary>
    /// <param name="input">调用方提交的待处理数据。</param>
    /// <returns>用于与已发布结构要求比较的规范字符串。</returns>
    static string CanonicalPredicate(string input)
    {
        // Only the simple installed literals/equality in SchemaRequirements.
        // Keep literal case and internal spaces; remove catalog-added casts
        // and balanced outer parentheses, not operators from arbitrary SQL.
        var s = input.Trim();
        while (s.Length >= 2 && s[0] == '(' && s[^1] == ')') s = s[1..^1].Trim();
        var simple = Regex.Match(s, @"^(?:(?:""?([a-z_][a-z0-9_]*)""?)\s*=\s*)?('(?:[^']|'')*'|[0-9]+)(?:\s*::\s*(?:text|bigint|integer|character varying))?$",
            RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
        if (!simple.Success) return s;
        return (simple.Groups[1].Success ? simple.Groups[1].Value.ToLowerInvariant() + "=" : "") + simple.Groups[2].Value;
    }
}
