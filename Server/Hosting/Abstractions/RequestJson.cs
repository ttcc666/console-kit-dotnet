using System.Text.Json;

namespace ConsoleKit.Hosting;

// 为接收动态 JSON 的端点统一读取字段，区分缺失值、错误类型与默认值。
static class RequestJson
{
    /// <summary>构建符合统一错误格式的 HTTP 400 响应。</summary>
    public static IResult Bad(string text, string? code = null, IDictionary<string, object?>? args = null)
        => ApiContract.Error(400, text, code, args: args);

    /// <summary>读取 JSON 对象的指定属性；非对象或缺少该属性时返回未定义的 JsonElement。</summary>
    public static JsonElement At(JsonElement j, string key) => j.ValueKind == JsonValueKind.Object && j.TryGetProperty(key, out var v) ? v : default;

    /// <summary>读取字符串字段并修剪首尾空白；字段缺失或类型不符时返回 null。</summary>
    public static string? Text(JsonElement j, string key) => At(j, key) is { ValueKind: JsonValueKind.String } v ? v.GetString()?.Trim() : null;

    /// <summary>读取 JSON 布尔值，字段缺失或类型不符时采用调用方的默认值。</summary>
    public static bool Flag(JsonElement j, string key, bool fallback) => At(j, key).ValueKind switch { JsonValueKind.True => true, JsonValueKind.False => false, _ => fallback };

    /// <summary>读取能用 32 位有符号整数表示的数字，其他输入使用默认值。</summary>
    public static int Int(JsonElement j, string key, int fallback) => At(j, key) is { ValueKind: JsonValueKind.Number } v && v.TryGetInt32(out var n) ? n : fallback;

    /// <summary>读取大小受限的字符串数组，字段或数组元素不符合要求时返回 null。</summary>
    public static string[]? Strings(JsonElement j, string key, int limit = 200)
    {
        var value = At(j, key);
        if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() > limit) return null;
        return value.EnumerateArray().All(v => v.ValueKind == JsonValueKind.String && v.GetString()!.Length <= 100)
            ? value.EnumerateArray().Select(v => v.GetString()!).Distinct().ToArray()
            : null;
    }
}
