using System.Net;
using System.Net.Sockets;

namespace ConsoleKit.Infrastructure.Foundation;

// 维护当前异步请求链路的客户端 IP，并提供本地/离线 IP 归属地解析能力。
internal static class RequestIpContext
{
    static readonly AsyncLocal<string?> Current = new();
    internal static string? Ip => Current.Value;

    internal static IDisposable Push(string? ip)
    {
        var previous = Current.Value;
        Current.Value = Normalize(ip);
        return new Scope(previous);
    }

    static string? Normalize(string? ip)
    {
        if (string.IsNullOrWhiteSpace(ip)) return null;
        if (IPAddress.TryParse(ip.Trim(), out var addr))
            return addr.IsIPv4MappedToIPv6 ? addr.MapToIPv4().ToString() : addr.ToString();
        return ip.Trim().Length <= 64 ? ip.Trim() : ip.Trim()[..64];
    }

    sealed class Scope(string? previous) : IDisposable
    {
        public void Dispose() => Current.Value = previous;
    }
}

internal static class IpLocationResolver
{
    static Func<string, string?>? externalLookup;

    internal static void Configure(Func<string, string?>? lookup) => externalLookup = lookup;

    /// <summary>解析客户端 IP 的归属地；优先识别回环与内网地址，再调用已配置的离线数据库。</summary>
    internal static string Resolve(string? ip)
    {
        if (string.IsNullOrWhiteSpace(ip)) return "未知";
        if (!IPAddress.TryParse(ip, out var addr)) return "未知";
        if (addr.IsIPv4MappedToIPv6) addr = addr.MapToIPv4();
        if (IPAddress.IsLoopback(addr)) return "本机回环";
        if (addr.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = addr.GetAddressBytes();
            if (b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168)) return "内网 IP";
            if (b[0] == 169 && b[1] == 254) return "链路本地";
            if (b[0] == 100 && b[1] >= 64 && b[1] <= 127) return "运营商内网";
        }
        else if (addr.AddressFamily == AddressFamily.InterNetworkV6)
        {
            if (addr.IsIPv6LinkLocal || addr.IsIPv6SiteLocal || addr.GetAddressBytes()[0] is 0xfc or 0xfd) return "内网 IPv6";
        }
        try
        {
            var resolved = externalLookup?.Invoke(addr.ToString());
            if (!string.IsNullOrWhiteSpace(resolved)) return resolved.Trim();
        }
        catch { }
        return "外网 IP";
    }
}
