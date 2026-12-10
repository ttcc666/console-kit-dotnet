using IGeekFan.AspNetCore.Knife4jUI;
using Microsoft.Extensions.Http;
using Swashbuckle.AspNetCore.SwaggerUI;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Integrations;

// 注册集成功能的 HTTP 入口，使工作区能够查询和使用已配置的服务。
static class IntegrationEndpoints
{
    /// <summary>注册外部服务集成入口，并根据宿主环境配置开发诊断端点。</summary>
    /// <param name="app">承载服务及 HTTP 路由注册的应用实例。</param>
    /// <param name="db">提供应用数据库连接、事务相关配置和持久化服务。</param>
    public static void Map(WebApplication app, Store db)
    {
        // Historical Knife4j browser bundle and API diagnostics remain development tools,
        // never mounted on a public production deployment.
        if (app.Environment.IsDevelopment() && app.Configuration.RequireValue<bool>("Docs:Enabled"))
        {
            app.MapOpenApi("/openapi/{documentName}.json");
            app.UseSwaggerUI(options =>
            {
                options.RoutePrefix = "swagger";
                options.SwaggerEndpoint("/openapi/v1.json", "Console Kit API v1");
                options.DocumentTitle = "Console Kit Swagger";
            });
            app.UseKnife4UI(options =>
            {
                options.RoutePrefix = "knife4j";
                options.SwaggerEndpoint("/openapi/v1.json", "Console Kit API v1");
            });
        }
        // GET /api/integrations/status：返回已配置集成的公开可用状态。
        app.MapGet("/api/integrations/status", () => Results.Ok(new
        {
            mail = NotificationIntegrations.MailReady(app.Configuration),
            sms = NotificationIntegrations.SmsReady(app.Configuration),
            wechatMini = WeChatIdentity.Read(app.Configuration, "Mini") is not null,
            wechatOAuth = WeChatIdentity.Read(app.Configuration, "OAuth") is not null,
            wechatPay = WeChatPayAdapter.Configured(app.Configuration),
            docs = app.Environment.IsDevelopment() && app.Configuration.RequireValue<bool>("Docs:Enabled")
        }))
            .WithMetadata(IntegrationsSpecs.GetIntegrationFlags, new ConsoleKit.Tenancy.PermissionResourceMetadata("identity", "cookie", "@account")).RequireAuthorization().WithSummary("Read enabled integration flags without disclosing configuration.");
        NotificationIntegrations.Map(app, db);
        WeChatIdentity.Map(app, db);
        // POST /webhooks/wechat-pay：接收微信支付回调并核对支付身份。
        // 处理器输入：h — 承载本次请求、响应和已认证主体的 HTTP 上下文；adapter — 处理微信支付协议及验证的适配器。
        app.MapPost("/webhooks/wechat-pay", async (HttpContext h, WeChatPayAdapter adapter) => await adapter.ReceiveAsync(h))
            .WithMetadata(IntegrationsSpecs.ReceiveWeChatPay, new ConsoleKit.Tenancy.PermissionResourceMetadata("wechat-pay", "provider-signed", "@provider-signature"))
            .WithTags("Integrations").WithSummary("Receive a signed WeChat Pay payment notification.");
    }
}
