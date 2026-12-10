using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using ConsoleKit.Hosting;
using static ConsoleKit.Hosting.EndpointTransactions;

namespace ConsoleKit.Tenancy;

// 公开权限目录，供管理界面读取可用权限定义。
static partial class PermissionCatalog
{
    /// <summary>注册租户权限及端点分类清单的查询入口。</summary>
    /// <param name="app">接收端点或中间件配置的应用实例。</param>
    /// <param name="db">提供数据库连接和应用存储配置的服务。</param>
    public static void Map(WebApplication app, Store db)
    {
        // 返回权限目录及当前路由权限分类。
        app.MapGet(Prefix + "/permission-catalog", (HttpContext h, string tenant) => With(h, tenant, (_, _, access) =>
        {
            if (!access.Owner) return Results.StatusCode(403);
            var endpoints = Catalog(((IEndpointRouteBuilder)app).DataSources);
            h.Response.Headers.CacheControl = "no-store";
            return Results.Ok(new
            {
                permissions = Permissions(),
                endpoints,
                unclassifiedCount = endpoints.Count(e => e.Classification == "unclassified"),
                warning = "目录仅用于核查。明确声明、人工归类和未分类应区分；未分类不代表公开，也不表示授权已经正确。"
            });
        }, db))
            .WithMetadata(TenancySpecs.GetPermissionCatalog).RequireAuthorization().WithMetadata(new PermissionResourceMetadata("permission-catalog", "tenant-owner", "@tenant-owner"))
            .WithSummary("Inventory permission codes and API route metadata; catalogue rows are not authorization.");
    }
}
