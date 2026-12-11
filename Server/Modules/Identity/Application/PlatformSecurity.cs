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

// 处理平台多因素认证的绑定、验证和恢复码，控制高权限操作的认证状态。
static partial class PlatformSecurity
{
    internal const string MfaRequiredSettingKey = "mfa_required";
    const string SessionFactorClaim = "console_mfa_at";
    const string EnrollmentCookie = "ConsoleMfaPending";
    const string EnrollmentPath = "/api/security/enroll";
    const string Base32Digits = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
    static readonly PasswordHasher<string> Hasher = new();


    /// <summary>为已登录 API 请求应用 MFA 门禁；允许认证流程自身继续，其他受保护操作按状态返回验证挑战。</summary>
    /// <param name="h">当前 HTTP 请求的身份、请求数据和响应上下文。</param>
    /// <param name="next">下游处理委托或条件更新后的目标值。</param>
    /// <param name="db">提供数据库连接和应用存储配置的服务。</param>
    /// <returns>等待下游处理或 MFA 挑战响应完成的任务。</returns>
    public static async Task Enforce(HttpContext h, Func<Task> next, Store db)
    {
        if (h.User.Identity?.IsAuthenticated != true || !h.Request.Path.StartsWithSegments("/api")) { await next(); return; }
        var path = h.Request.Path;
        if (path.StartsWithSegments("/api/security", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(path.Value, "/api/csrf", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(path.Value, "/api/me", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(path.Value, "/api/logout", StringComparison.OrdinalIgnoreCase) ||
            path.StartsWithSegments("/api/reset", StringComparison.OrdinalIgnoreCase)) { await next(); return; }
        string uid = UserId(h);
        bool enrolled, required;
        using (var c = db.Open())
        {
            if (!IsMfaRequired(c, null)) { await next(); return; }
            enrolled = Enrolled(c, null, uid);
            required = enrolled || Required(c, null, uid);
        }
        if (required && (!enrolled || !Verified(h)))
        {
            await Challenge(enrolled).ExecuteAsync(h);
            return;
        }
        await next();
    }

    /// <summary>判断当前已认证账号是否尚需绑定或验证 MFA。</summary>
    /// <param name="h">当前 HTTP 请求的身份、请求数据和响应上下文。</param>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <returns>当前身份仍需绑定或验证因子时为 true。</returns>
    public static bool Pending(HttpContext h, DbConnection c)
    {
        if (h.User.Identity?.IsAuthenticated != true) return false;
        if (!IsMfaRequired(c, null)) return false;
        string uid = UserId(h);
        bool enrolled = Enrolled(c, null, uid);
        return (enrolled || Required(c, null, uid)) && (!enrolled || !Verified(h));
    }



    /// <summary>校验当前密码后生成受保护的待绑定因子，返回用于设置验证器的密钥和 URI。</summary>
    /// <param name="h">当前 HTTP 请求的身份、请求数据和响应上下文。</param>
    /// <param name="db">提供数据库连接和应用存储配置的服务。</param>
    /// <param name="input">调用方提交的待处理数据。</param>
    /// <param name="provider">创建指定用途保护器的 ASP.NET Core 数据保护服务。</param>
    /// <returns>成功返回 secret 和 otpauth URI；已绑定、密码错误或尝试过多时返回对应错误。</returns>
    static IResult StartEnrollment(HttpContext h, Store db, SetupInput input, IDataProtectionProvider provider)
    {
        if (input.Password is null || input.Password.Length < 1 || input.Password.Length > PasswordMax(db.Settings)) return Bad("请先确认当前密码。", "identity.confirm_current_password");
        string uid = UserId(h);
        using var c = db.Open(); using var tx = c.BeginTransaction();
        Store.Lock(c, tx, "account:" + uid);
        if (Enrolled(c, tx, uid)) return ApiContract.Error(409, "此账号已开启双因素验证。", "identity.mfa_already_enabled");
        if (!TakeAttempt(c, tx, uid, db.Settings)) return TooMany(tx);
        var a = By(c, tx, uid);
        if (a is null || Hasher.VerifyHashedPassword(a.Email, a.Hash, input.Password) == PasswordVerificationResult.Failed)
        {
            tx.Commit(); return Bad("当前密码不正确。", "identity.current_password_incorrect");
        }
        var secret = EncodeBase32(RandomNumberGenerator.GetBytes(20));
        var browserToken = Token();
        var encrypted = Protector(provider).Protect(uid + ":" + secret);
        var sql = Orm(c, tx);
        var pending = new MfaPendingRow
        {
            UserId = uid,
            SessionDigest = Digest(browserToken),
            Secret = encrypted,
            Expires = Now() + Math.Clamp(db.Settings.RequireValue<int>("Auth:MfaEnrollmentMinutes"), 1, 30) * 60L
        };
        // The account advisory/write lock above protects this typed insert-or-update.
        if (sql.Queryable<MfaPendingRow>().Where(m => m.UserId == uid).Any())
            sql.Updateable(pending).ExecuteCommand();
        else sql.Insertable(pending).ExecuteCommand();
        tx.Commit();
        h.Response.Cookies.Append(EnrollmentCookie, browserToken, new CookieOptions
        {
            Path = EnrollmentPath,
            HttpOnly = true,
            Secure = h.Request.IsHttps || !h.RequestServices.GetRequiredService<IHostEnvironment>().IsDevelopment(),
            SameSite = SameSiteMode.Strict,
            MaxAge = TimeSpan.FromMinutes(Math.Clamp(db.Settings.RequireValue<int>("Auth:MfaEnrollmentMinutes"), 1, 30)),
            IsEssential = true
        });
        string identifier = Uri.EscapeDataString("Console Kit:" + a.Email);
        return Results.Ok(new { secret, uri = $"otpauth://totp/{identifier}?secret={secret}&issuer=Console%20Kit&digits=6&period=30" });
    }

    /// <summary>用验证码确认待绑定因子，提交绑定及恢复码后再为浏览器签发已验证票据。</summary>
    /// <param name="h">当前 HTTP 请求的身份、请求数据和响应上下文。</param>
    /// <param name="db">提供数据库连接和应用存储配置的服务。</param>
    /// <param name="input">调用方提交的待处理数据。</param>
    /// <param name="provider">创建指定用途保护器的 ASP.NET Core 数据保护服务。</param>
    /// <returns>成功包含新恢复码；绑定已失效、验证码错误、已绑定或尝试过多时为错误响应。</returns>
    static async Task<IResult> ConfirmEnrollment(HttpContext h, Store db, MfaCodeInput input, IDataProtectionProvider provider)
    {
        string uid = UserId(h);
        long version;
        string[] recovery;
        using (var c = db.Open()) using (var tx = c.BeginTransaction())
        {
            Store.Lock(c, tx, "account:" + uid);
            if (Enrolled(c, tx, uid)) return ApiContract.Error(409, "此账号已开启双因素验证。", "identity.mfa_already_enabled");
            if (!TakeAttempt(c, tx, uid, db.Settings)) return TooMany(tx);
            h.Request.Cookies.TryGetValue(EnrollmentCookie, out var cookie);
            if (cookie is not { Length: 64 }) { tx.Commit(); return Bad("设置已失效，请重新开始。", "identity.mfa_setup_expired"); }
            var sql = Orm(c, tx);
            var digest = Digest(cookie);
            long now = Now();
            var row = sql.Queryable<MfaPendingRow>()
                .Where(m => m.UserId == uid && m.SessionDigest == digest && m.Expires > now)
                .Take(1).ToList().SingleOrDefault();
            if (row is null) { tx.Commit(); return Bad("设置已失效，请重新开始。", "identity.mfa_setup_expired"); }
            string encrypted = row.Secret;
            long step = MatchStep(Secret(provider, uid, encrypted), input.Code, -1);
            if (step < 0) { tx.Commit(); return Bad("验证码不正确，请确认设备时间。", "identity.mfa_invalid_code_time"); }
            sql.Insertable(new MfaFactorRow { UserId = uid, Secret = encrypted, LastStep = step }).ExecuteCommand();
            sql.Deleteable<MfaPendingRow>().Where(m => m.UserId == uid).ExecuteCommand();
            sql.Deleteable<MfaAttemptRow>().Where(m => m.UserId == uid).ExecuteCommand();
            recovery = GenerateRecovery(c, tx, uid);
            // Signing in with a password before enrollment must not authorize old cookies.
            RevokeAccountVersion(c, tx, uid);
            version = By(c, tx, uid)!.Version;
            Audit(c, tx, null, uid, "auth.mfa_enabled");
            tx.Commit();
        }
        h.Response.Cookies.Delete(EnrollmentCookie, new CookieOptions { Path = EnrollmentPath });
        await IssueVerifiedCookie(h, version);
        return Results.Ok(new { recoveryCodes = recovery });
    }

    /// <summary>校验 TOTP 或恢复码；按轮换选项决定是否替换恢复码，并在事务结束后签发已验证 Cookie。</summary>
    /// <param name="h">当前 HTTP 请求的身份、请求数据和响应上下文。</param>
    /// <param name="db">提供数据库连接和应用存储配置的服务。</param>
    /// <param name="input">调用方提交的待处理数据。</param>
    /// <param name="provider">创建指定用途保护器的 ASP.NET Core 数据保护服务。</param>
    /// <param name="rotate">为 true 时在验证成功后替换恢复码。</param>
    /// <returns>普通验证成功返回 204；轮换成功返回新恢复码；验证失败返回挑战、错误或限流响应。</returns>
    static async Task<IResult> Verify(HttpContext h, Store db, MfaCodeInput input, IDataProtectionProvider provider, bool rotate)
    {
        string uid = UserId(h);
        string[]? recovery;
        using (var c = db.Open()) using (var tx = c.BeginTransaction())
        {
            Store.Lock(c, tx, "account:" + uid);
            var sql = Orm(c, tx);
            var factor = sql.Queryable<MfaFactorRow>().Where(m => m.UserId == uid).Take(1).ToList().SingleOrDefault();
            if (factor is null) return Challenge(false);
            if (rotate && !Verified(h)) return Challenge(true);
            if (!TakeAttempt(c, tx, uid, db.Settings)) return TooMany(tx);
            var code = (input.Code ?? "").Trim();
            long step = MatchStep(Secret(provider, uid, factor.Secret), code, factor.LastStep);
            bool valid = step >= 0 && sql.Updateable<MfaFactorRow>().SetColumns(m => new MfaFactorRow { LastStep = step })
                .Where(m => m.UserId == uid && m.LastStep < step).ExecuteCommand() == 1;
            if (!valid && !rotate && Regex.IsMatch(code, "^[A-Fa-f0-9-]{20,31}$"))
            {
                var normalized = code.Replace("-", "").ToUpperInvariant();
                if (normalized.Length == 24)
                {
                    var digest = Digest(normalized);
                    valid = sql.Deleteable<MfaRecoveryRow>().Where(m => m.UserId == uid && m.Digest == digest).ExecuteCommand() == 1;
                }
            }
            if (!valid) { Audit(c, tx, null, uid, "auth.mfa_failed"); tx.Commit(); return Bad("验证码无效或已使用。", "identity.mfa_invalid_code"); }
            sql.Deleteable<MfaAttemptRow>().Where(m => m.UserId == uid).ExecuteCommand();
            recovery = rotate ? GenerateRecovery(c, tx, uid) : null;
            Audit(c, tx, null, uid, rotate ? "auth.mfa_recovery_rotated" : "auth.mfa_verified");
            tx.Commit();
        }
        await IssueVerifiedCookie(h);
        return recovery is null ? Results.NoContent() : Results.Ok(new { recoveryCodes = recovery });
    }

    /// <summary>替换该账号已有恢复码，数据库只保留新码摘要，明文仅随本次结果返回。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">调用方已开启的事务，数据操作在同一事务内执行。</param>
    /// <param name="uid">当前或目标账号的内部标识。</param>
    /// <returns>本次生成的八个明文恢复码。</returns>
    static string[] GenerateRecovery(DbConnection c, DbTransaction tx, string uid)
    {
        var sql = Orm(c, tx);
        sql.Deleteable<MfaRecoveryRow>().Where(m => m.UserId == uid).ExecuteCommand();
        var codes = Enumerable.Range(0, 8).Select(_ => Convert.ToHexString(RandomNumberGenerator.GetBytes(12))).ToArray();
        sql.Insertable(codes.Select(code => new MfaRecoveryRow { UserId = uid, Digest = Digest(code) }).ToList()).ExecuteCommand();
        return codes.Select(code => string.Join("-", Enumerable.Range(0, 6).Select(i => code.Substring(i * 4, 4)))).ToArray();
    }
    /// <summary>在账号锁保护下检查并更新尝试窗口；达到配置上限时拒绝本次尝试。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">调用方已开启的事务，数据操作在同一事务内执行。</param>
    /// <param name="uid">当前或目标账号的内部标识。</param>
    /// <param name="cfg">已加载的应用配置。</param>
    /// <returns>此次尝试获准继续时为 true；窗口内额度已用尽时为 false。</returns>
    static bool TakeAttempt(DbConnection c, DbTransaction tx, string uid, IConfiguration cfg)
    {
        var now = Now();
        long cutoff = now - Math.Clamp(cfg.RequireValue<int>("Auth:MfaAttemptWindowSeconds"), 30, 3600);
        var sql = Orm(c, tx);
        // Every caller holds the account lock in this transaction. It serializes the read/write across replicas.
        var row = sql.Queryable<MfaAttemptRow>().Where(m => m.UserId == uid).Take(1).ToList().SingleOrDefault();
        if (row is null)
        {
            row = new MfaAttemptRow { UserId = uid, WindowStart = now, Attempts = 1 };
            sql.Insertable(row).ExecuteCommand();
        }
        else
        {
            if (row.WindowStart <= cutoff) { row.WindowStart = now; row.Attempts = 1; }
            else if (row.Attempts < int.MaxValue) row.Attempts++;
            sql.Updateable(row).ExecuteCommand();
        }
        return row.Attempts <= Math.Clamp(cfg.RequireValue<int>("Auth:MfaAttemptLimit"), 1, 30);
    }
    /// <summary>提交尝试计数事务并返回 HTTP 429。</summary>
    /// <param name="tx">调用方已开启的事务，数据操作在同一事务内执行。</param>
    /// <returns>429 问题响应；计数事务已提交。</returns>
    static IResult TooMany(DbTransaction tx) { tx.Commit(); return ApiContract.Error(429, "尝试次数过多，请稍后重试。", "identity.rate_limited"); }
    /// <summary>创建专用于此版本 TOTP 密钥的保护器。</summary>
    /// <param name="p">创建指定用途保护器的 ASP.NET Core 数据保护服务。</param>
    /// <returns>用应用指定用途隔离的密钥保护器。</returns>
    static IDataProtector Protector(IDataProtectionProvider p) => p.CreateProtector("ConsoleKit.Mfa.Totp.v1");
    /// <summary>解密因子并核实其绑定的账号前缀，绑定不匹配时抛出加密异常。</summary>
    /// <param name="p">创建指定用途保护器的 ASP.NET Core 数据保护服务。</param>
    /// <param name="uid">当前或目标账号的内部标识。</param>
    /// <param name="cipher">数据保护器加密后的 TOTP 因子。</param>
    /// <returns>去掉账号前缀后的 Base32 密钥。</returns>
    /// <exception cref="System.Security.Cryptography.CryptographicException">密文用途前缀与要求不符或无法解密。</exception>
    static string Secret(IDataProtectionProvider p, string uid, string cipher)
    {
        var plaintext = Protector(p).Unprotect(cipher);
        string prefix = uid + ":";
        if (!plaintext.StartsWith(prefix, StringComparison.Ordinal)) throw new CryptographicException("Factor binding mismatch.");
        return plaintext[prefix.Length..];
    }
    /// <summary>保留原认证票据的属性，更新 MFA 验证时间与可选账号版本后重新签发 Cookie。</summary>
    /// <param name="h">当前 HTTP 请求的身份、请求数据和响应上下文。</param>
    /// <param name="version">记录或认证票据的版本号。</param>
    /// <returns>Cookie 重签完成的任务。</returns>
    static async Task IssueVerifiedCookie(HttpContext h, long? version = null)
    {
        var previous = await h.AuthenticateAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        var claims = h.User.Claims.Where(c => c.Type != SessionFactorClaim && (version is null || c.Type != "rev")).ToList();
        if (version is long v) claims.Add(new Claim("rev", v.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        claims.Add(new Claim(SessionFactorClaim, Now().ToString(System.Globalization.CultureInfo.InvariantCulture)));
        await h.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme)),
            previous.Properties);
    }

    /// <summary>将六位验证码与允许的 TOTP 时间步匹配，同时拒绝已消耗的步；失败返回 -1。</summary>
    /// <param name="secret">待验证的 TOTP Base32 密钥。</param>
    /// <param name="code">稳定的业务代码或待校验的验证码。</param>
    /// <param name="minimum">已消费的时间步下界，匹配步必须严格晚于该值。</param>
    /// <returns>成功时为匹配的时间步，格式错误、重放或无法匹配时为 -1。</returns>
    static long MatchStep(string secret, string? code, long minimum)
    {
        if (code is not { Length: 6 } || code.Any(ch => ch is < '0' or > '9')) return -1;
        long t = Now() / 30;
        Span<byte> counter = stackalloc byte[8];
        var key = DecodeBase32(secret);
        var candidate = Encoding.ASCII.GetBytes(code);
        for (long offset = -1; offset <= 1; offset++)
        {
            long step = t + offset;
            if (step <= minimum) continue;
            BinaryPrimitives.WriteInt64BigEndian(counter, step);
            var result = HMACSHA1.HashData(key, counter);
            int index = result[^1] & 15;
            int truncated = BinaryPrimitives.ReadInt32BigEndian(result.AsSpan(index, 4)) & int.MaxValue;
            var expected = Encoding.ASCII.GetBytes((truncated % 1000000).ToString("D6", System.Globalization.CultureInfo.InvariantCulture));
            if (CryptographicOperations.FixedTimeEquals(candidate, expected)) return step;
        }
        return -1;
    }
    /// <summary>使用验证器兼容的 Base32 字符表编码原始密钥字节。</summary>
    /// <param name="data">请求输入的 JSON 字段或持久化资源数据。</param>
    /// <returns>编码后的 Base32 字符串。</returns>
    static string EncodeBase32(byte[] data)
    {
        int bits = 0, value = 0; var output = new StringBuilder();
        foreach (var b in data)
        {
            value = (value << 8) | b; bits += 8;
            while (bits >= 5) { bits -= 5; output.Append(Base32Digits[(value >> bits) & 31]); }
        }
        if (bits > 0) output.Append(Base32Digits[(value << (5 - bits)) & 31]);
        return output.ToString();
    }
    /// <summary>将 Base32 密钥还原为字节，遇到不在字母表内的字符时抛出加密异常。</summary>
    /// <param name="s">待校验或转换的文本。</param>
    /// <returns>解码恢复出的原始字节序列。</returns>
    /// <exception cref="System.Security.Cryptography.CryptographicException">输入包含非法的 Base32 字符。</exception>
    static byte[] DecodeBase32(string s)
    {
        int bits = 0, value = 0; var output = new List<byte>();
        foreach (char ch in s)
        {
            int digit = Base32Digits.IndexOf(ch);
            if (digit < 0) throw new CryptographicException("Invalid factor encoding.");
            value = (value << 5) | digit; bits += 5;
            if (bits >= 8) { bits -= 8; output.Add((byte)((value >> bits) & 255)); }
        }
        return output.ToArray();
    }

    /// <summary>从当前请求主体读取账号标识，缺失时返回空串。</summary>
    /// <param name="h">当前 HTTP 请求的身份、请求数据和响应上下文。</param>
    /// <returns>当前账号标识；缺少声明时使用空串。</returns>
    internal static string UserId(HttpContext h) => h.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
    /// <summary>检查指定账号是否存在平台管理员授权行。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">可选的现有事务；为空时在当前连接上直接执行。</param>
    /// <param name="uid">当前或目标账号的内部标识。</param>
    /// <returns>平台管理员授权存在时为 true。</returns>
    internal static bool PlatformAdmin(DbConnection c, DbTransaction? tx, string uid) => Orm(c, tx).Queryable<PlatformAdminRow>().Where(m => m.UserId == uid).Any();
    /// <summary>读取平台级 MFA 总开关状态；未配置时默认开启。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">可选的现有事务；为空时在当前连接上直接执行。</param>
    /// <returns>平台要求强制启用和校验 MFA 时为 true。</returns>
    internal static bool IsMfaRequired(DbConnection c, DbTransaction? tx)
    {
        var row = Orm(c, tx).Queryable<PlatformSecuritySettingRow>()
            .Where(r => r.SettingKey == MfaRequiredSettingKey)
            .Take(1).ToList().SingleOrDefault();
        return row is null || !string.Equals(row.SettingValue, "false", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>更新平台级 MFA 总开关并记录审计日志。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">调用方已开启的事务，数据操作在同一事务内执行。</param>
    /// <param name="uid">执行变更的平台管理员账号标识。</param>
    /// <param name="mfaRequired">新的总开关状态。</param>
    internal static void SetMfaRequired(DbConnection c, DbTransaction tx, string uid, bool mfaRequired)
    {
        var previous = IsMfaRequired(c, tx);
        var now = Now();
        var row = new PlatformSecuritySettingRow
        {
            SettingKey = MfaRequiredSettingKey,
            SettingValue = mfaRequired ? "true" : "false",
            UpdatedAt = now,
            UpdatedBy = uid
        };
        var sql = Orm(c, tx);
        if (sql.Queryable<PlatformSecuritySettingRow>().Where(r => r.SettingKey == MfaRequiredSettingKey).Any())
            sql.Updateable(row).ExecuteCommand();
        else
            sql.Insertable(row).ExecuteCommand();
        if (previous != mfaRequired)
            ConsoleKit.Operations.AuditContract.Track(c, tx, null, uid, "platform.mfa_policy_updated", MfaRequiredSettingKey,
                new { mfaRequired = previous }, new { mfaRequired });
    }

    /// <summary>检查账号是否已经持久化 MFA 因子。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">可选的现有事务；为空时在当前连接上直接执行。</param>
    /// <param name="uid">当前或目标账号的内部标识。</param>
    /// <returns>存在已绑定的因子记录时为 true。</returns>
    internal static bool Enrolled(DbConnection c, DbTransaction? tx, string uid) => Orm(c, tx).Queryable<MfaFactorRow>().Where(m => m.UserId == uid).Any();
    /// <summary>判断账号是否为有效成员关系中的租户所有者，并排除平台已禁用的租户。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">可选的现有事务；为空时在当前连接上直接执行。</param>
    /// <param name="uid">当前或目标账号的内部标识。</param>
    /// <returns>至少具备一个满足条件的启用所有者关系时为 true。</returns>
    static bool RequiredOwner(DbConnection c, DbTransaction? tx, string uid)
        => Orm(c, tx).Queryable<TenantMembershipRow>().Where(m => m.UserId == uid && m.Owner == 1 && m.Active == 1 &&
            SqlFunc.Subqueryable<PlatformTenantRow>().Where(p => p.Tenant == m.Tenant && p.Enabled != 1).NotAny()).Any();
    /// <summary>判断平台管理员或租户所有者是否必须启用 MFA。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">可选的现有事务；为空时在当前连接上直接执行。</param>
    /// <param name="uid">当前或目标账号的内部标识。</param>
    /// <returns>平台管理或所有者规则要求身份验证时为 true。</returns>
    static bool Required(DbConnection c, DbTransaction? tx, string uid) => PlatformAdmin(c, tx, uid) || RequiredOwner(c, tx, uid);
    /// <summary>读取票据记录的 MFA 验证时间戳；不可解析时返回零。</summary>
    /// <param name="h">当前 HTTP 请求的身份、请求数据和响应上下文。</param>
    /// <returns>声明可解析时返回 Unix 秒数，否则返回 0。</returns>
    static long VerifiedAt(HttpContext h) => long.TryParse(h.User.FindFirstValue(SessionFactorClaim), out var n) ? n : 0;
    /// <summary>检查票据是否有已发生的正数 MFA 验证时间。</summary>
    /// <param name="h">当前 HTTP 请求的身份、请求数据和响应上下文。</param>
    /// <returns>已有不晚于当前时间的验证记录时为 true。</returns>
    internal static bool Verified(HttpContext h) => VerifiedAt(h) > 0 && VerifiedAt(h) <= Now();
    /// <summary>检查 MFA 验证时间是否仍在配置的新鲜度窗口内。</summary>
    /// <param name="h">当前 HTTP 请求的身份、请求数据和响应上下文。</param>
    /// <returns>票据上的验证时间仍在配置窗口内时为 true。</returns>
    internal static bool Fresh(HttpContext h) => Verified(h) && Now() - VerifiedAt(h) <= 60L * Math.Clamp(h.RequestServices.GetRequiredService<IConfiguration>().RequireValue<int>("Auth:MfaFreshMinutes"), 1, 30);
    /// <summary>根据是否已绑定因子构建 428 响应，以区分绑定与验证步骤。</summary>
    /// <param name="enrolled">账号是否已经绑定 MFA 因子。</param>
    /// <returns>带有下一步 MFA 要求的问题响应，HTTP 状态为 428。</returns>
    internal static IResult Challenge(bool enrolled) => ApiContract.Error(428, enrolled ? "请完成双因素验证。" : "管理员需要先开启双因素验证。",
        enrolled ? "mfa_verification_required" : "mfa_enrollment_required");
    /// <summary>返回要求重新进行近期 MFA 验证的 428 响应。</summary>
    /// <returns>带有下一步 MFA 要求的问题响应，HTTP 状态为 428。</returns>
    internal static IResult RecentRequired() => ApiContract.Error(428, "请重新完成双因素验证后再执行此操作。", code: "mfa_recent_required");
    /// <summary>将安全输入错误转换为标准 HTTP 400 响应。</summary>
    /// <param name="error">操作失败原因或对外错误说明。</param>
    /// <returns>含调用方可读原因的 HTTP 400 问题响应。</returns>
    static IResult Bad(string error, string? code = null) => ApiContract.Error(400, error, code);
    /// <summary>携带启动 MFA 绑定时用于确认当前身份的密码。</summary>
    /// <param name="Password">用于本次登录、校验或重置的密码明文。</param>
    record SetupInput(string? Password);
    /// <summary>携带验证器验证码或相关验证输入。</summary>
    /// <param name="Code">稳定的业务代码或待校验的验证码。</param>
    record MfaCodeInput(string? Code);
}
