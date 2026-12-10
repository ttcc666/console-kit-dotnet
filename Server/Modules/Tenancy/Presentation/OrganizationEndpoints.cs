using ConsoleKit.Hosting;
using static ConsoleKit.Hosting.EndpointTransactions;

namespace ConsoleKit.Tenancy;

// 注册部门树、目录及岗位管理接口。
static class OrganizationEndpoints
{
    internal sealed record PositionBody(string? Name, string? Code, string? Description = null, bool? Active = null);

    /// <summary>注册租户部门树、岗位和组织成员目录的管理入口。</summary>
    /// <param name="app">接收端点或中间件配置的应用实例。</param>
    /// <param name="store">提供数据库连接和应用存储配置的服务。</param>
    public static void Map(WebApplication app, Store store)
    {
        var group = app.MapGroup("/api/t/{tenant}").RequireAuthorization();
        // 读取租户的部门层级树及扁平列表。
        group.MapGet("/org-tree", (HttpContext h, string tenant) => With(h, tenant, (c, tx, a) =>
        {
            var flat = OrganizationRepository.Departments(c, tx, tenant);
            return Results.Ok(new { items = OrganizationDirectory.Tree(flat), flatItems = flat });
        }, store))
            .WithMetadata(TenancySpecs.GetOrgTree, new PermissionResourceMetadata("departments", "tenant-permission", "departments:read"));
        // 验证分页和权限后返回岗位列表。
        group.MapGet("/positions", (HttpContext h, string tenant, [AsParameters] PageQuery query) => With(h, tenant, (c, tx, a) =>
        {
            if (ApiContract.ValidatePage(query) is { } invalid) return invalid;
            var rows = OrganizationRepository.Positions(c, tx, tenant, query);
            return ApiContract.Page(rows, query);
        }, store))
            .WithMetadata(TenancySpecs.ListPositions, new PermissionResourceMetadata("positions", "tenant-permission", "positions:read"));
        // 新增或更新指定岗位，应用组织管理权限与资源版本条件。
        group.MapPut("/positions/{id}", (HttpContext h, string tenant, string id, PositionBody data)
            => WithWrite(h, tenant, (c, tx, a) => OrganizationDirectory.PutPosition(c, tx, a, id, data.Name, data.Code, data.Description, data.Active), store, lockScope: "positions"))
            .WithMetadata(TenancySpecs.SavePosition, new PermissionResourceMetadata("positions", "tenant-permission", "positions:write"));
        // 删除目标岗位，拒绝仍有关联的记录。
        group.MapDelete("/positions/{id}", (HttpContext h, string tenant, string id)
            => WithWrite(h, tenant, (c, tx, a) => OrganizationDirectory.DeletePosition(c, tx, a, id), store, lockScope: "positions"))
            .WithMetadata(TenancySpecs.DeletePosition, new PermissionResourceMetadata("positions", "tenant-permission", "positions:write"));
        // 按操作者的数据范围和筛选条件读取成员目录。
        group.MapGet("/directory/members", (HttpContext h, string tenant, [AsParameters] PageQuery query, string? department)
            => With(h, tenant, (c, tx, a) => OrganizationDirectory.ListVisible(c, tx, a, query, department), store))
            .WithMetadata(TenancySpecs.ListDirectoryMembers, new PermissionResourceMetadata("directory", "tenant-permission", "directory:read"));
    }
}
