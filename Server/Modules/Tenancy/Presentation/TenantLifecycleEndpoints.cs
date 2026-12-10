using System.Data.Common;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using ConsoleKit.Operations;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Tenancy;

// 将租户生命周期管理请求分派给开户和生命周期服务。
static partial class TenantLifecycle
{
    /// <summary>注册平台租户生命周期管理及公开开户认领端点。</summary>
    /// <param name="app">接收端点或中间件配置的应用实例。</param>
    /// <param name="store">提供数据库连接和应用存储配置的服务。</param>
    public static void Map(WebApplication app, Store store)
    {
        var platform = app.MapGroup("/api/platform/tenants").RequireAuthorization();
        // 通过平台权限检查后创建待认领的租户。
        platform.MapPost("/onboarding", (HttpContext h, OnboardInput input, SnowflakeId ids) => Begin(h, store, input, ids))
            .WithMetadata(TenancySpecs.OnboardTenant);
        // 查询指定租户的生命周期和配额状态。
        platform.MapGet("/{tenant}/lifecycle", (HttpContext h, string tenant) => Read(h, store, tenant))
            .WithMetadata(TenancySpecs.GetTenantLifecycle);
        // 核验平台权限后调整租户套餐及容量限制。
        platform.MapPut("/{tenant}/plan", (HttpContext h, string tenant, PlanInput input, SnowflakeId ids) => SetPlan(h, store, tenant, input, ids))
            .WithMetadata(TenancySpecs.SetTenantPlan);
        // 重发尚可操作的开户邀请，使新链接接管后续认领。
        platform.MapPost("/{tenant}/onboarding/reissue", (HttpContext h, string tenant) => Reissue(h, store, tenant))
            .WithMetadata(TenancySpecs.ReissueOnboarding);
        // 校验租户标识确认值后归档租户。
        platform.MapPost("/{tenant}/archive", (HttpContext h, string tenant, ConfirmationInput input, SnowflakeId ids) => Archive(h, store, tenant, input, ids))
            .WithMetadata(TenancySpecs.ArchiveTenant);
        // 通过平台授权和显式确认恢复已归档的租户。
        platform.MapPost("/{tenant}/restore", (HttpContext h, string tenant, ConfirmationInput input) => Restore(h, store, tenant, input))
            .WithMetadata(TenancySpecs.RestoreTenant);
        // 导出指定租户的受控管理数据。
        platform.MapGet("/{tenant}/export", (HttpContext h, string tenant) => Export(h, store, tenant))
            .WithMetadata(TenancySpecs.ExportTenant);
        // 使用开户令牌和账号凭据认领租户所有者身份。
        app.MapPost("/api/tenant-onboarding/claim", (HttpContext h, ClaimInput input) => Claim(h, store, input))
            .WithMetadata(TenancySpecs.ClaimOnboarding).RequireRateLimiting("credentials");
        // 核对当前账号及开户令牌，完成已认领租户的入驻。
        app.MapPost("/api/tenant-onboarding/complete", (HttpContext h, CompleteInput input) => Complete(h, store, input))
            .WithMetadata(TenancySpecs.CompleteOnboarding).RequireAuthorization();
    }
}
