namespace ConsoleKit.Integrations;

// 统一校验外部服务端点的 HTTPS 地址。
internal static class ProviderEndpoint
{
    // Guard the destination before using provider credentials. The hostname
    // allow-list is a security boundary, not a deployment setting.
    /// <summary>校验外部端点使用受信任 HTTPS 服务及允许的路径。</summary>
    /// <param name="input">本次操作需要解析的原始字段。</param>
    /// <param name="provider">在当前上下文中选择数据或存储后端的名称。</param>
    /// <param name="requireRoot">为 true 时要求端点路径为根路径。</param>
    /// <returns>可用于供应商请求的 URI。</returns>
    /// <exception cref="InvalidOperationException">配置的端点未通过供应商 HTTPS 地址校验。</exception>
    internal static Uri Https(string input, string provider, bool requireRoot)
    {
        if (!Uri.TryCreate(input, UriKind.Absolute, out var uri) || uri.Scheme != "https" ||
           !string.Equals(uri.IdnHost, provider, StringComparison.OrdinalIgnoreCase) || !uri.IsDefaultPort ||
           uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0 ||
           (requireRoot && uri.AbsolutePath != "/"))
            throw new InvalidOperationException("Provider endpoint must use the trusted HTTPS service: " + provider);
        return uri;
    }
}
