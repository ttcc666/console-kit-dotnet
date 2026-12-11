using System.Text.Json;
using ConsoleKit.Hosting;
using ConsoleKit.Operations;
using static ConsoleKit.Hosting.EndpointTransactions;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Tenancy;

// 提供平台级租户套餐 CRUD、套餐菜单权限配置及批量绑定/移除套餐企业端点。
static class TenantPackageEndpoints
{
    internal static void Map(WebApplication app, Store store)
    {
        var group = app.MapGroup("/api/platform/tenant-packages").RequireAuthorization().WithTags("Tenant Packages");

        group.MapGet("", (HttpContext h, [AsParameters] PageQuery query) =>
            WithPlatform(h, (c, _, _) =>
            {
                if (ApiContract.ValidatePage(query) is { } invalid) return invalid;
                var items = TenantPackageRepository.List(c, query);
                return ApiContract.Page(items, query);
            }, store))
            .WithMetadata(TenancySpecs.ListTenantPackages, new PermissionResourceMetadata("platform", "platform-admin", "@platform-admin"));

        group.MapGet("/all", (HttpContext h, bool? enabledOnly) =>
            WithPlatform(h, (c, _, _) =>
                TypedResults.Ok(new TenancySpecs.TenantPackageOptionList([.. TenantPackageRepository.ListAll(c, enabledOnly == true)])),
                store))
            .WithMetadata(TenancySpecs.ListAllTenantPackages, new PermissionResourceMetadata("platform", "platform-admin", "@platform-admin"));

        group.MapPost("", (HttpContext h, TenantPackageInput input) =>
        {
            var code = (input.Code ?? "").Trim();
            var name = (input.Name ?? "").Trim();
            if (code.Length is < 1 or > 40) return Bad("套餐编码应为 1–40 个字符。", "tenancy.invalid_package_code");
            if (name.Length is < 1 or > 100) return Bad("套餐名称应为 1–100 个字符。", "tenancy.invalid_package_name");
            if (input.MaxMembers is < 1 or > 100000) return Bad("成员上限应为 1–100000。", "tenancy.invalid_package_max_members");
            return WithPlatformWrite(h, (c, tx, uid) =>
            {
                if (TenantPackageRepository.CodeExists(c, tx, code)) return ApiContract.Error(409, "套餐编码已存在。", "tenancy.package_code_exists");
                var row = new TenantPackageRow
                {
                    Id = Key(),
                    Code = code,
                    Name = name,
                    Description = input.Description?.Trim(),
                    MaxMembers = input.MaxMembers,
                    MenuNodeIdsJson = JsonSerializer.Serialize(input.MenuNodeIds ?? []),
                    Enabled = input.Enabled == false ? 0 : 1,
                    CreatedAt = Now()
                };
                TenantPackageRepository.Insert(c, tx, row);
                Audit(c, tx, null, uid, "tenant_package.created", row.Id);
                return TypedResults.Created($"/api/platform/tenant-packages/{row.Id}", new IdResult(row.Id));
            }, store, lockKey: "platform:packages");
        }).WithMetadata(TenancySpecs.CreateTenantPackage, new PermissionResourceMetadata("platform", "platform-admin", "@platform-admin"));

        group.MapPut("/{id}", (HttpContext h, string id, TenantPackageInput input) =>
        {
            var code = (input.Code ?? "").Trim();
            var name = (input.Name ?? "").Trim();
            if (code.Length is < 1 or > 40) return Bad("套餐编码应为 1–40 个字符。", "tenancy.invalid_package_code");
            if (name.Length is < 1 or > 100) return Bad("套餐名称应为 1–100 个字符。", "tenancy.invalid_package_name");
            if (input.MaxMembers is < 1 or > 100000) return Bad("成员上限应为 1–100000。", "tenancy.invalid_package_max_members");
            return WithPlatformWrite(h, (c, tx, uid) =>
            {
                var existing = TenantPackageRepository.Find(c, tx, id);
                if (existing is null) return Results.NotFound();
                if (TenantPackageRepository.CodeExists(c, tx, code, id)) return ApiContract.Error(409, "套餐编码已存在。", "tenancy.package_code_exists");
                var syncMax = input.SyncBoundMaxMembers == true;
                if ((existing.Code != code || syncMax) &&
                    TenantPackageRepository.SyncBoundTenants(c, tx, id, code, input.MaxMembers, syncMax, Now()) is { } conflict)
                    return ApiContract.Error(409, conflict, "tenancy.package_sync_exceeds_member_count");
                existing.Code = code;
                existing.Name = name;
                existing.Description = input.Description?.Trim();
                existing.MaxMembers = input.MaxMembers;
                existing.MenuNodeIdsJson = JsonSerializer.Serialize(input.MenuNodeIds ?? []);
                existing.Enabled = input.Enabled == false ? 0 : 1;
                TenantPackageRepository.Update(c, tx, existing);
                Audit(c, tx, null, uid, "tenant_package.updated", id);
                return Results.NoContent();
            }, store, lockKey: "platform:packages");
        }).WithMetadata(TenancySpecs.UpdateTenantPackage, new PermissionResourceMetadata("platform", "platform-admin", "@platform-admin"));

        group.MapDelete("/{id}", (HttpContext h, string id) =>
            WithPlatformWrite(h, (c, tx, uid) =>
            {
                if (!TenantPackageRepository.Delete(c, tx, id)) return Results.NotFound();
                Audit(c, tx, null, uid, "tenant_package.deleted", id);
                return Results.NoContent();
            }, store, lockKey: "platform:packages"))
            .WithMetadata(TenancySpecs.DeleteTenantPackage, new PermissionResourceMetadata("platform", "platform-admin", "@platform-admin"));

        group.MapPost("/{id}/tenants/batch-add", (HttpContext h, string id, BatchTenantsInput input) =>
        {
            var tenants = (input.TenantIds ?? []).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().ToArray();
            if (tenants.Length == 0) return Bad("请至少选择一个租户企业。", "tenancy.select_at_least_one_tenant");
            return WithPlatformWrite(h, (c, tx, uid) =>
            {
                var pkg = TenantPackageRepository.Find(c, tx, id);
                if (pkg is null) return Results.NotFound();
                var count = TenantPackageRepository.BatchBindTenants(c, tx, pkg, tenants, Now());
                AuditContract.Track(c, tx, null, uid, "tenant_package.tenants_bound", id, null, new { count, tenants });
                return TypedResults.Ok(new CountResult(count));
            }, store, lockKey: "platform:packages");
        }).WithMetadata(TenancySpecs.BatchAddPackageTenants, new PermissionResourceMetadata("platform", "platform-admin", "@platform-admin"));

        group.MapPost("/{id}/tenants/batch-remove", (HttpContext h, string id, BatchTenantsInput input) =>
        {
            var tenants = (input.TenantIds ?? []).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().ToArray();
            if (tenants.Length == 0) return Bad("请至少选择一个租户企业。", "tenancy.select_at_least_one_tenant");
            return WithPlatformWrite(h, (c, tx, uid) =>
            {
                var count = TenantPackageRepository.BatchUnbindTenants(c, tx, id, tenants);
                AuditContract.Track(c, tx, null, uid, "tenant_package.tenants_unbound", id, null, new { count, tenants });
                return TypedResults.Ok(new CountResult(count));
            }, store, lockKey: "platform:packages");
        }).WithMetadata(TenancySpecs.BatchRemovePackageTenants, new PermissionResourceMetadata("platform", "platform-admin", "@platform-admin"));
    }

    internal sealed record TenantPackageInput(string? Code, string? Name, string? Description = null, int? MaxMembers = null, string[]? MenuNodeIds = null, bool? Enabled = null, bool? SyncBoundMaxMembers = null);
    internal sealed record BatchTenantsInput(string[]? TenantIds);
}
