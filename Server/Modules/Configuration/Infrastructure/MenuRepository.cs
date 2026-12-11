using System.Data.Common;
using System.Text.Json;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Configuration;

// 读取租户菜单并写入节点；更新和删除均同时匹配租户与节点 ID。
internal static class MenuRepository
{
    internal const string Platform = SharedScopes.Platform;
    static string Table(string scope)=>scope switch {
        Platform=>"platform_menu_nodes",SharedScopes.Draft=>"menu_template_nodes",_=>"menu_nodes"
    };

    /// <summary>读取实际持久化的租户菜单节点，按显示顺序排序。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的可选事务；为空时通过连接直接读取。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <returns>按显示顺序、标签、节点 ID 排列的已保存节点。</returns>
    internal static List<MenuNodeRow> StoredRows(DbConnection c,DbTransaction? tx,string tenant)
        =>ConfigurationRepository.ForTenant(c,tx,tenant).Queryable<MenuNodeRow>().AS(Table(tenant)).OrderBy(r=>r.sort_order).OrderBy(r=>r.label).OrderBy(r=>r.id)
            .ToList();

    internal static MenuNodeContract[] Stored(DbConnection c,DbTransaction? tx,string tenant)
    {
        var settings=Orm(c,tx).Queryable<MenuNodeSettings>().Where(r=>r.t==tenant).ToList().ToDictionary(r=>r.id);
        return StoredRows(c,tx,tenant).Select(r=>{
            var s=settings.GetValueOrDefault(r.id);
            var component=s?.component_key??r.route_key;
            var labels=string.IsNullOrWhiteSpace(r.labels_json)?null:JsonSerializer.Deserialize<Dictionary<string,string>>(r.labels_json);
            return new MenuNodeContract(r.id,r.kind,r.label,r.parent_id,component,r.permission,r.sort_order,r.visible==1,
                r.icon,r.label_key,r.kind=="menu"?r.route_key:null,s?.enabled!=0,s?.version??1,labels is {Count:>0}?labels:null);
        }).ToArray();
    }

    internal static void SaveSettings(DbConnection c,DbTransaction tx,MenuNodeSettings settings)
    {
        var orm=Orm(c,tx);
        if(orm.Updateable(settings).ExecuteCommand()==0)orm.Insertable(settings).ExecuteCommand();
    }

    /// <summary>新增菜单节点或按租户与节点 ID 更新可编辑字段。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的当前事务，由外层提交或回滚。</param>
    /// <param name="row">当前正在处理的持久化记录。</param>
    /// <param name="create">为 true 时创建新记录，为 false 时按已有标识更新。</param>
    internal static void Save(DbConnection c,DbTransaction tx,MenuNodeRow row,bool create)
    {
        var orm=Orm(c,tx);
        if(create)orm.Insertable(row).AS(Table(row.t)).ExecuteCommand();
        else orm.Updateable(row).AS(Table(row.t)).UpdateColumns(r=>new{r.label,r.labels_json,r.parent_id,r.route_key,r.permission,r.sort_order,r.visible,r.icon,r.label_key})
            .Where(r=>r.t==row.t&&r.id==row.id).ExecuteCommand();
    }

    /// <summary>删除指定租户的菜单节点，由调用方处理权限和节点关系。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的当前事务，由外层提交或回滚。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="id">要操作的记录在当前资源范围内的标识。</param>
    internal static void Delete(DbConnection c,DbTransaction tx,string tenant,string id)
    {
        var orm=Orm(c,tx);
        orm.Deleteable<MenuNodeSettings>().Where(r=>r.t==tenant&&r.id==id).ExecuteCommand();
        orm.Deleteable<MenuNodeRow>().AS(Table(tenant)).Where(r=>r.t==tenant&&r.id==id).ExecuteCommand();
    }
}
