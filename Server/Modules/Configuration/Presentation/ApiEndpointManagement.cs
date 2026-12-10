using ConsoleKit.Hosting;
using ConsoleKit.Operations;
using Microsoft.AspNetCore.Routing;
using static ConsoleKit.Hosting.EndpointTransactions;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Configuration;

// 提供接口同步、树形列表、操作日志参数配置，以及权限点绑定多个接口地址的端点。
static class ApiEndpointManagement
{
    internal static void Map(WebApplication app, Store store)
    {
        var platform = app.MapGroup("/api/platform/apis").RequireAuthorization().WithTags("API Management");

        platform.MapGet("", (HttpContext h, string? q) =>
            WithPlatform(h, (c, _, _) =>
            {
                var flat = ApiEndpointRepository.List(c, q);
                return TypedResults.Ok(new ConfigurationSpecs.ApiEndpointTree(ApiEndpointRepository.GroupTree(flat), [.. flat]));
            }, store))
            .WithMetadata(ConfigurationSpecs.ListApiEndpoints, new ConsoleKit.Tenancy.PermissionResourceMetadata("platform", "platform-admin", "@platform-admin"));

        platform.MapPost("/sync", (HttpContext h, EndpointDataSource endpoints) =>
            WithPlatformWrite(h, (c, tx, uid) =>
            {
                var now = Now();
                var discovered = new List<ApiEndpointRow>();
                foreach (var ep in endpoints.Endpoints.OfType<RouteEndpoint>())
                {
                    var route = ep.RoutePattern.RawText ?? "";
                    if (!route.StartsWith("/api/", StringComparison.OrdinalIgnoreCase)) continue;
                    var methods = ep.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? ["GET"];
                    var op = ep.Metadata.GetMetadata<Operation>();
                    var groupName = op?.Module ?? (route.StartsWith("/api/platform", StringComparison.OrdinalIgnoreCase) ? "Platform" : "General");
                    foreach (var method in methods)
                    {
                        var m = method.ToUpperInvariant();
                        discovered.Add(new ApiEndpointRow
                        {
                            Id = $"{m}:{route}",
                            GroupName = groupName,
                            Method = m,
                            Route = route,
                            OperationId = op?.Id,
                            Summary = op?.Id ?? route,
                            LogEnabled = 1,
                            LogRequest = 0,
                            LogResponse = 0,
                            SyncedAt = now
                        });
                    }
                }
                var synced = ApiEndpointRepository.Sync(c, tx, discovered);
                Audit(c, tx, null, uid, "api_endpoints.synced", synced.ToString());
                return TypedResults.Ok(new CountResult(synced));
            }, store, lockKey: "platform:apis"))
            .WithMetadata(ConfigurationSpecs.SyncApiEndpoints, new ConsoleKit.Tenancy.PermissionResourceMetadata("platform", "platform-admin", "@platform-admin"));

        platform.MapPut("/{id}", (HttpContext h, string id, ApiLogConfigInput input) =>
            WithPlatformWrite(h, (c, tx, uid) =>
            {
                var decoded = Uri.UnescapeDataString(id);
                if (!ApiEndpointRepository.UpdateLogConfig(c, tx, decoded, input.LogEnabled, input.LogRequest, input.LogResponse, input.Summary))
                    return Results.NotFound();
                Audit(c, tx, null, uid, "api_endpoints.updated", decoded);
                return Results.NoContent();
            }, store, lockKey: "platform:apis"))
            .WithMetadata(ConfigurationSpecs.UpdateApiEndpointLogConfig, new ConsoleKit.Tenancy.PermissionResourceMetadata("platform", "platform-admin", "@platform-admin"));

        // 租户权限点绑定多个接口地址
        var tenantGroup = app.MapGroup("/api/t/{tenant}/menu-tree").RequireAuthorization().WithTags("Menus");
        tenantGroup.MapGet("/{nodeId}/apis", (HttpContext h, string tenant, string nodeId) =>
            With(h, tenant, (c, _, _) =>
            {
                var selected = ApiEndpointRepository.GetNodeApis(c, tenant, nodeId);
                var available = ApiEndpointRepository.List(c, null);
                return TypedResults.Ok(new ConfigurationSpecs.MenuNodeApisResult(selected, [.. available]));
            }, store))
            .WithMetadata(ConfigurationSpecs.GetMenuNodeApis, new ConsoleKit.Tenancy.PermissionResourceMetadata("menus", "tenant-permission", "menus:read"));

        tenantGroup.MapPut("/{nodeId}/apis", (HttpContext h, string tenant, string nodeId, NodeApisInput input) =>
            WithWrite(h, tenant, (c, tx, a) =>
            {
                ApiEndpointRepository.ReplaceNodeApis(c, tx, tenant, nodeId, input.ApiIds ?? []);
                Audit(c, tx, tenant, a.User, "menu_node.apis_updated", nodeId);
                return Results.NoContent();
            }, store, lockScope: "menus"))
            .WithMetadata(ConfigurationSpecs.SetMenuNodeApis, new ConsoleKit.Tenancy.PermissionResourceMetadata("menus", "tenant-permission", "menus:write"));
    }

    internal sealed record ApiLogConfigInput(bool? LogEnabled = null, bool? LogRequest = null, bool? LogResponse = null, string? Summary = null);
    internal sealed record NodeApisInput(string[]? ApiIds);
}
