using ConsoleKit.Identity;
using ConsoleKit.Infrastructure.Foundation;
using ConsoleKit.Operations;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Operations;

// 提供平台管理员查看受管内存缓存键及按需清除缓存的端点。
static class CacheEndpoints
{
    internal static void Map(WebApplication app, Store store)
    {
        var group = app.MapGroup("/api/platform/cache").RequireAuthorization().WithTags("Cache Management");

        group.MapGet("", (HttpContext h, CacheRegistry registry, [AsParameters] PageQuery query) =>
        {
            using var c = store.Open();
            if (!PlatformAdmin(c, null, Uid(h))) return Results.StatusCode(403);
            if (ApiContract.ValidatePage(query) is { } invalid) return invalid;
            var all = registry.List(query.Q);
            query.Total = all.Count;
            return ApiContract.Page(all.Skip(query.Offset).Take(query.Size).ToArray(), query);
        }).WithMetadata(OperationsSpecs.ListCacheKeys, new ConsoleKit.Tenancy.PermissionResourceMetadata("platform", "platform-admin", "@platform-admin"));

        group.MapDelete("/{key}", (HttpContext h, string key, CacheRegistry registry) =>
        {
            using var c = store.Open();
            if (!PlatformAdmin(c, null, Uid(h))) return Results.StatusCode(403);
            var decoded = Uri.UnescapeDataString(key);
            registry.Remove(decoded);
            Audit(c, null, null, Uid(h), "cache.cleared", decoded);
            return Results.NoContent();
        }).WithMetadata(OperationsSpecs.ClearCacheKey, new ConsoleKit.Tenancy.PermissionResourceMetadata("platform", "platform-admin", "@platform-admin"));

        group.MapPost("/clear", (HttpContext h, CacheRegistry registry, ClearCacheInput? input) =>
        {
            using var c = store.Open();
            if (!PlatformAdmin(c, null, Uid(h))) return Results.StatusCode(403);
            var removed = registry.Clear(input?.Prefix);
            Audit(c, null, null, Uid(h), "cache.cleared_batch", input?.Prefix ?? "*");
            return Results.Ok(new { updated = removed });
        }).WithMetadata(OperationsSpecs.ClearCacheByPrefix, new ConsoleKit.Tenancy.PermissionResourceMetadata("platform", "platform-admin", "@platform-admin"));
    }

    sealed record ClearCacheInput(string? Prefix);
}
