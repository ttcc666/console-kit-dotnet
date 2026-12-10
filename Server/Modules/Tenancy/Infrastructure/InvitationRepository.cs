using System.Data.Common;
using SqlSugar;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Tenancy;

// 按租户读取邀请记录，通过状态更新完成撤销。
internal static class InvitationRepository
{
    /// <summary>根据摘要读取尚未到期的邀请凭据，未知或失效时返回 null。</summary>
    /// <param name="db">沿用当前操作所绑定连接的 SqlSugar 客户端。</param>
    /// <param name="digest">一次性凭据的摘要，以持久化摘要匹配原始令牌。</param>
    /// <param name="now">当前时刻的 Unix 秒数，供有效期比较。</param>
    /// <returns>有效的邀请令牌行，未找到或过期时为 null。</returns>
    internal static TnToken? Current(SqlSugarClient db, string digest, long now)
        => db.Queryable<TnToken>().Where(x => x.Digest == digest && x.Kind == "invite" && x.Expires > now
                    && SqlSugar.SqlFunc.Subqueryable<TnInvitation>().Where(i => i.Digest == digest && i.Status == "pending" && i.Expires > now).Any()
                    && !SqlSugar.SqlFunc.Subqueryable<TnPlatformTenant>().Where(p => p.Tenant == x.Tenant && p.Enabled != 1).Any()).First();

    /// <summary>按租户、搜索和时间条件返回邀请历史分页。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tenant">路由或已校验上下文中的租户标识，限定本次数据范围。</param>
    /// <param name="query">包含页码、每页数量与可选搜索词的查询参数。</param>
    /// <returns>当前租户的邀请历史页。</returns>
    internal static List<TnInvitation> List(DbConnection c, string tenant, PageQuery query)
    {
        var term = query.Term;
        return TenantOrm(c, null, tenant).Queryable<TnInvitation>().WhereIF(term.Length > 0, i => SqlFunc.CharIndexNew(i.Email.ToLower(), term) > 0)
                .WhereIF(query.From.HasValue, i => i.Created >= query.From!.Value).WhereIF(query.To.HasValue, i => i.Created <= query.To!.Value).OrderByDescending(i => i.Created)
                .OrderByDescending(i => i.Id).ReadPage(query);
    }

    /// <summary>根据租户及邀请标识读取历史记录，不匹配时返回 null。</summary>
    /// <param name="db">沿用当前操作所绑定连接的 SqlSugar 客户端。</param>
    /// <param name="tenant">路由或已校验上下文中的租户标识，限定本次数据范围。</param>
    /// <param name="id">本次操作定位的业务标识。</param>
    /// <returns>本租户的邀请历史行，不存在时为 null。</returns>
    internal static TnInvitation? Find(SqlSugarClient db, string tenant, string id)
        => db.Queryable<TnInvitation>().Where(i => i.Tenant == tenant && i.Id == id).First();

    /// <summary>将本租户指定邀请更新为撤销状态并记录结束时间。</summary>
    /// <param name="db">沿用当前操作所绑定连接的 SqlSugar 客户端。</param>
    /// <param name="tenant">路由或已校验上下文中的租户标识，限定本次数据范围。</param>
    /// <param name="id">本次操作定位的业务标识。</param>
    /// <param name="now">当前时刻的 Unix 秒数，供有效期比较。</param>
    internal static void Revoke(SqlSugarClient db, string tenant, string id, long now)
        => db.Updateable<TnInvitation>().SetColumns(i => new TnInvitation { Status = "revoked", Closed = now })
                .Where(i => i.Tenant == tenant && i.Id == id).ExecuteCommand();
}
