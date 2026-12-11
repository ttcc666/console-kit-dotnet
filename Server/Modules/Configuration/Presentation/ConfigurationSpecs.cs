using System.Text.Json.Serialization;
using static ConsoleKit.Infrastructure.Foundation.ApiSpec;

namespace ConsoleKit.Configuration;

internal static class ConfigurationSpecs
{
    internal sealed record RegionSyncResult(int Synced, string Source);
    internal sealed record ApiEndpointTree(ApiEndpointGroup[] Groups, ApiEndpointItem[] Items);
    internal sealed record MenuNodeApisResult(string[] ApiIds, ApiEndpointItem[] Available);

    /// <summary>描述菜单树与路由权限。</summary>
    internal sealed record MenuActionChoice(string Key, string Label, string[] OperationIds, bool Grantable);
    internal sealed record MenuPageChoice(string Key, string Label, MenuActionChoice[] Actions, bool Grantable);
    internal sealed record MenuTree(MenuNodeContract[] Items, MenuPageChoice[] Routes, string[] Permissions, MenuNodeContract[] AccessibleItems, KeyLabel[] Roles, string[] OperationIds, string ManifestVersion, string[] LegacyOperationIds);

    /// <summary>描述菜单节点编辑参数。</summary>
    internal sealed record MenuNodeInput(string Kind, string Label, string? ParentId = null, string? RouteKey = null, string? Permission = null, int? Order = null, bool? Visible = null, string? Icon = null,
        string? ComponentKey = null, string? RoutePath = null, bool? Enabled = null, int? ExpectedVersion = null, string? ActionKey = null, string[]? RoleIds = null, MenuActionInput[]? NewActions = null, Dictionary<string, string>? Labels = null);
    internal sealed record MenuActionInput(string Key, string[]? RoleIds = null);

    /// <summary>描述配置版本变更。</summary>
    internal sealed record History(long Version, string Key, string Value, long? At, string? Actor, string Action, long? SourceVersion);

    /// <summary>描述配置历史分页。</summary>
    internal sealed record ConfigHistoryPage(History[] Items, int Page, int PageSize, int Total, int TotalPages, bool HasNext, long CurrentVersion);

    /// <summary>描述所选语言。</summary>
    internal sealed record LocaleResult(string Locale);

    /// <summary>描述当前与支持的语言。</summary>
    internal sealed record Preferences(string Locale, KeyLabel[] Locales, bool IsExplicit);

    /// <summary>描述本地化消息目录。</summary>
    internal sealed record LocaleMessages(string Locale, KeyLabel[] Locales, [property: JsonPropertyName("messages")] Dictionary<string, string> Text);

    /// <summary>描述语言覆盖条目。</summary>
    internal sealed record LocaleOverride(string Id, string Locale, string Key, string Value);

    /// <summary>描述语言覆盖分页。</summary>
    internal sealed record LocaleOverridesPage(LocaleOverride[] Items, int Page, int PageSize, int Total, int TotalPages, bool HasNext, string Locale, KeyLabel[] Locales, Dictionary<string, string> Messages, bool CanWrite);

    /// <summary>描述内容模板。</summary>
    internal sealed record TemplateItem(string Id, string Key, string Name, string Channel, string Subject, string Body, int Version, long At);

    /// <summary>描述模板版本快照。</summary>
    internal sealed record TemplateRevision(string Id, int Version, string Name, string Channel, string Subject, string Body, string? Actor, long At);

    /// <summary>描述模板分页。</summary>
    internal sealed record TemplatePage(TemplateItem[] Items, int Page, int PageSize, int Total, int TotalPages, bool HasNext, bool CanWrite);

    /// <summary>描述模板历史分页。</summary>
    internal sealed record TemplateRevisions(TemplateRevision[] Items, int Page, int PageSize, int Total, int TotalPages, bool HasNext, int CurrentVersion, bool CanWrite);

    /// <summary>描述模板预览及缺失变量。</summary>
    internal sealed record RenderedTemplate(string Channel, string Subject, string Body, string[] Missing, string ContentType);

    internal static readonly Operation GetLocalization = new("getLocalization", "Configuration", Json<LocaleMessages>(200), null, LegalErrors);
    internal static readonly Operation GetProfileLocale = new("getProfileLocale", "Configuration", Json<Preferences>(200), null, LegalErrors);
    internal static readonly Operation SetProfileLocale = new("setProfileLocale", "Configuration", Json<LocaleResult>(200), null, LegalErrors);
    internal static readonly Operation GetTenantLocalization = new("getTenantLocalization", "Configuration", Json<LocaleMessages>(200), null, LegalErrors);
    internal static readonly Operation ListLocaleOverrides = new("listLocaleOverrides", "Configuration", Json<LocaleOverridesPage>(200), null, LegalErrors);
    internal static readonly Operation SaveLocaleOverride = new("saveLocaleOverride", "Configuration", Json<LocaleOverride>(200), null, LegalErrors);
    internal static readonly Operation DeleteLocaleOverride = new("deleteLocaleOverride", "Configuration", Empty(204), null, LegalErrors);
    internal static readonly Operation ListTemplates = new("listTemplates", "Configuration", Json<TemplatePage>(200), null, LegalErrors);
    internal static readonly Operation CreateTemplate = new("createTemplate", "Configuration", Json<IdVersion>(201), null, LegalErrors);
    internal static readonly Operation GetTemplate = new("getTemplate", "Configuration", Json<TemplateItem>(200), null, LegalErrors);
    internal static readonly Operation UpdateTemplate = new("updateTemplate", "Configuration", Json<IdVersion>(200), null, LegalErrors);
    internal static readonly Operation ListTemplateVersions = new("listTemplateVersions", "Configuration", Json<TemplateRevisions>(200), null, LegalErrors);
    internal static readonly Operation RollbackTemplate = new("rollbackTemplate", "Configuration", Json<IdVersion>(200), null, LegalErrors);
    internal static readonly Operation PreviewTemplate = new("previewTemplate", "Configuration", Json<RenderedTemplate>(200), null, LegalErrors);
    internal static readonly Operation GetMenuTree = new("getMenuTree", "Configuration", Json<MenuTree>(200), null, LegalErrors);
    internal static readonly Operation SaveMenuNode = new("saveMenuNode", "Configuration", Json<MenuNodeContract>(200), typeof(MenuNodeInput), LegalErrors);
    internal static readonly Operation DeleteMenuNode = new("deleteMenuNode", "Configuration", Empty(204), null, LegalErrors);
    internal static readonly Operation GetPlatformMenuTree = new("getPlatformMenuTree", "Configuration", Json<MenuTree>(200), null, LegalErrors);
    internal static readonly Operation SavePlatformMenuNode = new("savePlatformMenuNode", "Configuration", Json<MenuNodeContract>(200), typeof(MenuNodeInput), LegalErrors);
    internal static readonly Operation DeletePlatformMenuNode = new("deletePlatformMenuNode", "Configuration", Empty(204), null, LegalErrors);
    internal static readonly Operation ListConfigHistory = new("listConfigHistory", "Configuration", Json<ConfigHistoryPage>(200), null, LegalErrors);
    internal static readonly Operation RollbackConfig = new("rollbackConfig", "Configuration", Json<IdVersion>(200), null, LegalErrors);
    internal static readonly Operation ListDictionaryTypes = new("listDictionaryTypes", "Configuration", Json<PageResponse<DictionaryTypeItem>>(200), null, LegalErrors);
    internal static readonly Operation CreateDictionaryType = new("createDictionaryType", "Configuration", Json<IdResult>(201), null, LegalErrors);
    internal static readonly Operation UpdateDictionaryType = new("updateDictionaryType", "Configuration", Empty(204), null, LegalErrors);
    internal static readonly Operation DeleteDictionaryType = new("deleteDictionaryType", "Configuration", Empty(204), null, LegalErrors);
    internal static readonly Operation ListDictionaryItems = new("listDictionaryItems", "Configuration", Json<PageResponse<DictionaryEntryItem>>(200), null, LegalErrors);
    internal static readonly Operation CreateDictionaryItem = new("createDictionaryItem", "Configuration", Json<IdResult>(201), null, LegalErrors);
    internal static readonly Operation UpdateDictionaryItem = new("updateDictionaryItem", "Configuration", Empty(204), null, LegalErrors);
    internal static readonly Operation DeleteDictionaryItem = new("deleteDictionaryItem", "Configuration", Empty(204), null, LegalErrors);
    internal static readonly Operation ListRegions = new("listRegions", "Configuration", Json<PageResponse<RegionItem>>(200), null, LegalErrors);
    internal static readonly Operation UpdateRegion = new("updateRegion", "Configuration", Empty(204), null, LegalErrors);
    internal static readonly Operation SyncRegions = new("syncRegions", "Configuration", Json<RegionSyncResult>(200), null, LegalErrors);
    internal static readonly Operation ListApiEndpoints = new("listApiEndpoints", "Configuration", Json<ApiEndpointTree>(200), null, LegalErrors);
    internal static readonly Operation SyncApiEndpoints = new("syncApiEndpoints", "Configuration", Json<CountResult>(200), null, LegalErrors);
    internal static readonly Operation UpdateApiEndpointLogConfig = new("updateApiEndpointLogConfig", "Configuration", Empty(204), null, LegalErrors);
    internal static readonly Operation GetMenuNodeApis = new("getMenuNodeApis", "Configuration", Json<MenuNodeApisResult>(200), null, LegalErrors);
    internal static readonly Operation SetMenuNodeApis = new("setMenuNodeApis", "Configuration", Empty(204), null, LegalErrors);
}
