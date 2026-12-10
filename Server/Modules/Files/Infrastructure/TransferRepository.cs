using System.Data.Common;
using System.Globalization;
using SqlSugar;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Files;

// 读写传输批次并清理过期预检数据；用户历史按租户和操作者查询。
internal static class TransferRepository
{
    /// <summary>为传输批次行注册本次租户过滤条件，返回可继续组合的查询。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的可选事务；为空时通过连接直接读取。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <returns>可继续叠加操作者和批次条件的租户查询。</returns>
    private static ISugarQueryable<TransferBatch> Batches(DbConnection c,DbTransaction? tx,string tenant)
    {
        var orm=Orm(c,tx);
        orm.QueryFilter.AddTableFilter<TransferBatch>(row=>row.tenant==tenant);
        return orm.Queryable<TransferBatch>();
    }

    /// <summary>按租户、操作者及数值批次 ID 获取传输批次。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的可选事务；为空时通过连接直接读取。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="actor">触发操作的账号标识，供归属检查或审计记录使用。</param>
    /// <param name="id">要操作的记录在当前资源范围内的标识。</param>
    /// <returns>匹配的批次；ID 无效或记录不存在时为 null。</returns>
    internal static TransferBatch? Find(DbConnection c,DbTransaction? tx,string tenant,string actor,string id)=>
        long.TryParse(id,NumberStyles.None,CultureInfo.InvariantCulture,out var number)&&number>0?
        Batches(c,tx,tenant).Where(x=>x.actor==actor&&x.id==number).Single():null;

    /// <summary>在事务中标记批次的终止状态并清空规范化内容，同时更新当前行对象。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的当前事务，由外层提交或回滚。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="row">保存预检状态、操作者与统计信息的持久化批次。</param>
    /// <param name="status">用于判定或写回的业务状态。</param>
    internal static void Finish(DbConnection c,DbTransaction tx,string tenant,TransferBatch row,string status) {
        var now=Now();
        Orm(c,tx).Updateable<TransferBatch>().SetColumns(x=>new TransferBatch{status=status,normalized="",updated_at=now})
            .Where(x=>x.tenant==tenant&&x.actor==row.actor&&x.id==row.id).ExecuteCommand();
        row.status=status;row.updated_at=now;
    }

    /// <summary>仅列出当前操作者可访问资源类型的传输批次，按 ID 倒序分页。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的可选事务；为空时通过连接直接读取。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="actor">触发操作的账号标识，供归属检查或审计记录使用。</param>
    /// <param name="providers">当前成员可读取的传输资源键。</param>
    /// <param name="query">页码、每页条数、搜索词及适用的时间区间。</param>
    /// <returns>符合资源、操作者与分页条件的批次，按 ID 降序排列。</returns>
    internal static List<TransferBatch> List(DbConnection c,DbTransaction? tx,string tenant,string actor,string[] providers,PageQuery query)
    {
        var term=query.Term;
        return Batches(c,tx,tenant)
            .Where(x=>x.actor==actor&&SqlFunc.ContainsArray(providers,x.provider))
            .WhereIF(term.Length>0,x=>SqlFunc.CharIndexNew(x.filename.ToLower(),term)>0||SqlFunc.CharIndexNew(x.provider.ToLower(),term)>0||SqlFunc.CharIndexNew(x.status.ToLower(),term)>0)
            .WhereIF(query.From.HasValue,x=>x.created_at>=query.From!.Value).WhereIF(query.To.HasValue,x=>x.created_at<=query.To!.Value)
            .OrderByDescending(x=>x.id)
            .Select(x=>new TransferBatch{id=x.id,provider=x.provider,filename=x.filename,status=x.status,errors=x.errors,
                row_count=x.row_count,create_count=x.create_count,update_count=x.update_count,created_at=x.created_at,updated_at=x.updated_at}).ReadPage(query);
    }

    /// <summary>根据预检指纹寻找同一操作者仍有效的 ready 或 invalid 批次。</summary>
    /// <param name="orm">绑定本次数据库工作单元的 SqlSugar 客户端。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="actor">触发操作的账号标识，供归属检查或审计记录使用。</param>
    /// <param name="provider">在当前上下文中选择数据或存储后端的名称。</param>
    /// <param name="fingerprint">预检时计算的内容指纹，用于识别数据是否已变更。</param>
    /// <param name="expiry">用于判定过期或清理资格的截止时刻，单位 Unix 秒。</param>
    /// <returns>最新的相同预检批次；没有仍在有效期内的匹配记录时为 null。</returns>
    internal static TransferBatch? MatchingPreview(SqlSugarClient orm,string tenant,string actor,string provider,string fingerprint,long expiry)
        =>orm.Queryable<TransferBatch>().Where(x=>x.tenant==tenant&&x.actor==actor&&x.provider==provider&&x.fingerprint==fingerprint
                &&(x.status=="ready"||x.status=="invalid")&&x.created_at>expiry).OrderByDescending(x=>x.id).First();

    /// <summary>清除过期数据并统计当前操作者的待提交及历史批次数。</summary>
    /// <param name="orm">绑定本次数据库工作单元的 SqlSugar 客户端。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="actor">触发操作的账号标识，供归属检查或审计记录使用。</param>
    /// <param name="expiry">用于判定过期或清理资格的截止时刻，单位 Unix 秒。</param>
    /// <param name="pruneBefore">用于判定过期或清理资格的截止时刻，单位 Unix 秒。</param>
    /// <returns>当前待提交数与保留历史数。</returns>
    internal static (int Pending,int History) PruneAndCount(SqlSugarClient orm,string tenant,string actor,long expiry,long pruneBefore)
    {
        orm.Deleteable<TransferBatch>().Where(x=>x.tenant==tenant&&x.actor==actor&&x.created_at<pruneBefore).ExecuteCommand();
        orm.Updateable<TransferBatch>().SetColumns(x=>new TransferBatch{normalized=""})
            .Where(x=>x.tenant==tenant&&x.actor==actor&&x.status=="ready"&&x.created_at<=expiry&&x.normalized!="").ExecuteCommand();
        var pending=orm.Queryable<TransferBatch>()
            .Count(x=>x.tenant==tenant&&x.actor==actor&&x.status=="ready"&&x.created_at>expiry);
        var history=orm.Queryable<TransferBatch>().Count(x=>x.tenant==tenant&&x.actor==actor);
        return (pending,history);
    }

    /// <summary>在当前工作单元中插入新的传输批次。</summary>
    /// <param name="orm">绑定本次数据库工作单元的 SqlSugar 客户端。</param>
    /// <param name="batch">保存预检状态、操作者与统计信息的持久化批次。</param>
    internal static void Insert(SqlSugarClient orm,TransferBatch batch)=>orm.Insertable(batch).ExecuteCommand();

    /// <summary>分批清空过期预检内容并删除超过保留期的历史。</summary>
    /// <param name="store">提供应用数据库连接、事务相关配置和持久化服务。</param>
    /// <param name="expiry">用于判定过期或清理资格的截止时刻，单位 Unix 秒。</param>
    /// <param name="retention">用于判定过期或清理资格的截止时刻，单位 Unix 秒。</param>
    /// <returns>本轮清理内容和删除历史的数量。</returns>
    internal static (int PreviewsCleared,int HistoryDeleted) Prune(Store store,long expiry,long retention){
        using var orm=store.CreateOrmClient();
        var expired=orm.Queryable<TransferBatch>().Where(x=>x.created_at<=expiry&&x.normalized!="").OrderBy(x=>x.id)
            .Take(500).Select(x=>x.id).ToArray();
        var cleared=expired.Length==0?0:orm.Updateable<TransferBatch>().SetColumns(x=>new TransferBatch{normalized=""})
            .Where(x=>expired.Contains(x.id)&&x.created_at<=expiry&&x.normalized!="").ExecuteCommand();
        var old=orm.Queryable<TransferBatch>().Where(x=>x.created_at<retention).OrderBy(x=>x.id).Take(500).Select(x=>x.id).ToArray();
        var deleted=old.Length==0?0:orm.Deleteable<TransferBatch>().Where(x=>old.Contains(x.id)&&x.created_at<retention).ExecuteCommand();
        return (cleared,deleted);
    }
}
