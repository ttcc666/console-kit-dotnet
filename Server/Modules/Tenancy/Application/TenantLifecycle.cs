using System.Data.Common;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using ConsoleKit.Operations;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Tenancy;

// 管理租户的启用、配额、到期与归档状态，并在成员加入前核对限制。
internal static partial class TenantLifecycle
{
    /// <summary>在事务内创建租户生命周期查询所需索引。</summary>
    /// <param name="store">提供数据库连接和应用存储配置的服务。</param>
    internal static void CreateIndexes(Store store)
    {
        using var c = store.Open();
        using var tx = c.BeginTransaction();
        MigrationIndexes.ApplyTenantLifecycleIndexes(c, tx);
        tx.Commit();
    }



    /// <summary>为新租户插入启用状态的生命周期及套餐记录。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">调用方已开启的事务，数据操作在同一事务内执行。</param>
    /// <param name="tenant">路由或已校验上下文中的租户标识，限定本次数据范围。</param>
    /// <param name="plan">租户采用的套餐标识，默认为 standard。</param>
    /// <param name="maxMembers">可选的成员数量上限。</param>
    /// <param name="expiresAt">可选的到期 Unix 秒时间戳。</param>
    internal static void InitializeActive(DbConnection c, DbTransaction tx, string tenant, string plan = "standard", int? maxMembers = null, long? expiresAt = null)
    {
        ConsoleKit.Configuration.MenuContract.InitializeTenant(c, tx, tenant);
        var now = Now();
        Orm(c, tx).Insertable(new TenantLifecycleRecord
        {
            Id = long.Parse(Key(), CultureInfo.InvariantCulture),
            Tenant = tenant,
            State = "active",
            Plan = plan,
            MaxMembers = maxMembers,
            ExpiresAt = expiresAt,
            CreatedAt = now,
            UpdatedAt = now
        }).ExecuteCommand();
    }

    /// <summary>检查目标租户是否存在有效且尚未到期的生命周期记录。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">可选的现有事务；为空时在当前连接上直接执行。</param>
    /// <param name="tenant">路由或已校验上下文中的租户标识，限定本次数据范围。</param>
    /// <returns>存在有效、未到期的启用记录时为 true。</returns>
    internal static bool AllowsAccess(DbConnection c, DbTransaction? tx, string tenant)
    {
        var now = Now();
        return Orm(c, tx).Queryable<TenantLifecycleRecord>().Any(l => l.Tenant == tenant && l.State == "active" && (l.ExpiresAt == null || l.ExpiresAt > now));
    }

    /// <summary>检查目标租户是否允许新增成员，区分不存在、停用或到期和配额不足。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">调用方已开启的事务，数据操作在同一事务内执行。</param>
    /// <param name="tenant">路由或已校验上下文中的租户标识，限定本次数据范围。</param>
    /// <returns>允许新增成员时返回 null；否则返回对应的权限、配额或不存在响应。</returns>
    internal static IResult? CheckNewMembership(DbConnection c, DbTransaction tx, string tenant)
    {
        var row = State(c, tx, tenant);
        if (row is null) return Results.NotFound();
        if (S(row, "state") != "active" || Expired(row)) return Results.StatusCode(403);
        var cap = Long(row, "max_members");
        return cap.HasValue && MemberCount(c, tx, tenant) >= cap.Value
            ? ApiContract.Error(409, "此租户的成员数已达套餐上限（含已停用成员）。", code: "tenant_member_capacity") : null;
    }

    /// <summary>在平台授权范围内读取租户套餐与生命周期详情。</summary>
    /// <param name="h">当前 HTTP 请求的身份、请求数据和响应上下文。</param>
    /// <param name="store">提供数据库连接和应用存储配置的服务。</param>
    /// <param name="tenant">路由或已校验上下文中的租户标识，限定本次数据范围。</param>
    /// <returns>操作成功时返回租户状态信息；权限或输入不满足时返回对应错误。</returns>
    static IResult Read(HttpContext h, Store store, string tenant)
    {
        using var c = store.Open();
        if (TenantAdministration.PlatformGate(c, null, h) is { } denied) return denied;
        var row = Find(c, null, tenant);
        return row is null ? Results.NotFound() : Results.Ok(Details(row));
    }

    /// <summary>在平台及租户锁内校验并更新套餐、配额和到期时间。</summary>
    /// <param name="h">当前 HTTP 请求的身份、请求数据和响应上下文。</param>
    /// <param name="store">提供数据库连接和应用存储配置的服务。</param>
    /// <param name="tenant">路由或已校验上下文中的租户标识，限定本次数据范围。</param>
    /// <param name="input">调用方提交的待处理数据。</param>
    /// <param name="ids">用于分配业务标识的 Snowflake 生成器。</param>
    /// <returns>操作成功时返回租户状态信息；权限或输入不满足时返回对应错误。</returns>
    static IResult SetPlan(HttpContext h, Store store, string tenant, PlanInput input, SnowflakeId ids)
    {
        if (input.MaxMembers is < 1 or > 100000 || input.ExpiresAt is <= 0 or > 253402300799L) return InvalidPlan();
        using var c = store.Open(); using var tx = c.BeginTransaction();
        Lock(c, tx, "platform:admins");
        if (TenantAdministration.PlatformGate(c, tx, h, true) is { } denied) return denied;
        Lock(c, tx, "tenant:" + tenant);
        var row = Find(c, tx, tenant);
        if (row is null) return Results.NotFound();
        if (S(row, "state") == "archived") return Conflict("归档租户恢复后才可修改套餐。", "tenancy.archived_tenant_plan_locked");
        var (plan, planError) = ResolvePlan(c, tx, input.Plan, input.MaxMembers, input.ExpiresAt);
        if (planError is not null) return planError;
        if (plan!.MaxMembers is int cap && N(row, "member_count") > cap)
            return Conflict("套餐上限不得低于现有成员数（含已停用成员）。", "tenancy.plan_below_member_count");
        var now = Now();
        var db = Orm(c, tx);
        db.Updateable<TenantLifecycleRecord>().SetColumns(l => new TenantLifecycleRecord
        {
            Plan = plan.Name,
            MaxMembers = plan.MaxMembers,
            ExpiresAt = plan.ExpiresAt,
            UpdatedAt = now
        }).Where(l => l.Tenant == tenant).ExecuteCommand();
        if (plan.Package is { } pkg) TenantPackageRepository.BindTenant(c, tx, pkg.Id, tenant, now);
        else TenantPackageRepository.UnbindTenant(c, tx, tenant);
        AuditContract.Track(c, tx, tenant, Uid(h), "platform.tenant_plan_updated", tenant,
            new { plan = Str(row, "plan"), maxMembers = Long(row, "max_members"), expiresAt = Long(row, "expires_at") },
            new { name = plan.Name, maxMembers = plan.MaxMembers, expiresAt = plan.ExpiresAt });
        var result = Details(Find(c, tx, tenant)!);
        tx.Commit(); return Results.Ok(result);
    }

    /// <summary>要求确认标识匹配，并在授权事务中归档租户与记录审计事件。</summary>
    /// <param name="h">当前 HTTP 请求的身份、请求数据和响应上下文。</param>
    /// <param name="store">提供数据库连接和应用存储配置的服务。</param>
    /// <param name="tenant">路由或已校验上下文中的租户标识，限定本次数据范围。</param>
    /// <param name="input">调用方提交的待处理数据。</param>
    /// <param name="ids">用于分配业务标识的 Snowflake 生成器。</param>
    /// <returns>操作成功时返回租户状态信息；权限或输入不满足时返回对应错误。</returns>
    static IResult Archive(HttpContext h, Store store, string tenant, ConfirmationInput input, SnowflakeId ids)
    {
        if (input.Confirmation != tenant) return Fail("请输入租户标识以确认归档。");
        using var c = store.Open(); using var tx = c.BeginTransaction();
        Lock(c, tx, "platform:admins");
        if (TenantAdministration.PlatformGate(c, tx, h, true) is { } denied) return denied;
        Lock(c, tx, "tenant:" + tenant);
        var row = Find(c, tx, tenant);
        if (row is null) return Results.NotFound();
        var prior = Str(row, "state") ?? "active";
        if (prior == "archived") return Results.NoContent();
        var now = Now();
        var db = Orm(c, tx);
        var resume = (int)N(row, "active");
        db.Updateable<TenantLifecycleRecord>().SetColumns(l => new TenantLifecycleRecord
        {
            State = "archived",
            ArchivedAt = now,
            ArchivedFrom = prior,
            ResumeEnabled = resume,
            InviteDigest = null,
            InviteExpiresAt = null,
            UpdatedAt = now
        }).Where(l => l.Tenant == tenant).ExecuteCommand();
        TnOrm.SetTenantEnabled(db, tenant, 0);
        db.Updateable<TnInvitation>().SetColumns(i => new TnInvitation { Status = "revoked", Closed = now })
            .Where(i => i.Tenant == tenant && i.Status == "pending" && i.Expires > now).ExecuteCommand();
        RemoveInviteTokens(c, tx, tenant);
        AuditContract.Track(c, tx, tenant, Uid(h), "platform.tenant_archived", tenant, new { state = prior, active = N(row, "active") == 1 }, new { state = "archived", active = false });
        tx.Commit(); return Results.NoContent();
    }

    /// <summary>在显式确认与平台授权通过后恢复已归档租户。</summary>
    /// <param name="h">当前 HTTP 请求的身份、请求数据和响应上下文。</param>
    /// <param name="store">提供数据库连接和应用存储配置的服务。</param>
    /// <param name="tenant">路由或已校验上下文中的租户标识，限定本次数据范围。</param>
    /// <param name="input">调用方提交的待处理数据。</param>
    /// <returns>操作成功时返回租户状态信息；权限或输入不满足时返回对应错误。</returns>
    static IResult Restore(HttpContext h, Store store, string tenant, ConfirmationInput input)
    {
        if (input.Confirmation != tenant) return Fail("请输入租户标识以确认恢复。");
        using var c = store.Open(); using var tx = c.BeginTransaction();
        Lock(c, tx, "platform:admins");
        if (TenantAdministration.PlatformGate(c, tx, h, true) is { } denied) return denied;
        Lock(c, tx, "tenant:" + tenant);
        var row = State(c, tx, tenant);
        if (row is null || S(row, "state") != "archived") return Results.NotFound();
        var previous = Str(row, "archived_from") switch { "invited" => "invited", "claimed" => "claimed", _ => "active" };
        var enabled = previous == "active" && N(row, "resume_enabled") == 1 ? 1 : 0;
        var db = Orm(c, tx);
        var now = Now();
        db.Updateable<TenantLifecycleRecord>().SetColumns(l => new TenantLifecycleRecord
        {
            State = previous,
            ArchivedAt = null,
            ArchivedFrom = null,
            ResumeEnabled = null,
            UpdatedAt = now
        }).Where(l => l.Tenant == tenant).ExecuteCommand();
        TnOrm.SetTenantEnabled(db, tenant, enabled);
        AuditContract.Track(c, tx, tenant, Uid(h), "platform.tenant_restored", tenant, new { state = "archived", active = false }, new { state = previous, active = enabled == 1 && !Expired(row) });
        tx.Commit(); return Results.NoContent();
    }

    /// <summary>在受限平台操作中导出指定租户的数据，限制结果规模并记录审计。</summary>
    /// <param name="h">当前 HTTP 请求的身份、请求数据和响应上下文。</param>
    /// <param name="store">提供数据库连接和应用存储配置的服务。</param>
    /// <param name="tenant">路由或已校验上下文中的租户标识，限定本次数据范围。</param>
    /// <returns>经过授权和范围限制的租户导出响应，或拒绝导出的错误。</returns>
    static IResult Export(HttpContext h, Store store, string tenant)
    {
        using var c = store.Open(); using var tx = c.BeginTransaction();
        Lock(c, tx, "platform:admins");
        if (TenantAdministration.PlatformGate(c, tx, h, true) is { } denied) return denied;
        Lock(c, tx, "tenant:" + tenant);
        var info = Find(c, tx, tenant);
        if (info is null) return Results.NotFound();
        // A metadata export, not a backup: no account email, settings values, tokens,
        // secrets, audit payloads, or file contents are selected.
        var db = Orm(c, tx);
        var members = db.Queryable<TnMember>().Where(m => m.Tenant == tenant).OrderBy(m => m.User).Take(5001)
            .Select(m => new { account_id = m.User, owner = m.Owner, active = m.Active, department = m.Department }).ToList();
        var roles = db.Queryable<TnRole>().Where(r => r.Tenant == tenant).OrderBy(r => r.Id).Take(5001)
            .Select(r => new { id = r.Id, name = r.Name, grants = r.Grants }).ToList();
        var assignments = db.Queryable<TnMemberRole>().Where(r => r.Tenant == tenant).OrderBy(r => r.User).OrderBy(r => r.Role)
            .Take(5001).Select(r => new { account_id = r.User, role_id = r.Role }).ToList();
        var roleMenus = db.Queryable<TnRoleMenuNode>().Where(n => n.Tenant == tenant).OrderBy(n => n.Role).OrderBy(n => n.NodeId)
            .Take(5001).Select(n => new { role_id = n.Role, node_id = n.NodeId }).ToList();
        var departments = db.Queryable<TnDepartment>().Where(r => r.Tenant == tenant).OrderBy(r => r.Id)
            .Take(5001).Select(r => new { id = r.Id, name = r.Name }).ToList();
        var positions = db.Queryable<TnPosition>().Where(p => p.Tenant == tenant).OrderBy(p => p.Id).Take(5001)
            .Select(p => new { id = p.Id, code = p.Code, name = p.Name, active = p.Active }).ToList();
        var bindings = db.Queryable<TnMemberPosition>().Where(p => p.Tenant == tenant).OrderBy(p => p.User).OrderBy(p => p.Position)
            .Take(5001).Select(p => new { account_id = p.User, position_id = p.Position }).ToList();
        var config = ConsoleKit.Configuration.ConfigurationExchange.ConfigKeys(c, tx, tenant, 5001);
        Audit(c, tx, tenant, Uid(h), "platform.tenant_metadata_exported", tenant);
        tx.Commit();
        var result = new
        {
            schema = "consolekit.tenant-metadata.v1",
            tenant = Details(info),
            truncated = new[] { members.Count, roles.Count, assignments.Count, roleMenus.Count, departments.Count, positions.Count, bindings.Count, config.Count }.Any(x => x > 5000),
            members = members.Take(5000),
            roles = roles.Take(5000),
            roleBindings = assignments.Take(5000),
            roleMenuBindings = roleMenus.Take(5000),
            departments = departments.Take(5000),
            positions = positions.Take(5000),
            positionBindings = bindings.Take(5000),
            configurationKeys = config.Take(5000)
        };
        return Results.File(JsonSerializer.SerializeToUtf8Bytes(result, new JsonSerializerOptions(JsonSerializerDefaults.Web)),
            "application/json", "tenant-metadata.json");
    }

    /// <summary>读取指定租户的生命周期持久化行并投影为命名字段。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">可选的现有事务；为空时在当前连接上直接执行。</param>
    /// <param name="tenant">路由或已校验上下文中的租户标识，限定本次数据范围。</param>
    /// <returns>与目标租户或摘要匹配的字段映射；未找到时返回 null。</returns>
    static Dictionary<string, object?>? State(DbConnection c, DbTransaction? tx, string tenant)
        => ToRow(Orm(c, tx).Queryable<TenantLifecycleRecord>().Where(l => l.Tenant == tenant).First());
    /// <summary>将生命周期实体转换为供读写流程使用的字段映射，空实体返回 null。</summary>
    /// <param name="l">可空的生命周期实体。</param>
    /// <returns>可供生命周期服务读取的字段集合，输入为空时为 null。</returns>
    static Dictionary<string, object?>? ToRow(TenantLifecycleRecord? l)
        => l is null ? null : TnOrm.Row(("id", l.Id), ("t", l.Tenant), ("state", l.State), ("plan", l.Plan), ("max_members", l.MaxMembers),
            ("expires_at", l.ExpiresAt), ("archived_at", l.ArchivedAt), ("archived_from", l.ArchivedFrom), ("resume_enabled", l.ResumeEnabled),
            ("owner_email", l.OwnerEmail), ("invite_digest", l.InviteDigest), ("invite_expires_at", l.InviteExpiresAt), ("claimed_by", l.ClaimedBy));
    /// <summary>组合租户基础资料、平台启用标志及生命周期记录。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">可选的现有事务；为空时在当前连接上直接执行。</param>
    /// <param name="tenant">路由或已校验上下文中的租户标识，限定本次数据范围。</param>
    /// <returns>与目标租户或摘要匹配的字段映射；未找到时返回 null。</returns>
    static Dictionary<string, object?>? Find(DbConnection c, DbTransaction? tx, string tenant)
    {
        var db = Orm(c, tx);
        var tenantInfo = db.Queryable<TnTenant>().Where(t => t.Id == tenant).First();
        if (tenantInfo is null) return null;
        var row = State(c, tx, tenant) ?? [];
        row["lifecycle_id"] = row.GetValueOrDefault("id");
        row["id"] = tenantInfo.Id;
        row["name"] = tenantInfo.Name;
        row["active"] = db.Queryable<TnPlatformTenant>().Where(p => p.Tenant == tenant).First()?.Enabled ?? 1;
        row["member_count"] = MemberCount(c, tx, tenant);
        return row;
    }
    /// <summary>查询指定租户已登记的成员数量。</summary>
    /// <param name="c">调用方已打开的数据库连接。</param>
    /// <param name="tx">可选的现有事务；为空时在当前连接上直接执行。</param>
    /// <param name="tenant">路由或已校验上下文中的租户标识，限定本次数据范围。</param>
    /// <returns>在目标租户内计算的记录数。</returns>
    static long MemberCount(DbConnection c, DbTransaction? tx, string tenant)
        => Orm(c, tx).Queryable<TnMember>().Count(m => m.Tenant == tenant);
    /// <summary>从动态行中读取可空整数字段，缺失或空值时返回 null。</summary>
    /// <param name="row">当前读取或待持久化的记录。</param>
    /// <param name="name">对外显示名称或本次定位的键名。</param>
    /// <returns>可空 64 位整数。</returns>
    static long? Long(Dictionary<string, object?> row, string name) => row.GetValueOrDefault(name) is { } v ? Convert.ToInt64(v) : null;
    /// <summary>从动态行中读取指定字符串字段，缺失或类型不符时返回 null。</summary>
    /// <param name="row">当前读取或待持久化的记录。</param>
    /// <param name="name">对外显示名称或本次定位的键名。</param>
    /// <returns>可空字段文本。</returns>
    static string? Str(Dictionary<string, object?> row, string name) => row.GetValueOrDefault(name) as string;
    /// <summary>以当前 Unix 时间判断已设置的租户到期时间是否已到达。</summary>
    /// <param name="row">当前读取或待持久化的记录。</param>
    /// <returns>设置了到期时间且该时刻已到达时为 true。</returns>
    static bool Expired(Dictionary<string, object?> row) => Long(row, "expires_at") is long ts && ts <= Now();
    /// <summary>依据归档、到期和启用标记计算对外状态并投影套餐详情。</summary>
    /// <param name="row">当前读取或待持久化的记录。</param>
    /// <returns>面向平台管理界面的生命周期详情。</returns>
    static object Details(Dictionary<string, object?> row)
    {
        var dbState = Str(row, "state") ?? "active";
        var state = dbState == "archived" ? "archived" : Expired(row) ? "expired" :
            dbState == "active" && N(row, "active") == 0 ? "suspended" : dbState;
        return new
        {
            id = Long(row, "lifecycle_id")?.ToString(CultureInfo.InvariantCulture),
            tenant = S(row, "id"),
            name = S(row, "name"),
            plan = Str(row, "plan") ?? throw new InvalidOperationException("Tenant plan is missing."),
            maxMembers = Long(row, "max_members"),
            memberCount = N(row, "member_count"),
            expiresAt = Long(row, "expires_at"),
            state,
            archivedAt = Long(row, "archived_at"),
            inviteExpiresAt = Long(row, "invite_expires_at")
        };
    }
    /// <summary>优先按租户套餐编码解析并校验状态，否则退回旧式套餐标识正则校验。</summary>
    internal static (ResolvedPlan? Plan, IResult? Error) ResolvePlan(
        DbConnection c, DbTransaction tx, string? rawPlan, int? cap, long? expiry, bool defaultPackageMaxOnCreate = false)
    {
        if (cap is < 1 or > 100000 || expiry is <= 0 or > 253402300799L) return (null, InvalidPlan());
        var trimmed = (rawPlan ?? "").Trim();
        if (trimmed.Length == 0) trimmed = "standard";
        var pkg = TenantPackageRepository.FindByCode(c, tx, trimmed);
        if (pkg is not null)
        {
            if (pkg.Enabled == 0) return (null, Fail("该租户套餐已停用，无法分配。", "tenancy.package_disabled"));
            if (pkg.Code.Length > 40) return (null, InvalidPlan());
            var effectiveCap = cap ?? (defaultPackageMaxOnCreate ? pkg.MaxMembers : null);
            if (effectiveCap is < 1 or > 100000) return (null, InvalidPlan());
            return (new(pkg.Code, effectiveCap, expiry, pkg), null);
        }
        var legacy = ValidPlan(trimmed, cap, expiry);
        return legacy is null ? (null, InvalidPlan()) : (new(legacy.Name, legacy.MaxMembers, legacy.ExpiresAt, null), null);
    }
    /// <summary>规范化套餐标识并验证容量及到期时间，参数越界时返回 null。</summary>
    /// <param name="input">调用方提交的待处理数据。</param>
    /// <param name="cap">可选的成员容量上限。</param>
    /// <param name="expiry">绝对到期时间，单位为 Unix 秒。</param>
    /// <returns>已规范化的套餐定义；名称、容量或时间越界时为 null。</returns>
    static Plan? ValidPlan(string? input, int? cap, long? expiry)
    {
        var name = (input ?? "").Trim().ToLowerInvariant();
        if (!Regex.IsMatch(name, "^[a-z0-9][a-z0-9_-]{0,39}$") || cap is < 1 or > 100000 || expiry is <= 0 or > 253402300799L) return null;
        return new(name, cap, expiry);
    }
    /// <summary>返回套餐标识、成员上限或到期时间无效的请求错误。</summary>
    /// <returns>含调用方可读原因的 HTTP 400 问题响应。</returns>
    static IResult InvalidPlan() => Fail("套餐标识、成员上限或到期时间不符合格式。", "tenancy.invalid_plan_fields");
    /// <summary>将租户生命周期输入错误转换为 400 响应。</summary>
    /// <param name="message">供调用者或最终用户阅读的错误说明。</param>
    /// <returns>含调用方可读原因的 HTTP 400 问题响应。</returns>
    static IResult Fail(string message, string? code = null, IDictionary<string, object?>? args = null)
        => ApiContract.Error(400, message, code, args: args);
    /// <summary>将租户当前状态冲突转换为 409 响应。</summary>
    /// <param name="message">供调用者或最终用户阅读的错误说明。</param>
    /// <returns>与业务状态对应的错误响应。</returns>
    static IResult Conflict(string message, string? code = null) => ApiContract.Error(409, message, code);
    /// <summary>描述校验后的套餐。</summary>
    /// <param name="Name">对外显示名称或本次定位的键名。</param>
    /// <param name="MaxMembers">租户允许的成员容量；可空时表示未设置上限。</param>
    /// <param name="ExpiresAt">绝对到期时间，单位为 Unix 秒。</param>
    record Plan(string Name, int? MaxMembers, long? ExpiresAt);
    internal sealed record ResolvedPlan(string Name, int? MaxMembers, long? ExpiresAt, TenantPackageRow? Package);
    /// <summary>描述套餐变更参数。</summary>
    /// <param name="Plan">租户采用的套餐标识。</param>
    /// <param name="MaxMembers">租户允许的成员容量；可空时表示未设置上限。</param>
    /// <param name="ExpiresAt">绝对到期时间，单位为 Unix 秒。</param>
    record PlanInput(string? Plan, int? MaxMembers, long? ExpiresAt);
    /// <summary>描述显式操作确认字段。</summary>
    /// <param name="Confirmation">操作者输入用于确认操作的租户标识。</param>
    record ConfirmationInput(string? Confirmation);
}
