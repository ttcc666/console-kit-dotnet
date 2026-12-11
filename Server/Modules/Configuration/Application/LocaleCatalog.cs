namespace ConsoleKit.Configuration;

internal sealed record LocaleChoice(string Key, string Label);

internal static class LocaleCatalog
{
    internal const string DefaultLocale = SharedResource.DefaultLocale;

    private static readonly Dictionary<string, Dictionary<string, string>> Languages = new(StringComparer.Ordinal)
    {
        ["zh-CN"] = new(StringComparer.Ordinal)
        {
            ["app.title"] = "管理控制台",
            ["nav.dashboard"] = "工作台",
            ["nav.members"] = "用户管理",
            ["nav.roles"] = "角色与权限",
            ["nav.departments"] = "组织架构",
            ["nav.menus"] = "菜单配置",
            ["nav.dictionary"] = "数据字典",
            ["nav.config"] = "系统配置",
            ["nav.files"] = "文件管理",
            ["nav.audit"] = "审计日志",
            ["nav.announcements"] = "公告管理",
            ["nav.online"] = "在线用户",
            ["nav.access-logs"] = "访问日志",
            ["nav.failures"] = "异常日志",
            ["nav.positions"] = "职位管理",
            ["nav.directory"] = "成员目录",
            ["nav.inbox"] = "我的通知",
            ["nav.notify"] = "发送通知",
            ["nav.jobs"] = "定时任务",
            ["nav.transfers"] = "导入导出",
            ["nav.templates"] = "内容模板",
            ["nav.localization"] = "多语言",
            ["nav.workspace"] = "工作区",
            ["nav.platform"] = "平台管理",
            ["nav.tools"] = "工具",
            ["nav.tenant-picker"] = "选择租户",
            ["nav.platform-menus"] = "平台菜单管理",
            ["nav.tenants"] = "平台租户管理",
            ["nav.tenant-packages"] = "租户套餐",
            ["nav.users"] = "平台用户目录",
            ["nav.regions"] = "地区管理",
            ["nav.api-endpoints"] = "接口管理",
            ["nav.cache"] = "缓存管理",
            ["nav.monitor"] = "服务监控",
            ["nav.access"] = "平台访问日志",
            ["nav.platform-security"] = "安全设置",
            ["nav.integrations"] = "第三方集成",
            ["nav.docs"] = "API文档",
            ["nav.profile"] = "个人资料与会话",
            ["nav.member-center"] = "用户高级管理",
            ["nav.role-groups"] = "角色分组与成员",
            ["nav.permissions"] = "权限目录",
            ["nav.message-categories"] = "消息分类",
            ["nav.config-history"] = "配置历史",
            ["nav.maintenance"] = "系统维护",
            ["action.save"] = "保存",
            ["action.cancel"] = "取消",
            ["action.logout"] = "退出登录",
            ["action.refresh"] = "刷新",
            ["action.add"] = "新增",
            ["action.delete"] = "删除",
            ["action.edit"] = "编辑",
            ["action.search"] = "搜索",
            ["status.loading"] = "加载中",
            ["status.empty"] = "暂无数据",
            ["status.forbidden"] = "没有操作权限",
            ["label.locale"] = "界面语言",
            ["auth.login"] = "登录",
            ["auth.email"] = "邮箱",
            ["auth.password"] = "密码",
        },
        ["en-US"] = new(StringComparer.Ordinal)
        {
            ["app.title"] = "Admin Console",
            ["nav.dashboard"] = "Dashboard",
            ["nav.members"] = "Users",
            ["nav.roles"] = "Roles and permissions",
            ["nav.departments"] = "Organization",
            ["nav.menus"] = "Menus",
            ["nav.dictionary"] = "Dictionary",
            ["nav.config"] = "Settings",
            ["nav.files"] = "Files",
            ["nav.audit"] = "Audit log",
            ["nav.announcements"] = "Announcements",
            ["nav.online"] = "Online users",
            ["nav.access-logs"] = "Access log",
            ["nav.failures"] = "Error log",
            ["nav.positions"] = "Positions",
            ["nav.directory"] = "Directory",
            ["nav.inbox"] = "Inbox",
            ["nav.notify"] = "Send notification",
            ["nav.jobs"] = "Scheduled jobs",
            ["nav.transfers"] = "Import and export",
            ["nav.templates"] = "Templates",
            ["nav.localization"] = "Localization",
            ["nav.workspace"] = "Workspace",
            ["nav.platform"] = "Platform",
            ["nav.tools"] = "Tools",
            ["nav.tenant-picker"] = "Choose a tenant",
            ["nav.platform-menus"] = "Platform menus",
            ["nav.tenants"] = "Platform tenants",
            ["nav.tenant-packages"] = "Tenant plans",
            ["nav.users"] = "Platform users",
            ["nav.regions"] = "Region management",
            ["nav.api-endpoints"] = "API endpoints",
            ["nav.cache"] = "Cache management",
            ["nav.monitor"] = "Service monitor",
            ["nav.access"] = "Platform access log",
            ["nav.platform-security"] = "Security policy",
            ["nav.integrations"] = "Integrations",
            ["nav.docs"] = "API docs",
            ["nav.profile"] = "Profile and sessions",
            ["nav.member-center"] = "Advanced users",
            ["nav.role-groups"] = "Role groups",
            ["nav.permissions"] = "Permissions",
            ["nav.message-categories"] = "Message categories",
            ["nav.config-history"] = "Configuration history",
            ["nav.maintenance"] = "Maintenance",
            ["action.save"] = "Save",
            ["action.cancel"] = "Cancel",
            ["action.logout"] = "Sign out",
            ["action.refresh"] = "Refresh",
            ["action.add"] = "Add",
            ["action.delete"] = "Delete",
            ["action.edit"] = "Edit",
            ["action.search"] = "Search",
            ["status.loading"] = "Loading",
            ["status.empty"] = "No data",
            ["status.forbidden"] = "Permission denied",
            ["label.locale"] = "Language",
            ["auth.login"] = "Sign in",
            ["auth.email"] = "Email",
            ["auth.password"] = "Password",
        },
    };

    private static readonly LocaleChoice[] LocaleChoices = SharedResource.SupportedLocales
        .Select(item => new LocaleChoice(item.Key, item.Label))
        .ToArray();

    internal static LocaleChoice[] Locales => LocaleChoices;

    internal static bool Contains(string? locale) => SharedResource.IsSupported(locale);

    internal static Dictionary<string, string> Messages(string locale)
    {
        var messages = new Dictionary<string, string>(Languages[DefaultLocale], StringComparer.Ordinal);
        if (Languages.TryGetValue(locale, out var overrides))
            foreach (var (key, value) in overrides) messages[key] = value;
        return messages;
    }
}
