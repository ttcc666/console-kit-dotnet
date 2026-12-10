using ConsoleKit.Hosting;
using ConsoleKit.Identity;
using ConsoleKit.Operations;
using static ConsoleKit.Hosting.EndpointTransactions;

namespace ConsoleKit.Configuration;

// 提供平台级地区管理查询、启停/热门配置以及一键同步全国行政区划数据端点。
static class RegionEndpoints
{
    internal static void Map(WebApplication app, Store store)
    {
        var group = app.MapGroup("/api/platform/regions").RequireAuthorization().WithTags("Regions");

        group.MapGet("", (HttpContext h, string? parentCode, int? level, bool? hotOnly, bool? enabledOnly, [AsParameters] PageQuery query) =>
            WithPlatform(h, (c, _, _) =>
            {
                if (ApiContract.ValidatePage(query) is { } invalid) return invalid;
                var items = RegionRepository.List(c, parentCode, level, hotOnly, enabledOnly, query);
                return ApiContract.Page(items, query);
            }, store))
            .WithMetadata(ConfigurationSpecs.ListRegions, new ConsoleKit.Tenancy.PermissionResourceMetadata("platform", "platform-admin", "@platform-admin"));

        group.MapPut("/{code}", (HttpContext h, string code, RegionUpdateInput input) =>
            WithPlatformWrite(h, (c, tx, uid) =>
            {
                if (!RegionRepository.Update(c, tx, code, input.Name, input.Enabled, input.Hot, input.SortOrder))
                    return Results.NotFound();
                Audit(c, tx, null, uid, "region.updated", code);
                return Results.NoContent();
            }, store, lockKey: "platform:regions"))
            .WithMetadata(ConfigurationSpecs.UpdateRegion, new ConsoleKit.Tenancy.PermissionResourceMetadata("platform", "platform-admin", "@platform-admin"));

        group.MapPost("/sync", async (HttpContext h, IConfiguration cfg) =>
        {
            using (var c = store.Open())
                if (!PlatformAdmin(c, null, Uid(h))) return Results.StatusCode(403);
            var (synced, source) = await RegionRepository.SyncAsync(store, cfg, h.RequestAborted);
            using (var c = store.Open()) Audit(c, null, null, Uid(h), "region.synced", source);
            return TypedResults.Ok(new ConfigurationSpecs.RegionSyncResult(synced, source));
        }).WithMetadata(ConfigurationSpecs.SyncRegions, new ConsoleKit.Tenancy.PermissionResourceMetadata("platform", "platform-admin", "@platform-admin"));
    }

    internal sealed record RegionUpdateInput(string? Name = null, bool? Enabled = null, bool? Hot = null, int? SortOrder = null);
}
