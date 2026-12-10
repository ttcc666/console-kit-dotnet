using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Integrations;

// 构建微信预支付请求并验证响应，网络超时涵盖读取响应正文。
/// <summary>
/// Infrastructure-only WeChat Pay API v3 adapter. A future business module must first
/// authenticate its payer and derive the order total and description from its own trusted data.
/// This class exposes no browser-accessible checkout or client-controlled amount route.
/// </summary>
/// <summary>初始化支付适配器，使用应用数据库、HTTP 客户端工厂与商户配置。</summary>
/// <param name="db">提供应用数据库连接、事务相关配置和持久化服务。</param>
/// <param name="clients">创建配置好的外部服务 HTTP 客户端的工厂。</param>
/// <param name="config">当前应用配置，从对应模块配置节读取所需选项。</param>
sealed class WeChatPayAdapter(Store db, IHttpClientFactory clients, IConfiguration config)
{
    /// <summary>封装服务端已确认的订单号、分为单位的金额及付款人身份。</summary>
    /// <param name="OrderNumber">商户生成的订单号。</param>
    /// <param name="Description">展示给支付方的订单描述。</param>
    /// <param name="TotalFen">订单金额，单位为分。</param>
    /// <param name="PayerOpenId">相应微信应用下的用户标识。</param>
    public sealed record TrustedOrder(string OrderNumber, string Description, long TotalFen, string PayerOpenId);
    /// <summary>保存客户端发起微信支付所需的预支付包和签名参数。</summary>
    /// <param name="TimeStamp">微信客户端签名使用的时间戳文本。</param>
    /// <param name="NonceStr">参与签名的随机串。</param>
    /// <param name="Package">客户端支付使用的预支付包。</param>
    /// <param name="SignType">客户端支付参数中的签名算法或签名值。</param>
    /// <param name="PaySign">客户端支付参数中的签名算法或签名值。</param>
    public sealed record RequestPayment(string TimeStamp, string NonceStr, string Package, string SignType, string PaySign);
    /// <summary>保存商户及平台密钥位置、通知地址和预支付端点等支付设置。</summary>
    /// <param name="AppId">微信应用标识。</param>
    /// <param name="MerchantId">支付商户标识。</param>
    /// <param name="PublicKeyId">预期的平台验签公钥标识。</param>
    /// <param name="ProviderPublicKeyPath">配置的本地密钥文件路径。</param>
    /// <param name="ApiV3Key">用于解密通知资源的 API v3 密钥。</param>
    /// <param name="MerchantCertificateSerial">商户证书序列号。</param>
    /// <param name="MerchantPrivateKeyPath">配置的本地密钥文件路径。</param>
    /// <param name="NotifyUri">与当前集成操作对应的已配置服务地址。</param>
    /// <param name="AllowLivePrepay">是否允许向已配置端点提交真实预支付请求。</param>
    /// <param name="Endpoint">与当前集成操作对应的已配置服务地址。</param>
    sealed record Settings(string AppId, string MerchantId, string PublicKeyId, string ProviderPublicKeyPath, string ApiV3Key,
        string? MerchantCertificateSerial, string? MerchantPrivateKeyPath, Uri? NotifyUri, bool AllowLivePrepay, Uri Endpoint);
    const string Path = "/webhooks/wechat-pay";
    const string PrepayPath = "/v3/pay/transactions/jsapi";
    const int MaxBody = 64 * 1024;

    /// <summary>检查有效支付配置能否被加载。</summary>
    /// <param name="cfg">当前应用配置，从对应模块配置节读取所需选项。</param>
    /// <returns>能加载有效支付配置时为 true。</returns>
    public static bool Configured(IConfiguration cfg) => Read(cfg) is not null;

    /// <summary>读取并校验支付所需的配置字段。</summary>
    /// <param name="cfg">当前应用配置，从对应模块配置节读取所需选项。</param>
    /// <returns>有效的支付配置；功能关闭或配置不完整时可为 null。</returns>
    static Settings? Read(IConfiguration cfg)
    {
        const string prefix = "WeChatPay:";
        if (!cfg.RequireValue<bool>(prefix + "Enabled")) return null;
        // 从当前支付配置节取得指定键的值。
        // key：支付配置节内的子键名。
        // 返回：该支付配置项的文本值。
        string Get(string key) => cfg[prefix + key] ?? "";
        var app = Get("AppId"); var merchant = Get("MerchantId"); var publicId = Get("PublicKeyId");
        var publicPath = Get("ProviderPublicKeyPath"); var apiKey = Get("ApiV3Key");
        if (!Regex.IsMatch(app, "^wx[A-Za-z0-9]{8,62}$") || !Regex.IsMatch(merchant, "^[0-9]{6,32}$") ||
           !Regex.IsMatch(publicId, "^PUB_KEY_ID_[A-Za-z0-9]{3,80}$") || string.IsNullOrWhiteSpace(publicPath) ||
           Encoding.UTF8.GetByteCount(apiKey) != 32) return null;
        var serial = Get("MerchantCertificateSerial"); var keyPath = Get("MerchantPrivateKeyPath");
        Uri.TryCreate(Get("NotifyUrl"), UriKind.Absolute, out var notify);
        bool live = cfg.RequireValue<bool>(prefix + "AllowLivePrepay") && Regex.IsMatch(serial, "^[0-9A-Fa-f]{16,64}$") &&
            !string.IsNullOrWhiteSpace(keyPath) && notify is not null && notify.Scheme == "https" &&
            notify.AbsolutePath == Path && notify.Query == "" && notify.Fragment == "" && notify.UserInfo == "";
        return new(app, merchant, publicId, publicPath, apiKey, serial, keyPath, notify, live, ProviderEndpoint.Https(cfg.Require(prefix + "ApiBase"), "api.mch.weixin.qq.com", requireRoot: true));
    }

    /// <summary>Internal only; disabled unless the operator explicitly opts in to the live WeChat Pay merchant endpoint.</summary>
    /// <summary>根据服务端订单构造并签名预支付请求，在同一截止时间内读取和验证响应，再生成客户端支付参数。</summary>
    /// <param name="order">可信订单号、分为单位的金额和付款人 OpenID。</param>
    /// <param name="cancel">由调用方传入的取消信号，在等待或读写期间传递给底层操作；省略时为 default。</param>
    /// <returns>包含已签名客户端支付参数的任务结果。</returns>
    public async Task<RequestPayment> CreatePrepayAsync(TrustedOrder order, CancellationToken cancel = default)
    {
        var s = Read(config);
        if (s is null || !s.AllowLivePrepay) throw new InvalidOperationException("Live WeChat Pay prepay is disabled.");
        if (!OrderId(order.OrderNumber) ||
           order.Description is not { Length: >= 1 and <= 127 } || order.Description.Any(char.IsControl) ||
           order.TotalFen is < 1 or > 100000000 || !Regex.IsMatch(order.PayerOpenId, "^[A-Za-z0-9_-]{8,128}$"))
            throw new ArgumentException("Invalid trusted payment intent.", nameof(order));
        var data = JsonSerializer.Serialize(new
        {
            appid = s.AppId,
            mchid = s.MerchantId,
            description = order.Description,
            out_trade_no = order.OrderNumber,
            notify_url = s.NotifyUri!.AbsoluteUri,
            amount = new { total = order.TotalFen, currency = "CNY" },
            payer = new { openid = order.PayerOpenId }
        });
        var hash = Digest(data);
        using (var c = db.Open()) using (var tx = c.BeginTransaction())
        {
            Lock(c, tx, "wechatpay:" + order.OrderNumber);
            var orm = Orm(c, tx);
            var existing = orm.Queryable<WeChatPaymentRecord>().Single(x => x.OrderId == order.OrderNumber);
            if (existing is not null)
            {
                if (existing.IntentHash != hash || existing.Status != "pending")
                    throw new InvalidOperationException("This order is immutable or already paid.");
                if (existing.PrepayId is string existingId)
                    return PaymentParams(s, existingId);
                // Earlier provider submission may have succeeded without returning a verifiable response.
                // Reconcile via WeChat Pay before anyone retries a potentially live request.
                throw new InvalidOperationException("Existing pending intent requires merchant reconciliation.");
            }
            orm.Insertable(new WeChatPaymentRecord
            {
                OrderId = order.OrderNumber,
                AppId = s.AppId,
                MerchantId = s.MerchantId,
                Total = order.TotalFen,
                Currency = "CNY",
                IntentHash = hash,
                Status = "pending",
                Created = Now()
            }).ExecuteCommand();
            tx.Commit();
        }
        string timestamp = Now().ToString(CultureInfo.InvariantCulture), nonce = Token()[..32];
        string signature = Sign(s, "POST\n" + PrepayPath + "\n" + timestamp + "\n" + nonce + "\n" + data + "\n");
        using var req = new HttpRequestMessage(HttpMethod.Post, new Uri(s.Endpoint, PrepayPath))
        { Content = new StringContent(data, Encoding.UTF8, "application/json") };
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        req.Headers.UserAgent.ParseAdd("ConsoleKit/1.0");
        req.Headers.TryAddWithoutValidation("Wechatpay-Serial", s.PublicKeyId);
        req.Headers.TryAddWithoutValidation("Authorization",
            $"WECHATPAY2-SHA256-RSA2048 mchid=\"{s.MerchantId}\",nonce_str=\"{nonce}\",timestamp=\"{timestamp}\",serial_no=\"{s.MerchantCertificateSerial}\",signature=\"{signature}\"");
        using var http = clients.CreateClient("integrations-wechat-pay");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        deadline.CancelAfter(http.Timeout);
        // 收到响应头时请求仍未完成，读取正文也要沿用同一个截止时间。
        using var response = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException("WeChat Pay did not accept the intent; reconcile before retrying.");
        using var stream = await response.Content.ReadAsStreamAsync(deadline.Token);
        var raw = await ReadBoundedAsync(stream, MaxBody, deadline.Token);
        if (raw is null || !Verify(s, raw, name => response.Headers.TryGetValues(name, out var values) ? One(values) : null))
            throw new InvalidOperationException("WeChat Pay response could not be authenticated.");
        using var json = JsonDocument.Parse(raw);
        var prepay = Get(json.RootElement, "prepay_id");
        if (!Regex.IsMatch(prepay, "^[A-Za-z0-9_-]{8,128}$")) throw new InvalidOperationException("WeChat Pay returned no usable prepayment reference.");
        using (var c = db.Open()) using (var tx = c.BeginTransaction())
        {
            Lock(c, tx, "wechatpay:" + order.OrderNumber);
            if (Orm(c, tx).Updateable<WeChatPaymentRecord>().SetColumns(x => new WeChatPaymentRecord { PrepayId = prepay })
                .Where(x => x.OrderId == order.OrderNumber && x.Status == "pending").ExecuteCommand() != 1)
                throw new InvalidOperationException("The payment state changed while the prepayment was being created.");
            tx.Commit();
        }
        return PaymentParams(s, prepay);
    }

    /// <summary>验证微信回调签名、解密通知并核对订单身份，以幂等方式记录支付结果。</summary>
    /// <param name="h">承载本次请求、响应和已认证主体的 HTTP 上下文。</param>
    /// <returns>通知处理结果；验签失败返回 401，报文过大返回 413，支付身份冲突返回 409。</returns>
    public async Task<IResult> ReceiveAsync(HttpContext h)
    {
        var s = Read(config);
        if (s is null) return Results.NotFound();
        try
        {
            if (h.Request.ContentLength > MaxBody) return Results.StatusCode(413);
            byte[]? raw = await ReadBoundedAsync(h.Request.Body, MaxBody, h.RequestAborted);
            if (raw is null) return Results.StatusCode(413);
            if (!Verify(s, raw, name => One(h.Request.Headers[name]))) return Results.Unauthorized();
            using var envelope = JsonDocument.Parse(raw);
            var root = envelope.RootElement; string eventId = Get(root, "id");
            if (!Identifier(eventId) || Get(root, "event_type") != "TRANSACTION.SUCCESS" || !root.TryGetProperty("resource", out var resource) ||
               Get(resource, "algorithm") != "AEAD_AES_256_GCM" || Get(resource, "original_type") != "transaction")
                return Results.BadRequest(new { error = "Unsupported event" });
            var nonce = Encoding.UTF8.GetBytes(Get(resource, "nonce"));
            var ciphertext = Convert.FromBase64String(Get(resource, "ciphertext"));
            var aad = Encoding.UTF8.GetBytes(Get(resource, "associated_data"));
            if (nonce.Length != 12 || ciphertext.Length <= 16) return Results.BadRequest(new { error = "Invalid encrypted resource" });
            var clear = new byte[ciphertext.Length - 16];
            using (var aes = new AesGcm(Encoding.UTF8.GetBytes(s.ApiV3Key), 16))
                aes.Decrypt(nonce, ciphertext.AsSpan(0, clear.Length), ciphertext.AsSpan(clear.Length), clear, aad);
            try
            {
                using var document = JsonDocument.Parse(clear);
                var details = document.RootElement;
                var order = Get(details, "out_trade_no"); var provider = Get(details, "transaction_id");
                if (!OrderId(order) || !Identifier(provider) || Get(details, "appid") != s.AppId || Get(details, "mchid") != s.MerchantId ||
                   Get(details, "trade_state") != "SUCCESS" || !details.TryGetProperty("amount", out var amount) ||
                   !amount.TryGetProperty("total", out var totalElement) || !totalElement.TryGetInt64(out var total) || Get(amount, "currency") != "CNY")
                    return Results.BadRequest(new { error = "Invalid payment data" });
                using var c = db.Open(); using var tx = c.BeginTransaction();
                Lock(c, tx, "wechatpay-event:" + eventId);
                Lock(c, tx, "wechatpay:" + order);
                var orm = Orm(c, tx);
                var known = orm.Queryable<WeChatPaymentRecord>().Single(x => x.OrderId == order);
                if (known is null || known.AppId != s.AppId || known.MerchantId != s.MerchantId || known.Total != total || known.Currency != "CNY")
                    return Results.UnprocessableEntity(new { error = "No matching trusted order" });
                var previous = orm.Queryable<WeChatCallbackRecord>().Single(x => x.EventId == eventId);
                if (previous is not null)
                    return previous.OrderId == order && previous.ProviderId == provider ?
                        Results.NoContent() : Results.Conflict(new { error = "Notification identity mismatch" });
                var observed = Now();
                orm.Insertable(new WeChatCallbackRecord { EventId = eventId, OrderId = order, ProviderId = provider, Received = observed }).ExecuteCommand();
                if (known.Status == "paid")
                {
                    if (known.ProviderId != provider) return Results.Conflict(new { error = "Payment identity mismatch" });
                }
                else if (orm.Updateable<WeChatPaymentRecord>()
                    .SetColumns(x => new WeChatPaymentRecord { Status = "paid", ProviderId = provider, Confirmed = observed })
                    .Where(x => x.OrderId == order && x.Status == "pending").ExecuteCommand() != 1)
                    return Results.Conflict(new { error = "Payment state mismatch" });
                tx.Commit();
                return Results.NoContent();
            }
            finally { CryptographicOperations.ZeroMemory(clear); }
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException or CryptographicException or ArgumentException)
        {
            return Results.BadRequest(new { error = "Invalid signed notification" });
        }
        catch (System.Data.Common.DbException ex) when (IsUniqueConflict(ex))
        {
            return Results.Conflict(new { error = "Payment identity mismatch" });
        }
    }

    /// <summary>根据预支付标识构造时间戳、随机串和客户端签名。</summary>
    /// <param name="s">用于本次处理的配置或被校验的文本。</param>
    /// <param name="prepay">微信返回的预支付会话标识。</param>
    /// <returns>客户端发起支付所需的签名、随机串、时间戳及预支付标识。</returns>
    static RequestPayment PaymentParams(Settings s, string prepay)
    {
        string timestamp = Now().ToString(CultureInfo.InvariantCulture), nonce = Token()[..32], package = "prepay_id=" + prepay;
        return new(timestamp, nonce, package, "RSA", Sign(s, s.AppId + "\n" + timestamp + "\n" + nonce + "\n" + package + "\n"));
    }
    /// <summary>使用商户私钥对 UTF-8 文本作 RSA-SHA256 签名。</summary>
    /// <param name="s">用于本次处理的配置或被校验的文本。</param>
    /// <param name="text">要处理的原始文本。</param>
    /// <returns>Base64 编码的签名。</returns>
    /// <exception cref="CryptographicException">商户私钥无法用于要求的 RSA 签名。</exception>
    static string Sign(Settings s, string text)
    {
        using var rsa = RSA.Create();
        rsa.ImportFromPem(File.ReadAllText(s.MerchantPrivateKeyPath!));
        if (rsa.KeySize < 2048) throw new CryptographicException("Merchant key must be RSA 2048 or stronger.");
        return Convert.ToBase64String(rsa.SignData(Encoding.UTF8.GetBytes(text), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
    }
    /// <summary>根据微信平台公钥和响应头校验原始响应字节的签名，拒绝不匹配或无效输入。</summary>
    /// <param name="s">用于本次处理的配置或被校验的文本。</param>
    /// <param name="raw">计算签名时使用的原始响应或通知内容。</param>
    /// <param name="header">按名称获取签名响应头的委托。</param>
    /// <returns>消息签名通过当前微信平台公钥校验且签名头有效时为 true。</returns>
    static bool Verify(Settings s, byte[] raw, Func<string, string?> header)
    {
        var timestamp = header("Wechatpay-Timestamp"); var nonce = header("Wechatpay-Nonce"); var signature = header("Wechatpay-Signature");
        if (timestamp is not { Length: 10 } || !long.TryParse(timestamp, NumberStyles.None, CultureInfo.InvariantCulture, out var when)
            || when < Now() - 300 || when > Now() + 300 || nonce is not { Length: >= 1 and <= 128 } || !Regex.IsMatch(nonce, "^[A-Za-z0-9_-]+$")
            || signature is not { Length: >= 250 and <= 1024 } || header("Wechatpay-Serial") != s.PublicKeyId)
            return false;
        try
        {
            using var rsa = RSA.Create();
            rsa.ImportFromPem(File.ReadAllText(s.ProviderPublicKeyPath));
            if (rsa.KeySize < 2048) return false;
            var prefix = Encoding.UTF8.GetBytes(timestamp + "\n" + nonce + "\n");
            var message = new byte[prefix.Length + raw.Length + 1];
            prefix.CopyTo(message, 0); raw.CopyTo(message, prefix.Length); message[^1] = (byte)'\n';
            return rsa.VerifyData(message, Convert.FromBase64String(signature), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        }
        catch (Exception e) when (e is CryptographicException or FormatException or IOException or UnauthorizedAccessException or ArgumentException) { return false; }
    }
    /// <summary>从流中读取受大小上限约束的内容。</summary>
    /// <param name="source">本次读取或传输使用的流。</param>
    /// <param name="max">允许缓冲的最大字节数。</param>
    /// <param name="cancel">由调用方传入的取消信号，在等待或读写期间传递给底层操作。</param>
    /// <returns>完整字节数组；超出上限时为 null。</returns>
    static async Task<byte[]?> ReadBoundedAsync(Stream source, int max, CancellationToken cancel)
    {
        using var content = new MemoryStream(); var buffer = new byte[8192];
        for (int count; (count = await source.ReadAsync(buffer.AsMemory(), cancel)) > 0;)
        {
            if (content.Length + count > max) return null;
            content.Write(buffer, 0, count);
        }
        return content.ToArray();
    }
    /// <summary>从头字段中提取单一值，避免将重复头拼接为有效凭据。</summary>
    /// <param name="values">按输入顺序传入的值。</param>
    /// <returns>唯一的字段值；缺失或出现多次时为 null。</returns>
    static string? One(IEnumerable<string?> values) { using var it = values.GetEnumerator(); if (!it.MoveNext()) return null; var v = it.Current; return it.MoveNext() ? null : v; }
    /// <summary>校验支付标识符的字符与长度。</summary>
    /// <param name="s">用于本次处理的配置或被校验的文本。</param>
    /// <returns>长度为 1 至 128 且仅含 ASCII 字母、数字、连字符或下划线时为 true。</returns>
    static bool Identifier(string s) => Regex.IsMatch(s, "^[A-Za-z0-9_-]{1,128}$");
    /// <summary>校验微信商户订单号的格式。</summary>
    /// <param name="s">待校验的商户订单号。</param>
    /// <returns>长度为 6 至 32 且符合商户订单号字符规则时为 true。</returns>
    static bool OrderId(string s) => Regex.IsMatch(s, "^[A-Za-z0-9_-]{6,32}$");
    /// <summary>从支付 JSON 对象读取命名的字符串属性。</summary>
    /// <param name="j">要读取属性的 JSON 对象。</param>
    /// <param name="name">供存储或展示的名称。</param>
    /// <returns>命名字段的字符串值；对象、字段或字段类型不匹配时为空字符串。</returns>
    static string Get(JsonElement j, string name) => j.ValueKind == JsonValueKind.Object && j.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";
}
