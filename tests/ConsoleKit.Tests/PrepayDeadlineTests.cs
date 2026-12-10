using System.Net;
using System.Security.Cryptography;
using ConsoleKit.Infrastructure.Persistence;
using ConsoleKit.Integrations;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace ConsoleKit.IntegrationTests;

// 模拟响应头已到达但正文停滞，验证预支付操作的截止时间仍然有效。
public sealed class PrepayDeadlineTests
{
    /// <summary>模拟微信预支付已返回响应头但正文迟迟未到，验证客户端截止时间会中断读取。</summary>
    /// <returns>确认已开始读取、调用方令牌仍有效且本地订单仍为 pending 后完成的任务。</returns>
    /// <remarks>夹具创建临时 RSA 密钥和 SQLite 订单表，用内存响应模拟远端。结束时清理连接池和临时目录。</remarks>
    [Fact]
    public async Task PrepayDeadlineCancelsStalledBodyAfterHeaders()
    {
        var root = Directory.CreateTempSubdirectory("ck-prepay-").FullName;
        try
        {
            var keyPath = Path.Combine(root, "test-key.pem");
            using var key = RSA.Create(2048);
            File.WriteAllText(keyPath, key.ExportPkcs8PrivateKeyPem());
            var cfg = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Console:Db"] = "fixture.sqlite",
                ["Console:SqliteTimeoutSeconds"] = "5",
                ["WeChatPay:Enabled"] = "true",
                ["WeChatPay:AllowLivePrepay"] = "true",
                ["WeChatPay:ApiBase"] = "https://api.mch.weixin.qq.com/",
                ["WeChatPay:AppId"] = "wx12345678",
                ["WeChatPay:MerchantId"] = "1900000000",
                ["WeChatPay:PublicKeyId"] = "PUB_KEY_ID_TEST",
                ["WeChatPay:ProviderPublicKeyPath"] = keyPath,
                ["WeChatPay:ApiV3Key"] = new string('x', 32),
                ["WeChatPay:MerchantCertificateSerial"] = new string('A', 16),
                ["WeChatPay:MerchantPrivateKeyPath"] = keyPath,
                ["WeChatPay:NotifyUrl"] = "https://example.test/webhooks/wechat-pay"
            }).Build();
            var store = new Store(cfg, root);
            using var orm = store.CreateOrmClient();
            orm.CodeFirst.InitTables<WeChatPaymentRecord>();
            using var handler = new DelayedBodyHandler();
            var adapter = new WeChatPayAdapter(store, handler, cfg);
            using var caller = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                adapter.CreatePrepayAsync(new("test-order", "fixture", 10, "fixture-user"), caller.Token));
            Assert.True(handler.Body.ReadStarted);
            Assert.False(caller.IsCancellationRequested);
            Assert.Equal("pending", orm.Queryable<WeChatPaymentRecord>().Single().Status);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            Directory.Delete(root, true);
        }
    }

    private sealed class DelayedBodyHandler : HttpMessageHandler, IHttpClientFactory
    {
        public StalledBody Body { get; } = new();
        /// <summary>为预支付调用创建使用当前测试处理器的短超时客户端。</summary>
        /// <param name="name">调用方请求的客户端名；本夹具对所有名称使用同一处理器。</param>
        /// <returns>超时为 350 毫秒的客户端；释放客户端时仍保留夹具拥有的处理器。</returns>
        public HttpClient CreateClient(string name) => new(this, disposeHandler: false) { Timeout = TimeSpan.FromMilliseconds(350) };
        /// <summary>立即返回带流式正文的成功响应，将模拟延迟集中在随后的正文读取阶段。</summary>
        /// <param name="request">适配器提交的预支付请求。夹具只模拟响应时序，无需读取请求内容。</param>
        /// <param name="cancel">本次发送的取消令牌。响应头直接生成，挂起和取消发生在读取正文时。</param>
        /// <returns>已完成的任务，包含状态码 200 和包装 <see cref="Body"/> 的响应内容。</returns>
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(Body) });
    }

    private sealed class StalledBody : MemoryStream
    {
        public bool ReadStarted { get; private set; }
        /// <summary>记录已进入正文读取，然后等待取消，以模拟收到响应头后停滞的数据流。</summary>
        /// <param name="buffer">调用方提供的接收缓冲区；挂起期间不会写入任何字节。</param>
        /// <param name="cancellationToken">请求的正文读取令牌；可取消的令牌用于结束无限等待。</param>
        /// <returns>指示读取状态的任务；提供的令牌被取消时以取消状态结束，使用不可取消令牌时保持挂起。</returns>
        /// <exception cref="OperationCanceledException">读取期间令牌已取消。</exception>
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            ReadStarted = true;
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return 0;
        }
    }
}
