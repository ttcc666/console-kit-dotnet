using System.Data.Common;
using System.Text.Json;
using SqlSugar;
using static ConsoleKit.Infrastructure.Persistence.Store;
using static ConsoleKit.Tenancy.TnOrm;

namespace ConsoleKit.Tenancy;

// 读取成员、角色和部门的分页数据，批量加载关联信息和编辑选项。
internal static class MembershipRepository
{
    internal static object? Snapshot(DbConnection c, DbTransaction tx, string t, string kind, string id)
    {
        var orm = TenantOrm(c, tx, t);
        if (kind == "roles")
        {
            var row = orm.Queryable<TnRole>().LeftJoin<TnRoleScope>((r, s) => r.Tenant == s.Tenant && r.Id == s.Role)
                .Where((r, s) => r.Id == id).Select((r, s) => new { r.Name, r.Grants, s.Scope }).First();
            return row is null ? null : new
            {
                name = row.Name,
                grants = JsonSerializer.Deserialize<string[]>(row.Grants)?.OrderBy(x => x, StringComparer.Ordinal).ToArray(),
                nodeIds = orm.Queryable<TnRoleMenuNode>().Where(n => n.Role == id).OrderBy(n => n.NodeId).Select(n => n.NodeId).ToList(),
                dataScope = row.Scope ?? "own",
                dataDepartmentIds = orm.Queryable<TnRoleDepartment>().Where(x => x.Role == id)
                    .OrderBy(x => x.Department).Select(x => x.Department).ToList().ToArray()
            };
        }
        if (kind == "members")
        {
            var row = orm.Queryable<TnMember>().InnerJoin<TnAccount>((m, a) => m.User == a.Id)
                .Where((m, a) => m.User == id).Select((m, a) => new { m.Active, m.Owner, m.Department, a.Email }).First();
            if (row is null) return null;
            return new
            {
                email = row.Email,
                active = row.Active != 0,
                owner = row.Owner != 0,
                department = row.Department,
                roleIds = orm.Queryable<TnMemberRole>().Where(x => x.User == id).OrderBy(x => x.Role).Select(x => x.Role).ToList().ToArray(),
                positionIds = orm.Queryable<TnMemberPosition>().Where(x => x.User == id).OrderBy(x => x.Position).Select(x => x.Position).ToList().ToArray()
            };
        }
        var record = orm.Queryable<TnDepartment>().Where(r => r.Id == id).First();
        return record is null ? null : new { name = record.Name, data = new { parent = record.ParentId } };
    }

    /// <summary>按资源种类读取租户成员、角色或部门；按当前页批量附加载入相关选项或关联标签。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">可选的现有事务；为空时在当前连接上直接执行。</param>
    /// <param name="tenant">路由或已校验上下文中的租户标识，限定本次数据范围。</param>
    /// <param name="kind">资源、记录或迁移对象的类别。</param>
    /// <param name="page">当前查询的页码、页长及筛选范围。</param>
    /// <param name="options">已解析的选项，或随业务列表返回的编辑元数据。</param>
    /// <param name="q">用于筛选结果的可选搜索词。</param>
    /// <returns>当前页的业务行，字段依成员、角色或部门种类而定。</returns>
    public static List<Dictionary<string, object?>> List(DbConnection c, DbTransaction? tx, string tenant, string kind, PageQuery page,
        Dictionary<string, object> options, string? q = null)
    {
        var db = TenantOrm(c, tx, tenant);
        var term = (q ?? "").Trim().ToLowerInvariant();
        if (kind is "departments" or "roles")
            options["departments"] = DepartmentOptions(db);
        if (kind == "members")
        {
            var filters = (MemberPageQuery)page;
            var status = filters.Statuses;
            var roleIds = filters.RoleIds;
            var matching = db.Queryable<TnMember>().InnerJoin<TnAccount>((m, a) => a.Id == m.User)
                .LeftJoin<TnDepartment>((m, a, d) => d.Tenant == m.Tenant && d.Id == m.Department)
                .WhereIF(term.Length > 0, (m, a, d) => SqlFunc.CharIndexNew(a.Email.ToLower(), term) > 0)
                .WhereIF(roleIds.Length > 0, (m, a, d) => SqlFunc.Subqueryable<TnMemberRole>()
                    .Where(x => x.Tenant == m.Tenant && x.User == m.User && roleIds.Contains(x.Role)).Any());
            var statusCounts = matching.Clone().GroupBy((m, a, d) => new { m.Owner, m.Active })
                .Select((m, a, d) => new { m.Owner, m.Active, Count = SqlFunc.AggregateCount(m.User) }).ToList();
            var owners = status.Contains("owner"); var active = status.Contains("active"); var inactive = status.Contains("inactive");
            var roleCounts = db.Queryable<TnMemberRole>().InnerJoin<TnRole>((x, r) => x.Role == r.Id && r.Tenant == x.Tenant)
                .InnerJoin<TnMember>((x, r, m) => x.User == m.User && x.Tenant == m.Tenant)
                .InnerJoin<TnAccount>((x, r, m, a) => a.Id == m.User)
                .WhereIF(term.Length > 0, (x, r, m, a) => SqlFunc.CharIndexNew(a.Email.ToLower(), term) > 0)
                .WhereIF(status.Length > 0, (x, r, m, a) => (owners && m.Owner == 1) || (m.Owner == 0 && ((active && m.Active == 1) || (inactive && m.Active == 0))))
                .GroupBy((x, r, m, a) => new { r.Id, r.Name }).OrderBy((x, r, m, a) => r.Name)
                .Select((x, r, m, a) => new { id = r.Id, label = r.Name, count = SqlFunc.AggregateCount(x.User) }).ToList();
            filters.Facets = new
            {
                roles = roleCounts,
                status = new[]{
                new{id="owner",label="所有者",count=statusCounts.Where(x=>x.Owner==1).Sum(x=>x.Count)},
                new{id="active",label="启用",count=statusCounts.Where(x=>x.Owner==0&&x.Active==1).Sum(x=>x.Count)},
                new{id="inactive",label="停用",count=statusCounts.Where(x=>x.Owner==0&&x.Active==0).Sum(x=>x.Count)}
            }
            };
            var members = matching.WhereIF(status.Length > 0, (m, a, d) => (owners && m.Owner == 1) || (m.Owner == 0 && ((active && m.Active == 1) || (inactive && m.Active == 0))))
                .OrderBy((m, a, d) => a.Email, filters.Sort == "desc" ? OrderByType.Desc : OrderByType.Asc).OrderBy((m, a, d) => m.User, OrderByType.Asc)
                .Select((m, a, d) => new { m.User, a.Email, m.Owner, m.Active, m.Department, DepartmentName = d.Name }).ReadPage(page);
            if (members.Count == 0) return [];
            var ids = members.Select(m => m.User).ToArray();
            var roles = db.Queryable<TnMemberRole>().InnerJoin<TnRole>((x, r) => x.Tenant == r.Tenant && x.Role == r.Id)
                .Where((x, r) => ids.Contains(x.User))
                .Select((x, r) => new { x.User, Id = x.Role, r.Name }).ToList().ToLookup(r => r.User);
            var positions = db.Queryable<TnMemberPosition>().InnerJoin<TnPosition>((x, p) => x.Tenant == p.Tenant && x.Position == p.Id)
                .Where((x, p) => ids.Contains(x.User))
                .Select((x, p) => new { x.User, Id = x.Position, p.Name }).ToList().ToLookup(p => p.User);
            return members.Select(m =>
            {
                var row = Row(("id", m.User), ("name", m.Email), ("owner", m.Owner == 1), ("active", m.Active == 1), ("department", m.Department));
                // Only assignments on this page are sent, so read-only details still show labels.
                row["departmentName"] = m.DepartmentName;
                row["roles"] = roles[m.User].Select(r => new { id = r.Id, name = r.Name }).ToArray();
                row["positions"] = positions[m.User].Select(p => new { id = p.Id, name = p.Name }).ToArray();
                return row;
            }).ToList();
        }
        if (kind == "roles")
        {
            options["menuNodes"] = TenantNodeGrants.Choices(c, tx, tenant).Values;
            var roles = db.Queryable<TnRole>().LeftJoin<TnRoleScope>((r, s) => r.Tenant == s.Tenant && r.Id == s.Role)
                .WhereIF(term.Length > 0, (r, s) => SqlFunc.CharIndexNew(r.Name.ToLower(), term) > 0)
                .OrderBy((r, s) => r.Name, OrderByType.Asc).OrderBy((r, s) => r.Id, OrderByType.Asc)
                .Select((r, s) => new { r.Id, r.Name, r.Grants, s.Scope }).ReadPage(page);
            var ids = roles.Select(x => x.Id).ToArray();
            var nodes = db.Queryable<TnRoleMenuNode>().Where(n => ids.Contains(n.Role)).ToList().ToLookup(n => n.Role, n => n.NodeId);
            var depts = db.Queryable<TnRoleDepartment>().Where(d => ids.Contains(d.Role)).ToList()
                .ToLookup(d => d.Role, d => d.Department);
            return roles.Select(r => Row(("id", r.Id), ("name", r.Name), ("grants", JsonSerializer.Deserialize<string[]>(r.Grants)!), ("dataScope", r.Scope ?? "own"),
                ("nodeIds", nodes[r.Id].ToArray()), ("dataDepartmentIds", depts[r.Id].ToArray()))).ToList();
        }
        return db.Queryable<TnDepartment>()
            .WhereIF(term.Length > 0, d => SqlFunc.CharIndexNew(d.Name.ToLower(), term) > 0)
            .OrderBy(d => d.Name).OrderBy(d => d.Id).ReadPage(page)
            .Select(d => Row(("id", d.Id), ("name", d.Name), ("data", new { parent = d.ParentId }))).ToList();
    }

    private static object DepartmentOptions(TenantQueries db)
        => db.Queryable<TnDepartment>()
            .OrderBy(d => d.Name).Take(500).Select(d => new { id = d.Id, name = d.Name }).ToList();

    /// <summary>一次组装成员编辑所需的部门、角色和岗位选项，保留岗位启用标志。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">可选的现有事务；为空时在当前连接上直接执行。</param>
    /// <param name="tenant">路由或已校验上下文中的租户标识，限定本次数据范围。</param>
    /// <returns>由部门、角色和岗位选项组成的字典。</returns>
    internal static Dictionary<string, object> ReadMemberOptions(DbConnection c, DbTransaction? tx, string tenant)
    {
        var db = TenantOrm(c, tx, tenant);
        return new()
        {
            ["departments"] = DepartmentOptions(db),
            ["roles"] = db.Queryable<TnRole>().OrderBy(r => r.Name)
                .Take(500).Select(r => new { id = r.Id, name = r.Name }).ToList(),
            ["positions"] = db.Queryable<TnPosition>().OrderBy(p => p.Name).OrderBy(p => p.Id)
                .Take(500).Select(p => new { id = p.Id, name = p.Name, code = p.Code, active = p.Active }).ToList()
        };
    }

    /// <summary>按创建或编辑模式持久化部门记录，返回受影响行数。</summary>
    /// <param name="db">沿用当前操作所绑定连接的 SqlSugar 客户端。</param>
    /// <param name="t">要读写的租户标识。</param>
    /// <param name="kind">资源、记录或迁移对象的类别。</param>
    /// <param name="id">本次操作定位的业务标识。</param>
    /// <param name="name">对外显示名称或本次定位的键名。</param>
    /// <param name="payload">序列化后待写入的业务内容。</param>
    /// <param name="fresh">是否要求近期完成 MFA 或是否正在新增记录，按操作确定。</param>
    /// <returns>实际插入或更新的记录数。</returns>
    internal static int SaveDepartment(SqlSugarClient db, string t, string id, string name, string? parentId, bool fresh)
    {
        if (fresh) return db.Insertable(new TnDepartment { Tenant = t, Id = id, Name = name, ParentId = parentId }).ExecuteCommand();
        return db.Updateable<TnDepartment>().SetColumns(d => new TnDepartment { Name = name, ParentId = parentId })
                .Where(d => d.Tenant == t && d.Id == id).ExecuteCommand();
    }

    /// <summary>写入角色名称及序列化授权项，更新时同时匹配租户及业务标识。</summary>
    /// <param name="db">沿用当前操作所绑定连接的 SqlSugar 客户端。</param>
    /// <param name="t">要读写的租户标识。</param>
    /// <param name="id">本次操作定位的业务标识。</param>
    /// <param name="name">对外显示名称或本次定位的键名。</param>
    /// <param name="encoded">以 JSON 序列化的角色授权集合。</param>
    /// <param name="fresh">是否要求近期完成 MFA 或是否正在新增记录，按操作确定。</param>
    /// <returns>实际插入或更新的记录数。</returns>
    internal static int SaveRole(SqlSugarClient db, string t, string id, string name, string encoded, bool fresh)
    {
        if (fresh) return db.Insertable(new TnRole { Tenant = t, Id = id, Name = name, Grants = encoded }).ExecuteCommand();
        return db.Updateable<TnRole>().SetColumns(r => new TnRole { Name = name, Grants = encoded })
            .Where(r => r.Tenant == t && r.Id == id).ExecuteCommand();
    }

    /// <summary>统计给定角色标识中存在于当前租户的数量。</summary>
    /// <param name="db">沿用当前操作所绑定连接的 SqlSugar 客户端。</param>
    /// <param name="t">要读写的租户标识。</param>
    /// <param name="roleIds">当前租户内待关联的角色标识集合。</param>
    /// <returns>成功匹配到该租户内符合条件的输入标识数。</returns>
    internal static int CountRoles(SqlSugarClient db, string t, string[] roleIds)
        => db.Queryable<TnRole>().Where(r => r.Tenant == t && roleIds.Contains(r.Id)).Count();

    /// <summary>检查给定标识是否属于本租户且记录类型为部门。</summary>
    /// <param name="db">沿用当前操作所绑定连接的 SqlSugar 客户端。</param>
    /// <param name="t">要读写的租户标识。</param>
    /// <param name="department">部门标识或可选部门筛选条件。</param>
    /// <returns>该业务标识存在且种类为部门时为 true。</returns>
    internal static bool HasDepartment(SqlSugarClient db, string t, string department)
        => db.Queryable<TnDepartment>().Any(r => r.Tenant == t && r.Id == department);

    internal static TnDepartment? Department(SqlSugarClient db, string t, string p)
        => db.Queryable<TnDepartment>().Where(r => r.Tenant == t && r.Id == p).First();
}
