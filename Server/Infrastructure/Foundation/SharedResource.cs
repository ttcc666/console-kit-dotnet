using System.Data.Common;
using System.Globalization;
using System.Resources;

namespace ConsoleKit.Infrastructure.Foundation;

public sealed class SharedResource
{
    public const string DefaultLocale = "zh-CN";

    /// <summary>服务端支持语言的单一真源，供请求文化、语言目录及导入导出表头校验共用。</summary>
    public static readonly IReadOnlyList<LocaleDefinition> SupportedLocales =
    [
        new("zh-CN", "简体中文"),
        new("en-US", "English"),
    ];

    public static IReadOnlyList<CultureInfo> SupportedCultures { get; } =
        SupportedLocales.Select(x => CultureInfo.GetCultureInfo(x.Key)).ToArray();

    public static bool IsSupported(string? locale) =>
        locale is not null && SupportedLocales.Any(x => string.Equals(x.Key, locale, StringComparison.Ordinal));

    private static readonly ResourceManager Resources = new(typeof(SharedResource));

    /// <summary>按显式目标语言从服务端资源读取并格式化文案，不依赖线程当前文化。</summary>
    public static string Get(string? locale, string key, params object[] args)
    {
        var culture = CultureInfo.GetCultureInfo(string.IsNullOrWhiteSpace(locale) ? DefaultLocale : locale);
        var template = Resources.GetString(key, culture) ?? key;
        return args.Length == 0 ? template : string.Format(culture, template, args);
    }
}

public sealed record LocaleDefinition(string Key, string Label);

/// <summary>供后台任务与跨模块服务按账号和租户解析目标语言，不依赖 HTTP 请求文化。</summary>
public static class LocaleLookup
{
    private static Func<DbConnection, DbTransaction?, string, string?, string>? _resolver;

    public static void Register(Func<DbConnection, DbTransaction?, string, string?, string> resolver)
        => _resolver = resolver;

    public static string Resolve(DbConnection c, DbTransaction? tx, string tenant, string? accountId)
        => _resolver?.Invoke(c, tx, tenant, accountId) ?? SharedResource.DefaultLocale;
}
