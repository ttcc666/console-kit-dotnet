using System.Data.Common;
using System.Text.Json;
using static ConsoleKit.Infrastructure.Persistence.Store;
using ConsoleKit.Hosting;
using static ConsoleKit.Hosting.RequestJson;

namespace ConsoleKit.Configuration;

// 在通用资源编辑流程中分别校验字典项和配置项，再交给配置仓储保存。
static class ConfigurationResources
{
    /// <summary>校验并保存字典或配置项，按 fresh 决定插入或更新。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的当前事务，由外层提交或回滚。</param>
    /// <param name="t">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="kind">决定处理分支的资源类别。</param>
    /// <param name="id">要操作的记录在当前资源范围内的标识。</param>
    /// <param name="name">供存储或展示的名称。</param>
    /// <param name="data">本次操作需要解析的原始字段。</param>
    /// <param name="fresh">为 true 时创建新记录，为 false 时按已有标识更新。</param>
    /// <returns>成功返回 null；校验失败或找不到待更新记录时返回对应 HTTP 结果。</returns>
    public static IResult? Save(DbConnection c, DbTransaction tx, string t, string kind, string id, string name, JsonElement data, bool fresh)
    {
        if (kind == "dictionary")
        {
            var group = Text(data, "group"); var label = Text(data, "label");
            if (!ConfigurationRules.ValidDictionaryGroup(group) || !ConfigurationRules.ValidDictionaryLabel(label))
                return Bad("分组应为 1–50 字符，显示名称应为 1–120 字符，且不得含控制字符。", "configuration.invalid_dictionary_group_or_label");
            var key = name;
            if (!ConfigurationRules.ValidDictionaryKey(key))
                return Bad("字典键只允许字母、数字、下划线和短横线。", "configuration.invalid_dictionary_key");
            name = group + "/" + key;
            var active = Flag(data, "active", true);
            if (fresh) ConfigurationRepository.InsertDictionary(c, tx, t, id, name, group!, key, label!, active);
            else if (ConfigurationRepository.UpdateDictionary(c, tx, t, id, name, group!, key, label!, active) == 0) return Results.NotFound();
            return null;
        }
        var value = Text(data, "value") ?? "";
        if (name == "locale.default" && !LocaleCatalog.Contains(value))
            return ApiContract.Error(400, "不支持此语言。", "locale_unsupported");
        if (!ConfigHistory.Allowed(name, value))
            return Bad("配置项只用于非机密信息。", "configuration.non_secret_only");
        if (fresh) ConfigurationRepository.InsertConfig(c, tx, t, id, name, value);
        else if (ConfigurationRepository.UpdateConfig(c, tx, t, id, name, value) == 0) return Results.NotFound();
        return null;
    }
}
