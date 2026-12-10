using System.ComponentModel.DataAnnotations;
using FluentValidation;
using Riok.Mapperly.Abstractions;
using SqlSugar;
using ConsoleKit.Infrastructure.Foundation;

namespace ConsoleKit.Integrations.Delivery;

// 定义通知批次、目标和响应摘要，列表投影仅使用展示所需字段。
[SugarTable("delivery_requests")]
internal sealed class DeliveryRequest
{
    [SugarColumn(ColumnName = "batch_id", IsPrimaryKey = true)] public long BatchId { get; set; }
    [SugarColumn(ColumnName = "target_id", Length = 80)] public string TargetId { get; set; } = "";
}

[SugarTable("delivery_batches")]
internal sealed class DeliveryBatch : EntityFields, ITenantRow
{
    [SugarColumn(ColumnName = "submission_key", Length = 32, IsNullable = true)] public string? SubmissionKey { get; set; }
    [SugarColumn(ColumnName = "title", Length = 120)] public string Title { get; set; } = "";
    [SugarColumn(ColumnName = "body", ColumnDataType = "TEXT")] public string Body { get; set; } = "";
    [SugarColumn(ColumnName = "audience", Length = 20)] public string Audience { get; set; } = "";
    [SugarColumn(ColumnName = "recipients", ColumnDataType = "TEXT")] public string Recipients { get; set; } = "";
    [SugarColumn(ColumnName = "status", Length = 24)] public string Status { get; set; } = "";
    [SugarColumn(ColumnName = "attempts")] public int Attempts { get; set; }
    [SugarColumn(ColumnName = "next_at")] public long NextAt { get; set; }
    [SugarColumn(ColumnName = "receipt_count")] public int ReceiptCount { get; set; }
    [SugarColumn(ColumnName = "failed_count")] public int FailedCount { get; set; }
}

/// <summary>定义投递批次标题、正文、受众类型和幂等请求标识。</summary>
/// <param name="Title">消息或公告标题。</param>
/// <param name="Body">待提交或展示的正文。</param>
/// <param name="Audience">受众类型：all 为全员，user、role 和 department 分别按用户、角色和部门选择收件人。</param>
/// <param name="Target">指定受众时用于匹配用户、角色或部门的值，最长 80 个字符。向全员投递时可省略。</param>
/// <param name="RequestId">标识一次业务提交的幂等键；省略时为 null。</param>
internal sealed record DeliveryInput([property: Required, StringLength(120)] string? Title,
    [property: Required, StringLength(2000)] string? Body, string? Audience, string? Target, Guid? RequestId = null, string? CategoryId = null);
internal sealed class DeliveryInputValidator : AbstractValidator<DeliveryInput>
{
    /// <summary>配置通知投递请求的字段验证规则。</summary>
    public DeliveryInputValidator()
    {
        RuleFor(x => x.Title).NotEmpty().MaximumLength(120);
        RuleFor(x => x.Body).NotEmpty().MaximumLength(2000);
        RuleFor(x => x.Audience).Must(x => x is "all" or "user" or "role" or "department");
        RuleFor(x => x.RequestId).Must(v => v != Guid.Empty);
        RuleFor(x => x.Target).NotEmpty().MaximumLength(80).When(x => x.Audience != "all");
    }
}

/// <summary>描述投递列表的摘要，包括尝试次数、回执计数、状态及版本。</summary>
/// <param name="Id">要操作的记录在当前资源范围内的标识。</param>
/// <param name="Title">消息或公告标题。</param>
/// <param name="Audience">投递目标类别，如全员、指定角色或用户。</param>
/// <param name="Status">用于判定或写回的业务状态。</param>
/// <param name="Attempts">该批次已经尝试投递的次数。</param>
/// <param name="ReceiptCount">已经持久化的投递回执数。</param>
/// <param name="FailedCount">尚未成功送达的接收者数量。</param>
/// <param name="CreatedAt">投递批次创建时间，以 Unix 秒表示。</param>
/// <param name="UpdatedAt">投递批次最后一次更新的时间，以 Unix 秒表示。</param>
/// <param name="Version">操作依据的记录版本。</param>
internal sealed record DeliveryItem(string Id, string Title, string Audience, string Status, int Attempts, int ReceiptCount,
    int FailedCount, long CreatedAt, long UpdatedAt, long Version);
[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
internal static partial class DeliveryMapping
{
    /// <summary>将投递批次行投影为不包含正文和收件人清单的摘要。</summary>
    /// <param name="batch">本次投递批次的持久化记录。</param>
    /// <returns>适合列表返回的批次状态摘要。</returns>
    [MapProperty(nameof(DeliveryBatch.Id), nameof(DeliveryItem.Id), Use = nameof(IdAsString))]
    internal static partial DeliveryItem Summarize(DeliveryBatch batch);
    /// <summary>用固定区域性将数值 ID 转为接口传输文本。</summary>
    /// <param name="id">要操作的记录在当前资源范围内的标识。</param>
    /// <returns>十进制 ID 字符串。</returns>
    private static string IdAsString(long id) => id.ToString(System.Globalization.CultureInfo.InvariantCulture);
}
internal sealed class CapSettings
{
    public bool Enabled { get; set; }
    public string RabbitHost { get; set; } = "";
    public int RabbitPort { get; set; }
    public bool RabbitUseTls { get; set; }
    public string RabbitUser { get; set; } = "";
    public string RabbitPassword { get; set; } = "";
    public string RabbitVirtualHost { get; set; } = "";
    public int FailedRetryCount { get; set; }
    public int FailedRetryIntervalSeconds { get; set; }
    /// <summary>检查消息投递设置；启用时验证连接信息与重试参数范围。</summary>
    /// <returns>投递未启用，或 RabbitMQ 地址、凭据、虚拟主机和重试配置全部有效时为 true。</returns>
    public bool Valid() => !Enabled || (!string.IsNullOrWhiteSpace(RabbitHost) &&
        Uri.CheckHostName(RabbitHost) != UriHostNameType.Unknown &&
        RabbitPort is >= 1 and <= 65535 && RabbitUser.Length > 0 && RabbitPassword.Length > 0 && RabbitVirtualHost.Length > 0 &&
        FailedRetryCount is >= 1 and <= 100 && FailedRetryIntervalSeconds is >= 5 and <= 3600);
}

internal sealed class DeliverySettings
{
    public bool Enabled { get; set; }
    [Range(1, 5000)] public int MaxRecipients { get; set; }
    [Range(1, 300)] public int DispatchIntervalSeconds { get; set; }
    [Range(10, 3600)] public int ProcessingLeaseSeconds { get; set; }
    [Range(1, 100)] public int MaxAttempts { get; set; }
    [Range(1, 3600)] public int RetryDelaySeconds { get; set; }
}
