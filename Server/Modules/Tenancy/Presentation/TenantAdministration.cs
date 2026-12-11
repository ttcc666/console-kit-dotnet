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
using static ConsoleKit.Infrastructure.Persistence.Store;

using ConsoleKit.Operations;

namespace ConsoleKit.Tenancy;

// 区分平台管理和租户所有者操作，并在对应入口执行授权检查。
static class TenantAdministration
{
    /// <summary>根据邮箱授予或撤销平台管理员身份，在事务内保护管理员集合。</summary>
    /// <param name="db">提供数据库连接和应用存储配置的服务。</param>
    /// <param name="email">账号或邀请目标的邮箱。</param>
    /// <param name="revoke">为 true 时撤销现有授权，否则授予权限。</param>
    /// <returns>邮箱匹配到可处理的账号时为 true，未知账号为 false。</returns>
    public static bool Grant(Store db, string email, bool revoke = false)
    {
        using var c = db.Open(); using var tx = c.BeginTransaction();
        var a = By(c, tx, email.Trim(), true);
        if (a is null) return false;
        Store.Lock(c, tx, "platform:admins");
        var uid = a.Id;
        if (revoke)
        {
            if (RemovePlatformAdmin(c, tx, uid))
            {
                RevokeAccountVersion(c, tx, uid);
                Audit(c, tx, null, null, "platform.admin_revoked", uid);
            }
        }
        else if (!PlatformAdmin(c, tx, uid))
        {
            AddPlatformAdmin(c, tx, uid);
            Audit(c, tx, null, null, "platform.admin_granted", uid);
        }
        tx.Commit();
        return true;
    }

    /// <summary>注册平台租户、用户清单和所有权转移端点。</summary>
    /// <param name="app">接收端点或中间件配置的应用实例。</param>
    /// <param name="db">提供数据库连接和应用存储配置的服务。</param>
    public static void Map(WebApplication app, Store db)
    {
        TenantLifecycle.Map(app, db);
        var platform = app.MapGroup("/api/platform").RequireAuthorization();
        // 在平台授权后分页返回租户概览。
        platform.MapGet("/tenants", (HttpContext h, [AsParameters] PageQuery query) =>
        {
            using var c = db.Open();
            if (PlatformGate(c, null, h) is IResult denied) return denied;
            if (ApiContract.ValidatePage(query) is { } invalid) return invalid;
            var page = TenantAdministrationRepository.Tenants(c, query);
            return ApiContract.Page(page.Items, query);
        })
            .WithMetadata(TenancySpecs.ListTenants, new ConsoleKit.Tenancy.PermissionResourceMetadata("platform", "platform-admin", "@platform-admin"));
        // 拉取平台全部租户标识与名称，供套餐绑定等全量选择场景使用。
        platform.MapGet("/tenants/all", (HttpContext h) =>
        {
            using var c = db.Open();
            if (PlatformGate(c, null, h) is IResult denied) return denied;
            return Results.Ok(new { items = TenantAdministrationRepository.AllTenants(c) });
        })
            .WithMetadata(TenancySpecs.ListAllTenants, new ConsoleKit.Tenancy.PermissionResourceMetadata("platform", "platform-admin", "@platform-admin"));
        // 分页查询平台用户及其所属租户数量。
        platform.MapGet("/users", (HttpContext h, [AsParameters] PageQuery query) =>
        {
            using var c = db.Open();
            if (PlatformGate(c, null, h) is IResult denied) return denied;
            if (ApiContract.ValidatePage(query) is { } invalid) return invalid;
            var page = TenantAdministrationRepository.Users(Orm(c), query);
            return ApiContract.Page(page.Items, query);
        })
            .WithMetadata(TenancySpecs.ListPlatformUsers, new ConsoleKit.Tenancy.PermissionResourceMetadata("platform", "platform-admin", "@platform-admin"));
        // 创建租户并指定所有者账号。
        platform.MapPost("/tenants", (HttpContext h, NewTenant input) =>
        {
            string slug = (input.Slug ?? "").Trim();
            string name = (input.Name ?? "").Trim();
            if (!Regex.IsMatch(slug, "^[a-z0-9][a-z0-9-]{0,39}$") || name.Length is < 1 or > 120)
                return Bad("租户标识只能包含小写字母、数字和短横线，名称长度为 1–120。", "tenancy.invalid_tenant_id_or_name");
            string email = (input.OwnerEmail ?? "").Trim();
            if (email.Length > 254 || !MailAddress.TryCreate(email, out var address) || address.Address != email)
                return Bad("请输入有效的所有者邮箱。", "tenancy.invalid_owner_email");
            if (input.MaxMembers is < 1 or > 100000 || input.ExpiresAt is <= 0 or > 253402300799L || (input.ExpiresAt is long elapsed && elapsed <= Now()))
                return Bad("套餐标识、成员上限或到期时间不符合格式。", "tenancy.invalid_plan_fields");
            using var c = db.Open(); using var tx = c.BeginTransaction();
            Store.Lock(c, tx, "platform:admins");
            if (PlatformGate(c, tx, h, true) is IResult denied) return denied;
            var owner = By(c, tx, email, true);
            var mfaRequired = IsMfaRequired(c, tx);
            if (owner is null)
                return mfaRequired
                    ? Bad("请指定已开启双因素验证的现有账号。", "tenancy.owner_mfa_required")
                    : Bad("指定的负责人账号不存在。", "tenancy.owner_account_not_found");
            if (mfaRequired && !Enrolled(c, tx, owner.Id)) return Bad("请指定已开启双因素验证的现有账号。", "tenancy.owner_mfa_required");
            Store.Lock(c, tx, "tenant:" + slug);
            var orm = Orm(c, tx);
            if (TenantAdministrationRepository.Exists(orm, slug)) return ApiContract.Error(409, "该租户标识已被使用。", "tenancy.tenant_id_exists");
            var (plan, planError) = TenantLifecycle.ResolvePlan(c, tx, input.Plan, input.MaxMembers, input.ExpiresAt, defaultPackageMaxOnCreate: true);
            if (planError is not null) return planError;
            TenantAdministrationRepository.Create(orm, slug, name);
            TenantLifecycle.InitializeActive(c, tx, slug, plan!.Name, plan.MaxMembers, plan.ExpiresAt);
            if (plan.Package is { } pkg) TenantPackageRepository.BindTenant(c, tx, pkg.Id, slug, Now());
            TenantAccessRepository.AddMember(orm, slug, owner.Id, 1);
            TenantPackageRepository.InitializeDefaultOrgAndRoles(c, tx, slug, name, owner.Id);
            AuditContract.Track(c, tx, slug, UserId(h), "platform.tenant_created", slug, null, new { name, active = true, owner = owner.Email, plan = plan.Name, maxMembers = plan.MaxMembers, expiresAt = plan.ExpiresAt });
            tx.Commit();
            return Results.Created("/api/platform/tenants", new { id = slug });
        })
            .WithMetadata(TenancySpecs.CreateTenant, new ConsoleKit.Tenancy.PermissionResourceMetadata("platform", "platform-admin", "@platform-admin", "@mfa-recent"));
        // 修改平台租户的名称和启用状态。
        platform.MapPut("/tenants/{tenant}", (HttpContext h, string tenant, EditTenant input) =>
        {
            using var c = db.Open(); using var tx = c.BeginTransaction();
            Store.Lock(c, tx, "platform:admins");
            if (PlatformGate(c, tx, h, true) is IResult denied) return denied;
            var name = (input.Name ?? "").Trim();
            if (name.Length is < 1 or > 120 || input.Active is null) return Bad("需要合法的租户名称和启用状态。", "tenancy.invalid_tenant_name_or_active");
            Store.Lock(c, tx, "tenant:" + tenant);
            var orm = Orm(c, tx);
            var previous = TenantAdministrationRepository.Find(orm, tenant);
            if (previous is null) return Results.NotFound();
            if (TenantAdministrationRepository.Archived(orm, tenant))
                return ApiContract.Error(409, "请使用恢复流程，以便保留归档审计。", "tenancy.use_restore_for_archived_tenant");
            if (input.Active.Value && !TenantLifecycle.AllowsAccess(c, tx, tenant))
                return ApiContract.Error(409, "未完成入驻或套餐已到期，不能直接启用。", "tenancy.tenant_activation_blocked");
            string oldName = previous.Name;
            bool oldActive = TenantAdministrationRepository.Enabled(orm, tenant);
            if (oldName == name && oldActive == input.Active.Value) return Results.NoContent();
            TenantAdministrationRepository.Rename(orm, tenant, name);
            TnOrm.SetTenantEnabled(orm, tenant, input.Active.Value ? 1 : 0);
            var action = oldActive == input.Active.Value ? "platform.tenant_updated" : input.Active.Value ? "platform.tenant_enabled" : "platform.tenant_suspended";
            AuditContract.Track(c, tx, tenant, UserId(h), action, tenant, new { name = oldName, active = oldActive }, new { name, active = input.Active.Value });
            tx.Commit();
            return Results.NoContent();
        })
            .WithMetadata(TenancySpecs.UpdateTenant, new ConsoleKit.Tenancy.PermissionResourceMetadata("platform", "platform-admin", "@platform-admin", "@mfa-recent"));
        // 平台管理员一键代登指定租户的管理员（方案 A：强制近期 MFA + 30 分钟独立代登会话 + 强审计）。
        platform.MapPost("/tenants/{tenant}/impersonate-admin", async (HttpContext h, string tenant) =>
        {
            var actorId = UserId(h); var actorEmail = h.User.FindFirstValue(ClaimTypes.Email) ?? "";
            if (h.User.FindFirstValue("impersonated_by") is not null) return ApiContract.Error(409, "已在代登状态中，请先退出当前代登会话。", "tenancy.already_impersonating");
            ConsoleKit.Identity.Account? target;
            using (var c = db.Open()) using (var tx = c.BeginTransaction())
            {
                if (PlatformGate(c, tx, h, true) is IResult denied) return denied;
                var ownerId = TenantPackageRepository.FindFirstActiveOwner(c, tx, tenant);
                if (ownerId is null) return ApiContract.Error(404, "该租户下没有已启用的管理员账号。", "tenancy.no_active_admin_for_impersonation");
                target = By(c, tx, ownerId);
                if (target is null) return Results.NotFound();
                AuditContract.Track(c, tx, tenant, actorId, "platform.tenant_impersonate_started", ownerId, null, new { actor = actorEmail, target = target.Email });
                tx.Commit();
            }
            await TenancyEnhancementEndpoints.SignInImpersonated(h, target!, actorId, actorEmail);
            return Results.Ok(new { email = target!.Email, impersonatedBy = actorEmail });
        })
            .WithMetadata(TenancySpecs.ImpersonateTenantAdmin, new ConsoleKit.Tenancy.PermissionResourceMetadata("platform", "platform-admin", "@platform-admin", "@mfa-recent"));

        var ownership = app.MapGroup("/api/t/{tenant}/ownership").RequireAuthorization();
        // 返回当前所有者与可供转移的候选成员。
        ownership.MapGet("", (HttpContext h, string tenant, [AsParameters] PageQuery page) =>
        {
            using var c = db.Open();
            if (TenantOwner(c, null, h, tenant) is IResult denied) return denied;
            if (ApiContract.ValidatePage(page) is { } invalid) return invalid;
            var orm = Orm(c);
            var current = UserId(h);
            var rows = TenantAdministrationRepository.OwnerCandidates(orm, tenant, current, page);
            return ApiContract.Page(rows, page, new { current });
        })
            .WithMetadata(TenancySpecs.GetTenantOwners, new ConsoleKit.Tenancy.PermissionResourceMetadata("ownership", "tenant-owner", "@tenant-owner"));
        // 在权限和近期 MFA 检查通过后转移租户所有权。
        ownership.MapPost("", (HttpContext h, string tenant, TransferInput data) =>
        {
            string current = UserId(h), target = (data.MemberId ?? "").Trim();
            if (!TenantOwnership.CanNominate(current, target)) return Bad("请选择当前租户的另一位成员。", "tenancy.select_another_member");
            using var c = db.Open(); using var tx = c.BeginTransaction();
            Store.Lock(c, tx, "tenant:" + tenant);
            if (TenantOwner(c, tx, h, tenant, true) is IResult denied) return denied;
            var orm = Orm(c, tx);
            var candidate = TenantAccessRepository.FindMember(orm, tenant, target);
            var mfaRequired = IsMfaRequired(c, tx);
            var eligibility = TenantOwnership.Assess(candidate is not null, candidate?.Active == 1, candidate?.Owner == 1,
                !mfaRequired || Enrolled(c, tx, target));
            if (eligibility == OwnershipEligibility.MemberUnavailable) return Bad("请选择已启用、尚未担任所有者的本租户成员。", "tenancy.invalid_owner_successor");
            if (eligibility == OwnershipEligibility.FactorRequired) return Bad("接任者必须先开启双因素验证。", "tenancy.successor_mfa_required");
            if (TenantAdministrationRepository.ChangeOwner(orm, tenant, target, 0, 1) != 1)
                return ApiContract.Error(409, "接任者状态已发生变更，请刷新后再试。", "tenancy.successor_state_changed");
            if (TenantAdministrationRepository.ChangeOwner(orm, tenant, current, 1, 0) != 1)
                return ApiContract.Error(409, "所有者已发生变更，请刷新后再试。", "tenancy.owner_changed");
            AuditContract.Track(c, tx, tenant, current, "tenant.ownership_transferred", target,
                new { owner = By(c, tx, current)!.Email }, new { owner = By(c, tx, target)!.Email });
            tx.Commit();
            return Results.NoContent();
        })
            .WithMetadata(TenancySpecs.TransferOwnership, new ConsoleKit.Tenancy.PermissionResourceMetadata("ownership", "tenant-owner", "@tenant-owner", "@mfa-recent"));
    }

    /// <summary>核验平台管理员及可选近期 MFA 要求，授权通过时返回 null。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">可选的现有事务；为空时在当前连接上直接执行。</param>
    /// <param name="h">当前 HTTP 请求的身份、请求数据和响应上下文。</param>
    /// <param name="fresh">是否要求近期完成 MFA 或是否正在新增记录，按操作确定。</param>
    /// <returns>通过授权时为 null；失败时返回应直接发给调用方的 HTTP 响应。</returns>
    internal static IResult? PlatformGate(DbConnection c, DbTransaction? tx, HttpContext h, bool fresh = false)
    {
        if (!PlatformAdmin(c, tx, UserId(h))) return Results.StatusCode(403);
        if (!IsMfaRequired(c, tx)) return null;
        if (!Verified(h) || !Enrolled(c, tx, UserId(h))) return Challenge(Enrolled(c, tx, UserId(h)));
        return fresh && !Fresh(h) ? RecentRequired() : null;
    }
    /// <summary>核验目标租户的当前所有者及可选近期 MFA 要求，通过时返回 null。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">可选的现有事务；为空时在当前连接上直接执行。</param>
    /// <param name="h">当前 HTTP 请求的身份、请求数据和响应上下文。</param>
    /// <param name="tenant">路由或已校验上下文中的租户标识，限定本次数据范围。</param>
    /// <param name="fresh">是否要求近期完成 MFA 或是否正在新增记录，按操作确定。</param>
    /// <returns>通过授权时为 null；失败时返回应直接发给调用方的 HTTP 响应。</returns>
    static IResult? TenantOwner(DbConnection c, DbTransaction? tx, HttpContext h, string tenant, bool fresh = false)
    {
        var g = Gate(c, tx, tenant, UserId(h));
        if (g is null) return Results.NotFound();
        if (!g.Owner) return Results.StatusCode(403);
        if (!IsMfaRequired(c, tx)) return null;
        if (!Verified(h) || !Enrolled(c, tx, g.User)) return Challenge(Enrolled(c, tx, g.User));
        return fresh && !Fresh(h) ? RecentRequired() : null;
    }
    /// <summary>构造租户管理输入错误的 HTTP 400 响应。</summary>
    /// <param name="error">操作失败原因或对外错误说明。</param>
    /// <returns>含调用方可读原因的 HTTP 400 问题响应。</returns>
    static IResult Bad(string error, string? code = null) => ApiContract.Error(400, error, code);
    /// <summary>描述创建租户的标识名称、所有者邮箱与可选套餐设置。</summary>
    /// <param name="Slug">由平台分配并用于路由的租户标识。</param>
    /// <param name="Name">对外显示名称或本次定位的键名。</param>
    /// <param name="OwnerEmail">受邀成为租户所有者的账号邮箱。</param>
    /// <param name="Plan">可选的租户套餐编码。</param>
    /// <param name="MaxMembers">可选的租户成员上限。</param>
    /// <param name="ExpiresAt">可选的绝对到期时间（Unix 秒）。</param>
    record NewTenant(string? Slug, string? Name, string? OwnerEmail, string? Plan = null, int? MaxMembers = null, long? ExpiresAt = null);
    /// <summary>描述租户名称与启用状态变更。</summary>
    /// <param name="Name">对外显示名称或本次定位的键名。</param>
    /// <param name="Active">成员、岗位或租户的启用标志。</param>
    record EditTenant(string? Name, bool? Active);
    /// <summary>描述接任所有权的成员标识。</summary>
    /// <param name="MemberId">待管理的租户成员账号标识。</param>
    record TransferInput(string? MemberId);
}
