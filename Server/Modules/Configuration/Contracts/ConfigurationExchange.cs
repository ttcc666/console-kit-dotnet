using System.Data.Common;
using System.Text.RegularExpressions;

namespace ConsoleKit.Configuration;

internal interface IConfigurationExchangeService
{
    long OverrideCount(DbConnection c, DbTransaction? tx, string tenant);
    List<ConfigurationExchange.LocalizationSheetRow> ExportOverrides(DbConnection c, DbTransaction? tx, string tenant, int take);
    Dictionary<string, ConfigurationExchange.Existing> CurrentDictionary(DbConnection c, DbTransaction? tx, string tenant, IEnumerable<string> keys);
    Dictionary<string, ConfigurationExchange.Existing> CurrentLocalization(DbConnection c, DbTransaction? tx, string tenant, IEnumerable<string> keys);
    void WriteDictionary(DbConnection c, DbTransaction tx, string tenant, string actor, string key, string group,
        string entryKey, string label, bool active, string? existing, SnowflakeId ids);
    string? DictionaryId(DbConnection c, DbTransaction tx, string tenant, string key);
    List<string> DictionaryDocuments(DbConnection c, DbTransaction? tx, string tenant, int take);
    List<string> ConfigKeys(DbConnection c, DbTransaction? tx, string tenant, int take);
    string? ValidateOverride(string locale, string key, string value);
    void ImportOverrides(DbConnection c, DbTransaction tx, string tenant,
        IEnumerable<(string[] cells, string? existing)> rows, SnowflakeId ids, CancellationToken stop);
    string? Preference(DbConnection c, DbTransaction? tx, string tenant, string name);
    string ResolveLocale(DbConnection c, DbTransaction? tx, string tenant, string? accountId);
}

// 向导入导出与租户生命周期模块暴露字典、配置键与语言覆盖契约。
internal static class ConfigurationExchange
{
    internal sealed record Existing(string id, string fingerprint);

    public sealed class LocalizationSheetRow
    {
        public string Locale { get; set; } = "";
        public string Key { get; set; } = "";
        public string Value { get; set; } = "";
    }

    internal const int OverrideLimit = 200;

    private static IConfigurationExchangeService? _service;
    private static IConfigurationExchangeService Service => _service ?? throw new InvalidOperationException("ConfigurationExchange has not been registered.");

    internal static void Register(IConfigurationExchangeService service) => _service = service;

    internal static long OverrideCount(DbConnection c, DbTransaction? tx, string tenant) => Service.OverrideCount(c, tx, tenant);
    internal static List<LocalizationSheetRow> ExportOverrides(DbConnection c, DbTransaction? tx, string tenant, int take) => Service.ExportOverrides(c, tx, tenant, take);
    internal static Dictionary<string, Existing> CurrentDictionary(DbConnection c, DbTransaction? tx, string tenant, IEnumerable<string> keys) => Service.CurrentDictionary(c, tx, tenant, keys);
    internal static Dictionary<string, Existing> CurrentLocalization(DbConnection c, DbTransaction? tx, string tenant, IEnumerable<string> keys) => Service.CurrentLocalization(c, tx, tenant, keys);
    internal static void WriteDictionary(DbConnection c, DbTransaction tx, string tenant, string actor, string key, string group,
        string entryKey, string label, bool active, string? existing, SnowflakeId ids) => Service.WriteDictionary(c, tx, tenant, actor, key, group, entryKey, label, active, existing, ids);
    internal static string? DictionaryId(DbConnection c, DbTransaction tx, string tenant, string key) => Service.DictionaryId(c, tx, tenant, key);
    internal static List<string> DictionaryDocuments(DbConnection c, DbTransaction? tx, string tenant, int take) => Service.DictionaryDocuments(c, tx, tenant, take);
    internal static List<string> ConfigKeys(DbConnection c, DbTransaction? tx, string tenant, int take) => Service.ConfigKeys(c, tx, tenant, take);
    internal static string? ValidateOverride(string locale, string key, string value) => Service.ValidateOverride(locale, key, value);
    internal static void ImportOverrides(DbConnection c, DbTransaction tx, string tenant,
        IEnumerable<(string[] cells, string? existing)> rows, SnowflakeId ids, CancellationToken stop) => Service.ImportOverrides(c, tx, tenant, rows, ids, stop);
    internal static string? Preference(DbConnection c, DbTransaction? tx, string tenant, string name) => Service.Preference(c, tx, tenant, name);
    internal static string ResolveLocale(DbConnection c, DbTransaction? tx, string tenant, string? accountId) => Service.ResolveLocale(c, tx, tenant, accountId);

    internal static bool ValidDictionaryGroup(string? group) => group is { Length: > 0 and <= 50 } && !group.Any(char.IsControl);
    internal static bool ValidDictionaryLabel(string? label) => label is { Length: > 0 and <= 120 } && !label.Any(char.IsControl);
    internal static bool ValidDictionaryKey(string key) => Regex.IsMatch(key, @"\A[a-zA-Z0-9_-]{1,60}\z");
}
