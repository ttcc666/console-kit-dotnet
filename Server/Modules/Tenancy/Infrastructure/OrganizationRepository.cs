using System.Data.Common;
using System.Text.Json;
using SqlSugar;
using static ConsoleKit.Hosting.RequestJson;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Tenancy;

// 查询组织层级、可见成员及可分配岗位，限定当前租户的数据范围。
static class OrganizationRepository
{
    /// <summary>读取目标租户的部门、父节点及可用于编辑的版本信息。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">可选的现有事务；为空时在当前连接上直接执行。</param>
    /// <param name="tenant">路由或已校验上下文中的租户标识，限定本次数据范围。</param>
    /// <returns>当前租户的部门记录及对应编辑版本。</returns>
    public static OrganizationDirectory.Department[] Departments(DbConnection c, DbTransaction? tx, string tenant)
        => TenantOrm(c, tx, tenant).Queryable<TnDepartment>().LeftJoin<TnRevision>((d, v) => v.Tenant == d.Tenant && v.Kind == "departments" && v.ResourceId == d.Id)
            .OrderBy((d, v) => d.Name, OrderByType.Asc).OrderBy((d, v) => d.Id, OrderByType.Asc)
            .Select((d, v) => new { d.Id, d.Name, d.ParentId, EditVersion = SqlFunc.IsNull(v.Version, 0L) }).ToList()
            .Select(d => new OrganizationDirectory.Department(d.Id, d.Name, string.IsNullOrEmpty(d.ParentId) ? null : d.ParentId, d.EditVersion)).ToArray();

    /// <summary>描述组织目录对当前请求者可见的成员及部门显示信息。</summary>
    /// <param name="User">业务记录关联的账号标识。</param>
    /// <param name="Email">账号或邀请目标的邮箱。</param>
    /// <param name="Department">部门标识或可选部门筛选条件。</param>
    /// <param name="DepartmentName">部门的显示名称。</param>
    internal sealed record VisibleMember(string User, string Email, string? Department, string? DepartmentName);

    /// <summary>先限定成员可见范围，再应用部门和文本筛选并返回有序分页。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">可选的现有事务；为空时在当前连接上直接执行。</param>
    /// <param name="scope">当前账号针对成员目录的行级可见范围。</param>
    /// <param name="page">包含页码、每页数量与可选搜索词的查询参数。</param>
    /// <param name="department">部门标识或可选部门筛选条件。</param>
    /// <returns>经过范围和筛选限制的有序成员页。</returns>
    internal static List<VisibleMember> VisibleMembers(DbConnection c, DbTransaction? tx, DataScope scope, PageQuery page, string? department)
    {
        var tenant = scope.Tenant;
        var user = scope.User;
        var term = page.Term;
        var selected = scope.Departments.ToArray();
        var query = TenantOrm(c, tx, tenant).Queryable<TnMember>().InnerJoin<TnAccount>((m, x) => x.Id == m.User)
            .Where((m, x) => m.Active == 1)
            .WhereIF(!string.IsNullOrEmpty(department), (m, x) => m.Department == department)
            .WhereIF(term.Length > 0, (m, x) => SqlFunc.CharIndexNew(x.Email.ToLower(), term) > 0);
        if (!scope.All)
        {
            if (scope.Own && selected.Length > 0) query = query.Where((m, x) => m.User == user || selected.Contains(m.Department!));
            else if (scope.Own) query = query.Where((m, x) => m.User == user);
            else if (selected.Length > 0) query = query.Where((m, x) => selected.Contains(m.Department!));
            else return [];
        }
        return query.OrderBy((m, x) => x.Email.ToLower(), OrderByType.Asc).OrderBy((m, x) => m.User, OrderByType.Asc)
            .Select((m, x) => new
            {
                m.User,
                x.Email,
                m.Department,
                DepartmentName = SqlFunc.Subqueryable<TnDepartment>()
                .Where(d => d.Tenant == m.Tenant && d.Id == m.Department).Select(d => d.Name)
            })
            .ReadPage(page)
            .Select(r => new VisibleMember(r.User, r.Email, r.Department, r.DepartmentName)).ToList();
    }

    /// <summary>读取目标租户的岗位分页，包括启用状态供编辑器回显。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">可选的现有事务；为空时在当前连接上直接执行。</param>
    /// <param name="tenant">路由或已校验上下文中的租户标识，限定本次数据范围。</param>
    /// <param name="query">包含页码、每页数量与可选搜索词的查询参数。</param>
    /// <returns>可用于列表和编辑选项的岗位记录。</returns>
    internal static IReadOnlyList<object> Positions(DbConnection c, DbTransaction? tx, string tenant, PageQuery query)
    {
        var term = query.Term;
        return TenantOrm(c, tx, tenant).Queryable<TnPosition>().WhereIF(term.Length > 0, x => SqlFunc.CharIndexNew(x.Name.ToLower(), term) > 0 || SqlFunc.CharIndexNew(x.Code.ToLower(), term) > 0).OrderBy(x => x.Name).OrderBy(x => x.Id)
            .Select(x => new { id = x.Id, name = x.Name, code = x.Code, description = x.Description, active = x.Active }).ReadPage(query);
    }

    /// <summary>统计成员可分配或按规则可保留的岗位数，用于校验提交的关联集合。</summary>
    /// <param name="db">沿用当前操作所绑定连接的 SqlSugar 客户端。</param>
    /// <param name="tenant">路由或已校验上下文中的租户标识，限定本次数据范围。</param>
    /// <param name="memberId">待管理的租户成员账号标识。</param>
    /// <param name="positions">当前可用岗位或提交的岗位关联。</param>
    /// <returns>成功匹配到该租户内符合条件的输入标识数。</returns>
    internal static int CountAssignablePositions(SqlSugarClient db, string tenant, string memberId, string[] positions)
        => db.Queryable<TnPosition>().Where(p => p.Tenant == tenant && positions.Contains(p.Id) &&
            (p.Active != 0 || SqlFunc.Subqueryable<TnMemberPosition>().Where(m =>
                m.Tenant == p.Tenant && m.User == memberId && m.Position == p.Id).Any())).Count();

    /// <summary>统计给定部门标识中实际属于目标租户的数量。</summary>
    /// <param name="db">沿用当前操作所绑定连接的 SqlSugar 客户端。</param>
    /// <param name="tenant">路由或已校验上下文中的租户标识，限定本次数据范围。</param>
    /// <param name="departments">可见或可分配的部门集合。</param>
    /// <returns>成功匹配到该租户内符合条件的输入标识数。</returns>
    internal static int CountDepartments(SqlSugarClient db, string tenant, string[] departments)
        => db.Queryable<TnDepartment>().Where(r => r.Tenant == tenant && departments.Contains(r.Id)).Count();

    /// <summary>判断租户内是否仍有成员引用指定岗位。</summary>
    /// <param name="db">沿用当前操作所绑定连接的 SqlSugar 客户端。</param>
    /// <param name="t">要读写的租户标识。</param>
    /// <param name="id">本次操作定位的业务标识。</param>
    /// <returns>仍存在引用此岗位的成员关联时为 true。</returns>
    internal static bool PositionInUse(SqlSugarClient db, string t, string id)
        => db.Queryable<TnMemberPosition>().Any(p => p.Tenant == t && p.Position == id);

    /// <summary>在当前租户中删除与业务标识匹配的岗位。</summary>
    /// <param name="db">沿用当前操作所绑定连接的 SqlSugar 客户端。</param>
    /// <param name="t">要读写的租户标识。</param>
    /// <param name="id">本次操作定位的业务标识。</param>
    internal static void DeletePosition(SqlSugarClient db, string t, string id)
        => db.Deleteable<TnPosition>().Where(p => p.Tenant == t && p.Id == id).ExecuteCommand();

    /// <summary>删除成员当前岗位绑定后，写入提交的岗位集合。</summary>
    /// <param name="db">沿用当前操作所绑定连接的 SqlSugar 客户端。</param>
    /// <param name="tenant">路由或已校验上下文中的租户标识，限定本次数据范围。</param>
    /// <param name="memberId">待管理的租户成员账号标识。</param>
    /// <param name="positions">当前可用岗位或提交的岗位关联。</param>
    internal static void ReplacePositions(SqlSugarClient db, string tenant, string memberId, string[] positions)
    {
        db.Deleteable<TnMemberPosition>().Where(p => p.Tenant == tenant && p.User == memberId).ExecuteCommand();
        if (positions.Length > 0) db.Insertable(positions.Select(p => new TnMemberPosition { Tenant = tenant, User = memberId, Position = p }).ToArray()).ExecuteCommand();
    }

    /// <summary>保存指定角色的数据范围及自定义部门关联。</summary>
    /// <param name="db">沿用当前操作所绑定连接的 SqlSugar 客户端。</param>
    /// <param name="tenant">路由或已校验上下文中的租户标识，限定本次数据范围。</param>
    /// <param name="roleId">当前租户中的目标角色标识。</param>
    /// <param name="scope">为该角色保存的数据范围模式。</param>
    /// <param name="departments">可见或可分配的部门集合。</param>
    internal static void SaveScope(SqlSugarClient db, string tenant, string roleId, string scope, string[] departments)
    {
        if (db.Queryable<TnRoleScope>().Any(r => r.Tenant == tenant && r.Role == roleId))
            db.Updateable<TnRoleScope>().SetColumns(r => r.Scope == scope).Where(r => r.Tenant == tenant && r.Role == roleId).ExecuteCommand();
        else db.Insertable(new TnRoleScope { Tenant = tenant, Role = roleId, Scope = scope }).ExecuteCommand();
        db.Deleteable<TnRoleDepartment>().Where(r => r.Tenant == tenant && r.Role == roleId).ExecuteCommand();
        if (departments.Length > 0) db.Insertable(departments.Select(d => new TnRoleDepartment { Tenant = tenant, Role = roleId, Department = d }).ToArray()).ExecuteCommand();
    }

    /// <summary>根据新增标志创建或更新岗位的代码、说明及启用状态。</summary>
    /// <param name="db">沿用当前操作所绑定连接的 SqlSugar 客户端。</param>
    /// <param name="t">要读写的租户标识。</param>
    /// <param name="id">本次操作定位的业务标识。</param>
    /// <param name="name">对外显示名称或本次定位的键名。</param>
    /// <param name="code">稳定的业务代码或待校验的验证码。</param>
    /// <param name="description">岗位或资源的说明文本。</param>
    /// <param name="active">成员、岗位或租户的启用标志。</param>
    /// <param name="fresh">是否要求近期完成 MFA 或是否正在新增记录，按操作确定。</param>
    internal static void SavePosition(SqlSugarClient db, string t, string id, string name, string code, string description, int active, bool fresh)
    {
        if (fresh) db.Insertable(new TnPosition { Tenant = t, Id = id, Name = name, Code = code, Description = description, Active = active }).ExecuteCommand();
        else db.Updateable<TnPosition>().SetColumns(p => new TnPosition { Name = name, Code = code, Description = description, Active = active })
            .Where(p => p.Tenant == t && p.Id == id).ExecuteCommand();
    }

    /// <summary>读取单个岗位的编辑字段，租户内找不到该标识时返回 null。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">调用方已开启的事务，数据操作在同一事务内执行。</param>
    /// <param name="tenant">路由或已校验上下文中的租户标识，限定本次数据范围。</param>
    /// <param name="id">本次操作定位的业务标识。</param>
    /// <returns>该岗位的显示和编辑字段；未找到时为 null。</returns>
    internal static object? Position(DbConnection c, DbTransaction tx, string tenant, string id)
        => TenantOrm(c, tx, tenant).Queryable<TnPosition>().Where(p => p.Id == id)
            .Select(p => new { id = p.Id, name = p.Name, code = p.Code, description = p.Description, active = p.Active }).First();
}
