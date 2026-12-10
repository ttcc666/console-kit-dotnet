using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using ConsoleKit.Identity;
using ConsoleKit.Tenancy;
using ConsoleKit.Infrastructure.Persistence;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Realtime;

// 处理控制台 SignalR 连接、心跳和租户分组。
/// <summary>为 Hub 绑定数据库、连接目录、实时配置与诊断日志。</summary>
/// <param name="db">提供应用数据库连接、事务相关配置和持久化服务。</param>
/// <param name="directory">保存本进程已登记实时连接的目录。</param>
/// <param name="config">当前应用配置，从对应模块配置节读取所需选项。</param>
/// <param name="log">记录当前模块运行与异常信息的日志服务。</param>
[Authorize]
internal sealed class AdminHub(Store db, PresenceDirectory directory, IConfiguration config, ILogger<AdminHub> log) : Hub
{
    /// <summary>从租户标识生成 SignalR 分组名，供加入分组和定向广播共用。</summary>
    /// <param name="tenant">操作所属租户的标识，也是读取和写入时的数据隔离键。</param>
    /// <returns>该租户使用的 SignalR 分组名称。</returns>
    internal static string Group(string tenant) => "consolekit-tenant:" + tenant;

    /// <summary>验证来源、租户及会话后登记连接并加入分组，拒绝不符合条件的接入。</summary>
    /// <returns>完成连接准入检查及后续连接处理的任务。</returns>
    public override async Task OnConnectedAsync()
    {
        var http = Context.GetHttpContext();
        string tenant = http?.Request.Query["tenant"].ToString() ?? "";
        string uid = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
        string session = Context.User?.FindFirstValue("console_session_id") ?? "";
        if (http is null || !OriginIsAllowed(http, config) || tenant.Length is < 1 or > 40 || !Guid.TryParseExact(session, "N", out _))
        { Context.Abort(); return; }
        using (var c = db.Open())
        {
            if (Pending(http, c) || Gate(c, null, tenant, uid) is null ||
                !IsActiveSession(c, session, uid, Now()))
            { Context.Abort(); return; }

        }
        var proxy = Context;
        if (!directory.Enter(new(Context.ConnectionId, tenant, uid, session,
            Context.User?.FindFirstValue(ClaimTypes.Email) ?? "", Now(), proxy.Abort)))
        {
            Context.Abort(); return;
        }
        try { using var c = db.Open(); Audit(c, null, tenant, uid, "workspace.enter"); }
        catch { directory.Leave(Context.ConnectionId); Context.Abort(); throw; }
        await Groups.AddToGroupAsync(Context.ConnectionId, Group(tenant));
        await base.OnConnectedAsync();
    }

    /// <summary>核实已登记连接与当前会话并原子刷新心跳。</summary>
    /// <returns>成功刷新为 true；连接不再有效时为 false。</returns>
    public bool Heartbeat()
    {
        var row = directory.Find(Context.ConnectionId);
        if (row is null) { Context.Abort(); return false; }
        using var c = db.Open();
        var now = Now();
        if (!PresenceRepository.IsActive(c, row, now))
        {
            Context.Abort(); return false;
        }
        Interlocked.Exchange(ref row.LastSeenStorage, Now());
        return true;
    }
    /// <summary>根据允许来源配置校验浏览器 Origin，无 Origin 的请求沿用本地客户端路径。</summary>
    /// <param name="h">提供 Origin 和本次请求地址的 HTTP 上下文。</param>
    /// <param name="config">当前应用配置，从对应模块配置节读取所需选项。</param>
    /// <returns>请求来源符合允许来源规则时为 true；有效 Origin 比较协议、主机与端口。</returns>
    private static bool OriginIsAllowed(HttpContext h, IConfiguration config)
    {
        var requestOrigin = h.Request.Headers.Origin.ToString();
        if (requestOrigin.Length == 0) return true; // local CLI clients can supply their own authenticated cookie
        var external = config["Realtime:ExternalOrigin"];
        if (string.IsNullOrWhiteSpace(external)) external = $"{h.Request.Scheme}://{h.Request.Host}";
        return Uri.TryCreate(requestOrigin, UriKind.Absolute, out var origin) &&
            Uri.TryCreate(external, UriKind.Absolute, out var expected) &&
            origin.GetLeftPart(UriPartial.Authority).Equals(expected.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>从在线目录移除已断开连接，并交由 Hub 基类完成清理。</summary>
    /// <param name="exception">当前异常；正常断开连接时可为空。</param>
    /// <returns>完成连接移除并调用基类断开处理的任务。</returns>
    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        if (directory.Leave(Context.ConnectionId) is { } row)
        {
            try { using var c = db.Open(); Audit(c, null, row.Tenant, row.User, "workspace.exit"); }
            catch (Exception e) { log.LogWarning("Presence exit audit could not be written: {Type}", e.GetType().Name); }
        }
        await base.OnDisconnectedAsync(exception);
    }
}
