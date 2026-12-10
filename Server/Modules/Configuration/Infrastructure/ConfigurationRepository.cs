using System.Data.Common;
using SqlSugar;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Configuration;

// 为配置实体注册对应列名的租户过滤器，并提供列表与写入操作。
internal static class ConfigurationRepository
{
    internal static object? Snapshot(DbConnection c,DbTransaction tx,string t,string kind,string id) {
        if(kind=="config"){
            var record=ForTenant(c,tx,t).Queryable<ConfigEntryRecord>().Where(r=>r.id==id).First();
            return record is null?null:new{record.name,value="[不记录配置值]"};
        }
        var entry=ForTenant(c,tx,t).Queryable<DictionaryEntryRecord>().Where(r=>r.id==id).First();
        return entry is null?null:new{entry.name,data=new{group=entry.entry_group,key=entry.entry_key,entry.label,active=entry.active!=0}};
    }

    /// <summary>创建借用当前连接的 SqlSugar 客户端，为配置模块不同映射列注册同一租户过滤值。</summary>
    internal static SqlSugarClient ForTenant(DbConnection c,DbTransaction? tx,string tenant)
    {
        var orm=Orm(c,tx);
        orm.QueryFilter.AddTableFilter<DictionaryEntryRecord>(r=>r.t==tenant);
        orm.QueryFilter.AddTableFilter<ConfigEntryRecord>(r=>r.t==tenant);
        orm.QueryFilter.AddTableFilter<ConfigVersionRow>(r=>r.t==tenant);
        orm.QueryFilter.AddTableFilter<MenuNodeRow>(r=>r.t==tenant);
        orm.QueryFilter.AddTableFilter<LocaleOverride>(r=>r.tenant==tenant);
        orm.QueryFilter.AddTableFilter<ContentTemplate>(r=>r.tenant==tenant);
        orm.QueryFilter.AddTableFilter<ContentTemplateRevision>(r=>r.tenant==tenant);
        return orm;
    }

    /// <summary>查询特定租户及资源类型的记录，按名称和 ID 排序后分页。</summary>
    public static List<Dictionary<string,object?>> List(DbConnection c,DbTransaction? tx,string tenant,string kind,PageQuery page,string? q=null)
    {
        var search=(q??"").Trim().ToLowerInvariant();
        if(kind=="config")
            return ForTenant(c,tx,tenant).Queryable<ConfigEntryRecord>()
                .WhereIF(search.Length>0,r=>SqlFunc.CharIndexNew(r.name.ToLower(),search)>0)
                .OrderBy(r=>r.name).OrderBy(r=>r.id).ReadPage(page)
                .Select(r=>new Dictionary<string,object?>{["id"]=r.id,["name"]=r.name,["data"]=new{value=r.value}}).ToList();
        return ForTenant(c,tx,tenant).Queryable<DictionaryEntryRecord>()
            .WhereIF(search.Length>0,r=>SqlFunc.CharIndexNew(r.name.ToLower(),search)>0)
            .OrderBy(r=>r.name).OrderBy(r=>r.id).ReadPage(page)
            .Select(r=>new Dictionary<string,object?>{["id"]=r.id,["name"]=r.name,
                ["data"]=new{group=r.entry_group,key=r.entry_key,label=r.label,active=r.active!=0}}).ToList();
    }

    internal static void InsertDictionary(DbConnection c,DbTransaction tx,string tenant,string id,string name,string group,string entryKey,string label,bool active)
        =>Orm(c,tx).Insertable(new DictionaryEntryRecord{t=tenant,id=id,name=name,entry_group=group,entry_key=entryKey,label=label,active=active?1:0}).ExecuteCommand();

    internal static int UpdateDictionary(DbConnection c,DbTransaction tx,string tenant,string id,string name,string group,string entryKey,string label,bool active)
        =>Orm(c,tx).Updateable<DictionaryEntryRecord>()
            .SetColumns(r=>new DictionaryEntryRecord{name=name,entry_group=group,entry_key=entryKey,label=label,active=active?1:0})
            .Where(r=>r.t==tenant&&r.id==id).ExecuteCommand();

    internal static void InsertConfig(DbConnection c,DbTransaction tx,string tenant,string id,string name,string value)
        =>Orm(c,tx).Insertable(new ConfigEntryRecord{t=tenant,id=id,name=name,value=value}).ExecuteCommand();

    internal static int UpdateConfig(DbConnection c,DbTransaction tx,string tenant,string id,string name,string value)
        =>Orm(c,tx).Updateable<ConfigEntryRecord>().SetColumns(r=>new ConfigEntryRecord{name=name,value=value})
            .Where(r=>r.t==tenant&&r.id==id).ExecuteCommand();
}
