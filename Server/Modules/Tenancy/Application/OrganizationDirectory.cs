using System.Data.Common;
using System.Text.Json;
using System.Text.RegularExpressions;
using ConsoleKit.Hosting;
using ConsoleKit.Operations;
using static ConsoleKit.Hosting.RequestJson;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Tenancy;

// 组装组织树、岗位和可见成员目录，编辑时校验岗位关联。
static class OrganizationDirectory
{

    /// <summary>描述部门及其父节点和编辑版本。</summary>
    /// <param name="Id">本次操作定位的业务标识。</param>
    /// <param name="Name">对外显示名称或本次定位的键名。</param>
    /// <param name="ParentId">父节点标识；根节点为空。</param>
    /// <param name="EditVersion">读取记录时取得的版本，更新时用于乐观并发检查。</param>
    public record Department(string Id, string Name, string? ParentId, long EditVersion = 0);
    /// <summary>描述带子树的部门节点。</summary>
    /// <param name="Id">本次操作定位的业务标识。</param>
    /// <param name="Name">对外显示名称或本次定位的键名。</param>
    /// <param name="ParentId">父节点标识；根节点为空。</param>
    /// <param name="Children">当前部门节点的直接子分支。</param>
    /// <param name="EditVersion">读取记录时取得的版本，更新时用于乐观并发检查。</param>
    public record Branch(string Id, string Name, string? ParentId, IReadOnlyList<Branch> Children, long EditVersion = 0);

    // Depth is bounded for serialization, but all rows remain accessible in the flat list.
    /// <summary>把扁平部门列表组装为可供目录展示的树。</summary>
    /// <param name="flat">以扁平形式提供的部门记录。</param>
    /// <returns>按父子关系组装且受到递归边界保护的部门分支。</returns>
    public static Branch[] Tree(Department[] flat)
    {
        var ids = flat.Select(d => d.Id).ToHashSet(StringComparer.Ordinal);
        var byParent = flat.ToLookup(d => d.ParentId is not null && ids.Contains(d.ParentId) ? d.ParentId : "", StringComparer.Ordinal);
        // 递归组装当前分支，通过深度及祖先集合限制异常层级关系。
        // item：本次处理的记录。
        // depth：当前节点与树根之间的递归层数。
        // ancestors：当前递归分支已经经过的祖先节点，用于识别循环。
        // 返回值：按父子关系组装且受到递归边界保护的部门分支。
        Branch Make(Department item, int depth, HashSet<string> ancestors)
        {
            var trail = new HashSet<string>(ancestors, StringComparer.Ordinal) { item.Id };
            return new(item.Id, item.Name, item.ParentId, depth >= 20 ? [] : byParent[item.Id]
                .Where(d => !trail.Contains(d.Id)).Select(d => Make(d, depth + 1, trail)).ToArray(), item.EditVersion);
        }
        return byParent[""].Select(d => Make(d, 0, [])).ToArray();
    }

    /// <summary>校验成员提交的岗位标识并替换关联，允许保留符合规则的既有停用岗位。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">调用方已开启的事务，数据操作在同一事务内执行。</param>
    /// <param name="tenant">路由或已校验上下文中的租户标识，限定本次数据范围。</param>
    /// <param name="memberId">待管理的租户成员账号标识。</param>
    /// <param name="data">请求输入的 JSON 字段或持久化资源数据。</param>
    /// <returns>通过校验或成功完成写入时返回 null；失败时返回应直接交给客户端的错误。</returns>
    public static IResult? SaveMemberPositions(DbConnection c, DbTransaction tx, string tenant, string memberId, JsonElement data)
    {
        if (At(data, "positionIds").ValueKind == JsonValueKind.Undefined) return null;
        var positions = Strings(data, "positionIds");
        if (positions is null) return Bad("岗位列表无效。", "tenancy.invalid_positions");
        var db = Orm(c, tx);
        if (positions.Length > 0 && OrganizationRepository.CountAssignablePositions(db, tenant, memberId, positions) != positions.Length)
            return Bad("岗位不存在、已停用或不属于当前租户。", "tenancy.position_unavailable");
        OrganizationRepository.ReplacePositions(db, tenant, memberId, positions);
        return null;
    }

    /// <summary>根据角色范围模式验证自定义部门集合并保存配置。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">调用方已开启的事务，数据操作在同一事务内执行。</param>
    /// <param name="tenant">路由或已校验上下文中的租户标识，限定本次数据范围。</param>
    /// <param name="roleId">当前租户中的目标角色标识。</param>
    /// <param name="data">请求输入的 JSON 字段或持久化资源数据。</param>
    /// <returns>通过校验或成功完成写入时返回 null；失败时返回应直接交给客户端的错误。</returns>
    public static IResult? SaveRoleScope(DbConnection c, DbTransaction tx, string tenant, string roleId, JsonElement data)
    {
        if (At(data, "dataScope").ValueKind == JsonValueKind.Undefined && At(data, "dataDepartmentIds").ValueKind == JsonValueKind.Undefined)
            return null;
        var scope = Text(data, "dataScope");
        if (scope is null || !DirectoryPolicy.Valid(scope)) return Bad("请选择有效的数据范围。", "tenancy.invalid_data_scope");
        string[]? departments = At(data, "dataDepartmentIds").ValueKind == JsonValueKind.Undefined ? [] : Strings(data, "dataDepartmentIds");
        if (departments is null || (scope == "custom" && departments.Length == 0) || (scope != "custom" && departments.Length > 0))
            return Bad("只有自定义数据范围可以指定组织，且至少指定一个。", "tenancy.custom_scope_requires_departments");
        var db = Orm(c, tx);
        if (departments.Length > 0 && OrganizationRepository.CountDepartments(db, tenant, departments) != departments.Length)
            return Bad("数据范围中的组织不属于当前租户。", "tenancy.scope_department_not_in_tenant");
        OrganizationRepository.SaveScope(db, tenant, roleId, scope, departments);
        return null;
    }

    /// <summary>修剪并规范化目录搜索文本。</summary>
    /// <param name="q">用于筛选结果的可选搜索词。</param>
    /// <returns>供目录筛选使用的规范化搜索词。</returns>
    public static string Search(string? q) => "%" + (q ?? "").Trim().ToLowerInvariant()
        .Replace("!", "!!").Replace("%", "!%").Replace("_", "!_") + "%";

    /// <summary>解析目录数据权限后读取分页成员，限制部门筛选与搜索长度。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">可选的现有事务；为空时在当前连接上直接执行。</param>
    /// <param name="a">已解析的成员身份、角色授权及数据范围。</param>
    /// <param name="page">包含页码、每页数量与可选搜索词的查询参数。</param>
    /// <param name="department">部门标识或可选部门筛选条件。</param>
    /// <returns>当前成员可见的目录分页，或权限和参数错误响应。</returns>
    public static IResult ListVisible(DbConnection c, DbTransaction? tx, Access a, PageQuery page, string? department)
    {
        if (!a.Can("directory")) return Results.StatusCode(403);
        if (ApiContract.ValidatePage(page) is { } invalid) return invalid;
        if ((department?.Length ?? 0) > 100) return Bad("搜索条件长度无效。", "tenancy.invalid_search_length");
        var scope = DataPermission.Resolve(c, tx, a, "directory");
        var members = OrganizationRepository.VisibleMembers(c, tx, scope, page, department);
        return ApiContract.Page(members.Select(r => new
        {
            id = r.User,
            name = r.Email,
            email = r.Email,
            department = r.Department ?? "",
            departmentName = r.DepartmentName
        }),
            page, new { scope = scope.Mode });
    }

    /// <summary>验证并新增或修改岗位，同时维护版本和审计。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">调用方已开启的事务，数据操作在同一事务内执行。</param>
    /// <param name="a">已解析的成员身份、角色授权及数据范围。</param>
    /// <param name="id">本次操作定位的业务标识。</param>
    /// <param name="data">请求输入的 JSON 字段或持久化资源数据。</param>
    /// <returns>成功返回岗位标识；输入错误、无权操作或目标不存在时返回对应错误。</returns>
    public static IResult PutPosition(DbConnection c, DbTransaction tx, Access a, string id, string? rawName, string? rawCode, string? rawDescription, bool? rawActive)
    {
        if (!a.Can("positions", true)) return Results.StatusCode(403);
        bool fresh = id == "new";
        if (!fresh && !ConsoleKit.Infrastructure.Foundation.SnowflakeId.IsEntityId(id)) return Results.NotFound();
        if (fresh) id = Key();
        var name = (rawName ?? "").Trim();
        var code = (rawCode ?? "").Trim().ToLowerInvariant();
        var description = (rawDescription ?? "").Trim();
        if (name.Length is < 1 or > 120 || !Regex.IsMatch(code, "^[a-z0-9][a-z0-9_-]{0,39}$") || description.Length > 300)
            return Bad("岗位名称应为 1–120 字符，岗位编码应为 1–40 个字母、数字、下划线或短横线，描述不得超过 300 字符。", "tenancy.invalid_position_fields");
        var prior = OrganizationRepository.Position(c, tx, a.Tenant, id);
        if (!fresh && prior is null) return Results.NotFound();
        var active = (rawActive ?? true) ? 1 : 0;
        var t = a.Tenant;
        var db = Orm(c, tx);
        OrganizationRepository.SavePosition(db, t, id, name, code, description, active, fresh);
        AuditContract.Track(c, tx, a.Tenant, a.User, fresh ? "positions.create" : "positions.update", id, prior, new { name, code, description, active });
        return TypedResults.Ok(new IdResult(id));
    }

    /// <summary>删除未被成员关联的岗位，受权限和并发规则保护。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">调用方已开启的事务，数据操作在同一事务内执行。</param>
    /// <param name="a">已解析的成员身份、角色授权及数据范围。</param>
    /// <param name="id">本次操作定位的业务标识。</param>
    /// <returns>删除成功返回 204，仍有关联时返回 409，权限或标识错误时返回对应响应。</returns>
    public static IResult DeletePosition(DbConnection c, DbTransaction tx, Access a, string id)
    {
        if (!a.Can("positions", true)) return Results.StatusCode(403);
        if (!ConsoleKit.Infrastructure.Foundation.SnowflakeId.IsEntityId(id)) return Results.NotFound();
        var prior = OrganizationRepository.Position(c, tx, a.Tenant, id);
        if (prior is null) return Results.NotFound();
        var t = a.Tenant;
        var db = Orm(c, tx);
        if (OrganizationRepository.PositionInUse(db, t, id))
            return ApiContract.Error(409, "该岗位仍分配给成员，请先解除分配。", "tenancy.position_in_use");
        OrganizationRepository.DeletePosition(db, t, id);
        AuditContract.Track(c, tx, a.Tenant, a.User, "positions.delete", id, prior, null);
        return Results.NoContent();
    }

}
