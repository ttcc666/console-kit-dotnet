using System.Data.Common;
using System.Text.Json;
using ConsoleKit.Operations;
using ConsoleKit.Tenancy;
using static ConsoleKit.Hosting.ConsoleResourceCatalog;
using static ConsoleKit.Hosting.EndpointTransactions;
using static ConsoleKit.Hosting.RequestJson;
using static ConsoleKit.Infrastructure.Foundation.ApiSpec;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Hosting;

// 通用资源端点共享分页和编辑版本检查，再按资源类型交给所属仓储。
static class TenantRecordEndpoints
{
    internal delegate List<Dictionary<string, object?>> ListRecords(DbConnection c, DbTransaction? tx, Access access, string kind, PageQuery page, Dictionary<string, object> options);
    internal delegate IResult? SaveRecord(DbConnection c, DbTransaction tx, string tenant, string kind, string id, string name, JsonElement data, bool fresh);
    internal delegate object? SnapshotRecord(DbConnection c, DbTransaction tx, string tenant, string kind, string id);
    internal delegate Func<(long Version, bool ValueChanged)> RecordHistory(DbConnection c, DbTransaction tx, Access access, string id, bool fresh);
    internal sealed record Collection(string Kind, ListRecords List, Writer? Writer = null);
    internal sealed record Writer(SaveRecord Save, SnapshotRecord Snapshot, bool Create = true, bool RequireName = true, RecordHistory? History = null);

    /// <summary>注册租户上下文端点，按有效资源权限生成工作区模块列表。</summary>
    internal static void MapContext(WebApplication app, Store db)
    {
        app.MapGet("/api/t/{tenant}/context", (HttpContext h, string tenant) => With(h, tenant, (_, _, a) =>
            Results.Ok(new
            {
                owner = a.Owner,
                nodeIds = a.NodeIds,
                operationIds = a.OperationIds,
                legacyOperationIds = a.LegacyOperationIds.Order().ToArray(),
                modules = Labels.Where(kv => a.SummaryCan(kv.Key)).Select(kv => new
                {
                    key = kv.Key,
                    label = kv.Value,
                    visible = true,
                    order = 100,
                    editable = SupportsWrite(kv.Key) && a.SummaryCan(kv.Key, true)
                }),
                additionalPages = AdditionalPages(a),
                grants = Grantable
            }), db))
            .WithMetadata(HostSpecs.GetWorkspaceContext, new PermissionResourceMetadata("tenancy", "tenant-member", "@tenant-member")).RequireAuthorization();
    }

    /// <summary>为指定资源注册集合路由，按开关开放创建和更新，并为编辑列表附上版本。</summary>
    internal static void MapCollection(WebApplication app, Store db, string module, Collection collection)
    {
        var (kind, list, writer) = collection;
        var resourceName = char.ToUpperInvariant(kind[0]) + kind[1..];
        Operation Contract(string verb) => new(verb + resourceName, module,
            verb == "list" ? Json<HostSpecs.ResourcePage>() : Json<HostSpecs.ResourceSaved>(),
            verb == "list" ? null : typeof(HostSpecs.ResourceWrite), LegalErrors);
        PermissionResourceMetadata Permission(string action) => new(kind, "tenant-permission", kind + ":" + action);
        var group = app.MapGroup("/api/t/{tenant}/" + kind).RequireAuthorization();
        IResult Read(HttpContext h, string tenant, PageQuery page) =>
            With(h, tenant, (c, tx, a) =>
            {
                if (!a.Can(kind)) return Results.StatusCode(403);
                if (ApiContract.ValidatePage(page) is { } invalid) return invalid;
                if (page is MemberPageQuery m && (m.Sort is not (null or "asc" or "desc") ||
                    m.Statuses.Any(s => s is not ("owner" or "active" or "inactive")) || m.RoleIds.Any(s => !SnowflakeId.IsEntityId(s))))
                    return ApiContract.Error(400, "成员筛选或排序参数无效。", "tenancy.invalid_member_query");
                var options = new Dictionary<string, object>();
                var rows = list(c, tx, a, kind, page, options);
                var items = rows.ToArray();
                if (writer is not null && items.Length != 0)
                {
                    var versions = ResourceRevision.VersionsForPage(c, tx, tenant, kind, items.Select(row => S(row, "id")).ToArray());
                    foreach (var row in items) row["editVersion"] = versions.GetValueOrDefault(S(row, "id"), 0L);
                }
                return ApiContract.Page(items, page, page is MemberPageQuery member ? new { facets = member.Facets } : options.Count == 0 ? null : new { options });
            }, db, snapshot: writer is not null);
        var listing = kind == "members"
            ? group.MapGet("", (HttpContext h, string tenant, [AsParameters] MemberPageQuery page) => Read(h, tenant, page))
            : group.MapGet("", (HttpContext h, string tenant, [AsParameters] PageQuery page) => Read(h, tenant, page));
        listing.WithMetadata(Contract("list"), Permission("read"));
        if (writer is null) return;
        if (writer.Create)
            group.MapPost("", (HttpContext h, string tenant, JsonElement data) =>
                With(h, tenant, (c, tx, a) => Write(c, tx!, a, kind, null, data, writer), db, true)).WithMetadata(Contract("create"), Permission("write"));
        group.MapPut("/{id}", (HttpContext h, string tenant, string id, JsonElement data) =>
            With(h, tenant, (c, tx, a) => Write(c, tx!, a, kind, id, data, writer), db, true)).WithMetadata(Contract("update"), Permission("write"));
    }

    private static IResult Write(DbConnection c, DbTransaction tx, Access a, string kind, string? id, JsonElement data, Writer writer)
    {
        if (!a.Can(kind, true)) return Results.StatusCode(403);
        if (kind == "roles") Lock(c, tx, SharedLocks.MenuPublication);
        if (data.ValueKind != JsonValueKind.Object) return Bad("无效的数据。", "invalid_json_object");
        string t = a.Tenant;
        bool fresh = id is null;
        if (!fresh && !SnowflakeId.IsEntityId(id)) return Results.NotFound();
        id ??= Key();
        string name = Text(data, "name") ?? "";
        if (writer.RequireName && (name.Length is < 1 or > 120))
            return Bad("名称长度应为 1–120 字符。", "invalid_name_length", new Dictionary<string, object?> { ["min"] = 1, ["max"] = 120 });
        var before = fresh ? null : writer.Snapshot(c, tx, t, kind, id);
        if (!fresh)
        {
            if (before is null) return Results.NotFound();
            if (!data.TryGetProperty("editVersion", out var editVersion))
                return ApiContract.Error(428, "编辑时必须提供读取到的版本。", "edit_version_required");
            if (editVersion.ValueKind != JsonValueKind.Number || !editVersion.TryGetInt64(out var expected) || expected < 0)
                return ApiContract.Error(400, "版本格式无效。", "invalid_version_format");
            if (expected != ResourceRevision.VersionOf(c, tx, t, kind, id))
                return ApiContract.Error(412, "这条记录已被修改，请刷新后重新编辑。", "version_conflict");
        }
        var history = writer.History?.Invoke(c, tx, a, id, fresh);
        var error = writer.Save(c, tx, t, kind, id, name, data, fresh);
        if (error is not null) return error;
        ResourceRevision.Advance(c, tx, t, kind, id, a.User);
        var revision = history?.Invoke();
        var after = writer.Snapshot(c, tx, t, kind, id);
        if (revision is { } saved) after = new { record = after, version = saved.Version, valueChanged = saved.ValueChanged };
        AuditContract.Track(c, tx, t, a.User, kind + (fresh ? ".create" : ".update"), id, before, after);
        return revision is { } recorded ? Results.Ok(new { id, version = recorded.Version }) : Results.Ok(new { id });
    }
}
