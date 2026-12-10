using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using ConsoleKit.Hosting;
using static ConsoleKit.Hosting.EndpointTransactions;

namespace ConsoleKit.Tenancy;

// 描述模块、操作与可授予权限，供权限目录查询使用。
static partial class PermissionCatalog
{
    /// <summary>描述权限资源目录项。</summary>
    /// <param name="Key">配置、声明或资源命名空间内的键。</param>
    /// <param name="Label">向管理员显示的文本标签。</param>
    /// <param name="Module">权限或操作所属的模块键。</param>
    /// <param name="Action">审计动作或权限操作名称。</param>
    /// <param name="Kind">资源、记录或迁移对象的类别。</param>
    internal sealed record Resource(string Key, string Label, string Module, string Action, string Kind);
    /// <summary>描述端点授权分类结果。</summary>
    /// <param name="Method">HTTP 请求方法。</param>
    /// <param name="Route">客户端可访问的路由模板。</param>
    /// <param name="Resource">权限、校验或操作对应的资源键。</param>
    /// <param name="Permissions">当前操作要求或公开的权限项。</param>
    /// <param name="Security">路由声明的安全要求。</param>
    /// <param name="Classification">端点在权限目录中的分类结果。</param>
    /// <param name="FrameworkAuth">端点上由框架声明的认证要求。</param>
    internal sealed record EndpointItem(string Method, string Route, string Resource, string[] Permissions, string Security, string Classification, string FrameworkAuth);
    const string Prefix = "/api/t/{tenant}";



    /// <summary>列出可展示的权限资源及其模块与操作分类。</summary>
    /// <returns>可供管理界面展示的资源权限条目。</returns>
    static Resource[] Permissions()
        => [..ConsoleResourceCatalog.Grantable.Distinct(StringComparer.Ordinal).OrderBy(p=>p,StringComparer.Ordinal).Select(p=>{
            var parts=p.Split(':',2);
            string module=parts[0],action=parts.Length==2?parts[1]:"";
            string label=ConsoleResourceCatalog.Labels.GetValueOrDefault(module,module)+" · "+(action=="read"?"读取":action=="write"?"变更":action);
            return new Resource(p,label,module,action,"role-grant");
        }),
        new Resource("@tenant-owner","租户所有者","tenancy","owner","system-rule"),
        new Resource("@tenant-member","当前租户的有效成员","tenancy","member","system-rule"),
        new Resource("@account","当前登录账号","identity","self","system-rule"),
        new Resource("@platform-admin","平台管理员","platform","admin","system-rule"),
        new Resource("@mfa-recent","五分钟内重新验证 MFA","identity","mfa","system-rule"),
        new Resource("@provider-signature","服务端签名校验","integrations","signature","system-rule")];

    /// <summary>将实际注册的路由与已登记权限匹配，并标出未分类端点。</summary>
    /// <param name="sources">已映射到应用的端点数据源。</param>
    /// <returns>对实际请求方法和路由分类后的端点集合。</returns>
    static EndpointItem[] Catalog(IEnumerable<EndpointDataSource> sources)
    {
        List<EndpointItem> entries = [];
        foreach (var endpoint in sources.SelectMany(x => x.Endpoints).OfType<RouteEndpoint>())
        {
            var raw = endpoint.RoutePattern.RawText;
            if (string.IsNullOrWhiteSpace(raw)) continue;
            string path = "/" + raw.Trim('/');
            if (!(path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase)
                 || path.StartsWith("/webhooks/", StringComparison.OrdinalIgnoreCase)
                 || path.StartsWith("/hubs/", StringComparison.OrdinalIgnoreCase)
                 || path == "/healthz" || path == "/auth/wechat/callback") || path.Contains("{**unknown", StringComparison.OrdinalIgnoreCase))
                continue; // MVC fallback/static files are not authorization resources.
            var metadata = endpoint.Metadata.GetMetadata<PermissionResourceMetadata>();
            bool allowAnonymous = endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null;
            string authorization = allowAnonymous ? "allow-anonymous" : endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Count > 0 ? "authorization-required" : "none-declared";
            IReadOnlyList<string> verbs = endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? ["ANY"];
            foreach (string method in verbs.DefaultIfEmpty("ANY"))
            {
                entries.Add(new(method, path, metadata?.Resource ?? "",
                    metadata?.Permissions ?? [], metadata?.Security ?? "unclassified",
                    metadata is not null ? "explicit" : "unclassified", authorization));
            }
        }
        return entries.DistinctBy(x => (x.Method, x.Route)).OrderBy(x => x.Route, StringComparer.Ordinal).ThenBy(x => x.Method, StringComparer.Ordinal).ToArray();
    }
}
