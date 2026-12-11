using ConsoleKit.Operations;
using System.Text.Json;
using ConsoleKit.Infrastructure.Foundation;
using FluentValidation;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Integrations.Delivery;

// 提供租户通知批次的列表、详情及重试操作。
static partial class DeliveryModule
{
    /// <summary>投递功能启用时，注册租户内通知批次的查询和管理端点。</summary>
    /// <param name="app">承载服务及 HTTP 路由注册的应用实例。</param>
    /// <param name="store">提供应用数据库连接、事务相关配置和持久化服务。</param>
    public static void Map(WebApplication app, Store store)
    {
        if (!store.Settings.RequireValue<bool>("Delivery:Enabled")) return;
        var group = app.MapGroup("/api/t/{tenant}/delivery").RequireAuthorization().WithTags("Notification Delivery");
        // GET /options：读取投递表单的受众选项。
        // 处理器输入：h — 承载本次请求、响应和已认证主体的 HTTP 上下文；tenant — 操作所属租户的标识，也是读取和写入时的数据隔离键。
        group.MapGet("/options", (HttpContext h, string tenant) =>
        {
            using var c = store.Open();
            var a = Gate(c, null, tenant, Uid(h), h); if (a is null) return Results.NotFound();
            if (!a.Can("notify", true)) return Results.Forbid();
            var recipients = RecipientOptions(c, tenant);
            var options = a.Owner ? MemberOptions(c, null, tenant) : [];
            var categories = MessageCategoryRepository.BuildTree(MessageCategoryRepository.List(c, null, tenant, onlyEnabled: true));
            return Results.Ok(new { recipients, roles = options.GetValueOrDefault("roles"), departments = options.GetValueOrDefault("departments"), categories });
        })
            .WithMetadata(IntegrationsSpecs.GetDeliveryOptions, new ConsoleKit.Tenancy.PermissionResourceMetadata("notify", "tenant-permission", "notify:write"));
        // GET 当前路由组根路径：按租户分页检索投递摘要。
        // 处理器输入：h — 承载本次请求、响应和已认证主体的 HTTP 上下文；tenant — 操作所属租户的标识，也是读取和写入时的数据隔离键；query — 页码、每页条数、搜索词及适用的时间区间；validation — 分页参数校验器。
        group.MapGet("", (HttpContext h, string tenant, [AsParameters] PageQuery query, IValidator<PageQuery> validation) =>
        {
            using var c = store.Open();
            var a = Gate(c, null, tenant, Uid(h), h); if (a is null) return Results.NotFound();
            if (!a.Can("notify")) return Results.Forbid();
            var ok = validation.Validate(query);
            if (!ok.IsValid) return ApiContract.Error(400, "分页或筛选参数无效。", "validation_failed", errors: ok.ToDictionary());
            var list = DeliveryRepository.SummaryRows(c, tenant, query).ReadPage(query).ConvertAll(DeliveryMapping.Summarize);
            return ApiContract.Page(list, query);
        })
            .WithMetadata(IntegrationsSpecs.ListDelivery, new ConsoleKit.Tenancy.PermissionResourceMetadata("notify", "tenant-permission", "notify:read"));
        // GET /{id:long}：读取批次正文及阅读回执数。
        // 处理器输入：h — 承载本次请求、响应和已认证主体的 HTTP 上下文；tenant — 操作所属租户的标识，也是读取和写入时的数据隔离键；id — 要操作的记录在当前资源范围内的标识。
        group.MapGet("/{id:long}", (HttpContext h, string tenant, long id) =>
        {
            using var c = store.Open();
            var a = Gate(c, null, tenant, Uid(h), h); if (a is null) return Results.NotFound();
            if (!a.Can("notify")) return Results.Forbid();
            var row = DeliveryRepository.Find(c, tenant, id);
            if (row is null) return Results.NotFound();
            var inboxId = id.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var seen = Inbox.ReadReceipts(c, tenant, inboxId);
            var (categoryId, categoryName) = MessageCategoryRepository.ReadBatchCategory(c, tenant, id);
            return Results.Ok(new { item = DeliveryMapping.Summarize(row), body = row.Body, readCount = seen, categoryId, categoryName });
        })
            .WithMetadata(IntegrationsSpecs.GetDelivery, new ConsoleKit.Tenancy.PermissionResourceMetadata("notify", "tenant-permission", "notify:read"));
        // GET /{id:long}/recipients：分页查看指定批次每个收件人的已读状态和已读时间。
        group.MapGet("/{id:long}/recipients", (HttpContext h, string tenant, long id, [AsParameters] PageQuery query) =>
        {
            using var c = store.Open();
            var a = Gate(c, null, tenant, Uid(h), h); if (a is null) return Results.NotFound();
            if (!a.Can("notify")) return Results.Forbid();
            if (DeliveryRepository.Find(c, tenant, id) is null) return Results.NotFound();
            if (ApiContract.ValidatePage(query) is { } invalid) return invalid;
            var inboxId = id.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var list = Inbox.BatchRecipients(c, tenant, inboxId, query);
            return ApiContract.Page(list, query);
        })
            .WithMetadata(IntegrationsSpecs.ListDeliveryRecipients, new ConsoleKit.Tenancy.PermissionResourceMetadata("notify", "tenant-permission", "notify:read"));
        // POST 当前路由组根路径：按幂等键创建投递批次。
        // 处理器输入：h — 承载本次请求、响应和已认证主体的 HTTP 上下文；tenant — 操作所属租户的标识，也是读取和写入时的数据隔离键；input — 待验证的通知标题、内容及受众选择；validator — 提交数据的验证器；ids — 为新增记录分配全局业务标识的生成器。
        group.MapPost("", (HttpContext h, string tenant, DeliveryInput input, IValidator<DeliveryInput> validator, SnowflakeId ids) =>
        {
            using var c = store.Open();
            using var tx = c.BeginTransaction();
            Lock(c, tx, "tenant:" + tenant);
            var a = Gate(c, tx, tenant, Uid(h), h); if (a is null) return Results.NotFound();
            if (!a.Can("notify", true)) return Results.Forbid();
            if (input.Audience != "user" && !a.Owner) return Results.Forbid();
            input = input with { Title = input.Title?.Trim(), Body = input.Body?.Trim(), Target = input.Target?.Trim() };
            var validated = validator.Validate(input);
            if (!validated.IsValid) return ApiContract.Error(400, "通知参数无效。", "validation_failed", errors: validated.ToDictionary());
            var max = store.Settings.RequireValue<int>("Delivery:MaxRecipients");
            var target = input.Target?.Trim();
            var unit = Orm(c, tx);
            var submissionKey = input.RequestId?.ToString("N");
            if (submissionKey is not null)
            {
                var previous = DeliveryRepository.BySubmission(unit, tenant, submissionKey);
                if (previous is not null)
                {
                    var original = DeliveryRepository.OriginalTarget(unit, previous.Id);
                    var sameTarget = original is not null ? original.TargetId == (input.Audience == "all" ? "" : target) :
                        input.Audience == "all" || input.Audience == "user" && previous.Recipients == JsonSerializer.Serialize(new[] { target });
                    if (previous.CreatedBy != a.User || previous.Title != input.Title || previous.Body != input.Body || previous.Audience != input.Audience || !sameTarget)
                        return ApiContract.Error(409, "该编号已被使用，无法确认是同一通知。", "integrations.delivery_idempotency_conflict");
                    return Results.Accepted($"/api/t/{tenant}/delivery/{previous.Id}", DeliveryMapping.Summarize(previous));
                }
            }
            var recipients = DeliveryRepository.Recipients(unit, tenant, input.Audience, target, max);
            if (recipients.Count is 0 || recipients.Count > max)
                return ApiContract.Error(422, "没有收件人，或已超过每批收件人数上限。", "integrations.delivery_recipient_limit", args: new Dictionary<string, object?> { ["max"] = max });
            var now = Now();
            var categoryId = string.IsNullOrWhiteSpace(input.CategoryId) ? null : input.CategoryId.Trim();
            if (categoryId is not null && MessageCategoryRepository.Find(c, tx, tenant, categoryId) is not { Enabled: 1 })
                return ApiContract.Error(400, "所选消息分类不存在或已停用。", "integrations.delivery_category_invalid");
            var row = new DeliveryBatch { SubmissionKey = submissionKey, Title = input.Title!.Trim(), Body = input.Body!.Trim(), Audience = input.Audience!, Recipients = JsonSerializer.Serialize(recipients), Status = "queued", NextAt = now };
            row.Created(ids, tenant, a.User, now);
            DeliveryRepository.Insert(unit, row, target);
            MessageCategoryRepository.BindBatch(c, tx, row.Id, categoryId);
            tx.Commit();
            return Results.Accepted($"/api/t/{tenant}/delivery/{row.Id}", DeliveryMapping.Summarize(row));
        })
            .WithMetadata(IntegrationsSpecs.QueueDelivery, new ConsoleKit.Tenancy.PermissionResourceMetadata("notify", "tenant-permission", "notify:write"));
        // POST /{id:long}/retry：让失败或部分完成的批次重新排队。
        // 处理器输入：h — 承载本次请求、响应和已认证主体的 HTTP 上下文；tenant — 操作所属租户的标识，也是读取和写入时的数据隔离键；id — 要操作的记录在当前资源范围内的标识。
        group.MapPost("/{id:long}/retry", (HttpContext h, string tenant, long id) =>
        {
            using var c = store.Open();
            var a = Gate(c, null, tenant, Uid(h), h); if (a is null) return Results.NotFound();
            if (!a.Owner) return Results.Forbid();
            var changed = DeliveryRepository.Retry(c, tenant, id, Now());
            return changed == 0 ? ApiContract.Error(409, "只可重试失败或部分失败的通知。", "integrations.delivery_retry_invalid_state") : Results.Accepted();
        })
            .WithMetadata(IntegrationsSpecs.RetryDelivery);
    }
}
