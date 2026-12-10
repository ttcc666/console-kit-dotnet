using System.Collections.Concurrent;
using Microsoft.Extensions.Caching.Memory;

namespace ConsoleKit.Infrastructure.Foundation;

// 跟踪应用进程内的受管缓存键，供平台缓存管理页面查询和按需清理。
public sealed record CacheEntryInfo(string Key, string Category, long CreatedAt, long? ExpiresAt);

public sealed class CacheRegistry(IMemoryCache cache)
{
    readonly ConcurrentDictionary<string, CacheEntryInfo> entries = new(StringComparer.Ordinal);

    public T GetOrCreate<T>(string key, string category, TimeSpan ttl, Func<T> factory)
    {
        if (cache.TryGetValue(key, out T? existing) && existing is not null) return existing;
        var value = factory();
        Set(key, category, value, ttl);
        return value;
    }

    public void Set<T>(string key, string category, T value, TimeSpan ttl)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var exp = now + (long)Math.Max(1, ttl.TotalSeconds);
        var options = new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = ttl };
        options.RegisterPostEvictionCallback((k, _, _, _) =>
        {
            if (k is string s) entries.TryRemove(s, out _);
        });
        cache.Set(key, value, options);
        entries[key] = new(key, category, now, exp);
    }

    public IReadOnlyList<CacheEntryInfo> List(string? query)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var term = (query ?? "").Trim();
        var list = new List<CacheEntryInfo>();
        foreach (var kv in entries)
        {
            if (kv.Value.ExpiresAt.HasValue && kv.Value.ExpiresAt.Value <= now)
            {
                entries.TryRemove(kv.Key, out _);
                continue;
            }
            if (term.Length == 0 || kv.Key.Contains(term, StringComparison.OrdinalIgnoreCase) || kv.Value.Category.Contains(term, StringComparison.OrdinalIgnoreCase))
                list.Add(kv.Value);
        }
        return list.OrderBy(x => x.Category, StringComparer.Ordinal).ThenBy(x => x.Key, StringComparer.Ordinal).ToList();
    }

    public bool Remove(string key)
    {
        var existed = entries.TryRemove(key, out _);
        cache.Remove(key);
        return existed;
    }

    public int Clear(string? prefix = null)
    {
        var p = (prefix ?? "").Trim();
        int removed = 0;
        foreach (var key in entries.Keys.ToArray())
        {
            if (p.Length == 0 || key.StartsWith(p, StringComparison.OrdinalIgnoreCase))
            {
                if (entries.TryRemove(key, out _)) removed++;
                cache.Remove(key);
            }
        }
        return removed;
    }
}
