using System.Data.Common;
using SqlSugar;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Configuration;

// 维护后端接口元数据、操作日志开关配置，以及权限点与多接口地址的关联关系。
[SugarTable("api_endpoints")]
internal sealed class ApiEndpointRow
{
    [SugarColumn(ColumnName="id",IsPrimaryKey=true,Length=160)] public string Id {get;set;}="";
    [SugarColumn(ColumnName="group_name",Length=80)] public string GroupName {get;set;}="";
    [SugarColumn(ColumnName="method",Length=16)] public string Method {get;set;}="";
    [SugarColumn(ColumnName="route",Length=200)] public string Route {get;set;}="";
    [SugarColumn(ColumnName="operation_id",IsNullable=true,Length=100)] public string? OperationId {get;set;}
    [SugarColumn(ColumnName="summary",IsNullable=true,Length=200)] public string? Summary {get;set;}
    [SugarColumn(ColumnName="log_enabled")] public int LogEnabled {get;set;}=1;
    [SugarColumn(ColumnName="log_request")] public int LogRequest {get;set;}
    [SugarColumn(ColumnName="log_response")] public int LogResponse {get;set;}
    [SugarColumn(ColumnName="synced_at")] public long SyncedAt {get;set;}
}

[SugarTable("menu_node_apis")]
internal sealed class MenuNodeApiRow : ITenantRow
{
    [SugarColumn(ColumnName="t",IsPrimaryKey=true,Length=120)] public string Tenant {get;set;}="";
    [SugarColumn(ColumnName="node_id",IsPrimaryKey=true,Length=64)] public string NodeId {get;set;}="";
    [SugarColumn(ColumnName="api_id",IsPrimaryKey=true,Length=160)] public string ApiId {get;set;}="";
}

internal sealed record ApiEndpointItem(
    string Id,string GroupName,string Method,string Route,string? OperationId,string? Summary,
    bool LogEnabled,bool LogRequest,bool LogResponse,long SyncedAt);
internal sealed record ApiEndpointGroup(string GroupName,ApiEndpointItem[] Items);

internal static class ApiEndpointRepository
{
    internal static List<ApiEndpointItem> List(DbConnection c,string? q)
    {
        var term=(q??"").Trim().ToLowerInvariant();
        return Orm(c).Queryable<ApiEndpointRow>()
            .WhereIF(term.Length>0,x=>SqlFunc.CharIndexNew(x.Route.ToLower(),term)>0||SqlFunc.CharIndexNew(x.GroupName.ToLower(),term)>0||SqlFunc.CharIndexNew(SqlFunc.ToLower(SqlFunc.IsNull(x.OperationId,"")),term)>0)
            .OrderBy(x=>x.GroupName).OrderBy(x=>x.Route).OrderBy(x=>x.Method)
            .ToList()
            .ConvertAll(x=>new ApiEndpointItem(x.Id,x.GroupName,x.Method,x.Route,x.OperationId,x.Summary,x.LogEnabled!=0,x.LogRequest!=0,x.LogResponse!=0,x.SyncedAt));
    }

    internal static ApiEndpointGroup[] GroupTree(List<ApiEndpointItem> items)
        =>items.GroupBy(x=>x.GroupName).OrderBy(g=>g.Key,StringComparer.Ordinal)
            .Select(g=>new ApiEndpointGroup(g.Key,g.ToArray())).ToArray();

    internal static int Sync(DbConnection c,DbTransaction tx,IEnumerable<ApiEndpointRow> discovered)
    {
        var orm=Orm(c,tx);
        var existing=orm.Queryable<ApiEndpointRow>().ToList().ToDictionary(x=>x.Id,StringComparer.Ordinal);
        int count=0;
        var inserts=new List<ApiEndpointRow>();
        foreach(var item in discovered)
        {
            if(existing.TryGetValue(item.Id,out var prev))
            {
                orm.Updateable<ApiEndpointRow>().SetColumns(x=>new ApiEndpointRow{
                    GroupName=item.GroupName,Method=item.Method,Route=item.Route,OperationId=item.OperationId,SyncedAt=item.SyncedAt})
                    .Where(x=>x.Id==item.Id).ExecuteCommand();
                count++;
            }
            else
            {
                inserts.Add(item);
                existing[item.Id]=item;
                count++;
            }
        }
        if(inserts.Count>0)orm.Insertable(inserts).ExecuteCommand();
        return count;
    }

    internal static bool UpdateLogConfig(DbConnection c,DbTransaction tx,string id,bool? logEnabled,bool? logRequest,bool? logResponse,string? summary)
    {
        var orm=Orm(c,tx);
        var row=orm.Queryable<ApiEndpointRow>().Where(x=>x.Id==id).First();
        if(row is null)return false;
        if(logEnabled.HasValue)row.LogEnabled=logEnabled.Value?1:0;
        if(logRequest.HasValue)row.LogRequest=logRequest.Value?1:0;
        if(logResponse.HasValue)row.LogResponse=logResponse.Value?1:0;
        if(summary is not null)row.Summary=summary.Trim();
        return orm.Updateable(row).Where(x=>x.Id==id).ExecuteCommand()>0;
    }

    internal static string[] GetNodeApis(DbConnection c,string tenant,string nodeId)
        =>TenantOrm(c,null,tenant).Queryable<MenuNodeApiRow>().Where(x=>x.NodeId==nodeId).Select(x=>x.ApiId).ToList().ToArray();

    internal static void ReplaceNodeApis(DbConnection c,DbTransaction tx,string tenant,string nodeId,string[] apiIds)
    {
        var orm=Orm(c,tx);
        orm.Deleteable<MenuNodeApiRow>().Where(x=>x.Tenant==tenant&&x.NodeId==nodeId).ExecuteCommand();
        var distinct=apiIds.Where(x=>!string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.Ordinal).ToArray();
        if(distinct.Length>0)
            orm.Insertable(distinct.Select(a=>new MenuNodeApiRow{Tenant=tenant,NodeId=nodeId,ApiId=a}).ToArray()).ExecuteCommand();
    }
}
