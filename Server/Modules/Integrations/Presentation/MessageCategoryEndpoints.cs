using ConsoleKit.Hosting;
using ConsoleKit.Operations;
using static ConsoleKit.Hosting.EndpointTransactions;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Integrations.Delivery;

// 提供租户 2 级自定义消息分类的树形查询与增删改端点。
static class MessageCategoryEndpoints
{
    internal static void Map(WebApplication app, Store store)
    {
        var group = app.MapGroup("/api/t/{tenant}/message-categories").RequireAuthorization().WithTags("Message Categories");

        group.MapGet("", (HttpContext h, string tenant) =>
            With(h, tenant, (c, _, _) =>
            {
                var rows = MessageCategoryRepository.List(c, null, tenant);
                var flat = rows.Select(r => new MessageCategoryItem(r.Id, r.ParentId, r.Name, r.Code, r.SortOrder, r.Enabled != 0)).ToArray();
                return TypedResults.Ok(new IntegrationsSpecs.MessageCategoryTree(MessageCategoryRepository.BuildTree(rows), flat));
            }, store))
            .WithMetadata(IntegrationsSpecs.ListMessageCategories, new ConsoleKit.Tenancy.PermissionResourceMetadata("notify", "tenant-permission", "notify:read"));

        group.MapPost("", (HttpContext h, string tenant, MessageCategoryInput input) =>
        {
            var name = (input.Name ?? "").Trim();
            var code = (input.Code ?? "").Trim();
            var parentId = string.IsNullOrWhiteSpace(input.ParentId) ? null : input.ParentId.Trim();
            if (name.Length is < 1 or > 80) return ApiContract.Error(400, "分类名称应为 1–80 个字符。", "integrations.category_invalid_name");
            if (code.Length is < 1 or > 64) return ApiContract.Error(400, "分类编码应为 1–64 个字符。", "integrations.category_invalid_code");
            return WithWrite(h, tenant, (c, tx, a) =>
            {
                if (MessageCategoryRepository.CodeExists(c, tx, tenant, code)) return ApiContract.Error(409, "分类编码已存在。", "integrations.category_code_exists");
                if (parentId is not null)
                {
                    var parent = MessageCategoryRepository.Find(c, tx, tenant, parentId);
                    if (parent is null) return ApiContract.Error(400, "上级分类不存在。", "integrations.category_parent_not_found");
                    if (!string.IsNullOrEmpty(parent.ParentId)) return ApiContract.Error(400, "消息分类最多支持 2 级。", "integrations.category_max_depth");
                }
                var row = new MessageCategoryRow { Tenant = tenant, Id = Key(), ParentId = parentId, Name = name, Code = code, SortOrder = input.SortOrder ?? 0, Enabled = input.Enabled == false ? 0 : 1 };
                MessageCategoryRepository.Insert(c, tx, row);
                Audit(c, tx, tenant, a.User, "message_category.created", row.Id);
                return TypedResults.Created($"/api/t/{tenant}/message-categories/{row.Id}", new IdResult(row.Id));
            }, store, lockScope: "notify");
        }).WithMetadata(IntegrationsSpecs.CreateMessageCategory, new ConsoleKit.Tenancy.PermissionResourceMetadata("notify", "tenant-permission", "notify:write"));

        group.MapPut("/{id}", (HttpContext h, string tenant, string id, MessageCategoryInput input) =>
        {
            var name = (input.Name ?? "").Trim();
            var code = (input.Code ?? "").Trim();
            var parentId = string.IsNullOrWhiteSpace(input.ParentId) ? null : input.ParentId.Trim();
            if (name.Length is < 1 or > 80) return ApiContract.Error(400, "分类名称应为 1–80 个字符。", "integrations.category_invalid_name");
            if (code.Length is < 1 or > 64) return ApiContract.Error(400, "分类编码应为 1–64 个字符。", "integrations.category_invalid_code");
            if (parentId == id) return ApiContract.Error(400, "上级分类不能是自身。", "integrations.category_self_parent");
            return WithWrite(h, tenant, (c, tx, a) =>
            {
                var existing = MessageCategoryRepository.Find(c, tx, tenant, id);
                if (existing is null) return Results.NotFound();
                if (MessageCategoryRepository.CodeExists(c, tx, tenant, code, id)) return ApiContract.Error(409, "分类编码已存在。", "integrations.category_code_exists");
                if (parentId is not null)
                {
                    var parent = MessageCategoryRepository.Find(c, tx, tenant, parentId);
                    if (parent is null) return ApiContract.Error(400, "上级分类不存在。", "integrations.category_parent_not_found");
                    if (!string.IsNullOrEmpty(parent.ParentId)) return ApiContract.Error(400, "消息分类最多支持 2 级。", "integrations.category_max_depth");
                    if (MessageCategoryRepository.HasChildren(c, tx, tenant, id)) return ApiContract.Error(400, "当前分类已有子分类，无法降为二级分类。", "integrations.category_has_children");
                }
                existing.ParentId = parentId;
                existing.Name = name;
                existing.Code = code;
                existing.SortOrder = input.SortOrder ?? existing.SortOrder;
                existing.Enabled = input.Enabled == false ? 0 : 1;
                MessageCategoryRepository.Update(c, tx, existing);
                Audit(c, tx, tenant, a.User, "message_category.updated", id);
                return Results.NoContent();
            }, store, lockScope: "notify");
        }).WithMetadata(IntegrationsSpecs.UpdateMessageCategory, new ConsoleKit.Tenancy.PermissionResourceMetadata("notify", "tenant-permission", "notify:write"));

        group.MapDelete("/{id}", (HttpContext h, string tenant, string id) =>
            WithWrite(h, tenant, (c, tx, a) =>
            {
                if (MessageCategoryRepository.HasChildren(c, tx, tenant, id)) return ApiContract.Error(409, "请先删除下级消息分类。", "integrations.category_delete_children_first");
                if (MessageCategoryRepository.IsReferenced(c, tx, id)) return ApiContract.Error(409, "该分类已被消息投递记录引用，无法删除。", "integrations.category_in_use");
                if (!MessageCategoryRepository.Delete(c, tx, tenant, id)) return Results.NotFound();
                Audit(c, tx, tenant, a.User, "message_category.deleted", id);
                return Results.NoContent();
            }, store, lockScope: "notify"))
            .WithMetadata(IntegrationsSpecs.DeleteMessageCategory, new ConsoleKit.Tenancy.PermissionResourceMetadata("notify", "tenant-permission", "notify:write"));
    }

    internal sealed record MessageCategoryInput(string? Name, string? Code, string? ParentId = null, int? SortOrder = null, bool? Enabled = null);
}
