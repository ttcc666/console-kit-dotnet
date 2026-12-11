using System.Data.Common;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.SignalR;
using ConsoleKit.Identity;
using ConsoleKit.Tenancy;
using ConsoleKit.Infrastructure.Persistence;
using ConsoleKit.Operations;
using SqlSugar;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Realtime;

// 组合在线连接、公告、活动日志和仪表盘统计，按调用者权限返回结果。
internal static class RealtimeUseCases
{
    /// <summary>汇总当前租户可见的活动、未读消息、公告和在线情况。</summary>
    /// <param name="store">提供应用数据库连接、事务相关配置和持久化服务。</param>
    /// <param name="h">承载本次请求、响应和已认证主体的 HTTP 上下文。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="directory">保存本进程已登记实时连接的目录。</param>
    /// <returns>当前成员可见的租户统计、仪表盘标题与时间序列。</returns>
    internal static IResult Dashboard(Store store, HttpContext h, string tenant, PresenceDirectory directory, IActivityLogService activityLog)
    {
        using var c = store.Open();
        var a = Gate(c, null, tenant, Uid(h), h);
        if (a is null) return Results.NotFound();
        var orm = TenantOrm(c, null, tenant);
        var now = DateTimeOffset.UtcNow;
        var cutoff = new DateTimeOffset(now.UtcDateTime.Date, TimeSpan.Zero).AddDays(-6).ToUnixTimeSeconds();
        // Seven bounded, index-supported day buckets avoid provider-specific date arithmetic.
        var series = !a.Owner ? null : Enumerable.Range(0, 7).Select(i =>
        {
            var from = cutoff + i * 86400L;
            var until = Math.Min(now.ToUnixTimeSeconds() + 1, from + 86400L);
            var date = DateTimeOffset.FromUnixTimeSeconds(from).ToString("yyyy-MM-dd");
            return new { date, operations = activityLog.Count(c, tenant, from, until) };
        }).ToArray();
        return Results.Ok(new
        {
            members = a.Owner ? ActiveMembers(c, tenant) : (int?)null,
            roles = a.Owner ? RoleCount(c, tenant) : (int?)null,
            online = a.Owner ? ActiveConnections(store, c, directory, tenant, now.ToUnixTimeSeconds()).Select(x => x.User).Distinct().Count() : (int?)null,
            announcements = orm.Queryable<AnnouncementRow>().Count(),
            unread = Inbox.Unread(c, tenant, a.User),
            title = ConsoleKit.Configuration.ConfigurationExchange.Preference(c, null, tenant, "workspace.title") is { Length: > 0 and <= 80 } title ? title : null,
            days = series ?? []
        });
    }
    /// <summary>检查租户权限后读取租户访问日志。</summary>
    /// <param name="store">提供应用数据库连接、事务相关配置和持久化服务。</param>
    /// <param name="h">承载本次请求、响应和已认证主体的 HTTP 上下文。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="query">页码、每页条数、搜索词及适用的时间区间。</param>
    /// <returns>租户范围的工作区访问事件分页；非所有者返回 403。</returns>
    internal static IResult TenantAccessLog(Store store, HttpContext h, string tenant, PageQuery query, IActivityLogService activityLog)
    {
        using var c = store.Open(); var a = Gate(c, null, tenant, Uid(h), h);
        if (a is null) return Results.NotFound(); if (!a.Owner) return Results.StatusCode(403);
        if (ApiContract.ValidatePage(query) is { } invalid) return invalid;
        var rows = activityLog.AccessRows(c, tenant, ["workspace.enter", "workspace.exit", "workspace.session_revoked"], query);
        return ApiContract.Page(rows, query, new { scope = "tenant" });
    }
    /// <summary>检查平台访问权限后读取平台访问日志。</summary>
    /// <param name="store">提供应用数据库连接、事务相关配置和持久化服务。</param>
    /// <param name="h">承载本次请求、响应和已认证主体的 HTTP 上下文。</param>
    /// <param name="query">页码、每页条数、搜索词及适用的时间区间。</param>
    /// <returns>平台范围的认证访问事件分页；无平台管理权限时返回 403。</returns>
    internal static IResult PlatformAccessLog(Store store, HttpContext h, PageQuery query, IActivityLogService activityLog)
    {
        using var c = store.Open();
        if (!PlatformAdmin(c, null, Uid(h))) return Results.StatusCode(403);
        if (ApiContract.ValidatePage(query) is { } invalid) return invalid;
        var rows = activityLog.AccessRows(c, null, ["auth.login", "auth.logout", "auth.failed", "auth.oidc", "auth.session_revoked", "auth.revoke"], query);
        return ApiContract.Page(rows, query, new { scope = "platform" });
    }
    /// <summary>按登录会话是否仍有效筛选在线连接，再返回租户在线列表。</summary>
    /// <param name="store">提供应用数据库连接、事务相关配置和持久化服务。</param>
    /// <param name="h">承载本次请求、响应和已认证主体的 HTTP 上下文。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="directory">保存本进程已登记实时连接的目录。</param>
    /// <param name="query">页码、每页条数、搜索词及适用的时间区间。</param>
    /// <returns>当前实例中有效在线会话的分页结果，按最后活动时间排列。</returns>
    internal static IResult Online(Store store, HttpContext h, string tenant, PresenceDirectory directory, PageQuery query)
    {
        using var c = store.Open(); var a = Gate(c, null, tenant, Uid(h), h);
        if (a is null) return Results.NotFound(); if (!a.Owner) return Results.StatusCode(403);
        if (ApiContract.ValidatePage(query) is { } invalid) return invalid;
        var items = ActiveConnections(store, c, directory, tenant, Now())
            .GroupBy(x => x.Session).Select(g =>
            {
                var row = g.OrderByDescending(x => x.LastSeen).First();
                return new { id = row.Session, email = row.Email, connectedAt = g.Min(x => x.Connected), lastSeenAt = row.LastSeen, current = row.Session == Sid(h) };
            }).Where(x => (query.Term.Length == 0 || x.email.Contains(query.Term, StringComparison.OrdinalIgnoreCase))
                && (!query.From.HasValue || x.lastSeenAt >= query.From) && (!query.To.HasValue || x.lastSeenAt <= query.To))
            .OrderByDescending(x => x.lastSeenAt).ThenBy(x => x.id).ToArray();
        query.Total = items.Length;
        return ApiContract.Page(items.Skip(query.Offset).Take(query.Size), query, new { scope = "instance" });
    }
    /// <summary>从当前租户连接快照剔除过期心跳及失效会话，多个设备仍分别保留。</summary>
    /// <param name="store">提供应用数据库连接、事务相关配置和持久化服务。</param>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="directory">保存本进程已登记实时连接的目录。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="now">执行判断时的 Unix 时间戳，单位秒。</param>
    /// <returns>同时满足活动时间与会话有效性检查的连接。</returns>
    private static IEnumerable<PresenceConnection> ActiveConnections(Store store, DbConnection c, PresenceDirectory directory, string tenant, long now)
    {
        var cutoff = now - PresencePolicy.OnlineWindowSeconds(store.Settings);
        var live = directory.ForTenant(tenant).Where(x => x.LastSeen >= cutoff).ToArray();
        var valid = live.Select(x => x.Session).Distinct().Chunk(256)
            .SelectMany(batch => ActiveSessionIds(c, batch, now)).ToHashSet(StringComparer.Ordinal);
        return live.Where(x => valid.Contains(x.Session));
    }
    /// <summary>校验操作权限和目标会话后撤销会话，并通知实时客户端退出。</summary>
    /// <param name="store">提供应用数据库连接、事务相关配置和持久化服务。</param>
    /// <param name="h">承载本次请求、响应和已认证主体的 HTTP 上下文。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="id">被撤销的登录会话标识。</param>
    /// <param name="directory">保存本进程已登记实时连接的目录。</param>
    /// <param name="hub">向当前租户分组或会话发送实时通知的 Hub 上下文。</param>
    /// <param name="log">记录当前模块运行与异常信息的日志服务。</param>
    /// <returns>撤销指定会话后返回 204；不可操作的会话返回对应错误。</returns>
    internal static async Task<IResult> ForceSignout(Store store, HttpContext h, string tenant, string id, PresenceDirectory directory, IHubContext<AdminHub> hub, ILogger<AdminHub> log)
    {
        if (!Guid.TryParseExact(id, "N", out _)) return Results.NotFound();
        using (var c = store.Open())
        {
            using var tx = c.BeginTransaction();
            Lock(c, tx, "tenant:" + tenant);
            var a = Gate(c, tx, tenant, Uid(h), h);
            if (a is null) return Results.NotFound();
            if (!a.Owner) return Results.StatusCode(403);
            if (IsMfaRequired(c, tx) && !Fresh(h)) return ApiContract.Error(428, "强制下线前需要近期的 MFA 验证。", code: "mfa_recent_required");
            var target = directory.ForSession(id).FirstOrDefault(x => x.Tenant == tenant && Now() - x.LastSeen <= PresencePolicy.OnlineWindowSeconds(store.Settings));
            if (target is null) return Results.NotFound();
            if (target.User == a.User) return ApiContract.Error(400, "请在个人会话页注销自己的会话。", "realtime.cannot_revoke_own_session");
            // Tenant ownership never authorizes signing a platform or other tenant owner out globally.
            var elevated = IsActiveOwner(c, tx, target.User) ||
                         PlatformAdmin(c, tx, target.User);
            if (elevated) return Results.StatusCode(403);
            Lock(c, tx, "account:" + target.User);
            var revoked = Now();
            if (!RevokeSession(c, tx, id, target.User, revoked))
                return Results.NotFound();
            Audit(c, tx, tenant, a.User, "workspace.session_revoked", target.User);
            tx.Commit();
        }
        foreach (var connection in directory.ForSession(id))
        {
            try { await hub.Clients.Client(connection.Connection).SendAsync("forcedSignOut"); }
            catch (Exception ex) { log.LogWarning("SignalR sign-out notice not delivered: {Type}", ex.GetType().Name); }
            finally { connection.Disconnect(); }
        }
        return Results.NoContent();
    }
    /// <summary>分页查询当前租户可访问的公告。</summary>
    /// <param name="store">提供应用数据库连接、事务相关配置和持久化服务。</param>
    /// <param name="h">承载本次请求、响应和已认证主体的 HTTP 上下文。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="query">页码、每页条数、搜索词及适用的时间区间。</param>
    /// <returns>公告分页与当前成员的编辑、发布能力。</returns>
    internal static IResult Announcements(Store store, HttpContext h, string tenant, PageQuery query)
    {
        using var c = store.Open(); var a = Gate(c, null, tenant, Uid(h), h);
        if (a is null) return Results.NotFound();
        if (ApiContract.ValidatePage(query) is { } invalid) return invalid;
        var term = query.Term;
        var rows = TenantOrm(c, null, tenant).Queryable<AnnouncementRow>()
            .WhereIF(term.Length > 0, x => SqlFunc.CharIndexNew(x.Title.ToLower(), term) > 0 || SqlFunc.CharIndexNew(x.Body.ToLower(), term) > 0)
            .WhereIF(query.From.HasValue, x => x.At >= query.From!.Value).WhereIF(query.To.HasValue, x => x.At <= query.To!.Value)
            .OrderBy(x => x.At, OrderByType.Desc).OrderBy(x => x.Id)
            .ReadPage(query);
        var ids = rows.Select(x => x.Author).OfType<string>().Distinct().ToArray();
        var authors = ids.Length == 0 ? new Dictionary<string, string>() : ReadEmails(c, null, ids);
        var items = rows.Select(x => new
        {
            id = x.Id,
            title = x.Title,
            body = x.Body,
            at = x.At,
            author = x.Author is null ? "—" : authors.GetValueOrDefault(x.Author, "—")
        });
        return ApiContract.Page(items, query, new
        {
            canWrite = a.ForOperation("updateAnnouncement").Can("announcements", true) || a.ForOperation("deleteAnnouncement").Can("announcements", true),
            canPublish = a.ForOperation("publishAnnouncement").Can("announcements", true) && AnnouncementPublishingEnabled(c, null, tenant)
        });
    }
    /// <summary>校验发文权限后新建公告并通知订阅者。</summary>
    /// <param name="store">提供应用数据库连接、事务相关配置和持久化服务。</param>
    /// <param name="h">承载本次请求、响应和已认证主体的 HTTP 上下文。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="input">本次操作需要解析的原始字段。</param>
    /// <param name="hub">向当前租户分组或会话发送实时通知的 Hub 上下文。</param>
    /// <param name="log">记录当前模块运行与异常信息的日志服务。</param>
    /// <param name="ids">为新增记录分配全局业务标识的生成器。</param>
    /// <returns>成功发布返回 201 和新公告 ID；租户关闭发布时返回 409。</returns>
    internal static async Task<IResult> Publish(Store store, HttpContext h, string tenant, AnnouncementInput input, IHubContext<AdminHub> hub, ILogger<AdminHub> log, SnowflakeId ids)
    {
        var payload = AnnouncementContent.Create(input.Title, input.Body);
        if (payload is null) return ApiContract.Error(400, "标题 1–120 字符，正文 1–5,000 字符。", "realtime.invalid_announcement");
        string id = ids.NextString();
        using (var c = store.Open())
        {
            using var tx = c.BeginTransaction(); Lock(c, tx, "tenant:" + tenant);
            var a = Gate(c, tx, tenant, Uid(h), h);
            if (a is null) return Results.NotFound(); if (!a.Can("announcements", true)) return Results.StatusCode(403);
            if (!AnnouncementPublishingEnabled(c, tx, tenant)) return ApiContract.Error(409, "当前租户已关闭发布公告。", "realtime.announcements_disabled");
            Orm(c, tx).Insertable(new AnnouncementRow { Tenant = tenant, Id = id, Title = payload.Title, Body = payload.Body, Author = a.User, At = Now() }).ExecuteCommand();
            Audit(c, tx, tenant, a.User, "announcement.published", id); tx.Commit();
        }
        await Notify(hub, log, tenant); return Results.Created("/api/t/" + tenant + "/announcements", new { id });
    }
    /// <summary>更新租户内的公告并广播变更通知。</summary>
    /// <param name="store">提供应用数据库连接、事务相关配置和持久化服务。</param>
    /// <param name="h">承载本次请求、响应和已认证主体的 HTTP 上下文。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="id">要操作的记录在当前资源范围内的标识。</param>
    /// <param name="input">本次操作需要解析的原始字段。</param>
    /// <param name="hub">向当前租户分组或会话发送实时通知的 Hub 上下文。</param>
    /// <param name="log">记录当前模块运行与异常信息的日志服务。</param>
    /// <returns>修改成功返回 204，目标不存在返回 404，欠缺写权限返回 403。</returns>
    internal static async Task<IResult> Edit(Store store, HttpContext h, string tenant, string id, AnnouncementInput input, IHubContext<AdminHub> hub, ILogger<AdminHub> log)
    {
        if (!ConsoleKit.Infrastructure.Foundation.SnowflakeId.IsEntityId(id)) return Results.NotFound();
        var payload = AnnouncementContent.Create(input.Title, input.Body);
        if (payload is null) return ApiContract.Error(400, "标题 1–120 字符，正文 1–5,000 字符。", "realtime.invalid_announcement");
        using (var c = store.Open())
        {
            using var tx = c.BeginTransaction(); Lock(c, tx, "tenant:" + tenant);
            var a = Gate(c, tx, tenant, Uid(h), h);
            if (a is null) return Results.NotFound(); if (!a.Can("announcements", true)) return Results.StatusCode(403);
            if (Orm(c, tx).Updateable<AnnouncementRow>().SetColumns(x => new AnnouncementRow { Title = payload.Title, Body = payload.Body })
                .Where(x => x.Tenant == tenant && x.Id == id).ExecuteCommand() == 0) return Results.NotFound();
            Audit(c, tx, tenant, a.User, "announcement.updated", id); tx.Commit();
        }
        await Notify(hub, log, tenant); return Results.NoContent();
    }
    /// <summary>删除租户内的公告并通知在线客户端。</summary>
    /// <param name="store">提供应用数据库连接、事务相关配置和持久化服务。</param>
    /// <param name="h">承载本次请求、响应和已认证主体的 HTTP 上下文。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <param name="id">要操作的记录在当前资源范围内的标识。</param>
    /// <param name="hub">向当前租户分组或会话发送实时通知的 Hub 上下文。</param>
    /// <param name="log">记录当前模块运行与异常信息的日志服务。</param>
    /// <returns>删除成功返回 204，目标不存在返回 404，欠缺写权限返回 403。</returns>
    internal static async Task<IResult> Delete(Store store, HttpContext h, string tenant, string id, IHubContext<AdminHub> hub, ILogger<AdminHub> log)
    {
        if (!ConsoleKit.Infrastructure.Foundation.SnowflakeId.IsEntityId(id)) return Results.NotFound();
        using (var c = store.Open())
        {
            using var tx = c.BeginTransaction(); Lock(c, tx, "tenant:" + tenant);
            var a = Gate(c, tx, tenant, Uid(h), h);
            if (a is null) return Results.NotFound(); if (!a.Can("announcements", true)) return Results.StatusCode(403);
            if (Orm(c, tx).Deleteable<AnnouncementRow>().Where(x => x.Tenant == tenant && x.Id == id).ExecuteCommand() == 0) return Results.NotFound();
            Audit(c, tx, tenant, a.User, "announcement.removed", id); tx.Commit();
        }
        await Notify(hub, log, tenant); return Results.NoContent();
    }
    /// <summary>向指定租户的 Hub 分组广播公告变更通知。</summary>
    /// <param name="hub">向当前租户分组或会话发送实时通知的 Hub 上下文。</param>
    /// <param name="log">记录当前模块运行与异常信息的日志服务。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <returns>完成租户分组通知尝试后结束的任务。</returns>
    private static async Task Notify(IHubContext<AdminHub> hub, ILogger<AdminHub> log, string tenant)
    {
        // The persisted row is authoritative. The event carries no content and only prompts refetch.
        try { await hub.Clients.Group(AdminHub.Group(tenant)).SendAsync("announcementChanged"); }
        catch (Exception e) { log.LogWarning("Announcement broadcast failed: {Type}", e.GetType().Name); }
    }
    /// <summary>读取租户的公告发布开关。</summary>
    /// <param name="c">由调用方打开并管理生命周期的数据库连接。</param>
    /// <param name="tx">与连接配对的可选事务；为空时通过连接直接读取。</param>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <returns>当前租户的发布设置允许发公告时为 true。</returns>
    private static bool AnnouncementPublishingEnabled(DbConnection c, DbTransaction? tx, string tenant)
        => !string.Equals(ConsoleKit.Configuration.ConfigurationExchange.Preference(c, tx, tenant, "announcements.enabled"), "false", StringComparison.OrdinalIgnoreCase);

    /// <summary>从已认证请求提取账号标识。</summary>
    /// <param name="h">承载本次请求、响应和已认证主体的 HTTP 上下文。</param>
    /// <returns>NameIdentifier 声明值；缺失时为空字符串。</returns>
    private static string Uid(HttpContext h) => h.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
    /// <summary>从当前身份读取服务端会话标识。</summary>
    /// <param name="h">读取 console_session_id 声明的当前 HTTP 上下文。</param>
    /// <returns>会话声明值；不存在时为空字符串。</returns>
    private static string Sid(HttpContext h) => h.User.FindFirstValue("console_session_id") ?? "";
    /// <summary>携带提交的公告标题和正文。</summary>
    /// <param name="Title">消息或公告标题。</param>
    /// <param name="Body">待提交或展示的正文。</param>
    internal sealed record AnnouncementInput(string? Title, string? Body);
}
