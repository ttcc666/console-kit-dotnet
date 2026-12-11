using System.Data.Common;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ConsoleKit.Identity;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Integrations;

// 处理外部通知提交及结果核对，保留结果未知的请求供后续对账。
static partial class NotificationIntegrations
{
    /// <summary>定义一次外部通知所需的幂等请求标识、收件地址和渠道载荷。</summary>
    /// <param name="RequestId">标识一次业务提交的幂等键。</param>
    /// <param name="Recipient">渠道要求的收件地址或号码。</param>
    /// <param name="Subject">邮件或模板的主题。</param>
    /// <param name="Body">待提交或展示的正文。</param>
    /// <param name="Parameters">短信模板所需的有序参数。</param>
    record Delivery(Guid RequestId, string? Recipient, string? Subject, string? Body, string[]? Parameters);
    /// <summary>处理待对账请求查询与人工核对命令，限制可变更的旧状态。</summary>
    /// <param name="args">维护命令名称及其位置参数。</param>
    /// <param name="store">提供应用数据库连接、事务相关配置和持久化服务。</param>
    internal static void Reconcile(string[] args, Store store)
    {
        var cutoff = Now() - 3600;
        using var c = store.Open();
        if (args is ["notify-pending"])
        {
            var rows = NotificationRepository.Pending(c, cutoff);
            Console.WriteLine(JsonSerializer.Serialize(rows));
            return;
        }
        if (args is not ["notify-reconcile", var tenant, var channel, var key, var outcome] || channel is not ("mail" or "sms") ||
            !Guid.TryParseExact(key, "N", out _) || outcome is not ("accepted" or "rejected"))
            throw new ArgumentException("Use notify-reconcile <tenant> <mail|sms> <request-id-N> <accepted|rejected>.");
        using var tx = c.BeginTransaction();
        Lock(c, tx, "tenant:" + tenant);
        var orm = Orm(c, tx);
        var now = Now();
        var row = NotificationRepository.Find(orm, tenant, channel, key);
        if (row is null) throw new InvalidOperationException("Unknown notification submission.");
        if (row.Status == outcome) return;
        if (NotificationRepository.Reconcile(orm, tenant, channel, key, outcome, now, cutoff) != 1)
            throw new InvalidOperationException("Only unresolved submissions can be reconciled.");
        Audit(c, tx, tenant, null, "integration." + channel + "_reconciled_" + outcome, key);
        tx.Commit();
    }
    /// <summary>统计早于截止时间且仍在提交中的外部请求。</summary>
    /// <param name="store">提供应用数据库连接、事务相关配置和持久化服务。</param>
    /// <param name="cutoff">用于判定过期或清理资格的截止时刻，单位 Unix 秒。</param>
    /// <returns>长时间停留在提交状态的记录数。</returns>
    internal static int StaleSubmissions(Store store, long cutoff)
    {
        using var orm = store.CreateOrmClient();
        return orm.Queryable<ProviderDeliveryRecord>().Count(x => x.Status == "submitting" && x.Created <= cutoff);
    }
    /// <summary>读取指定通知渠道的启用开关。</summary>
    /// <param name="c">当前应用配置，从对应模块配置节读取所需选项。</param>
    /// <param name="kind">决定处理分支的资源类别。</param>
    /// <returns>对应渠道 Enabled 配置的布尔值。</returns>
    static bool Flag(IConfiguration c, string kind) => c.RequireValue<bool>("Integrations:Notify:" + kind + ":Enabled");
    /// <summary>检查外部通知计算幂等指纹所用的密钥长度。</summary>
    /// <param name="c">当前应用配置，从对应模块配置节读取所需选项。</param>
    /// <returns>幂等密钥至少包含 32 个字符时为 true。</returns>
    static bool KeyReady(IConfiguration c) => c["Integrations:Notify:IdempotencyKey"] is { Length: >= 32 };

    /// <summary>判断邮件渠道配置是否就绪。</summary>
    /// <param name="c">当前应用配置，从对应模块配置节读取所需选项。</param>
    /// <returns>邮件渠道开启、幂等密钥可用、主机已填写且发件地址有效时为 true。</returns>
    public static bool MailReady(IConfiguration c) => Flag(c, "Mail") && KeyReady(c) &&
        c["Mail:Host"] is { Length: > 0 } && Address(c["Mail:From"]);
    /// <summary>判断腾讯短信渠道配置是否就绪。</summary>
    /// <param name="c">当前应用配置，从对应模块配置节读取所需选项。</param>
    /// <returns>短信渠道开启、幂等密钥可用且全部腾讯短信配置项均已填写时为 true。</returns>
    public static bool SmsReady(IConfiguration c) => Flag(c, "Sms") && KeyReady(c) &&
        new[] { "SecretId", "SecretKey", "SdkAppId", "SignName", "TemplateId", "Region" }.All(k => !string.IsNullOrWhiteSpace(c["TencentSms:" + k]));



    /// <summary>在权限、目标白名单和载荷校验后登记请求，通过邮件或短信渠道提交；相同幂等键复用已有结果。</summary>
    /// <param name="h">承载本次请求、响应和已认证主体的 HTTP 上下文。</param>
    /// <param name="cfg">当前应用配置，从对应模块配置节读取所需选项。</param>
    /// <param name="db">提供应用数据库连接、事务相关配置和持久化服务。</param>
    /// <param name="clients">创建配置好的外部服务 HTTP 客户端的工厂。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="channel">投递或模板使用的渠道标识。</param>
    /// <param name="input">本次操作需要解析的原始字段。</param>
    /// <returns>当前请求的投递状态；重复请求按已登记状态响应，非法渠道返回 404。</returns>
    static async Task<IResult> SendAsync(HttpContext h, IConfiguration cfg, Store db, IHttpClientFactory clients, string tenant, string channel, Delivery input)
    {
        if (channel is not ("mail" or "sms")) return Results.NotFound();
        var uid = Uid(h);
        var configured = channel == "mail" ? MailReady(cfg) : SmsReady(cfg);
        var address = input.Recipient?.Trim() ?? "";
        // 根据当前渠道分别检验邮件主题正文或短信号码与模板参数。
        // 返回：请求标识有效且收件人、内容、模板参数满足所选渠道要求时为 true。
        bool PayloadValid() => input.RequestId != Guid.Empty && (channel == "mail" ?
            Address(address) && input.Subject is { Length: >= 1 and <= 120 } && !input.Subject.Any(ch => char.IsControl(ch)) &&
                input.Body is { Length: >= 1 and <= 3000 } && input.Parameters is null :
            Regex.IsMatch(address, @"^\+[1-9][0-9]{6,14}$") && input.Subject is null && input.Body is null &&
                input.Parameters is { Length: <= 8 } && input.Parameters.All(x => x is { Length: >= 1 and <= 32 } && !x.Any(ch => char.IsControl(ch))));
        var id = input.RequestId.ToString("N");
        using (var c = db.Open()) using (var tx = c.BeginTransaction())
        {
            Lock(c, tx, "tenant:" + tenant);
            var member = Gate(c, tx, tenant, uid);
            if (member is null) return Results.NotFound();
            if (!member.Owner) return Results.StatusCode(403);
            if (IsMfaRequired(c, tx) && !Fresh(h)) return ApiContract.Error(428, "发送外部通知前需要重新进行双因素验证。", code: "mfa_recent_required");
            if (!configured) return ApiContract.Error(409, "该外部通知渠道未启用。", "integrations.channel_disabled");
            if (!PayloadValid()) return ApiContract.Error(400, "收件地址或消息格式不符合要求。", "integrations.invalid_notification_payload");
            string list = channel == "mail" ? "Email" : "Sms";
            // Tenant recipients must be provisioned by the operator; never let an API client whitelist itself.
            var permitted = cfg.GetSection("Integrations:Notify:Recipients:" + tenant + ":" + list)
                .GetChildren().Select(x => x.Value?.Trim()).Where(x => !string.IsNullOrEmpty(x));
            if (!permitted.Contains(address, channel == "mail" ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal))
                return Results.StatusCode(403);
            var bytes = JsonSerializer.SerializeToUtf8Bytes(new { address, input.Subject, input.Body, input.Parameters });
            var hash = Hex(HMACSHA256.HashData(Encoding.UTF8.GetBytes(cfg["Integrations:Notify:IdempotencyKey"]!), bytes));
            var orm = Orm(c, tx);
            var previous = NotificationRepository.Find(orm, tenant, channel, id);
            if (previous is not null)
            {
                if (previous.Actor != uid || previous.PayloadHash != hash)
                    return ApiContract.Error(409, "幂等编号已用于另一个请求。", "integrations.idempotency_conflict");
                return Results.Ok(new { status = previous.Status, requestId = id });
            }
            NotificationRepository.Insert(orm, new ProviderDeliveryRecord { Tenant = tenant, Channel = channel, RequestId = id, Actor = uid, PayloadHash = hash, Status = "submitting", Created = Now() });
            Audit(c, tx, tenant, uid, "integration." + channel + "_submitted", id);
            tx.Commit();
        }
        string status;
        try
        {
            status = channel == "mail" ? await SmtpAsync(cfg, address, input.Subject!, input.Body!) : await SmsAsync(clients, cfg, address, input.Parameters!);
        }
        catch (Exception ex) when (ex is SmtpException or HttpRequestException or OperationCanceledException or JsonException or TimeoutException)
        {
            // Delivery may have happened despite a timeout. A retry must not accidentally send again.
            status = "unknown";
        }
        using (var c = db.Open()) using (var tx = c.BeginTransaction())
        {
            var finished = Now();
            Lock(c, tx, "tenant:" + tenant);
            var orm = Orm(c, tx);
            if (NotificationRepository.Finish(orm, tenant, channel, id, status, finished) != 1)
            {
                var final = NotificationRepository.Find(orm, tenant, channel, id);
                return Results.Ok(new { status = final!.Status, requestId = id });
            }
            Audit(c, tx, tenant, uid, "integration." + channel + "_" + status, id);
            tx.Commit();
        }
        return Results.Ok(new { status, requestId = id });
    }

    /// <summary>通过启用 TLS 的 SMTP 连接发送邮件；返回表示服务器已接受的状态。</summary>
    /// <param name="cfg">当前应用配置，从对应模块配置节读取所需选项。</param>
    /// <param name="address">已验证的 SMTP 收件地址。</param>
    /// <param name="subject">邮件或模板的主题。</param>
    /// <param name="body">待提交或展示的正文。</param>
    /// <returns>SMTP 服务接受请求后返回 accepted。</returns>
    static async Task<string> SmtpAsync(IConfiguration cfg, string address, string subject, string body)
    {
        using var smtp = new SmtpClient(cfg["Mail:Host"]!, cfg.RequireValue<int>("Mail:Port")) { EnableSsl = true, Timeout = 1000 * Math.Clamp(cfg.RequireValue<int>("Mail:TimeoutSeconds"), 1, 120) };
        if (cfg["Mail:User"] is { Length: > 0 } user) smtp.Credentials = new NetworkCredential(user, cfg["Mail:Password"]);
        using var msg = new MailMessage(cfg["Mail:From"]!, address, subject, body) { IsBodyHtml = false };
        await smtp.SendMailAsync(msg).WaitAsync(TimeSpan.FromSeconds(Math.Clamp(cfg.RequireValue<int>("Mail:TimeoutSeconds"), 1, 120)));
        return "accepted";
    }

    /// <summary>按供应商签名协议提交短信并解析响应，区分已接受、拒绝和结果未知。</summary>
    /// <param name="clients">创建配置好的外部服务 HTTP 客户端的工厂。</param>
    /// <param name="cfg">当前应用配置，从对应模块配置节读取所需选项。</param>
    /// <param name="recipient">渠道要求的收件地址或号码。</param>
    /// <param name="parameters">短信模板所需的有序参数。</param>
    /// <returns>根据供应商响应判定的 accepted、rejected 或 unknown。</returns>
    static async Task<string> SmsAsync(IHttpClientFactory clients, IConfiguration cfg, string recipient, string[] parameters)
    {
        const string service = "sms", action = "SendSms", version = "2021-01-11";
        var endpoint = ProviderEndpoint.Https(cfg.Require("TencentSms:Endpoint"), "sms.tencentcloudapi.com", requireRoot: true);
        string host = endpoint.Host;
        var body = JsonSerializer.SerializeToUtf8Bytes(new
        {
            PhoneNumberSet = new[] { recipient },
            SmsSdkAppId = cfg["TencentSms:SdkAppId"],
            SignName = cfg["TencentSms:SignName"],
            TemplateId = cfg["TencentSms:TemplateId"],
            TemplateParamSet = parameters
        });
        var now = DateTimeOffset.UtcNow;
        string timestamp = now.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture), date = now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        string scope = date + "/" + service + "/tc3_request";
        const string signed = "content-type;host;x-tc-action";
        var canonical = "POST\n/\n\ncontent-type:application/json; charset=utf-8\nhost:" + host + "\nx-tc-action:sendsms\n\n" + signed + "\n" + Hex(SHA256.HashData(body));
        var toSign = "TC3-HMAC-SHA256\n" + timestamp + "\n" + scope + "\n" + Hex(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
        var dateKey = Hmac(Encoding.UTF8.GetBytes("TC3" + cfg["TencentSms:SecretKey"]), date);
        string signature = Hex(Hmac(Hmac(Hmac(dateKey, service), "tc3_request"), toSign));
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint) { Content = new ByteArrayContent(body) };
        request.Content.Headers.ContentType = MediaTypeHeaderValue.Parse("application/json; charset=utf-8");
        request.Headers.TryAddWithoutValidation("Authorization", "TC3-HMAC-SHA256 Credential=" + cfg["TencentSms:SecretId"] + "/" + scope + ", SignedHeaders=" + signed + ", Signature=" + signature);
        request.Headers.Add("X-TC-Action", action);
        request.Headers.Add("X-TC-Version", version);
        request.Headers.Add("X-TC-Timestamp", timestamp);
        request.Headers.Add("X-TC-Region", cfg["TencentSms:Region"]!);
        using var res = await clients.CreateClient("integrations-tencent-sms").SendAsync(request);
        if (!res.IsSuccessStatusCode) return (int)res.StatusCode >= 500 ? "unknown" : "rejected";
        using var doc = JsonDocument.Parse(await res.Content.ReadAsByteArrayAsync());
        if (!doc.RootElement.TryGetProperty("Response", out var envelope)) return "unknown";
        if (envelope.TryGetProperty("Error", out _)) return "rejected";
        return envelope.TryGetProperty("SendStatusSet", out var statuses) && statuses.ValueKind == JsonValueKind.Array && statuses.GetArrayLength() == 1
            && statuses[0].TryGetProperty("Code", out var code) ? (code.GetString() == "Ok" ? "accepted" : "rejected") : "unknown";
    }
    /// <summary>检查邮件地址是否可完整解析且等于输入值。</summary>
    /// <param name="value">要校验或写入的字段值。</param>
    /// <returns>解析得到的邮箱地址与传入地址一致时为 true。</returns>
    static bool Address(string? value) => value is { Length: > 3 and <= 254 } && MailAddress.TryCreate(value, out var parsed) && parsed.Address == value;
    /// <summary>将字节编码为十六进制字符串，供请求摘要使用。</summary>
    /// <param name="bytes">要编码的原始字节。</param>
    /// <returns>原始字节的十六进制表示。</returns>
    static string Hex(byte[] bytes) => Convert.ToHexStringLower(bytes);
    /// <summary>使用给定密钥计算请求签名所需的 HMAC。</summary>
    /// <param name="key">签名所用的原始密钥字节。</param>
    /// <param name="value">要校验或写入的字段值。</param>
    /// <returns>对 UTF-8 编码文本计算得到的 32 字节 HMAC-SHA256 摘要。</returns>
    static byte[] Hmac(byte[] key, string value) => HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(value));
}
