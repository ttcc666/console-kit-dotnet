using System.Data.Common;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using ConsoleKit.Identity;
using ConsoleKit.Operations;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Tenancy;

// 协调租户创建与所有者认领，跟踪邀请到开户完成的过程。
internal static partial class TenantLifecycle
{
    /// <summary>验证平台授权、租户标识和套餐后，创建待认领租户及所有者邀请。</summary>
    /// <param name="h">当前 HTTP 请求的身份、请求数据和响应上下文。</param>
    /// <param name="store">提供数据库连接和应用存储配置的服务。</param>
    /// <param name="input">调用方提交的待处理数据。</param>
    /// <param name="ids">用于分配业务标识的 Snowflake 生成器。</param>
    /// <returns>成功返回新的所有者认领链接；无权限、参数或状态冲突返回相应错误。</returns>
    static IResult Begin(HttpContext h, Store store, OnboardInput input, SnowflakeId ids)
    {
        var tenant = (input.Slug ?? "").Trim(); var name = (input.Name ?? "").Trim();
        var email = (input.OwnerEmail ?? "").Trim().ToLowerInvariant();
        if (!Regex.IsMatch(tenant, "^[a-z0-9][a-z0-9-]{0,39}$") || name.Length is < 1 or > 120)
            return Fail("租户标识或名称不符合格式。", "tenancy.invalid_tenant_id_or_name");
        if (!Email(email)) return Fail("请输入有效的租户负责人邮箱。", "tenancy.invalid_owner_email");
        if (input.MaxMembers is < 1 or > 100000 || input.ExpiresAt is <= 0 or > 253402300799L || (input.ExpiresAt is long elapsed && elapsed <= Now()))
            return InvalidPlan();
        using var c = store.Open(); using var tx = c.BeginTransaction();
        Lock(c, tx, "platform:admins");
        if (TenantAdministration.PlatformGate(c, tx, h, true) is { } denied) return denied;
        Lock(c, tx, "tenant:" + tenant);
        var db = Orm(c, tx);
        if (db.Queryable<TnTenant>().Any(t => t.Id == tenant)) return Conflict("该租户标识已被使用。", "tenancy.tenant_id_exists");
        var (plan, planError) = ResolvePlan(c, tx, input.Plan, input.MaxMembers, input.ExpiresAt, defaultPackageMaxOnCreate: true);
        if (planError is not null) return planError;
        db.Insertable(new TnTenant { Id = tenant, Name = name }).ExecuteCommand();
        ConsoleKit.Configuration.MenuContract.InitializeTenant(c, tx, tenant);
        db.Insertable(new TnPlatformTenant { Tenant = tenant, Enabled = 0 }).ExecuteCommand();
        var id = ids.Next(); var invite = NewLink(store.Settings); var now = Now();
        db.Insertable(new TenantLifecycleRecord
        {
            Id = id,
            Tenant = tenant,
            State = "invited",
            Plan = plan!.Name,
            MaxMembers = plan.MaxMembers,
            ExpiresAt = plan.ExpiresAt,
            OwnerEmail = email,
            InviteDigest = Digest(invite.Token),
            InviteExpiresAt = invite.Expires,
            CreatedAt = now,
            UpdatedAt = now
        })
            .ExecuteCommand();
        if (plan.Package is { } pkg) TenantPackageRepository.BindTenant(c, tx, pkg.Id, tenant, now);
        AuditContract.Track(c, tx, tenant, Uid(h), "platform.tenant_invited", tenant, null, new { name, state = "invited", plan = plan.Name, maxMembers = plan.MaxMembers, expiresAt = plan.ExpiresAt });
        tx.Commit();
        return Results.Created("/api/platform/tenants/" + tenant + "/lifecycle", LinkResponse(tenant, id, invite, "invited"));
    }

    /// <summary>在平台及租户锁内替换开户认领链接。</summary>
    /// <param name="h">当前 HTTP 请求的身份、请求数据和响应上下文。</param>
    /// <param name="store">提供数据库连接和应用存储配置的服务。</param>
    /// <param name="tenant">路由或已校验上下文中的租户标识，限定本次数据范围。</param>
    /// <returns>成功返回新的所有者认领链接；无权限、参数或状态冲突返回相应错误。</returns>
    static IResult Reissue(HttpContext h, Store store, string tenant)
    {
        using var c = store.Open(); using var tx = c.BeginTransaction();
        Lock(c, tx, "platform:admins");
        if (TenantAdministration.PlatformGate(c, tx, h, true) is { } denied) return denied;
        Lock(c, tx, "tenant:" + tenant);
        var row = State(c, tx, tenant);
        if (row is null) return Results.NotFound();
        var state = S(row, "state");
        if (state is not ("invited" or "claimed") || Expired(row))
            return Conflict("仅有效期内且尚未完成的入驻邀请可以重新生成。", "tenancy.onboarding_reissue_unavailable");
        var invite = NewLink(store.Settings);
        var now = Now(); var digest = Digest(invite.Token); var expiry = invite.Expires;
        Orm(c, tx).Updateable<TenantLifecycleRecord>().SetColumns(l => new TenantLifecycleRecord { InviteDigest = digest, InviteExpiresAt = expiry, UpdatedAt = now })
            .Where(l => l.Tenant == tenant).ExecuteCommand();
        Audit(c, tx, tenant, Uid(h), "platform.tenant_invite_reissued", tenant);
        tx.Commit(); return Results.Ok(LinkResponse(tenant, N(row, "id"), invite, state));
    }

    /// <summary>根据开户令牌为目标所有者建立账号或核对已有凭据，提交后继续 MFA 流程。</summary>
    /// <param name="h">当前 HTTP 请求的身份、请求数据和响应上下文。</param>
    /// <param name="store">提供数据库连接和应用存储配置的服务。</param>
    /// <param name="input">调用方提交的待处理数据。</param>
    /// <returns>认领成功返回 claimed 状态及 MFA 要求；令牌、账号或密码不符时返回错误。</returns>
    static async Task<IResult> Claim(HttpContext h, Store store, ClaimInput input)
    {
        if (!ValidToken(input.Token)) return InvalidInvite();
        var digest = Digest(input.Token!);
        string tenant;
        Account? account;
        bool needsMfa;
        bool signed = h.User.Identity?.IsAuthenticated == true;
        using (var c = store.Open()) using (var tx = c.BeginTransaction())
        {
            var peek = ByDigest(c, tx, digest);
            if (peek is null) return InvalidInvite();
            tenant = S(peek, "t"); Lock(c, tx, "tenant:" + tenant);
            var row = ByDigest(c, tx, digest);
            if (!Claimable(row)) return InvalidInvite();
            var email = S(row!, "owner_email"); Lock(c, tx, "consolekit-account-email:" + email);
            account = By(c, tx, email, true);
            if (account is not null && (!signed || Uid(h) != account.Id))
                return ApiContract.Error(409, "请登录入驻邀请指定的账号，再继续。", code: "tenant_onboarding_login_required");
            if (account is null)
            {
                var min = PasswordMin(store.Settings);
                var max = PasswordMax(store.Settings);
                if (signed || !Password(input.Password, store.Settings))
                    return Fail($"请退出其他账号，并设置 {min}–{max} 位密码。", "tenancy.onboarding_password_required", new Dictionary<string, object?> { ["min"] = min, ["max"] = max });
                account = new Account(Key(), email, new PasswordHasher<string>().HashPassword(email, input.Password!), 0);
                CreateAccount(c, tx, account);
            }
            var claimant = Str(row!, "claimed_by");
            if (claimant is not null && claimant != account.Id) return InvalidInvite();
            if (claimant is null)
            {
                var now = Now(); var accountId = account.Id;
                Orm(c, tx).Updateable<TenantLifecycleRecord>().SetColumns(l => new TenantLifecycleRecord { State = "claimed", ClaimedBy = accountId, UpdatedAt = now })
                    .Where(l => l.Tenant == tenant).ExecuteCommand();
                Audit(c, tx, tenant, account.Id, "tenant.onboarding_claimed", tenant);
            }
            needsMfa = IsMfaRequired(c, tx) && (!Enrolled(c, tx, account.Id) || !Fresh(h));
            tx.Commit();
        }
        if (!signed) await h.SignInAsync(Principal(account));
        return Results.Ok(new { tenant, state = "claimed", mfaRequired = needsMfa });
    }

    /// <summary>核对已认领的账号和 MFA 要求，将租户转为可使用状态。</summary>
    /// <param name="h">当前 HTTP 请求的身份、请求数据和响应上下文。</param>
    /// <param name="store">提供数据库连接和应用存储配置的服务。</param>
    /// <param name="input">调用方提交的待处理数据。</param>
    /// <returns>开户完成时返回 active 状态；需先验证因子或租户状态冲突时返回相应错误。</returns>
    static IResult Complete(HttpContext h, Store store, CompleteInput input)
    {
        if (!ValidToken(input.Token)) return InvalidInvite();
        var digest = Digest(input.Token!);
        using var c = store.Open(); using var tx = c.BeginTransaction();
        var peek = ByDigest(c, tx, digest);
        if (peek is null) return InvalidInvite();
        var tenant = S(peek, "t"); Lock(c, tx, "tenant:" + tenant);
        var row = ByDigest(c, tx, digest);
        if (!Claimable(row) || S(row!, "state") != "claimed" || Str(row!, "claimed_by") != Uid(h)) return InvalidInvite();
        var uid = Uid(h);
        if (IsMfaRequired(c, tx))
        {
            if (!Enrolled(c, tx, uid)) return Challenge(false);
            if (!Verified(h)) return Challenge(true);
            if (!Fresh(h)) return RecentRequired();
        }
        if (MemberCount(c, tx, tenant) != 0) return Conflict("租户已有成员，不能通过入驻流程提升负责人。", "tenancy.tenant_already_has_members");
        var root = Key();
        var db = Orm(c, tx); var now = Now();
        db.Insertable(new TnDepartment { Tenant = tenant, Id = root, Name = "默认部门", ParentId = null })
            .ExecuteCommand();
        var roles = new[]{new TnRole{Tenant=tenant,Id=Key(),Name="成员查看",Grants=JsonSerializer.Serialize(new[]{"directory:read"})},
            new TnRole{Tenant=tenant,Id=Key(),Name="配置维护",Grants=JsonSerializer.Serialize(new[]{"config:write","dictionary:write"})}};
        db.Insertable(roles).ExecuteCommand();
        var menuChoices = TenantNodeGrants.Choices(c, tx, tenant);
        foreach (var role in roles) TenantNodeGrants.ConvertLegacy(c, tx, role, menuChoices);
        db.Insertable(new TnMember { Tenant = tenant, User = uid, Owner = 1, Department = root }).ExecuteCommand();
        TnOrm.SetTenantEnabled(db, tenant, 1);
        db.Updateable<TenantLifecycleRecord>().SetColumns(l => new TenantLifecycleRecord
        {
            State = "active",
            InviteDigest = null,
            InviteExpiresAt = null,
            OwnerEmail = null,
            ClaimedBy = null,
            UpdatedAt = now
        }).Where(l => l.Tenant == tenant).ExecuteCommand();
        AuditContract.Track(c, tx, tenant, uid, "tenant.onboarding_completed", tenant, new { state = "claimed" }, new { state = "active", initialized = true });
        tx.Commit(); return Results.Ok(new { tenant, state = "active" });
    }

    /// <summary>在调用方事务中用令牌摘要定位入驻记录。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">调用方已开启的事务，数据操作在同一事务内执行。</param>
    /// <param name="digest">一次性凭据的摘要，以持久化摘要匹配原始令牌。</param>
    /// <returns>与目标租户或摘要匹配的字段映射；未找到时返回 null。</returns>
    static Dictionary<string, object?>? ByDigest(DbConnection c, DbTransaction tx, string digest)
        => ToRow(Orm(c, tx).Queryable<TenantLifecycleRecord>().Where(l => l.InviteDigest == digest).First());
    /// <summary>核对入驻状态、租户到期时间及邀请的独立有效期。</summary>
    /// <param name="row">当前读取或待持久化的记录。</param>
    /// <returns>当前状态及两项有效期均允许继续认领时为 true。</returns>
    static bool Claimable(Dictionary<string, object?>? row)
        => row is not null && !Expired(row) && (S(row, "state") is "invited" or "claimed") && Long(row, "invite_expires_at") is long expiry && expiry > Now();
    /// <summary>对归属不符、尚未认领或已过期的邀请返回统一失败结果。</summary>
    /// <returns>与业务状态对应的错误响应。</returns>
    static IResult InvalidInvite() => Fail("入驻邀请已失效、尚未认领或不属于当前账号。", "tenancy.onboarding_invite_invalid");
    /// <summary>生成一次性所有者令牌，并按配置计算其到期时间。</summary>
    /// <param name="cfg">已加载的应用配置。</param>
    /// <returns>明文一次性令牌及其绝对失效时间。</returns>
    static OwnerLink NewLink(IConfiguration cfg) => new(Token(), Now() + 3600L * Math.Clamp(cfg.RequireValue<int>("Auth:InviteHours"), 1, 168));
    /// <summary>将开户令牌放在链接片段中，组装前端认领所需的响应。</summary>
    /// <param name="tenant">路由或已校验上下文中的租户标识，限定本次数据范围。</param>
    /// <param name="id">本次操作定位的业务标识。</param>
    /// <param name="invite">此次签发的邀请信息。</param>
    /// <param name="state">资源当前所处的业务状态。</param>
    /// <returns>包含租户标识、生命周期记录 ID、带片段的链接及到期信息的对象。</returns>
    static object LinkResponse(string tenant, long id, OwnerLink invite, string state) => new
    {
        id = tenant,
        lifecycleId = id.ToString(CultureInfo.InvariantCulture),
        path = "/auth/onboarding#token=" + invite.Token,
        inviteExpiresAt = invite.Expires,
        state
    };
    /// <summary>描述一次性所有者令牌与到期时间。</summary>
    /// <param name="Token">交付给候任所有者的原始认领令牌。</param>
    /// <param name="Expires">绝对失效时间，单位为 Unix 秒。</param>
    record OwnerLink(string Token, long Expires);
    /// <summary>描述新租户入驻参数。</summary>
    /// <param name="Slug">由平台分配并用于路由的租户标识。</param>
    /// <param name="Name">对外显示名称或本次定位的键名。</param>
    /// <param name="OwnerEmail">受邀成为租户所有者的账号邮箱。</param>
    /// <param name="Plan">租户采用的套餐标识。</param>
    /// <param name="MaxMembers">租户允许的成员容量；可空时表示未设置上限。</param>
    /// <param name="ExpiresAt">绝对到期时间，单位为 Unix 秒。</param>
    record OnboardInput(string? Slug, string? Name, string? OwnerEmail, string? Plan, int? MaxMembers, long? ExpiresAt);
    /// <summary>描述认领开户邀请的凭据。</summary>
    /// <param name="Token">开户邀请链接中的认领令牌。</param>
    /// <param name="Password">用于本次登录、校验或重置的密码明文。</param>
    record ClaimInput(string? Token, string? Password);
    /// <summary>描述完成开户所用的令牌。</summary>
    /// <param name="Token">完成开户时再次提交的认领令牌。</param>
    record CompleteInput(string? Token);
}
