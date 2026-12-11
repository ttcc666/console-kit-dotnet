using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace ConsoleKit.Operations;

// 整理审计快照和字段差异，供记录详情展示变更前后的值。
static class FieldAudit
{
    // Config keys/versions are useful; actual configured values, credentials,
    // challenge material and bearer/session identifiers are not audit fields.
    static readonly Regex Secrets = new("password|secret|token|credential|authorization|cookie|otp|recoverycode|privatekey|apikey|sessionid",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
    /// <summary>序列化变更快照供审计持久化，限制可记录的形状和内容。</summary>
    /// <param name="data">本次操作需要解析的原始字段。</param>
    /// <returns>已脱敏的 JSON 文本；输入对象为 null 时为 null。</returns>
    public static string? SnapshotJson(object? data)
        => data is null ? null : JsonSerializer.Serialize(Redact(JsonSerializer.SerializeToNode(data), 0));
    /// <summary>解析审计行的前后快照并添加字段差异供界面展示。</summary>
    /// <param name="row">当前正在处理的持久化记录。</param>
    public static void Project(Dictionary<string, object?> row)
    {
        var action = Convert.ToString(row["name"]) ?? "";
        row["module"] = action.Split('.', 2)[0];
        var before = Parse(row["before"]);
        var after = Parse(row["after"]);
        row["before"] = before?.ToJsonString();
        row["after"] = after?.ToJsonString();
        Dictionary<string, JsonNode?> a = new(StringComparer.Ordinal), b = new(StringComparer.Ordinal);
        Flatten(NormalShape(before), a, "", 0);
        Flatten(NormalShape(after), b, "", 0);
        row["changes"] = a.Keys.Concat(b.Keys).Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal)
            .Where(path => !JsonNode.DeepEquals(a.GetValueOrDefault(path), b.GetValueOrDefault(path)))
            .Take(100).Select(path => new { field = path, before = a.GetValueOrDefault(path), after = b.GetValueOrDefault(path) }).ToArray();
    }
    /// <summary>规范化旧配置审计包装，使包装结构变更不会产生虚假的字段变化。</summary>
    /// <param name="node">认领批次的处理节点标识。</param>
    /// <returns>对旧版 record 包装展开后的审计节点；无需规范化时返回传入节点。</returns>
    static JsonNode? NormalShape(JsonNode? node)
    {
        if (node is not JsonObject obj || obj["record"] is not JsonObject wrapped) return node;
        // Older config audits used before={name,value}, after={record:{...},version,valueChanged}.
        // Normalize the wrapper before comparing to avoid artificial removals/additions.
        var flat = (JsonObject)wrapped.DeepClone();
        foreach (var kv in obj.Where(kv => kv.Key != "record")) flat[kv.Key] = kv.Value?.DeepClone();
        return flat;
    }
    /// <summary>有界解析审计 JSON 并脱敏；超长或不可解析的输入返回 null。</summary>
    /// <param name="json">待解析的审计字段，接受 JSON 文本，其他类型表示无快照。</param>
    /// <returns>经过脱敏的 JSON；非文本、超限或解析失败时为 null。</returns>
    static JsonNode? Parse(object? json)
    {
        if (json is not string text || text.Length > 65536) return null;
        try { return Redact(JsonNode.Parse(text, documentOptions: new JsonDocumentOptions { MaxDepth = 24 }), 0); }
        catch (JsonException) { return null; }
    }
    /// <summary>递归清理审计值中的敏感内容并限制遍历深度。</summary>
    /// <param name="value">要校验或写入的字段值。</param>
    /// <param name="depth">当前递归深度，用于限制嵌套展开。</param>
    /// <returns>已脱敏并限制深度、集合大小及字符串长度的节点；空值仍为 null。</returns>
    static JsonNode? Redact(JsonNode? value, int depth)
    {
        if (depth > 8) return JsonValue.Create("[省略]");
        if (value is JsonObject obj)
        {
            JsonObject safe = new();
            foreach (var kv in obj.Take(100))
            {
                var normalized = Regex.Replace(kv.Key, "[^a-zA-Z0-9]", "");
                safe[kv.Key] = Secrets.IsMatch(normalized) ? JsonValue.Create("[已隐藏]") : Redact(kv.Value, depth + 1);
            }
            return safe;
        }
        if (value is JsonArray list)
            return new JsonArray(list.Take(100).Select(v => Redact(v, depth + 1)).ToArray());
        if (value is JsonValue val && val.TryGetValue<string>(out var str) && str.Length > 1024) return JsonValue.Create(str[..1024] + "…");
        return value?.DeepClone();
    }
    /// <summary>按字段路径展开审计快照，最多收集 160 项。</summary>
    /// <param name="value">要校验或写入的字段值。</param>
    /// <param name="target">接收字段路径和对应 JSON 值的字典。</param>
    /// <param name="path">待访问或校验的资源路径。</param>
    /// <param name="depth">当前递归深度，用于限制嵌套展开。</param>
    static void Flatten(JsonNode? value, Dictionary<string, JsonNode?> target, string path, int depth)
    {
        if (target.Count >= 160) return;
        if (value is JsonObject map && depth < 7)
        {
            foreach (var kv in map)
                Flatten(kv.Value, target, path.Length == 0 ? kv.Key : path + "." + kv.Key, depth + 1);
        }
        else if (path.Length != 0) target[path] = value;
    }
    /// <summary>验证模块过滤词的格式及结果过滤枚举。</summary>
    /// <param name="module">所属资源模块的标识。</param>
    /// <param name="outcome">核对或筛选使用的业务结果。</param>
    /// <returns>模块名合法且结果筛选为空、recorded 或 failure 时为 true。</returns>
    public static bool ValidFilters(string? module, string? outcome) =>
        (module is null || Regex.IsMatch(module, "^[a-zA-Z0-9_-]{1,48}$", RegexOptions.CultureInvariant)) &&
        (outcome is null or "recorded" or "failure");

    /// <summary>生成含 UTF-8 BOM 的审计 CSV，对导出内容做表格文本保护。</summary>
    /// <param name="rows">按调用顺序传入的数据行。</param>
    /// <returns>带 UTF-8 BOM 的 CSV 字节。</returns>
    public static byte[] Csv(IEnumerable<Dictionary<string, object?>> rows, Microsoft.Extensions.Localization.IStringLocalizer<ConsoleKit.Infrastructure.Foundation.SharedResource>? text = null)
    {
        var output = new StringBuilder();
        Add(output, [
            text?["audit.csv.id"].Value ?? "id",
            text?["audit.csv.utc_time"].Value ?? "UTC 时间",
            text?["audit.csv.module"].Value ?? "模块",
            text?["audit.csv.action"].Value ?? "动作",
            text?["audit.csv.outcome"].Value ?? "结果",
            text?["audit.csv.actor"].Value ?? "操作者",
            text?["audit.csv.target"].Value ?? "目标",
            text?["audit.csv.changes"].Value ?? "字段变更",
        ]);
        foreach (var row in rows)
        {
            var at = Convert.ToInt64(row["at"] ?? 0);
            var when = at is >= 0 and <= 253402300799 ? DateTimeOffset.FromUnixTimeSeconds(at).ToString("O") : "";
            Add(output, [Convert.ToString(row["id"]),when,Convert.ToString(row["module"]),Convert.ToString(row["name"]),Convert.ToString(row["outcome"]),
                Convert.ToString(row["actor"]),Convert.ToString(row["target"]),JsonSerializer.Serialize(row["changes"])]);
        }
        return new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes(output.ToString())).ToArray();
    }
    /// <summary>将一行字段编码并追加至 CSV 输出缓冲。</summary>
    /// <param name="output">用于接收本次转换结果的输出参数或缓冲区。</param>
    /// <param name="values">按输入顺序传入的值。</param>
    static void Add(StringBuilder output, string?[] values)
    {
        output.AppendJoin(',', values.Select(v =>
        {
            var text = v ?? "";
            int first = 0;
            while (first < text.Length && (char.IsWhiteSpace(text[first]) || char.IsControl(text[first]) || text[first] == '\uFEFF')) first++;
            if (first < text.Length && (text[first] is '=' or '+' or '-' or '@')) text = "'" + text;
            else if (text.Length > 0 && (text[0] is '\t' or '\r' or '\n')) text = "'" + text;
            return "\"" + text.Replace("\"", "\"\"") + "\"";
        }));
        output.Append("\r\n");
    }
}
