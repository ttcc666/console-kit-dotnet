using System.Data.Common;
using SqlSugar;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Integrations.Delivery;

// 维护 2 级自定义消息分类以及投递批次与分类的绑定关系。
[SugarTable("message_categories")]
internal sealed class MessageCategoryRow : ITenantRow
{
    [SugarColumn(ColumnName = "t", IsPrimaryKey = true, Length = 120)] public string Tenant { get; set; } = "";
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true, Length = 64)] public string Id { get; set; } = "";
    [SugarColumn(ColumnName = "parent_id", IsNullable = true, Length = 64)] public string? ParentId { get; set; }
    [SugarColumn(ColumnName = "name", Length = 80)] public string Name { get; set; } = "";
    [SugarColumn(ColumnName = "code", Length = 64)] public string Code { get; set; } = "";
    [SugarColumn(ColumnName = "sort_order")] public int SortOrder { get; set; }
    [SugarColumn(ColumnName = "enabled")] public int Enabled { get; set; } = 1;
}

[SugarTable("delivery_batch_categories")]
internal sealed class DeliveryBatchCategoryRow
{
    [SugarColumn(ColumnName = "batch_id", IsPrimaryKey = true)] public long BatchId { get; set; }
    [SugarColumn(ColumnName = "category_id", Length = 64)] public string CategoryId { get; set; } = "";
}

internal sealed record MessageCategoryItem(string Id, string? ParentId, string Name, string Code, int SortOrder, bool Enabled);
internal sealed record MessageCategoryNode(string Id, string? ParentId, string Name, string Code, int SortOrder, bool Enabled, MessageCategoryNode[] Children);

internal static class MessageCategoryRepository
{
    internal static List<MessageCategoryRow> List(DbConnection c, DbTransaction? tx, string tenant, bool onlyEnabled = false)
        => TenantOrm(c, tx, tenant).Queryable<MessageCategoryRow>()
            .WhereIF(onlyEnabled, x => x.Enabled == 1)
            .OrderBy(x => x.SortOrder).OrderBy(x => x.Name).OrderBy(x => x.Id)
            .ToList();

    internal static MessageCategoryRow? Find(DbConnection c, DbTransaction? tx, string tenant, string id)
        => TenantOrm(c, tx, tenant).Queryable<MessageCategoryRow>().Where(x => x.Id == id).First();

    internal static bool CodeExists(DbConnection c, DbTransaction tx, string tenant, string code, string? excludeId = null)
        => TenantOrm(c, tx, tenant).Queryable<MessageCategoryRow>()
            .Where(x => x.Code.ToLower() == code.ToLower())
            .WhereIF(excludeId is not null, x => x.Id != excludeId)
            .Any();

    internal static bool HasChildren(DbConnection c, DbTransaction tx, string tenant, string id)
        => TenantOrm(c, tx, tenant).Queryable<MessageCategoryRow>().Any(x => x.ParentId == id);

    internal static bool IsReferenced(DbConnection c, DbTransaction tx, string id)
        => Orm(c, tx).Queryable<DeliveryBatchCategoryRow>().Any(x => x.CategoryId == id);

    internal static void Insert(DbConnection c, DbTransaction tx, MessageCategoryRow row)
        => Orm(c, tx).Insertable(row).ExecuteCommand();

    internal static bool Update(DbConnection c, DbTransaction tx, MessageCategoryRow row)
        => Orm(c, tx).Updateable<MessageCategoryRow>()
            .SetColumns(x => new MessageCategoryRow { ParentId = row.ParentId, Name = row.Name, Code = row.Code, SortOrder = row.SortOrder, Enabled = row.Enabled })
            .Where(x => x.Tenant == row.Tenant && x.Id == row.Id).ExecuteCommand() > 0;

    internal static bool Delete(DbConnection c, DbTransaction tx, string tenant, string id)
        => Orm(c, tx).Deleteable<MessageCategoryRow>().Where(x => x.Tenant == tenant && x.Id == id).ExecuteCommand() > 0;

    internal static void BindBatch(DbConnection c, DbTransaction tx, long batchId, string? categoryId)
    {
        if (string.IsNullOrWhiteSpace(categoryId)) return;
        var orm = Orm(c, tx);
        if (orm.Updateable<DeliveryBatchCategoryRow>().SetColumns(x => x.CategoryId == categoryId)
            .Where(x => x.BatchId == batchId).ExecuteCommand() == 0)
            orm.Insertable(new DeliveryBatchCategoryRow { BatchId = batchId, CategoryId = categoryId }).ExecuteCommand();
    }

    internal static (string? Id, string? Name) ReadBatchCategory(DbConnection c, string tenant, long batchId)
    {
        var link = Orm(c).Queryable<DeliveryBatchCategoryRow>().Where(x => x.BatchId == batchId).First();
        if (link is null) return (null, null);
        var cat = Find(c, null, tenant, link.CategoryId);
        return (link.CategoryId, cat?.Name);
    }

    internal static MessageCategoryNode[] BuildTree(IEnumerable<MessageCategoryRow> rows)
    {
        var list = rows.ToList();
        var byParent = list.GroupBy(x => x.ParentId ?? "").ToDictionary(g => g.Key, g => g.ToList());
        MessageCategoryNode Map(MessageCategoryRow r) => new(r.Id, r.ParentId, r.Name, r.Code, r.SortOrder, r.Enabled != 0,
            byParent.TryGetValue(r.Id, out var children) ? children.Select(Map).ToArray() : []);
        return byParent.TryGetValue("", out var roots) ? roots.Select(Map).ToArray() : [];
    }
}
