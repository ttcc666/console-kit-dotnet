using ConsoleKit.Tenancy;
using ConsoleKit.Identity;
using System.Data.Common;
using SqlSugar;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Files;

// 文件列表、详情和用量统计共用可见范围，避免汇总泄露不可见文件的大小。
internal static class FileAssetRepository
{
    sealed class FileUsage { public long Bytes {get;set;} }
    internal sealed class FileListItem {
        public string Id {get;set;}="";
        public string Name {get;set;}="";
        public string Provider {get;set;}="";
        public long Bytes {get;set;}
        public long Created {get;set;}
        public string Actor {get;set;}="";
        public string? Department {get;set;}
    }

    /// <summary>组合租户过滤器与文件数据权限；本人和部门范围在同一条查询中求并集。</summary>
    /// <param name="orm">绑定了已验证租户的只读查询入口。</param>
    /// <param name="scope">该成员针对文件资源的本人、部门或全租户可见范围。</param>
    /// <returns>可继续叠加文件状态、搜索和分页条件的查询。</returns>
    static ISugarQueryable<FileAssetRow,FileMemberDepartmentRow> Scoped(TenantQueries orm,DataScope scope){
        var query=orm.Queryable<FileAssetRow>().LeftJoin<FileMemberDepartmentRow>((f,m)=>f.Tenant==m.Tenant&&f.Actor==m.UserId);
        if(!scope.Allowed||!scope.All){
            var departments=scope.Departments.ToArray();
            if(!scope.Allowed||!scope.Own&&departments.Length==0)query.Where((f,m)=>false);
            else if(departments.Length==0)query.Where((f,m)=>f.Actor==scope.User);
            else if(scope.Own)query.Where((f,m)=>f.Actor==scope.User||SqlFunc.ContainsArray(departments,m.Department!));
            else query.Where((f,m)=>SqlFunc.ContainsArray(departments,m.Department!));
        }
        return query;
    }

    /// <summary>在成员可见范围内查找 ready 文件。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的可选事务；为空时通过连接直接读取。</param>
    /// <param name="scope">当前指标适用的采集范围。</param>
    /// <param name="id">要操作的记录在当前资源范围内的标识。</param>
    /// <returns>文件行；不存在、无权读取或 ID 无效均为 null。</returns>
    internal static FileAssetRow? FindReady(DbConnection c,DbTransaction? tx,DataScope scope,string id)=>FileRules.ValidId(id)
        ? Scoped(TenantOrm(c,tx,scope.Tenant),scope).Where((f,m)=>f.Id==id&&f.State=="ready").Select((f,m)=>f).Single()
        : null;
    /// <summary>按租户、ID 和预期旧状态更新文件状态。</summary>
    /// <param name="orm">绑定本次数据库工作单元的 SqlSugar 客户端。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="id">要操作的记录在当前资源范围内的标识。</param>
    /// <param name="previous">调用方要求仍然匹配的旧状态。</param>
    /// <param name="next">操作完成后要保存的新状态或下一调度时刻。</param>
    /// <returns>受影响行数；为零时调用方未取得本次状态转换。</returns>
    internal static int Transition(SqlSugarClient orm,string tenant,string id,string previous,string next)=>
        orm.Updateable<FileAssetRow>().SetColumns(x=>new FileAssetRow{State=next})
            .Where(x=>x.Tenant==tenant&&x.Id==id&&x.State==previous).ExecuteCommand();
    /// <summary>仅在文件仍处于指定状态时删除元数据。</summary>
    /// <param name="orm">绑定本次数据库工作单元的 SqlSugar 客户端。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="id">要操作的记录在当前资源范围内的标识。</param>
    /// <param name="state">用于判定或写回的业务状态。</param>
    /// <returns>受影响行数。</returns>
    internal static int Remove(SqlSugarClient orm,string tenant,string id,string state)=>
        orm.Deleteable<FileAssetRow>().Where(x=>x.Tenant==tenant&&x.Id==id&&x.State==state).ExecuteCommand();
    /// <summary>对当前租户所有文件元数据汇总字节数，供配额检查使用。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的可选事务；为空时通过连接直接读取。</param>
    /// <param name="t">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <returns>当前租户文件的累计字节数。</returns>
    internal static long Usage(System.Data.Common.DbConnection c,System.Data.Common.DbTransaction? tx,string t)
        =>TenantOrm(c,tx,t).Queryable<FileAssetRow>()
            .Select(x=>new FileUsage{Bytes=SqlFunc.IsNull(SqlFunc.AggregateSum(x.Bytes),0L)}).Single().Bytes;

    /// <summary>分页加载可见文件并汇总同一权限范围内的字节用量。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="scope">同时约束列表和用量汇总的权限范围。</param>
    /// <param name="query">页码、每页条数、搜索词及适用的时间区间。</param>
    /// <returns>Rows 为请求分页中的文件，Usage 为同一可见数据范围内的总字节数。</returns>
    internal static (List<FileListItem> Rows,long Usage) List(DbConnection c,DataScope scope,PageQuery query)
    {
        var term=query.Term;
        var orm=TenantOrm(c,null,scope.Tenant);
        var rows=Scoped(orm,scope).Where((f,m)=>f.State=="ready")
            .WhereIF(term.Length>0,(f,m)=>SqlFunc.CharIndexNew(f.Name.ToLower(),term)>0)
            .WhereIF(query.From.HasValue,(f,m)=>f.Created>=query.From!.Value).WhereIF(query.To.HasValue,(f,m)=>f.Created<=query.To!.Value)
            .OrderBy((f,m)=>f.Created,OrderByType.Desc).OrderBy((f,m)=>f.Id)
            .Select((f,m)=>new FileListItem { Id=f.Id,Name=f.Name,Provider=f.Provider,Bytes=f.Bytes,
                Created=f.Created,Actor=f.Actor,Department=m.Department }).ReadPage(query);
        var usage=Scoped(orm,scope)
            .Select((f,m)=>new FileUsage { Bytes=SqlFunc.IsNull(SqlFunc.AggregateSum(f.Bytes),0L) })
            .Single().Bytes;
        return (rows,usage);
    }

    /// <summary>将领域对象转换为持久化行后插入当前事务。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的当前事务，由外层提交或回滚。</param>
    /// <param name="asset">包含租户、文件 ID、存储后端、大小及状态的资产元数据。</param>
    internal static void Insert(DbConnection c,DbTransaction tx,FileAsset asset)
        =>Orm(c,tx).Insertable(FileAssetRow.FromDomain(asset)).ExecuteCommand();

    /// <summary>跨租户读取非 ready 的文件元数据供离线恢复使用。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <returns>需要核对的跨租户未完成资产清单。</returns>
    internal static IReadOnlyList<object> Pending(DbConnection c)
        =>Store.Orm(c).Queryable<FileAssetRow>().Where(x=>x.State!="ready")
                .OrderBy(x=>x.Tenant).OrderBy(x=>x.Id).Select(x=>new{x.Tenant,x.Id,x.Provider,x.State,x.Bytes}).ToList();

    /// <summary>按租户与 ID 查询文件，包括需要恢复的中间状态。</summary>
    /// <param name="orm">绑定本次数据库工作单元的 SqlSugar 客户端。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="id">要操作的记录在当前资源范围内的标识。</param>
    /// <returns>包含中间状态的资产行；该租户下没有指定 ID 时为 null。</returns>
    internal static FileAssetRow? Find(SqlSugarClient orm,string tenant,string id)
        =>orm.Queryable<FileAssetRow>().Single(x=>x.Tenant==tenant&&x.Id==id);
}
