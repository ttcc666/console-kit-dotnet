using System.Data.Common;
using SqlSugar;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Tenancy;

// 向其他模块提供租户列表、名称和启用成员等目录数据。
internal static class TenantDirectory
{
    public static List<SessionTenant> ActiveTenants(DbConnection c, DbTransaction? tx, string uid, long now)
        => Orm(c, tx).Queryable<TnMember>()
            .InnerJoin<TnTenant>((m, t) => m.Tenant == t.Id)
            .Where((m, t) => m.User == uid && m.Active == 1 &&
                SqlFunc.Subqueryable<TnPlatformTenant>().Where(p => p.Tenant == m.Tenant && p.Enabled != 1).NotAny() &&
                SqlFunc.Subqueryable<TenantLifecycleRecord>().Where(l => l.Tenant == m.Tenant &&
                    (l.State != "active" || (l.ExpiresAt.HasValue && l.ExpiresAt.Value <= now))).NotAny())
            .OrderBy((m, t) => t.Name)
            .Select((m, t) => new SessionTenant(t.Id, t.Name, m.Owner)).ToList();

    internal static string? Name(DbConnection c, string tenant)
        => Orm(c).Queryable<TnTenant>().Where(x => x.Id == tenant).Select(x => x.Name).Single();

    internal static int ActiveMembers(DbConnection c, string tenant)
        => TenantOrm(c, null, tenant).Queryable<TnMember>().Count(x => x.Active == 1);

    internal static int RoleCount(DbConnection c, string tenant)
        => TenantOrm(c, null, tenant).Queryable<TnRole>().Count();

    internal static bool IsActiveOwner(DbConnection c, DbTransaction? tx, string user)
        => Orm(c, tx).Queryable<TnMember>().Any(m => m.User == user && m.Owner == 1 && m.Active == 1);

    internal static IReadOnlyList<object> RecipientOptions(DbConnection c, string tenant)
    {
        var db = Orm(c);
        return db.Queryable<TnMember, TnAccount>((m, u) => new JoinQueryInfos(JoinType.Inner, m.User == u.Id))
            .Where((m, u) => m.Tenant == tenant && m.Active == 1).OrderBy((m, u) => u.Email)
            .Select((m, u) => new { name = u.Email, id = m.User }).Take(500).ToList();
    }

    internal static string[] ActiveUsers(DbConnection c, DbTransaction tx, string tenant, string[] group)
        => TenantAccessRepository.ActiveMemberships(Orm(c, tx), tenant).Where(m => group.Contains(m.User)).Select(m => m.User).ToList().ToArray();

    internal static Dictionary<string, object> MemberOptions(DbConnection c, DbTransaction? tx, string tenant)
        => MembershipRepository.ReadMemberOptions(c, tx, tenant);
}
