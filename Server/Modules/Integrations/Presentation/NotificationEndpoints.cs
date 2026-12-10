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

// 接收外部通知请求并交给对应集成处理。
static partial class NotificationIntegrations
{
    /// <summary>注册租户邮件或短信渠道的外部通知提交端点。</summary>
    /// <param name="app">承载服务及 HTTP 路由注册的应用实例。</param>
    /// <param name="db">提供应用数据库连接、事务相关配置和持久化服务。</param>
    public static void Map(WebApplication app, Store db)
    {
        app.MapPost("/api/t/{tenant}/integrations/notify/{channel}",
            // POST /api/t/{tenant}/integrations/notify/{channel}：向租户允许的渠道提交外部通知。
            // 处理器输入：h — 承载本次请求、响应和已认证主体的 HTTP 上下文；tenant — 操作所属租户的标识，也是读取和写入时的数据隔离键；channel — 投递或模板使用的渠道标识；input — 本次操作需要解析的原始字段；clients — 创建配置好的外部服务 HTTP 客户端的工厂。
            async (HttpContext h, string tenant, string channel, Delivery input, IHttpClientFactory clients) =>
                await SendAsync(h, app.Configuration, db, clients, tenant, channel, input))
            .WithMetadata(IntegrationsSpecs.SendProviderNotification, new ConsoleKit.Tenancy.PermissionResourceMetadata("delivery", "tenant-owner", "@tenant-owner", "@mfa-recent"))
            .RequireAuthorization().RequireRateLimiting("credentials")
            .WithTags("Integrations").WithSummary("Submit a single notification to an explicitly allowlisted recipient.");
        // GET /api/t/{tenant}/integrations/notify/{channel}/{id:guid}：按操作者及请求键查询通知状态。
        // 处理器输入：h — 承载本次请求、响应和已认证主体的 HTTP 上下文；tenant — 操作所属租户的标识，也是读取和写入时的数据隔离键；channel — 投递或模板使用的渠道标识；id — 要操作的记录在当前资源范围内的标识。
        app.MapGet("/api/t/{tenant}/integrations/notify/{channel}/{id:guid}", (HttpContext h, string tenant, string channel, Guid id) =>
        {
            using var c = db.Open(); var uid = Uid(h);
            var member = Gate(c, null, tenant, uid);
            if (member is null) return Results.NotFound();
            if (!member.Owner) return Results.StatusCode(403);
            var key = id.ToString("N");
            var row = NotificationRepository.ByActor(c, tenant, channel, key, uid);
            return row is null ? Results.NotFound() : Results.Ok(new { status = row.Status });
        })
            .WithMetadata(IntegrationsSpecs.GetProviderNotification, new ConsoleKit.Tenancy.PermissionResourceMetadata("delivery", "tenant-owner", "@tenant-owner")).RequireAuthorization().WithTags("Integrations").WithSummary("Check whether a notification submission was accepted.");
    }
}
