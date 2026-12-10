using System.Data.Common;
using SqlSugar;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Operations;

internal static class ActivityLogRepository
{
    internal static int Count(DbConnection c, string tenant, long from, long until)
        => TenantOrm(c, null, tenant).Queryable<OpsAuditRow>().Count(x => x.At >= from && x.At < until);

    internal static List<ActivityLog.AccessItem> AccessRows(DbConnection c, string? tenant, string[] events, PageQuery query)
        => Orm(c).Queryable<OpsAuditRow, OpsAccountRow, OpsAuditIpRow>((x, u, ip) => new JoinQueryInfos(
                JoinType.Left, x.Actor == u.Id,
                JoinType.Left, x.Id == ip.Id))
            .Where((x, u, ip) => events.Contains(x.Action)).WhereIF(tenant is null, (x, u, ip) => x.Tenant == null)
            .WhereIF(tenant is not null, (x, u, ip) => x.Tenant == tenant)
            .WhereIF(query.Term.Length > 0, (x, u, ip) => SqlFunc.CharIndexNew(x.Action.ToLower(), query.Term) > 0 || SqlFunc.CharIndexNew(SqlFunc.IsNull(u.Email, "").ToLower(), query.Term) > 0 || SqlFunc.CharIndexNew(SqlFunc.ToLower(SqlFunc.IsNull(ip.Ip, "")), query.Term) > 0 || SqlFunc.CharIndexNew(SqlFunc.ToLower(SqlFunc.IsNull(ip.IpLocation, "")), query.Term) > 0)
            .WhereIF(query.From.HasValue, (x, u, ip) => x.At >= query.From!.Value).WhereIF(query.To.HasValue, (x, u, ip) => x.At <= query.To!.Value)
            .OrderBy((x, u, ip) => x.Id, OrderByType.Desc)
            .Select((x, u, ip) => new ActivityLog.AccessItem { Sequence = x.Id, @event = x.Action, at = x.At, actor = SqlFunc.IsNull(u.Email, "—"), ip = ip.Ip, ipLocation = ip.IpLocation })
            .ReadPage(query);
}
