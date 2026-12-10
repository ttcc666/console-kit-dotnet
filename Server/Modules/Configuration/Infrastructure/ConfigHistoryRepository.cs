using System.Data.Common;
using System.Text.Json;
using SqlSugar;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Configuration;

// 读取配置快照和分页版本记录，查询同时限定租户和资源标识。
internal static class ConfigHistoryRepository
{
    /// <summary>读取当前配置并解析历史记录需要的字段。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的可选事务；为空时通过连接直接读取。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="id">要操作的记录在当前资源范围内的标识。</param>
    /// <returns>配置快照；记录不存在时为 null。</returns>
    internal static ConfigHistory.Snapshot? Read(DbConnection c,DbTransaction? tx,string tenant,string id) {
        var row=ConfigurationRepository.ForTenant(c,tx,tenant).Queryable<ConfigEntryRecord>().Where(r=>r.id==id).First();
        return row is null?null:new(row.name,row.value);
    }

    static ISugarQueryable<ConfigVersionRow> Versions(DbConnection c,DbTransaction? tx,string tenant,string id)
        =>ConfigurationRepository.ForTenant(c,tx,tenant).Queryable<ConfigVersionRow>().Where(r=>r.id==id);
    /// <summary>查询该配置的最大已保存版本号。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的可选事务；为空时通过连接直接读取。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="id">要操作的记录在当前资源范围内的标识。</param>
    /// <returns>最新版本；无历史时为 0。</returns>
    internal static long Latest(DbConnection c,DbTransaction? tx,string tenant,string id)
        =>Versions(c,tx,tenant,id).OrderByDescending(r=>r.version).Select(r=>r.version).First();
    /// <summary>写入指定版本的配置快照及变更来源；由调用方提交事务。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的当前事务，由外层提交或回滚。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="id">要操作的记录在当前资源范围内的标识。</param>
    /// <param name="version">操作依据的记录版本。</param>
    /// <param name="data">本次操作需要解析的原始字段。</param>
    /// <param name="actor">触发操作的账号标识，供归属检查或审计记录使用。</param>
    /// <param name="action">持久化到审计或版本记录的动作标识。</param>
    /// <param name="at">记录对应事件的 Unix 时间戳，单位秒。</param>
    /// <param name="source">源文本、源数据或该操作的发起来源。</param>
    internal static void Insert(DbConnection c,DbTransaction tx,string tenant,string id,long version,ConfigHistory.Snapshot data,string? actor,string action,long? at,long? source)
        =>Orm(c,tx).Insertable(new ConfigVersionRow{
            t=tenant,id=id,version=version,name=data.Name,value=data.Value,actor=actor,action=action,at=at,source_version=source
        }).ExecuteCommand();

    /// <summary>根据搜索词及时间范围分页查询配置历史，按版本倒序排列。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="id">要操作的记录在当前资源范围内的标识。</param>
    /// <param name="query">页码、每页条数、搜索词及适用的时间区间。</param>
    /// <returns>按版本从新到旧排列的记录，额外读取一条供调用方判断是否还有下一页。</returns>
    internal static List<ConfigVersionRow> Page(DbConnection c,string tenant,string id,PageQuery query)
    {
        var term=query.Term;
        return Versions(c,null,tenant,id)
            .WhereIF(term.Length>0,row=>SqlFunc.CharIndexNew(row.name.ToLower(),term)>0||SqlFunc.CharIndexNew(row.action.ToLower(),term)>0)
            .WhereIF(query.From.HasValue,row=>row.at>=query.From!.Value).WhereIF(query.To.HasValue,row=>row.at<=query.To!.Value)
            .OrderByDescending(row=>row.version).ReadPage(query);
    }

    /// <summary>加载指定租户配置的某一次修订。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的当前事务，由外层提交或回滚。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="id">要操作的记录在当前资源范围内的标识。</param>
    /// <param name="version">操作依据的记录版本。</param>
    /// <returns>匹配的历史行；不存在时为 null。</returns>
    internal static ConfigVersionRow? Version(DbConnection c,DbTransaction tx,string tenant,string id,long version)
        =>Versions(c,tx,tenant,id).Where(r=>r.version==version).First();
}
