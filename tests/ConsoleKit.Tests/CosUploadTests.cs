using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using ConsoleKit.Files;
using COSXML;
using COSXML.Auth;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace ConsoleKit.IntegrationTests;

// 通过本地 HTTP 端点接收真实 COS SDK 上传，逐个比对并发文件的长度和摘要。
public sealed class CosUploadTests
{
    /// <summary>让三个并发上传各自发送达到单文件上限的 16 MiB 载荷，按对象键核对接收长度及 SHA-256。</summary>
    /// <returns>在三份内容均已独立接收并通过比对后完成的任务。</returns>
    /// <remarks>通过回环代理接入真实 COS SDK。接收端按路由键记录结果，测试对三个操作共用 20 秒截止时间。</remarks>
    [Fact]
    public async Task ConcurrentUploadsPreserveAllBytesAtFileLimit()
    {
        var received = new ConcurrentDictionary<string, (long Length, string Digest)>();
        var builder = WebApplication.CreateBuilder();
        builder.Configuration.Sources.Clear();
        builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, 0));
        await using var app = builder.Build();
        // PUT 的剩余路径即对象键；读完整个请求正文后按键保存长度与摘要，再返回 SDK 识别成功响应所需的请求 ID 和 ETag。
        app.MapPut("/{**key}", async (HttpContext context, string key) =>
        {
            var bytes = await SHA256.HashDataAsync(context.Request.Body);
            received[key] = (context.Request.ContentLength!.Value, Convert.ToHexString(bytes));
            context.Response.Headers["x-cos-request-id"] = context.TraceIdentifier;
            context.Response.Headers.ETag = "\"fixture\"";
        });
        await app.StartAsync();
        var endpoint = new Uri(app.Urls.Single());
        var config = new CosXmlConfig.Builder().SetRegion("ap-beijing").SetHost("storage.example.invalid")
            .SetProxyHost(endpoint.Host).SetProxyPort(endpoint.Port).IsHttps(false).Build();
        var client = new CosXmlServer(config, new DefaultQCloudCredentialProvider("fixture-id", "fixture-key", 600));
        var storage = new TencentStorage(client, "fixture-1250000000", Path.GetTempPath());
        byte[] payload = new byte[16 * 1024 * 1024];
        new Random(17).NextBytes(payload);
        // 接收端独立计算摘要，同时比对长度以发现内容损坏或截断。
        var expected = Convert.ToHexString(SHA256.HashData(payload));
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        await Task.WhenAll(Enumerable.Range(1, 3).Select(async i =>
        {
            var asset = new FileAsset("test", i.ToString(), "cos", "example.bin", payload.Length, 1, "owner", "uploading");
            using var source = new MemoryStream(payload, writable: false);
            await storage.Save(asset, source, deadline.Token);
            Assert.Equal(((long)payload.Length, expected), received[asset.ObjectKey]);
        }));
        Assert.Equal(3, received.Count);
    }
}
