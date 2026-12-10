using SqlSugar;

namespace ConsoleKit;

// 描述外部服务集成所需的持久化记录及供应商请求标识。
[SugarTable("members")]
public sealed class DeliveryMemberRecord
{
    [SugarColumn(ColumnName = "t", IsPrimaryKey = true)] public string Tenant { get; set; } = "";
    [SugarColumn(ColumnName = "u", IsPrimaryKey = true)] public string UserId { get; set; } = "";
    [SugarColumn(ColumnName = "department", IsNullable = true)] public string? Department { get; set; }
    [SugarColumn(ColumnName = "active")] public int Active { get; set; }
    [SugarColumn(ColumnName = "owner")] public int Owner { get; set; }
}
[SugarTable("tenants")]
public sealed class BootstrapTenantRecord
{
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true)] public string Id { get; set; } = "";
    [SugarColumn(ColumnName = "name")] public string Name { get; set; } = "";
}
[SugarTable("accounts")]
public sealed class BootstrapAccountRecord
{
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true)] public string Id { get; set; } = "";
    [SugarColumn(ColumnName = "email")] public string Email { get; set; } = "";
    [SugarColumn(ColumnName = "hash")] public string Hash { get; set; } = "";
    [SugarColumn(ColumnName = "version")] public long Version { get; set; }
}
[SugarTable("member_roles")]
public sealed class DeliveryMemberRoleRecord
{
    [SugarColumn(ColumnName = "t", IsPrimaryKey = true)] public string Tenant { get; set; } = "";
    [SugarColumn(ColumnName = "u", IsPrimaryKey = true)] public string UserId { get; set; } = "";
    [SugarColumn(ColumnName = "r", IsPrimaryKey = true)] public string RoleId { get; set; } = "";
}
[SugarTable("integration_deliveries")]
public sealed class ProviderDeliveryRecord : ITenantRow
{
    [SugarColumn(ColumnName = "t", IsPrimaryKey = true)] public string Tenant { get; set; } = "";
    [SugarColumn(ColumnName = "channel", IsPrimaryKey = true)] public string Channel { get; set; } = "";
    [SugarColumn(ColumnName = "request_id", IsPrimaryKey = true)] public string RequestId { get; set; } = "";
    [SugarColumn(ColumnName = "actor")] public string Actor { get; set; } = "";
    [SugarColumn(ColumnName = "payload_hash")] public string PayloadHash { get; set; } = "";
    [SugarColumn(ColumnName = "status")] public string Status { get; set; } = "";
    [SugarColumn(ColumnName = "created")] public long Created { get; set; }
    [SugarColumn(ColumnName = "finished", IsNullable = true)] public long? Finished { get; set; }
}
[SugarTable("wechat_pay_intents")]
public sealed class WeChatPaymentRecord
{
    [SugarColumn(ColumnName = "order_id", IsPrimaryKey = true)] public string OrderId { get; set; } = "";
    [SugarColumn(ColumnName = "app_id")] public string AppId { get; set; } = "";
    [SugarColumn(ColumnName = "merchant_id")] public string MerchantId { get; set; } = "";
    [SugarColumn(ColumnName = "total")] public long Total { get; set; }
    [SugarColumn(ColumnName = "currency")] public string Currency { get; set; } = "";
    [SugarColumn(ColumnName = "intent_hash")] public string IntentHash { get; set; } = "";
    [SugarColumn(ColumnName = "status")] public string Status { get; set; } = "";
    [SugarColumn(ColumnName = "prepay_id", IsNullable = true)] public string? PrepayId { get; set; }
    [SugarColumn(ColumnName = "provider_id", IsNullable = true)] public string? ProviderId { get; set; }
    [SugarColumn(ColumnName = "created")] public long Created { get; set; }
    [SugarColumn(ColumnName = "confirmed", IsNullable = true)] public long? Confirmed { get; set; }
}
[SugarTable("wechat_pay_callbacks")]
public sealed class WeChatCallbackRecord
{
    [SugarColumn(ColumnName = "event_id", IsPrimaryKey = true)] public string EventId { get; set; } = "";
    [SugarColumn(ColumnName = "order_id")] public string OrderId { get; set; } = "";
    [SugarColumn(ColumnName = "provider_id")] public string ProviderId { get; set; } = "";
    [SugarColumn(ColumnName = "received")] public long Received { get; set; }
}
