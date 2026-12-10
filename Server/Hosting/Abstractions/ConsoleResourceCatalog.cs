using ConsoleKit.Tenancy;

namespace ConsoleKit.Hosting;

// 集中列出可显示、可写和可授予的资源，供导航和权限检查共用。
static class ConsoleResourceCatalog
{
    private static IReadOnlySet<string> mutable = new HashSet<string>(StringComparer.Ordinal);

    public static readonly Dictionary<string, string> Labels = new()
    {
        ["members"] = "用户管理",
        ["roles"] = "角色与权限",
        ["departments"] = "组织架构",
        ["menus"] = "菜单配置",
        ["dictionary"] = "数据字典",
        ["config"] = "系统配置",
        ["inbox"] = "我的通知",
        ["notify"] = "发送通知",
        ["jobs"] = "定时任务",
        ["audit"] = "审计日志",
        ["positions"] = "职位管理",
        ["directory"] = "成员目录",
        ["files"] = "文件管理",
        ["announcements"] = "公告管理",
        ["online"] = "在线用户",
        ["access-logs"] = "访问日志",
        ["failures"] = "异常日志"
    };

    public static IEnumerable<string> AdditionalPages(Access access)
    {
        return PublishedPages.Tenant.Values.Where(page => page.LegacyAdditional &&
            (access.Package is null || access.Package.AllowsPage(page.Key)) &&
            (PublishedPages.CanOpenTenant(access, page.Key) || page.Policy.Split('|').Any(resource => access.SummaryCan(resource))))
            .Select(page => page.Key);
    }

    public static readonly string[] Catalog = ["departments", "menus", "dictionary", "config"];

    public static IReadOnlySet<string> Mutable => mutable;

    internal static void RegisterCollections(IEnumerable<TenantRecordEndpoints.Collection> collections) =>
        mutable = collections.Where(resource => resource.Writer is not null).Select(resource => resource.Kind).ToHashSet(StringComparer.Ordinal);

    /// <summary>检查资源种类是否具有写入入口；该结果只表示功能能力，调用者仍需核验成员权限。</summary>
    public static bool SupportsWrite(string key) => Mutable.Contains(key) || key is "positions" or "files" or "announcements" or "menus" or "notify";

    public static readonly string[] Grantable = [.. Catalog.SelectMany(k => new[] { k + ":read", k + ":write" }), "notify:write", "jobs:read", "jobs:write", "positions:read", "positions:write", "directory:read", "files:read", "files:write", "announcements:write"];
}
