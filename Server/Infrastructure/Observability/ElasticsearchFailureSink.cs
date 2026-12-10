using System.Text.RegularExpressions;
using System.Threading.Channels;
using Elasticsearch.Net;
using Nest;
using Serilog.Core;
using Serilog.Events;

namespace ConsoleKit.Infrastructure.Observability;

// 以有界队列把失败日志交给后台发送，索引写入不会阻塞原请求等待容量。
/// <summary>组合 Elasticsearch 配置、环境信息和宿主服务，并建立有界发送队列。</summary>
/// <param name="cfg">已加载的应用配置。</param>
/// <param name="environment">宿主环境，用于确定日志目标和运行设置。</param>
/// <param name="services">宿主服务提供者。</param>
internal sealed class ElasticsearchFailureSink(IConfiguration cfg, IHostEnvironment environment, IServiceProvider services)
    : BackgroundService, ILogEventSink
{
    readonly Channel<DiagnosticDocument> pending = Channel.CreateBounded<DiagnosticDocument>(
        new BoundedChannelOptions(256) { SingleReader = true, SingleWriter = false, FullMode = BoundedChannelFullMode.Wait });
    readonly bool enabled = cfg.RequireValue<bool>("Logging:Elasticsearch:Enabled");
    long lost;

    /// <summary>对允许转发的事件进行脱敏并尝试入队；队列满或缺少事件标识时累计丢弃数。</summary>
    /// <param name="logEvent">Serilog 提供的原始结构化事件。</param>
    public void Emit(LogEvent logEvent)
    {
        if (!enabled || !SafeDiagnosticFormatter.Forwardable(logEvent)) return;
        var doc = SafeDiagnosticFormatter.Envelope(logEvent);
        if (doc.Id is null || !pending.Writer.TryWrite(doc)) Interlocked.Increment(ref lost);
    }

    /// <summary>后台消费队列并投递脱敏文档，遵守宿主取消令牌。</summary>
    /// <param name="stop">通知异步操作取消的令牌。</param>
    /// <returns>表示后台发送任务运行生命周期的任务。</returns>
    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        if (!enabled) return;
        var config = cfg.GetSection("Logging:Elasticsearch");
        var endpoint = config["Endpoint"];
        var index = config.Require("Index");
        var keyId = config["ApiKeyId"];
        var key = config["ApiKey"];
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) || !string.IsNullOrEmpty(uri.UserInfo)
            || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment)
            || (uri.Scheme != "https" && !(uri.Scheme == "http" && uri.IsLoopback
                && environment.IsDevelopment() && config.RequireValue<bool>("AllowHttpLoopback")))
            || !Regex.IsMatch(index, @"\A[a-z0-9][a-z0-9._-]{0,127}\z")
            || string.IsNullOrWhiteSpace(keyId) != string.IsNullOrWhiteSpace(key))
        {
            Report("observability.elastic_invalid_configuration", 1);
            return;
        }
        var options = new ConnectionSettings(uri).DefaultIndex(index)
            .RequestTimeout(TimeSpan.FromSeconds(Math.Clamp(config.RequireValue<int>("TimeoutSeconds"), 1, 30))).MaximumRetries(0);
        if (!string.IsNullOrWhiteSpace(keyId) && !string.IsNullOrWhiteSpace(key))
            options.ApiKeyAuthentication(new ApiKeyAuthenticationCredentials(keyId, key));
        var client = new ElasticClient(options);
        long nextReport = 0;
        try
        {
            await foreach (var doc in pending.Reader.ReadAllAsync(stop))
            {
                bool indexed;
                try
                {
                    var result = await client.IndexAsync(doc, r => r.Index(index).Id(doc.Id!), stop);
                    indexed = result.IsValid;
                }
                catch (Exception) when (!stop.IsCancellationRequested) { indexed = false; }
                if (!indexed && DateTimeOffset.UtcNow.ToUnixTimeSeconds() >= nextReport)
                {
                    nextReport = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 60;
                    Report("observability.elastic_unavailable", 1);
                }
                long discarded = Interlocked.Exchange(ref lost, 0);
                if (discarded > 0) Report("observability.elastic_queue_full", discarded);
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
    }

    // Resolve this only in the worker, not while constructing the Serilog provider.
    // The event is diagnostic-only and has no forwarding marker.
    /// <summary>记录索引转发失败或丢弃事件的汇总信息。</summary>
    /// <param name="code">稳定的业务代码或待校验的验证码。</param>
    /// <param name="count">本次统计或报告的数量。</param>
    void Report(string code, long count)
        => services.GetRequiredService<ILogger<ElasticsearchFailureSink>>()
            .LogWarning("Elasticsearch sink status {EventCode} {Count}", code, count);
}
