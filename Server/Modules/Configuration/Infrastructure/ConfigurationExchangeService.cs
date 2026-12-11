using System.Data.Common;
using System.Globalization;
using System.Text.Json;
using SqlSugar;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Configuration;

// 向导入导出模块提供字典与语言覆盖的数据接口实现，由 ConfigurationModule 注册到 ConfigurationExchange。
internal sealed class ConfigurationExchangeService : IConfigurationExchangeService
{
    public long OverrideCount(DbConnection c, DbTransaction? tx, string tenant)
        => ConfigurationRepository.ForTenant(c, tx, tenant).Queryable<LocaleOverride>().Count();

    public List<ConfigurationExchange.LocalizationSheetRow> ExportOverrides(DbConnection c, DbTransaction? tx, string tenant, int take)
        => ConfigurationRepository.ForTenant(c, tx, tenant).Queryable<LocaleOverride>()
            .OrderBy(x => x.locale).OrderBy(x => x.message_key).Take(take)
            .Select(x => new ConfigurationExchange.LocalizationSheetRow { Locale = x.locale, Key = x.message_key, Value = x.message_value }).ToList();

    public Dictionary<string, ConfigurationExchange.Existing> CurrentDictionary(DbConnection c, DbTransaction? tx, string tenant, IEnumerable<string> keys)
    {
        var result = new Dictionary<string, ConfigurationExchange.Existing>(StringComparer.Ordinal);
        var orm = ConfigurationRepository.ForTenant(c, tx, tenant);
        foreach (var chunk in keys.Chunk(100))
        {
            var rows = orm.Queryable<DictionaryEntryRecord>()
                .Where(x => SqlFunc.ContainsArray(chunk, x.name)).ToList();
            foreach (var row in rows)
            {
                var json = JsonSerializer.Serialize(new { group = row.entry_group, key = row.entry_key, label = row.label, active = row.active != 0 });
                result.Add(row.name, new(row.id, Digest(row.id + "\n" + json)));
            }
        }
        return result;
    }

    public Dictionary<string, ConfigurationExchange.Existing> CurrentLocalization(DbConnection c, DbTransaction? tx, string tenant, IEnumerable<string> keys)
    {
        var result = new Dictionary<string, ConfigurationExchange.Existing>(StringComparer.Ordinal);
        var orm = ConfigurationRepository.ForTenant(c, tx, tenant);
        foreach (var chunk in keys.Chunk(100))
        {
            foreach (var group in chunk.Select(x => x.Split('/', 2)).GroupBy(x => x[0]))
            {
                var locale = group.Key;
                var messageKeys = group.Select(x => x[1]).ToArray();
                var rows = orm.Queryable<LocaleOverride>()
                    .Where(x => x.locale == locale && SqlFunc.ContainsArray(messageKeys, x.message_key)).ToList();
                foreach (var row in rows)
                {
                    var id = row.id.ToString(CultureInfo.InvariantCulture);
                    result.Add(row.locale + "/" + row.message_key, new(id, Digest(id + "\n" + row.message_value)));
                }
            }
        }
        return result;
    }

    public void WriteDictionary(DbConnection c, DbTransaction tx, string tenant, string actor, string key, string group,
        string entryKey, string label, bool active, string? existing, SnowflakeId ids)
    {
        var id = existing ?? ids.NextString();
        var orm = Orm(c, tx);
        if (existing is null)
            orm.Insertable(new DictionaryEntryRecord { t = tenant, id = id, name = key, entry_group = group, entry_key = entryKey, label = label, active = active ? 1 : 0 }).ExecuteCommand();
        else
            orm.Updateable<DictionaryEntryRecord>().SetColumns(x => new DictionaryEntryRecord { entry_group = group, entry_key = entryKey, label = label, active = active ? 1 : 0 })
                .Where(x => x.t == tenant && x.id == id).ExecuteCommand();
        ResourceRevision.Advance(c, tx, tenant, "dictionary", id, actor);
    }

    public string? DictionaryId(DbConnection c, DbTransaction tx, string tenant, string key)
        => ConfigurationRepository.ForTenant(c, tx, tenant).Queryable<DictionaryEntryRecord>().Where(x => x.name == key)
            .Select(x => x.id).Single();

    public List<string> DictionaryDocuments(DbConnection c, DbTransaction? tx, string tenant, int take)
        => ConfigurationRepository.ForTenant(c, tx, tenant).Queryable<DictionaryEntryRecord>()
            .OrderBy(x => x.name).Take(take).ToList()
            .Select(r => JsonSerializer.Serialize(new { group = r.entry_group, key = r.entry_key, label = r.label, active = r.active != 0 })).ToList();

    public List<string> ConfigKeys(DbConnection c, DbTransaction? tx, string tenant, int take)
        => ConfigurationRepository.ForTenant(c, tx, tenant).Queryable<ConfigEntryRecord>()
            .OrderBy(x => x.name).Take(take).Select(x => x.name).ToList();

    public string? ValidateOverride(string locale, string key, string value)
        => ContentStudio.ValidateOverride(locale, key, value);

    public void ImportOverrides(DbConnection c, DbTransaction tx, string tenant,
        IEnumerable<(string[] cells, string? existing)> rows, SnowflakeId ids, CancellationToken stop)
    {
        var orm = Orm(c, tx);
        foreach (var batch in rows.Chunk(100))
        {
            stop.ThrowIfCancellationRequested();
            List<LocaleOverride> inserts = [], updates = [];
            foreach (var (cells, existing) in batch)
            {
                var row = new LocaleOverride
                {
                    id = existing is null ? ids.Next() : long.Parse(existing, CultureInfo.InvariantCulture),
                    tenant = tenant,
                    locale = cells[0],
                    message_key = cells[1],
                    message_value = cells[2]
                };
                (existing is null ? inserts : updates).Add(row);
            }
            if (inserts.Count > 0) orm.Insertable(inserts).ExecuteCommand();
            if (updates.Count > 0) orm.Updateable(updates).UpdateColumns(x => x.message_value).ExecuteCommand();
        }
    }

    public string? Preference(DbConnection c, DbTransaction? tx, string tenant, string name)
        => ConfigurationRepository.ForTenant(c, tx, tenant).Queryable<ConfigEntryRecord>().Where(x => x.name == name).Select(x => x.value).First();

    public string ResolveLocale(DbConnection c, DbTransaction? tx, string tenant, string? accountId)
    {
        if (!string.IsNullOrWhiteSpace(accountId))
        {
            var saved = Orm(c, tx).Queryable<LocalePreference>()
                .Where(row => row.account == accountId)
                .Select(row => row.locale)
                .First();
            if (LocaleCatalog.Contains(saved)) return saved!;
        }
        var tenantDefault = Preference(c, tx, tenant, "locale.default");
        return LocaleCatalog.Contains(tenantDefault) ? tenantDefault! : LocaleCatalog.DefaultLocale;
    }
}
