using static ConsoleKit.Hosting.EndpointTransactions;

namespace ConsoleKit.Tenancy;

// 单独提供成员编辑所需选项，避免每页成员列表都携带完整选项集。
internal static class MemberOptionsEndpoints
{
    /// <summary>注册仅供授权编辑者加载成员表单选项的端点。</summary>
    /// <param name="app">接收端点或中间件配置的应用实例。</param>
    /// <param name="store">提供数据库连接和应用存储配置的服务。</param>
    internal static void Map(WebApplication app, Store store)
    {
        // 返回当前租户的部门、角色与岗位供成员编辑使用。
        app.MapGet("/api/t/{tenant}/member-edit-options", (HttpContext h, string tenant) =>
            With(h, tenant, (c, tx, access) => access.Can("members", true)
                ? Results.Ok(TenantDirectory.MemberOptions(c, tx, tenant))
                : Results.StatusCode(403), store))
            .WithMetadata(TenancySpecs.GetMemberEditOptions, new ConsoleKit.Tenancy.PermissionResourceMetadata("members", "tenant-permission", "members:write"))
            .RequireAuthorization()
            .WithSummary("Load tenant-scoped department, role and position options for editing members.");
    }
}
