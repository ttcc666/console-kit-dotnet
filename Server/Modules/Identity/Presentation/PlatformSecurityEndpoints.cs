using System.Buffers.Binary;
using System.Data.Common;
using System.Net.Mail;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using SqlSugar;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Identity;

// 将平台 MFA 操作映射到身份安全服务。
static partial class PlatformSecurity
{
    /// <summary>注册平台安全状态、MFA 绑定、验证及恢复码轮换端点。</summary>
    /// <param name="app">接收端点或中间件配置的应用实例。</param>
    /// <param name="db">提供数据库连接和应用存储配置的服务。</param>
    public static void MapIdentity(WebApplication app, Store db)
    {
        var security = app.MapGroup("/api/security").RequireAuthorization();
        // 返回当前账号的 MFA 要求、绑定状态、验证时间状态及平台身份。
        security.MapGet("/status", (HttpContext h) =>
        {
            using var c = db.Open();
            string uid = UserId(h);
            bool mfaEnabled = IsMfaRequired(c, null);
            bool enrolled = Enrolled(c, null, uid), platformAdmin = PlatformAdmin(c, null, uid);
            return Results.Ok(new
            {
                mfaEnabled,
                required = mfaEnabled && (enrolled || platformAdmin || RequiredOwner(c, null, uid)),
                enrolled,
                verified = enrolled && Verified(h),
                recent = enrolled && Fresh(h),
                platformAdmin
            });
        })
            .WithMetadata(IdentitySpecs.GetMfaStatus, new ConsoleKit.Tenancy.PermissionResourceMetadata("identity", "cookie", "@account"));
        // 校验密码后开始绑定流程并返回待确认的因子。
        security.MapPost("/enroll/start", (HttpContext h, SetupInput input, IDataProtectionProvider protector) =>
            StartEnrollment(h, db, input, protector))
            .WithMetadata(IdentitySpecs.StartMfaEnrollment, new ConsoleKit.Tenancy.PermissionResourceMetadata("identity", "cookie", "@account")).RequireRateLimiting("credentials");
        // 校验首次验证码后确认绑定并交付恢复码。
        security.MapPost("/enroll/confirm", async (HttpContext h, MfaCodeInput input, IDataProtectionProvider protector) =>
            await ConfirmEnrollment(h, db, input, protector))
            .WithMetadata(IdentitySpecs.ConfirmMfaEnrollment, new ConsoleKit.Tenancy.PermissionResourceMetadata("identity", "cookie", "@account")).RequireRateLimiting("credentials");
        // 使用提交的验证码完成本次会话 MFA 验证。
        security.MapPost("/verify", async (HttpContext h, MfaCodeInput input, IDataProtectionProvider protector) =>
            await Verify(h, db, input, protector, false))
            .WithMetadata(IdentitySpecs.VerifyMfa, new ConsoleKit.Tenancy.PermissionResourceMetadata("identity", "cookie", "@account")).RequireRateLimiting("credentials");
        // 验证身份后替换恢复码，之前的恢复码随之失效。
        security.MapPost("/recovery/rotate", async (HttpContext h, MfaCodeInput input, IDataProtectionProvider protector) =>
            await Verify(h, db, input, protector, true))
            .WithMetadata(IdentitySpecs.RotateRecoveryCodes, new ConsoleKit.Tenancy.PermissionResourceMetadata("identity", "cookie", "@account")).RequireRateLimiting("credentials");

        var platformSecurity = app.MapGroup("/api/platform/security").RequireAuthorization();
        // 读取当前平台级 MFA 安全策略开关。
        platformSecurity.MapGet("", (HttpContext h) =>
            EndpointTransactions.WithPlatform(h, (c, tx, _) =>
                TypedResults.Ok(new IdentitySpecs.PlatformSecuritySettings(IsMfaRequired(c, tx))), db))
            .WithMetadata(IdentitySpecs.GetPlatformSecuritySettings, new ConsoleKit.Tenancy.PermissionResourceMetadata("platform", "platform-admin", "@platform-admin"));
        // 切换平台级 MFA 安全策略开关。
        platformSecurity.MapPut("", (HttpContext h, IdentitySpecs.PlatformSecuritySettings input) =>
            EndpointTransactions.WithPlatformWrite(h, (c, tx, uid) =>
            {
                SetMfaRequired(c, tx, uid, input.MfaRequired);
                return TypedResults.Ok(new IdentitySpecs.PlatformSecuritySettings(input.MfaRequired));
            }, db, lockKey: "platform:security"))
            .WithMetadata(IdentitySpecs.UpdatePlatformSecuritySettings, new ConsoleKit.Tenancy.PermissionResourceMetadata("platform", "platform-admin", "@platform-admin"));
    }
}
