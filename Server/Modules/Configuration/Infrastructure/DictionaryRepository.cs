using System.Data.Common;
using SqlSugar;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Configuration;

// 维护字典大类与字典小类的两级结构，支持按大类联动查询和服务端多列排序。
[SugarTable("dictionary_types")]
internal sealed class DictionaryTypeRow : ITenantRow
{
    [SugarColumn(ColumnName="t",IsPrimaryKey=true,Length=120)] public string Tenant {get;set;}="";
    [SugarColumn(ColumnName="id",IsPrimaryKey=true,Length=64)] public string Id {get;set;}="";
    [SugarColumn(ColumnName="code",Length=64)] public string Code {get;set;}="";
    [SugarColumn(ColumnName="name",Length=100)] public string Name {get;set;}="";
    [SugarColumn(ColumnName="description",IsNullable=true,Length=240)] public string? Description {get;set;}
    [SugarColumn(ColumnName="sort_order")] public int SortOrder {get;set;}
    [SugarColumn(ColumnName="active")] public int Active {get;set;}=1;
}

[SugarTable("dictionary_items")]
internal sealed class DictionaryItemRow : ITenantRow
{
    [SugarColumn(ColumnName="t",IsPrimaryKey=true,Length=120)] public string Tenant {get;set;}="";
    [SugarColumn(ColumnName="id",IsPrimaryKey=true,Length=64)] public string Id {get;set;}="";
    [SugarColumn(ColumnName="type_id",Length=64)] public string TypeId {get;set;}="";
    [SugarColumn(ColumnName="code",Length=80)] public string Code {get;set;}="";
    [SugarColumn(ColumnName="label",Length=120)] public string Label {get;set;}="";
    [SugarColumn(ColumnName="value",IsNullable=true,Length=240)] public string? Value {get;set;}
    [SugarColumn(ColumnName="sort_order")] public int SortOrder {get;set;}
    [SugarColumn(ColumnName="active")] public int Active {get;set;}=1;
}

internal sealed record DictionaryTypeItem(string Id,string Code,string Name,string? Description,int SortOrder,bool Active);
internal sealed record DictionaryEntryItem(string Id,string TypeId,string Code,string Label,string? Value,int SortOrder,bool Active);

internal static class DictionaryRepository
{
    internal static List<DictionaryTypeItem> ListTypes(DbConnection c,string tenant,PageQuery page)
    {
        var term=page.Term;
        return TenantOrm(c,null,tenant).Queryable<DictionaryTypeRow>()
            .WhereIF(term.Length>0,x=>SqlFunc.CharIndexNew(x.Name.ToLower(),term)>0||SqlFunc.CharIndexNew(x.Code.ToLower(),term)>0)
            .OrderBy(x=>x.SortOrder).OrderBy(x=>x.Code).OrderBy(x=>x.Id)
            .Select(x=>new{x.Id,x.Code,x.Name,x.Description,x.SortOrder,x.Active})
            .ReadPage(page)
            .ConvertAll(x=>new DictionaryTypeItem(x.Id,x.Code,x.Name,x.Description,x.SortOrder,x.Active!=0));
    }

    internal static DictionaryTypeRow? FindType(DbConnection c,DbTransaction? tx,string tenant,string id)
        =>TenantOrm(c,tx,tenant).Queryable<DictionaryTypeRow>().Where(x=>x.Id==id).First();

    internal static bool TypeCodeExists(DbConnection c,DbTransaction tx,string tenant,string code,string? excludeId=null)
        =>TenantOrm(c,tx,tenant).Queryable<DictionaryTypeRow>()
            .Where(x=>x.Code.ToLower()==code.ToLower())
            .WhereIF(excludeId is not null,x=>x.Id!=excludeId).Any();

    internal static bool HasItems(DbConnection c,DbTransaction tx,string tenant,string typeId)
        =>TenantOrm(c,tx,tenant).Queryable<DictionaryItemRow>().Any(x=>x.TypeId==typeId);

    internal static void InsertType(DbConnection c,DbTransaction tx,DictionaryTypeRow row)
        =>Orm(c,tx).Insertable(row).ExecuteCommand();

    internal static bool UpdateType(DbConnection c,DbTransaction tx,DictionaryTypeRow row)
        =>Orm(c,tx).Updateable<DictionaryTypeRow>()
            .SetColumns(x=>new DictionaryTypeRow{Code=row.Code,Name=row.Name,Description=row.Description,SortOrder=row.SortOrder,Active=row.Active})
            .Where(x=>x.Tenant==row.Tenant&&x.Id==row.Id).ExecuteCommand()>0;

    internal static bool DeleteType(DbConnection c,DbTransaction tx,string tenant,string id)
        =>Orm(c,tx).Deleteable<DictionaryTypeRow>().Where(x=>x.Tenant==tenant&&x.Id==id).ExecuteCommand()>0;

    /// <summary>按大类联动查询字典小类，支持白名单校验的服务端多列排序（例如 sortOrder:asc,code:desc）。</summary>
    internal static List<DictionaryEntryItem> ListItems(DbConnection c,string tenant,string? typeId,string? sort,PageQuery page)
    {
        var term=page.Term;
        var q=TenantOrm(c,null,tenant).Queryable<DictionaryItemRow>()
            .WhereIF(!string.IsNullOrWhiteSpace(typeId),x=>x.TypeId==typeId)
            .WhereIF(term.Length>0,x=>SqlFunc.CharIndexNew(x.Label.ToLower(),term)>0||SqlFunc.CharIndexNew(x.Code.ToLower(),term)>0||SqlFunc.CharIndexNew(SqlFunc.ToLower(SqlFunc.IsNull(x.Value,"")),term)>0);
        var orderClauses=ParseMultiSort(sort);
        if(orderClauses.Count==0)
            q=q.OrderBy(x=>x.SortOrder).OrderBy(x=>x.Code).OrderBy(x=>x.Id);
        else
        {
            foreach(var (col,desc) in orderClauses)
                q=q.OrderByPropertyName(col,desc?OrderByType.Desc:OrderByType.Asc);
            q=q.OrderBy(x=>x.Id);
        }
        return q.Select(x=>new{x.Id,x.TypeId,x.Code,x.Label,x.Value,x.SortOrder,x.Active})
            .ReadPage(page)
            .ConvertAll(x=>new DictionaryEntryItem(x.Id,x.TypeId,x.Code,x.Label,x.Value,x.SortOrder,x.Active!=0));
    }

    static List<(string Property,bool Desc)> ParseMultiSort(string? sort)
    {
        var result=new List<(string,bool)>();
        if(string.IsNullOrWhiteSpace(sort))return result;
        foreach(var part in sort.Split(',',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries))
        {
            var seg=part.Split(':',StringSplitOptions.TrimEntries);
            var key=seg[0].ToLowerInvariant();
            var desc=seg.Length>1&&string.Equals(seg[1],"desc",StringComparison.OrdinalIgnoreCase);
            var prop=key switch{
                "sortorder" or "sort_order"=>nameof(DictionaryItemRow.SortOrder),
                "code"=>nameof(DictionaryItemRow.Code),
                "label"=>nameof(DictionaryItemRow.Label),
                "value"=>nameof(DictionaryItemRow.Value),
                "active"=>nameof(DictionaryItemRow.Active),
                _=>null
            };
            if(prop is not null&&!result.Any(x=>x.Item1==prop))result.Add((prop,desc));
        }
        return result;
    }

    internal static DictionaryItemRow? FindItem(DbConnection c,DbTransaction? tx,string tenant,string id)
        =>TenantOrm(c,tx,tenant).Queryable<DictionaryItemRow>().Where(x=>x.Id==id).First();

    internal static bool ItemCodeExists(DbConnection c,DbTransaction tx,string tenant,string typeId,string code,string? excludeId=null)
        =>TenantOrm(c,tx,tenant).Queryable<DictionaryItemRow>()
            .Where(x=>x.TypeId==typeId&&x.Code.ToLower()==code.ToLower())
            .WhereIF(excludeId is not null,x=>x.Id!=excludeId).Any();

    internal static void InsertItem(DbConnection c,DbTransaction tx,DictionaryItemRow row)
        =>Orm(c,tx).Insertable(row).ExecuteCommand();

    internal static bool UpdateItem(DbConnection c,DbTransaction tx,DictionaryItemRow row)
        =>Orm(c,tx).Updateable<DictionaryItemRow>()
            .SetColumns(x=>new DictionaryItemRow{TypeId=row.TypeId,Code=row.Code,Label=row.Label,Value=row.Value,SortOrder=row.SortOrder,Active=row.Active})
            .Where(x=>x.Tenant==row.Tenant&&x.Id==row.Id).ExecuteCommand()>0;

    internal static bool DeleteItem(DbConnection c,DbTransaction tx,string tenant,string id)
        =>Orm(c,tx).Deleteable<DictionaryItemRow>().Where(x=>x.Tenant==tenant&&x.Id==id).ExecuteCommand()>0;
}
