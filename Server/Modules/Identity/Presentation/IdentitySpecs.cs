using ConsoleKit.Tenancy;
using static ConsoleKit.Infrastructure.Foundation.ApiSpec;

namespace ConsoleKit.Identity;

internal static class IdentitySpecs
{
    /// <summary>描述当前账号及所属租户。</summary>
    internal sealed record CurrentUser(string? Email, SessionTenant[] Tenants, string? ImpersonatedBy = null);

    /// <summary>描述平台 MFA 状态。</summary>
    internal sealed record MfaStatus(bool MfaEnabled, bool Required, bool Enrolled, bool Verified, bool Recent, bool PlatformAdmin);

    /// <summary>描述平台级安全策略开关。</summary>
    internal sealed record PlatformSecuritySettings(bool MfaRequired);

    /// <summary>描述新 MFA 秘钥及绑定 URI。</summary>
    internal sealed record MfaStart(string Secret, string Uri);

    /// <summary>描述一次性恢复码。</summary>
    internal sealed record Recovery(string[] RecoveryCodes);

    /// <summary>描述账号会话和生命周期。</summary>
    internal sealed record SessionItem(string Id, bool Current, string Client, DateTimeOffset CreatedAt, DateTimeOffset LastSeenAt, DateTimeOffset ExpiresAt);

    internal sealed record ProfileInfo(string Id, string Email, string DisplayName, string Phone, string AvatarUrl);

    internal static readonly Operation StartOidc = new("startOidc", "Identity", Empty(302), null, [.. LegalErrors, 404, 429]);
    internal static readonly Operation Login = new("login", "Identity", Empty(204), null, [.. LegalErrors, 401, 429]);
    internal static readonly Operation Logout = new("logout", "Identity", Empty(204), null, LegalErrors);
    internal static readonly Operation RevokeAllSessions = new("revokeAllSessions", "Identity", Empty(204), null, LegalErrors);
    internal static readonly Operation GetCurrentUser = new("getCurrentUser", "Identity", Json<CurrentUser>(200), null, LegalErrors);
    internal static readonly Operation RequestPasswordReset = new("requestPasswordReset", "Identity", Empty(204), null, [.. LegalErrors, 429]);
    internal static readonly Operation ConfirmPasswordReset = new("confirmPasswordReset", "Identity", Empty(204), null, [.. LegalErrors, 429]);
    internal static readonly Operation GetProfile = new("getProfile", "Identity", Json<ProfileInfo>(200), null, LegalErrors);
    internal static readonly Operation UpdateProfile = new("updateProfile", "Identity", Json<ProfileInfo>(200), null, LegalErrors);
    internal static readonly Operation ChangePassword = new("changePassword", "Identity", Empty(204), null, [.. LegalErrors, 429]);
    internal static readonly Operation UpdateProfileContact = new("updateProfileContact", "Identity", Json<ProfileInfo>(200), null, [.. LegalErrors, 429]);
    internal static readonly Operation GetMfaStatus = new("getMfaStatus", "Identity", Json<MfaStatus>(200), null, LegalErrors);
    internal static readonly Operation StartMfaEnrollment = new("startMfaEnrollment", "Identity", Json<MfaStart>(200), null, [.. LegalErrors, 428, 429]);
    internal static readonly Operation ConfirmMfaEnrollment = new("confirmMfaEnrollment", "Identity", Json<Recovery>(200), null, [.. LegalErrors, 428, 429]);
    internal static readonly Operation VerifyMfa = new("verifyMfa", "Identity", Empty(204), null, [.. LegalErrors, 428, 429]);
    internal static readonly Operation RotateRecoveryCodes = new("rotateRecoveryCodes", "Identity", Json<Recovery>(200), null, [.. LegalErrors, 428, 429]);
    internal static readonly Operation GetPlatformSecuritySettings = new("getPlatformSecuritySettings", "Identity", Json<PlatformSecuritySettings>(200), null, LegalErrors);
    internal static readonly Operation UpdatePlatformSecuritySettings = new("updatePlatformSecuritySettings", "Identity", Json<PlatformSecuritySettings>(200), typeof(PlatformSecuritySettings), LegalErrors);
    internal static readonly Operation ListSessions = new("listSessions", "Identity", Json<PageResponse<SessionItem>>(200), null, LegalErrors);
    internal static readonly Operation RevokeSession = new("revokeSession", "Identity", Empty(204), null, LegalErrors);
}
