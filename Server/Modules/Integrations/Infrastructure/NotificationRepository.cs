using System.Data.Common;
using SqlSugar;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Integrations;

// 按请求标识查询和更新外部投递状态，供结果确认与人工核对使用。
internal static class NotificationRepository
{
    /// <summary>按租户、渠道、请求标识及操作者读取外部投递记录。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="channel">投递或模板使用的渠道标识。</param>
    /// <param name="key">当前资源的业务键，按该键精确匹配。</param>
    /// <param name="uid">当前账号标识。</param>
    /// <returns>当前操作者对应的渠道投递记录；没有匹配时为 null。</returns>
    internal static ProviderDeliveryRecord? ByActor(DbConnection c, string tenant, string channel, string key, string uid)
        => TenantOrm(c, null, tenant).Queryable<ProviderDeliveryRecord>().Single(x => x.Channel == channel && x.RequestId == key && x.Actor == uid);

    /// <summary>查询结果未知或长期未完成的请求供离线对账。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="cutoff">长期停留在 submitting 的判定边界。</param>
    /// <returns>按创建时间排序的待对账请求摘要，包含租户、渠道、请求标识和状态。</returns>
    internal static IReadOnlyList<object> Pending(DbConnection c, long cutoff)
        => Orm(c).Queryable<ProviderDeliveryRecord>().Where(x => x.Status == "unknown" || x.Status == "submitting" && x.Created <= cutoff)
            .OrderBy(x => x.Created).Select(x => new { x.Tenant, x.Channel, x.RequestId, x.Status, x.Created }).ToList();

    /// <summary>根据租户、渠道和请求键读取投递记录供维护流程使用。</summary>
    /// <param name="orm">绑定本次数据库工作单元的 SqlSugar 客户端。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="channel">投递或模板使用的渠道标识。</param>
    /// <param name="key">当前资源的业务键，按该键精确匹配。</param>
    /// <returns>与租户、渠道、请求键匹配的记录；不存在时为 null。</returns>
    internal static ProviderDeliveryRecord? Find(SqlSugarClient orm, string tenant, string channel, string key)
        => orm.Queryable<ProviderDeliveryRecord>().Single(x => x.Tenant == tenant && x.Channel == channel && x.RequestId == key);

    /// <summary>对符合条件的未知或超期请求写入人工核对结果。</summary>
    /// <param name="orm">绑定本次数据库工作单元的 SqlSugar 客户端。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="channel">投递或模板使用的渠道标识。</param>
    /// <param name="key">当前资源的业务键，按该键精确匹配。</param>
    /// <param name="outcome">核对或筛选使用的业务结果。</param>
    /// <param name="now">执行判断时的 Unix 时间戳，单位秒。</param>
    /// <param name="cutoff">用于判定过期或清理资格的截止时刻，单位 Unix 秒。</param>
    /// <returns>满足更新或删除条件的行数，未匹配时为 0。</returns>
    internal static int Reconcile(SqlSugarClient orm, string tenant, string channel, string key, string outcome, long now, long cutoff)
        => orm.Updateable<ProviderDeliveryRecord>().SetColumns(x => new ProviderDeliveryRecord { Status = outcome, Finished = now })
            .Where(x => x.Tenant == tenant && x.Channel == channel && x.RequestId == key &&
            (x.Status == "unknown" || x.Status == "submitting" && x.Created <= cutoff)).ExecuteCommand();

    /// <summary>仅将仍处于提交中的外部请求转为最终状态。</summary>
    /// <param name="orm">绑定本次数据库工作单元的 SqlSugar 客户端。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="channel">投递或模板使用的渠道标识。</param>
    /// <param name="id">要操作的记录在当前资源范围内的标识。</param>
    /// <param name="status">用于判定或写回的业务状态。</param>
    /// <param name="finished">记录对应事件的 Unix 时间戳，单位秒。</param>
    /// <returns>满足更新或删除条件的行数，未匹配时为 0。</returns>
    internal static int Finish(SqlSugarClient orm, string tenant, string channel, string id, string status, long finished)
        => orm.Updateable<ProviderDeliveryRecord>().SetColumns(x => new ProviderDeliveryRecord { Status = status, Finished = finished })
            .Where(x => x.Tenant == tenant && x.Channel == channel && x.RequestId == id && x.Status == "submitting").ExecuteCommand();

    /// <summary>登记一次外部提供程序投递请求。</summary>
    /// <param name="orm">绑定本次数据库工作单元的 SqlSugar 客户端。</param>
    /// <param name="row">当前正在处理的持久化记录。</param>
    internal static void Insert(SqlSugarClient orm, ProviderDeliveryRecord row) => orm.Insertable(row).ExecuteCommand();
}
