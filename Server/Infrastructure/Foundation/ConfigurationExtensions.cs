namespace ConsoleKit.Infrastructure.Foundation;

internal static class ConfigurationExtensions
{
    /// <summary>读取非空配置字符串；设置不存在或仅含空白时抛出配置错误。</summary>
    internal static string Require(this IConfiguration config, string name)
        => config[name] is { Length: > 0 } value && !string.IsNullOrWhiteSpace(value)
            ? value
            : throw new InvalidOperationException("Missing appsettings value: " + name);

    /// <summary>读取必需配置并转换为指定类型；缺少配置时中止初始化。</summary>
    internal static T RequireValue<T>(this IConfiguration config, string name)
    {
        if (config[name] is null) throw new InvalidOperationException("Missing appsettings value: " + name);
        return config.GetValue<T>(name)!;
    }
}
