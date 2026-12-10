using System.Data.Common;
using SqlSugar;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Tenancy;

// 为平台管理和所有权操作读取租户及候选成员信息。
internal static class TenantAdministrationRepository
{
    /// <summary>分页查询平台中的租户详情，包括当前占用、所有者和生命周期信息。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="query">包含页码、每页数量与可选搜索词的查询参数。</param>
    /// <returns>由当前页的记录和是否还有下一页的标志组成的元组。</returns>
    internal static (IReadOnlyList<object> Items, bool HasNext) Tenants(DbConnection c, PageQuery query)
    {
        var orm = Orm(c);
        var rows = orm.Queryable<TnTenant>().WhereIF(query.Term.Length > 0, t => SqlFunc.CharIndexNew(t.Name.ToLower(), query.Term) > 0 || SqlFunc.CharIndexNew(t.Id.ToLower(), query.Term) > 0).OrderBy(t => t.Id).ReadPage(query);
        var ids = rows.Select(x => x.Id).ToArray();
        var platformStates = orm.Queryable<TnPlatformTenant>().Where(p => ids.Contains(p.Tenant)).ToList().ToDictionary(p => p.Tenant);
        var lifecycle = orm.Queryable<TenantLifecycleRecord>().Where(l => ids.Contains(l.Tenant)).ToList().ToDictionary(l => l.Tenant);
        var members = orm.Queryable<TnMember>().Where(m => ids.Contains(m.Tenant))
            .GroupBy(m => new { m.Tenant, m.Owner, m.Active }).Select(m => new { m.Tenant, m.Owner, m.Active, Count = SqlFunc.AggregateCount(m.User) }).ToList()
            .ToLookup(m => m.Tenant);
        var now = Now();
        var items = rows.Select(t =>
        {
            var l = lifecycle.GetValueOrDefault(t.Id);
            var enabled = (platformStates.GetValueOrDefault(t.Id)?.Enabled ?? 1) == 1;
            var expired = l?.ExpiresAt is long end && end <= now;
            var active = enabled && !expired && (l is null || l.State == "active");
            var state = l?.State == "archived" ? "archived" : expired ? "expired" : l?.State is "invited" or "claimed" ? l.State : enabled ? "active" : "suspended";
            return new
            {
                id = t.Id,
                name = t.Name,
                active = active ? 1 : 0,
                state,
                plan = l?.Plan,
                max_members = l?.MaxMembers,
                expires_at = l?.ExpiresAt,
                occupied_seats = members[t.Id].Sum(x => x.Count),
                member_count = members[t.Id].Where(x => x.Active == 1).Sum(x => x.Count),
                owner_count = members[t.Id].Where(x => x.Active == 1 && x.Owner == 1).Sum(x => x.Count)
            };
        }).ToArray();
        return (items, query.Number < query.TotalPages);
    }

    /// <summary>拉取平台全部租户的标识与名称，供套餐绑定等选择弹窗使用。</summary>
    internal static List<IdName> AllTenants(DbConnection c)
        => Orm(c).Queryable<TnTenant>().OrderBy(t => t.Id).Select(t => new { t.Id, t.Name }).ToList()
            .Select(t => new IdName(t.Id, t.Name)).ToList();

    /// <summary>分页读取平台用户及各自的租户关系数量和管理员身份。</summary>
    /// <param name="orm">沿用当前操作所绑定连接的 SqlSugar 客户端。</param>
    /// <param name="query">包含页码、每页数量与可选搜索词的查询参数。</param>
    /// <returns>由当前页的记录和是否还有下一页的标志组成的元组。</returns>
    internal static (IReadOnlyList<object> Items, bool HasNext) Users(SqlSugarClient orm, PageQuery query)
    {
        var term = query.Term;
        var users = orm.Queryable<TnAccount>().WhereIF(term.Length > 0, x => SqlFunc.CharIndexNew(x.Email.ToLower(), term) > 0)
            .OrderBy(x => x.Email.ToLower()).OrderBy(x => x.Id)
            .Select(x => new { x.Id, x.Email, IsPlatformAdmin = SqlFunc.Subqueryable<TnPlatformAdmin>().Where(p => p.User == x.Id).Any() }).ReadPage(query);
        if (users.Count == 0) return (Array.Empty<object>(), false);
        var ids = users.Select(x => x.Id).ToArray();
        var membership = orm.Queryable<TnMember>().Where(m => ids.Contains(m.User) && m.Active == 1).GroupBy(m => m.User)
            .Select(m => new { m.User, Count = SqlFunc.AggregateCount(m.Tenant) }).ToList().ToDictionary(m => m.User, m => m.Count);
        var items = users.Select(r => new { id = r.Id, email = r.Email, tenantCount = membership.GetValueOrDefault(r.Id), isPlatformAdmin = r.IsPlatformAdmin }).ToArray();
        return (items, query.Number < query.TotalPages);
    }

    /// <summary>读取指定租户的所有权转移候选成员，排除或标出不满足候选条件的成员。</summary>
    /// <param name="orm">沿用当前操作所绑定连接的 SqlSugar 客户端。</param>
    /// <param name="tenant">路由或已校验上下文中的租户标识，限定本次数据范围。</param>
    /// <param name="current">当前租户所有者的账号标识。</param>
    /// <param name="page">包含页码、每页数量与可选搜索词的查询参数。</param>
    /// <returns>当前页可供所有权管理界面展示的候选记录。</returns>
    internal static IReadOnlyList<object> OwnerCandidates(SqlSugarClient orm, string tenant, string current, PageQuery page)
        => orm.Queryable<TnMember>().InnerJoin<TnAccount>((m, a) => a.Id == m.User)
                .Where((m, a) => m.Tenant == tenant && m.Active == 1 && m.User != current)
                .WhereIF(page.Term.Length > 0, (m, a) => SqlFunc.CharIndexNew(a.Email.ToLower(), page.Term) > 0)
                .OrderBy((m, a) => a.Email).OrderBy((m, a) => m.User)
                .Select((m, a) => new { id = m.User, email = a.Email, owner = m.Owner == 1, enrolled = SqlFunc.Subqueryable<TnMfaFactor>().Where(f => f.User == m.User).Any() })
                .ReadPage(page);

    /// <summary>写入租户基础信息并创建默认启用的平台记录。</summary>
    /// <param name="orm">沿用当前操作所绑定连接的 SqlSugar 客户端。</param>
    /// <param name="slug">由平台分配并用于路由的租户标识。</param>
    /// <param name="name">对外显示名称或本次定位的键名。</param>
    internal static void Create(SqlSugarClient orm, string slug, string name)
    {
        orm.Insertable(new TnTenant { Id = slug, Name = name }).ExecuteCommand();
        orm.Insertable(new TnPlatformTenant { Tenant = slug, Enabled = 1 }).ExecuteCommand();
    }

    /// <summary>判断租户标识是否已被占用。</summary>
    /// <param name="orm">沿用当前操作所绑定连接的 SqlSugar 客户端。</param>
    /// <param name="slug">由平台分配并用于路由的租户标识。</param>
    /// <returns>当前数据库已有该租户标识时为 true。</returns>
    internal static bool Exists(SqlSugarClient orm, string slug)
        => orm.Queryable<TnTenant>().Any(t => t.Id == slug);

    /// <summary>根据租户标识读取基础资料，不存在时返回 null。</summary>
    /// <param name="orm">沿用当前操作所绑定连接的 SqlSugar 客户端。</param>
    /// <param name="tenant">路由或已校验上下文中的租户标识，限定本次数据范围。</param>
    /// <returns>租户基础信息行，未知租户返回 null。</returns>
    internal static TnTenant? Find(SqlSugarClient orm, string tenant)
        => orm.Queryable<TnTenant>().Where(t => t.Id == tenant).First();

    /// <summary>检查生命周期记录是否标记为已归档。</summary>
    /// <param name="orm">沿用当前操作所绑定连接的 SqlSugar 客户端。</param>
    /// <param name="tenant">路由或已校验上下文中的租户标识，限定本次数据范围。</param>
    /// <returns>生命周期为归档状态时为 true。</returns>
    internal static bool Archived(SqlSugarClient orm, string tenant)
        => orm.Queryable<TenantLifecycleRecord>().Any(l => l.Tenant == tenant && l.State == "archived");

    /// <summary>读取平台启用状态；缺少平台记录时沿用默认启用值。</summary>
    /// <param name="orm">沿用当前操作所绑定连接的 SqlSugar 客户端。</param>
    /// <param name="tenant">路由或已校验上下文中的租户标识，限定本次数据范围。</param>
    /// <returns>显式启用或尚无平台启用记录时为 true。</returns>
    internal static bool Enabled(SqlSugarClient orm, string tenant)
        => (orm.Queryable<TnPlatformTenant>().Where(p => p.Tenant == tenant).First()?.Enabled ?? 1) == 1;

    /// <summary>更新目标租户的显示名称。</summary>
    /// <param name="orm">沿用当前操作所绑定连接的 SqlSugar 客户端。</param>
    /// <param name="tenant">路由或已校验上下文中的租户标识，限定本次数据范围。</param>
    /// <param name="name">对外显示名称或本次定位的键名。</param>
    internal static void Rename(SqlSugarClient orm, string tenant, string name)
        => orm.Updateable<TnTenant>().SetColumns(t => t.Name == name).Where(t => t.Id == tenant).ExecuteCommand();

    /// <summary>仅当旧所有者标志匹配预期时更新成员标志，返回受影响行数。</summary>
    /// <param name="orm">沿用当前操作所绑定连接的 SqlSugar 客户端。</param>
    /// <param name="tenant">路由或已校验上下文中的租户标识，限定本次数据范围。</param>
    /// <param name="user">业务记录关联的账号标识。</param>
    /// <param name="expected">进行条件更新时要求匹配的旧所有者标记。</param>
    /// <param name="next">下游处理委托或条件更新后的目标值。</param>
    /// <returns>匹配原条件后实际更新的成员数。</returns>
    internal static int ChangeOwner(SqlSugarClient orm, string tenant, string user, int expected, int next)
        => orm.Updateable<TnMember>().SetColumns(m => m.Owner == next)
            .Where(m => m.Tenant == tenant && m.User == user && m.Active == 1 && m.Owner == expected).ExecuteCommand();
}
