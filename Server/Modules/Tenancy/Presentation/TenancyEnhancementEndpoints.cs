using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using ConsoleKit.Hosting;
using ConsoleKit.Identity;
using ConsoleKit.Operations;
using ConsoleKit.Realtime;
using static ConsoleKit.Hosting.EndpointTransactions;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Tenancy;

// 提供角色分组、角色联动成员批量维护，以及成员多部门、主管、回收站、高级查询方案、重置密码与受控代登端点。
static class TenancyEnhancementEndpoints
{
    internal static void Map(WebApplication app, Store store)
    {
        var hasher = new PasswordHasher<string>();
        var group = app.MapGroup("/api/t/{tenant}").RequireAuthorization().WithTags("Tenancy Enhanced");

        // --- 角色分组与按角色联动成员 ---
        group.MapGet("/role-groups", (HttpContext h, string tenant) =>
            With(h, tenant, (c, _, _) =>
                TypedResults.Ok(new TenancySpecs.RoleGroupList([.. TenancyEnhancementRepository.ListRoleGroups(c, tenant)])),
                store))
            .WithMetadata(TenancySpecs.ListRoleGroups, new PermissionResourceMetadata("roles", "tenant-permission", "roles:read"));

        group.MapGet("/roles/all", (HttpContext h, string tenant) =>
            With(h, tenant, (c, _, _) =>
                TypedResults.Ok(new IdNameList([.. TenancyEnhancementRepository.ListAllRoles(c, tenant)])),
                store))
            .WithMetadata(TenancySpecs.ListAllRoles, new PermissionResourceMetadata("roles", "tenant-permission", "roles:read"));

        group.MapPost("/role-groups", (HttpContext h, string tenant, RoleGroupInput input) =>
        {
            var name = (input.Name ?? "").Trim();
            if (name.Length is < 1 or > 80) return Bad("角色分组名称应为 1–80 个字符。", "tenancy.invalid_role_group_name");
            return WithWrite(h, tenant, (c, tx, a) =>
            {
                var row = new RoleGroupRow { Tenant = tenant, Id = Key(), Name = name, SortOrder = input.SortOrder ?? 0 };
                TenancyEnhancementRepository.CreateRoleGroup(c, tx, row);
                Audit(c, tx, tenant, a.User, "role_group.created", row.Id);
                return TypedResults.Created($"/api/t/{tenant}/role-groups/{row.Id}", new IdResult(row.Id));
            }, store, lockScope: "roles");
        }).WithMetadata(TenancySpecs.CreateRoleGroup, new PermissionResourceMetadata("roles", "tenant-permission", "roles:write"));

        group.MapPut("/role-groups/{id}", (HttpContext h, string tenant, string id, RoleGroupInput input) =>
        {
            var name = (input.Name ?? "").Trim();
            if (name.Length is < 1 or > 80) return Bad("角色分组名称应为 1–80 个字符。", "tenancy.invalid_role_group_name");
            return WithWrite(h, tenant, (c, tx, a) =>
            {
                if (!TenancyEnhancementRepository.UpdateRoleGroup(c, tx, tenant, id, name, input.SortOrder ?? 0))
                    return Results.NotFound();
                Audit(c, tx, tenant, a.User, "role_group.updated", id);
                return Results.NoContent();
            }, store, lockScope: "roles");
        }).WithMetadata(TenancySpecs.UpdateRoleGroup, new PermissionResourceMetadata("roles", "tenant-permission", "roles:write"));

        group.MapDelete("/role-groups/{id}", (HttpContext h, string tenant, string id) =>
            WithWrite(h, tenant, (c, tx, a) =>
            {
                if (!TenancyEnhancementRepository.DeleteRoleGroup(c, tx, tenant, id)) return Results.NotFound();
                Audit(c, tx, tenant, a.User, "role_group.deleted", id);
                return Results.NoContent();
            }, store, lockScope: "roles"))
            .WithMetadata(TenancySpecs.DeleteRoleGroup, new PermissionResourceMetadata("roles", "tenant-permission", "roles:write"));

        group.MapPut("/roles/{id}/group", (HttpContext h, string tenant, string id, AssignRoleGroupInput input) =>
            WithWrite(h, tenant, (c, tx, a) =>
            {
                TenancyEnhancementRepository.AssignRoleGroup(c, tx, tenant, id, input.GroupId);
                Audit(c, tx, tenant, a.User, "role.group_assigned", id);
                return Results.NoContent();
            }, store, lockScope: "roles"))
            .WithMetadata(TenancySpecs.AssignRoleGroup, new PermissionResourceMetadata("roles", "tenant-permission", "roles:write"));

        group.MapGet("/roles/{id}/members", (HttpContext h, string tenant, string id, [AsParameters] PageQuery query) =>
            With(h, tenant, (c, _, _) =>
            {
                if (ApiContract.ValidatePage(query) is { } invalid) return invalid;
                var items = TenancyEnhancementRepository.ListRoleMembers(c, tenant, id, query);
                return ApiContract.Page(items, query);
            }, store))
            .WithMetadata(TenancySpecs.ListRoleMembers, new PermissionResourceMetadata("roles", "tenant-permission", "roles:read"));

        group.MapPost("/roles/{id}/members/batch-add", (HttpContext h, string tenant, string id, BatchUsersInput input) =>
        {
            var ids = (input.UserIds ?? []).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().ToArray();
            if (ids.Length == 0) return Bad("请至少选择一名成员。", "tenancy.select_at_least_one_member");
            return WithWrite(h, tenant, (c, tx, a) =>
            {
                var count = TenancyEnhancementRepository.BatchAddRoleMembers(c, tx, tenant, id, ids);
                AuditContract.Track(c, tx, tenant, a.User, "role.members_added", id, null, new { count, userIds = ids });
                return TypedResults.Ok(new CountResult(count));
            }, store, lockScope: "roles");
        }).WithMetadata(TenancySpecs.BatchAddRoleMembers, new PermissionResourceMetadata("roles", "tenant-permission", "roles:write"));

        group.MapPost("/roles/{id}/members/batch-remove", (HttpContext h, string tenant, string id, BatchUsersInput input) =>
        {
            var ids = (input.UserIds ?? []).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().ToArray();
            if (ids.Length == 0) return Bad("请至少选择一名成员。", "tenancy.select_at_least_one_member");
            return WithWrite(h, tenant, (c, tx, a) =>
            {
                var count = TenancyEnhancementRepository.BatchRemoveRoleMembers(c, tx, tenant, id, ids);
                AuditContract.Track(c, tx, tenant, a.User, "role.members_removed", id, null, new { count, userIds = ids });
                return TypedResults.Ok(new CountResult(count));
            }, store, lockScope: "roles");
        }).WithMetadata(TenancySpecs.BatchRemoveRoleMembers, new PermissionResourceMetadata("roles", "tenant-permission", "roles:write"));

        group.MapGet("/members/all", (HttpContext h, string tenant) =>
            With(h, tenant, (c, _, _) =>
                TypedResults.Ok(new TenancySpecs.MemberOptionList([.. TenancyEnhancementRepository.ListAllMembers(c, tenant)])),
                store))
            .WithMetadata(TenancySpecs.ListAllMembers, new PermissionResourceMetadata("members", "tenant-permission", "members:read"));

        // --- 成员增强查询（按部门联动、在线状态、主管、回收站） ---
        group.MapGet("/members/enhanced", (HttpContext h, string tenant, string? departmentId, string? roleId, bool? active, bool? managerOnly, bool? recycled, ITenantPresenceReader presence, [AsParameters] PageQuery query) =>
            With(h, tenant, (c, _, _) =>
            {
                if (ApiContract.ValidatePage(query) is { } invalid) return invalid;
                var onlineUsers = presence.ActiveUserIds(tenant);
                var items = TenancyEnhancementRepository.ListEnhancedMembers(c, tenant, departmentId, roleId, active, managerOnly, recycled == true, onlineUsers, query);
                return ApiContract.Page(items, query);
            }, store))
            .WithMetadata(TenancySpecs.ListEnhancedMembers, new PermissionResourceMetadata("members", "tenant-permission", "members:read"));

        group.MapPut("/members/{id}/departments", (HttpContext h, string tenant, string id, MemberDepartmentsInput input) =>
            WithWrite(h, tenant, (c, tx, a) =>
            {
                var depts = (input.DepartmentIds ?? []).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().ToArray();
                var orm = Orm(c, tx);
                foreach (var d in depts)
                    if (!MembershipRepository.HasDepartment(orm, tenant, d)) return Bad("所选部门不属于当前租户。", "tenancy.department_not_in_tenant");
                TenancyEnhancementRepository.SetMemberDepartments(c, tx, tenant, id, depts, input.PrimaryDepartmentId);
                AuditContract.Track(c, tx, tenant, a.User, "member.departments_updated", id, null, new { departments = depts });
                return Results.NoContent();
            }, store, lockScope: "members"))
            .WithMetadata(TenancySpecs.SetMemberDepartments, new PermissionResourceMetadata("members", "tenant-permission", "members:write"));

        group.MapPut("/members/{id}/manager", (HttpContext h, string tenant, string id, ManagerFlagInput input) =>
            WithWrite(h, tenant, (c, tx, a) =>
            {
                TenancyEnhancementRepository.SetMemberManager(c, tx, tenant, id, input.IsManager);
                AuditContract.Track(c, tx, tenant, a.User, input.IsManager ? "member.manager_set" : "member.manager_unset", id, null, new { isManager = input.IsManager });
                return Results.NoContent();
            }, store, lockScope: "members"))
            .WithMetadata(TenancySpecs.SetMemberManager, new PermissionResourceMetadata("members", "tenant-permission", "members:write"));

        group.MapPost("/members/transfer-department", (HttpContext h, string tenant, TransferDepartmentInput input) =>
        {
            var ids = (input.UserIds ?? []).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().ToArray();
            var target = (input.TargetDepartmentId ?? "").Trim();
            if (ids.Length == 0 || target.Length == 0) return Bad("请选择待转移成员和目标部门。", "tenancy.select_members_and_target_department");
            return WithWrite(h, tenant, (c, tx, a) =>
            {
                if (!MembershipRepository.HasDepartment(Orm(c, tx), tenant, target)) return Bad("目标部门不属于当前租户。", "tenancy.department_not_in_tenant");
                var count = TenancyEnhancementRepository.TransferDepartment(c, tx, tenant, ids, target);
                AuditContract.Track(c, tx, tenant, a.User, "member.department_transferred", target, null, new { count, userIds = ids });
                return TypedResults.Ok(new CountResult(count));
            }, store, lockScope: "members");
        }).WithMetadata(TenancySpecs.TransferMembersDepartment, new PermissionResourceMetadata("members", "tenant-permission", "members:write"));

        group.MapPost("/members/{id}/recycle", (HttpContext h, string tenant, string id) =>
            WithWrite(h, tenant, (c, tx, a) =>
            {
                if (!TenancyEnhancementRepository.RecycleMember(c, tx, tenant, id, Now())) return Results.NotFound();
                Audit(c, tx, tenant, a.User, "member.recycled", id);
                return Results.NoContent();
            }, store, lockScope: "members"))
            .WithMetadata(TenancySpecs.RecycleMember, new PermissionResourceMetadata("members", "tenant-permission", "members:write"));

        group.MapPost("/members/{id}/restore", (HttpContext h, string tenant, string id) =>
            WithWrite(h, tenant, (c, tx, a) =>
            {
                if (!TenancyEnhancementRepository.RestoreMember(c, tx, tenant, id)) return Results.NotFound();
                Audit(c, tx, tenant, a.User, "member.restored", id);
                return Results.NoContent();
            }, store, lockScope: "members"))
            .WithMetadata(TenancySpecs.RestoreMember, new PermissionResourceMetadata("members", "tenant-permission", "members:write"));

        group.MapDelete("/members/{id}/purge", (HttpContext h, string tenant, string id) =>
            WithWrite(h, tenant, (c, tx, a) =>
            {
                if (!TenancyEnhancementRepository.PurgeMember(c, tx, tenant, id)) return Results.NotFound();
                Audit(c, tx, tenant, a.User, "member.purged", id);
                return Results.NoContent();
            }, store, lockScope: "members"))
            .WithMetadata(TenancySpecs.PurgeMember, new PermissionResourceMetadata("members", "tenant-owner", "@tenant-owner"));

        // 管理员重置指定成员密码（需要租户所有者 + 近期 MFA）
        group.MapPost("/members/{id}/reset-password", (HttpContext h, string tenant, string id, AdminResetPasswordInput input) =>
        {
            var min = PasswordMin(store.Settings);
            var max = PasswordMax(store.Settings);
            if (!Password(input.NewPassword, store.Settings))
                return Bad($"新密码长度须为 {min}–{max} 位。", "tenancy.invalid_new_password", new Dictionary<string, object?> { ["min"] = min, ["max"] = max });
            return WithWrite(h, tenant, (c, tx, a) =>
            {
                var member = TenantAccessRepository.FindMember(Orm(c, tx), tenant, id);
                if (member is null || member.Owner == 1) return Results.NotFound();
                var target = By(c, tx, id);
                if (target is null) return Results.NotFound();
                Lock(c, tx, "account:" + id);
                ReplacePassword(c, tx, id, hasher.HashPassword(target.Email, input.NewPassword!));
                RevokeAllSessions(c, tx, id);
                Audit(c, tx, tenant, a.User, "member.password_reset", id);
                return Results.NoContent();
            }, store, lockScope: "members");
        }).WithMetadata(TenancySpecs.AdminResetMemberPassword, new PermissionResourceMetadata("members", "tenant-owner", "@tenant-owner", "@mfa-recent"));

        // 高级查询方案保存/读取/删除
        group.MapGet("/saved-queries", (HttpContext h, string tenant, string? scope) =>
            With(h, tenant, (c, _, a) =>
                TypedResults.Ok(new TenancySpecs.SavedQueryList([.. TenancyEnhancementRepository.ListSavedQueries(c, tenant, a.User, scope)])),
                store))
            .WithMetadata(TenancySpecs.ListSavedQueries, new PermissionResourceMetadata("members", "tenant-member", "@tenant-member"));

        group.MapPost("/saved-queries", (HttpContext h, string tenant, SavedQueryInput input) =>
        {
            var name = (input.Name ?? "").Trim();
            var scope = (input.Scope ?? "members").Trim();
            if (name.Length is < 1 or > 80) return Bad("查询方案名称应为 1–80 个字符。", "tenancy.invalid_saved_query_name");
            return WithWrite(h, tenant, (c, tx, a) =>
            {
                var row = new SavedQueryRow { Tenant = tenant, User = a.User, Id = Key(), Scope = scope, Name = name, FiltersJson = input.FiltersJson ?? "{}", CreatedAt = Now() };
                TenancyEnhancementRepository.SaveQuery(c, tx, row);
                return TypedResults.Created($"/api/t/{tenant}/saved-queries/{row.Id}", new IdResult(row.Id));
            }, store, lockScope: "saved-queries");
        }).WithMetadata(TenancySpecs.CreateSavedQuery, new PermissionResourceMetadata("members", "tenant-member", "@tenant-member"));

        group.MapDelete("/saved-queries/{id}", (HttpContext h, string tenant, string id) =>
            WithWrite(h, tenant, (c, tx, a) =>
                TenancyEnhancementRepository.DeleteSavedQuery(c, tx, tenant, a.User, id) ? Results.NoContent() : Results.NotFound(),
                store, lockScope: "saved-queries"))
            .WithMetadata(TenancySpecs.DeleteSavedQuery, new PermissionResourceMetadata("members", "tenant-member", "@tenant-member"));

        // --- 一键登录指定用户（方案 A：强制近期 MFA + 30 分钟独立受限代登会话 + 强审计 + 退出代登） ---
        group.MapPost("/members/{id}/impersonate", async (HttpContext h, string tenant, string id) =>
        {
            var actorId = Uid(h);
            var actorEmail = h.User.FindFirstValue(ClaimTypes.Email) ?? "";
            if (h.User.FindFirstValue("impersonated_by") is not null)
                return ApiContract.Error(409, "已在代登状态中，请先退出当前代登会话。", "tenancy.already_impersonating");
            Account? target;
            using (var c = store.Open()) using (var tx = c.BeginTransaction())
            {
                var a = Gate(c, tx, tenant, actorId, h);
                if (a is null) return Results.NotFound();
                if (!a.Owner && !PlatformAdmin(c, tx, actorId)) return Results.StatusCode(403);
                if (IsMfaRequired(c, tx) && !Fresh(h)) return RecentRequired();
                var member = TenantAccessRepository.FindMember(Orm(c, tx), tenant, id);
                if (member is null || member.Active == 0 || member.Owner == 1)
                    return ApiContract.Error(400, "只能代登本租户已启用的非所有者成员。", "tenancy.cannot_impersonate_target");
                target = By(c, tx, id);
                if (target is null) return Results.NotFound();
                AuditContract.Track(c, tx, tenant, actorId, "auth.impersonate_started", id, null, new { actor = actorEmail, target = target.Email });
                tx.Commit();
            }
            await SignInImpersonated(h, target!, actorId, actorEmail);
            return TypedResults.Ok(new ImpersonateResult(target!.Email, actorEmail));
        }).WithMetadata(TenancySpecs.ImpersonateMember, new PermissionResourceMetadata("members", "tenant-owner", "@tenant-owner", "@mfa-recent"));

        // 退出代登会话，恢复原管理员身份
        app.MapPost("/api/impersonate/exit", async (HttpContext h) =>
        {
            var originalId = h.User.FindFirstValue("impersonated_by");
            if (string.IsNullOrEmpty(originalId)) return ApiContract.Error(400, "当前未处于代登状态。", "tenancy.not_impersonating");
            var currentId = Uid(h);
            Account? admin;
            using (var c = store.Open()) using (var tx = c.BeginTransaction())
            {
                admin = By(c, tx, originalId);
                if (admin is null) return Results.Unauthorized();
                AuditContract.Track(c, tx, null, originalId, "auth.impersonate_ended", currentId, null, new { restored = admin.Email });
                tx.Commit();
            }
            LogoutSession(h, store);
            await h.SignInAsync(Principal(admin!));
            return TypedResults.Ok(new ImpersonateResult(admin!.Email));
        }).WithMetadata(TenancySpecs.ExitImpersonation, new PermissionResourceMetadata("identity", "cookie", "@account")).RequireAuthorization();
    }

    internal static async Task SignInImpersonated(HttpContext h, Account target, string actorId, string actorEmail)
    {
        var basePrincipal = Principal(target);
        var identity = (ClaimsIdentity)basePrincipal.Identity!;
        identity.AddClaim(new Claim("impersonated_by", actorId));
        identity.AddClaim(new Claim("impersonator_email", actorEmail));
        await h.SignInAsync(basePrincipal, new AuthenticationProperties
        {
            IsPersistent = false,
            ExpiresUtc = DateTimeOffset.UtcNow.AddMinutes(30)
        });
    }

    internal sealed record RoleGroupInput(string? Name, int? SortOrder = null);
    internal sealed record AssignRoleGroupInput(string? GroupId);
    internal sealed record BatchUsersInput(string[]? UserIds);
    internal sealed record MemberDepartmentsInput(string[]? DepartmentIds, string? PrimaryDepartmentId = null);
    internal sealed record ManagerFlagInput(bool IsManager);
    internal sealed record TransferDepartmentInput(string[]? UserIds, string? TargetDepartmentId);
    internal sealed record AdminResetPasswordInput(string? NewPassword);
    internal sealed record SavedQueryInput(string? Scope, string? Name, string? FiltersJson);
}
