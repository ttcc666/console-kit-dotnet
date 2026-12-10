using System.Security.Claims;
using static ConsoleKit.Infrastructure.Persistence.Store;

using ConsoleKit.Hosting;
using ConsoleKit.Configuration;
namespace ConsoleKit.Tenancy;

// 根据成员当前角色和资源规则生成权限预览。
static class PermissionInspector
{
    /// <summary>注册成员权限检查接口。</summary>
    /// <param name="app">接收端点或中间件配置的应用实例。</param>
    /// <param name="store">提供数据库连接和应用存储配置的服务。</param>
    public static void Map(WebApplication app, Store store)
    {
        // 核对所有者权限，返回目标成员的角色授权、模块能力与数据范围。
        app.MapGet("/api/t/{tenant}/permissions/{memberId}", (HttpContext h, string tenant, string memberId) =>
        {
            using var c = store.Open();
            var operatorId = h.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
            var current = Gate(c, null, tenant, operatorId);
            if (current is null) return Results.NotFound();
            if (!current.Owner) return Results.StatusCode(403);
            var db = Orm(c);
            var target = TenantAccessRepository.Profile(db, tenant, memberId);
            if (target is null) return Results.NotFound();
            var active = target.Active == 1;
            var owner = target.Owner == 1;
            var effective = active ? Gate(c, null, tenant, memberId) : null;
            var roles = TenantAccessRepository.Permissions(db, tenant, memberId);
            var labels = MenuContract.RouteLabels(c, tenant);
            var treeVisible = effective is null ? new HashSet<string>() : MenuContract.VisibleRouteKeys(c, null, effective);
            var modules = ConsoleResourceCatalog.Labels.Select(kv =>
            {
                string label = labels.GetValueOrDefault(kv.Key, kv.Value);
                bool read = effective?.SummaryCan(kv.Key) == true, write = ConsoleResourceCatalog.SupportsWrite(kv.Key) && effective?.SummaryCan(kv.Key, true) == true;
                // 收集支持某个读写结论的授权来源，供权限检查界面展示。
                // permitted：当前资源操作是否已获准。
                // editing：当前正在计算写权限时为 true。
                // 返回值：支持该权限判断的角色或规则名称集合。
                string[] Reasons(bool permitted, bool editing)
                {
                    if (!permitted) return [];
                    if (owner) return ["租户所有者"];
                    if (kv.Key == "inbox") return ["租户成员 · 仅自己的收件箱"];
                    var sources = effective!.Roles.Where(role => effective.Allows(role, kv.Key, editing) ||
                        effective.OperationIds.Any(id => effective.ForOperation(id).Allows(role, kv.Key, editing)))
                        .Select(role => role.Id).ToHashSet();
                    return roles.Where(role => sources.Contains(role.id)).Select(role => role.name).ToArray();
                }
                return new { key = kv.Key, label, read, write, readSources = Reasons(read, false), writeSources = Reasons(write, true), menuVisible = treeVisible.Contains(kv.Key) };
            }).ToArray();
            // 为目标资源和操作投影有效数据范围。
            // resource：权限、校验或操作对应的资源键。
            // write：是否计算写操作的数据范围。
            // 返回值：含 allowed、mode、includesSelf 和部门集合的权限预览。
            object Scope(string resource, string operation, bool write = false)
            {
                var scope = effective is null ? null : DataPermission.Resolve(c, null, effective.ForOperation(operation), resource, write);
                return new
                {
                    allowed = scope?.Allowed ?? false,
                    mode = scope?.Mode ?? "none",
                    includesSelf = scope?.Own ?? false,
                    departments = scope?.Departments.OrderBy(x => x, StringComparer.Ordinal).ToArray() ?? []
                };
            }
            var dataScopes = new
            {
                directory = new { read = Scope("directory", "listDirectoryMembers") },
                files = new
                {
                    read = Scope("files", "listFiles"),
                    write = Scope("files", "uploadFile", true),
                    upload = Scope("files", "uploadFile", true),
                    delete = Scope("files", "deleteFile", true),
                    download = Scope("files", "downloadFile")
                }
            };
            h.Response.Headers.CacheControl = "no-store";
            return Results.Ok(new
            {
                tenant,
                user = new { id = memberId, email = target.Email, active, owner },
                roles,
                modules,
                dataScopes,
                nodeIds = effective?.NodeIds.Order(),
                operationIds = effective?.OperationIds.Order()
            });
        })
            .WithMetadata(TenancySpecs.InspectPermissions, new ConsoleKit.Tenancy.PermissionResourceMetadata("permissions", "tenant-owner", "@tenant-owner")).RequireAuthorization();
    }
}
