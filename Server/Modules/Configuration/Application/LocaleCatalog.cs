namespace ConsoleKit.Configuration;

internal sealed record LocaleChoice(string Key, string Label);

internal static class LocaleCatalog
{
    internal const string DefaultLocale = "zh-CN";

    private sealed record LanguagePack(string Label, Dictionary<string, string> Messages);

    private static readonly Dictionary<string, LanguagePack> Languages = new(StringComparer.Ordinal)
    {
        ["zh-CN"] = new("简体中文", new(StringComparer.Ordinal)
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
            ["nav.integrations"] = "第三方集成",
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
        }),
        ["en-US"] = new("English", new(StringComparer.Ordinal)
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
            ["nav.integrations"] = "Integrations",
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
        }),
    };

    private static readonly LocaleChoice[] LocaleChoices = Languages
        .Select(pair => new LocaleChoice(pair.Key, pair.Value.Label))
        .ToArray();

    internal static LocaleChoice[] Locales => LocaleChoices;

    internal static bool Contains(string? locale) => locale is not null && Languages.ContainsKey(locale);

    internal static Dictionary<string, string> Messages(string locale)
    {
        var messages = new Dictionary<string, string>(Languages[DefaultLocale].Messages, StringComparer.Ordinal);
        foreach (var (key, value) in Languages[locale].Messages) messages[key] = value;
        return messages;
    }
}
