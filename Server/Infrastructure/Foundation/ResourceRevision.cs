using System.Data.Common;
using SqlSugar;
using static ConsoleKit.Infrastructure.Persistence.Store;
namespace ConsoleKit.Infrastructure.Foundation;

// 用租户、资源类型和业务 ID 定位编辑版本，列表可一次读取当前页的版本。
[SugarTable("resource_revisions")]
internal sealed class ResourceRevision
{
    [SugarColumn(ColumnName = "tenant", Length = 64, IsPrimaryKey = true)] public string Tenant { get; set; } = "";
    [SugarColumn(ColumnName = "kind", Length = 40, IsPrimaryKey = true)] public string Kind { get; set; } = "";
    [SugarColumn(ColumnName = "resource_id", Length = 80, IsPrimaryKey = true)] public string ResourceId { get; set; } = "";
    [SugarColumn(ColumnName = "version")] public long Version { get; set; }
    [SugarColumn(ColumnName = "created_at")] public long CreatedAt { get; set; }
    [SugarColumn(ColumnName = "created_by", Length = 80)] public string CreatedBy { get; set; } = "";
    [SugarColumn(ColumnName = "updated_at")] public long UpdatedAt { get; set; }
    [SugarColumn(ColumnName = "updated_by", Length = 80)] public string UpdatedBy { get; set; } = "";

    /// <summary>按租户、资源种类和业务标识读取当前编辑版本，无版本记录时为零。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">可选的现有事务；为空时在当前连接上直接执行。</param>
    /// <param name="t">要读写的租户标识。</param>
    /// <param name="kind">资源、记录或迁移对象的类别。</param>
    /// <param name="id">本次操作定位的业务标识。</param>
    /// <returns>当前编辑版本，未登记时为 0。</returns>
    public static long VersionOf(DbConnection c, DbTransaction? tx, string t, string kind, string id)
        => Orm(c, tx).Queryable<ResourceRevision>().Where(x => x.Tenant == t && x.Kind == kind && x.ResourceId == id)
            .Select(x => x.Version).First();

    /// <summary>用一次查询读取当前页的资源版本，空 ID 集合直接返回空映射。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">可选的现有事务；为空时在当前连接上直接执行。</param>
    /// <param name="tenant">路由或已校验上下文中的租户标识，限定本次数据范围。</param>
    /// <param name="kind">资源、记录或迁移对象的类别。</param>
    /// <param name="ids">当前页中需要读取编辑版本的资源标识。</param>
    /// <returns>以本页的资源 ID 为键的版本映射。</returns>
    internal static IReadOnlyDictionary<string, long> VersionsForPage(DbConnection c, DbTransaction? tx, string tenant, string kind, string[] ids)
    {
        if (ids.Length == 0) return new Dictionary<string, long>(StringComparer.Ordinal);
        using var operation = FoundationModule.Activity.StartActivity("resource_revision.page");
        operation?.SetTag("page.rows", ids.Length);
        return Orm(c, tx).Queryable<ResourceRevision>()
            .Where(x => x.Tenant == tenant && x.Kind == kind && ids.Contains(x.ResourceId))
            .Select(x => new { x.ResourceId, x.Version }).ToList()
            .ToDictionary(x => x.ResourceId, x => x.Version, StringComparer.Ordinal);
    }

    /// <summary>推进已有资源版本，首次修改时创建版本记录并记下操作者。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">调用方已开启的事务，数据操作在同一事务内执行。</param>
    /// <param name="t">要读写的租户标识。</param>
    /// <param name="kind">资源、记录或迁移对象的类别。</param>
    /// <param name="id">本次操作定位的业务标识。</param>
    /// <param name="actor">执行本次变更的账号标识，供审计关联。</param>
    public static void Advance(DbConnection c, DbTransaction tx, string t, string kind, string id, string actor)
    {
        var now = Now();
        var unit = Orm(c, tx);
        var changed = unit.Updateable<ResourceRevision>().SetColumns(x => new ResourceRevision
        {
            Version = x.Version + 1,
            UpdatedAt = now,
            UpdatedBy = actor
        })
            .Where(x => x.Tenant == t && x.Kind == kind && x.ResourceId == id).ExecuteCommand();
        if (changed == 0) unit.Insertable(new ResourceRevision
        {
            Tenant = t,
            Kind = kind,
            ResourceId = id,
            Version = 1,
            CreatedAt = now,
            CreatedBy = actor,
            UpdatedAt = now,
            UpdatedBy = actor
        }).ExecuteCommand();

    }
}
