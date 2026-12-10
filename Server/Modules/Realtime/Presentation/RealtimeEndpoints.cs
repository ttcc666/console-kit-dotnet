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

// 将公告、在线列表及仪表盘查询暴露为 HTTP 端点。
internal static class RealtimeEndpoints
{
    /// <summary>注册受认证保护的实时 Hub、仪表盘、访问日志、在线会话及公告端点。</summary>
    /// <param name="app">承载服务及 HTTP 路由注册的应用实例。</param>
    /// <param name="store">提供应用数据库连接、事务相关配置和持久化服务。</param>
    internal static void Map(WebApplication app, Store store)
    {
        app.MapHub<AdminHub>("/hubs/admin", o => o.CloseOnAuthenticationExpiration = true).RequireAuthorization();
        var group = app.MapGroup("/api/t/{tenant}").RequireAuthorization();
        // GET /dashboard：查询租户仪表盘。
        // 处理器输入：h — 承载本次请求、响应和已认证主体的 HTTP 上下文；tenant — 操作所属租户的标识，也是读取和写入时的数据隔离键；directory — 保存本进程已登记实时连接的目录。
        group.MapGet("/dashboard", (HttpContext h, string tenant, PresenceDirectory directory, IActivityLogService activityLog) => RealtimeUseCases.Dashboard(store, h, tenant, directory, activityLog))
            .WithMetadata(RealtimeSpecs.GetDashboard, new ConsoleKit.Tenancy.PermissionResourceMetadata("tenancy", "tenant-member", "@tenant-member"));
        // GET /access-logs：查询租户访问日志。
        // 处理器输入：h — 承载本次请求、响应和已认证主体的 HTTP 上下文；tenant — 操作所属租户的标识，也是读取和写入时的数据隔离键；query — 页码、每页条数、搜索词及适用的时间区间。
        group.MapGet("/access-logs", (HttpContext h, string tenant, [AsParameters] PageQuery query, IActivityLogService activityLog) => RealtimeUseCases.TenantAccessLog(store, h, tenant, query, activityLog))
            .WithMetadata(RealtimeSpecs.ListTenantAccessLog, new ConsoleKit.Tenancy.PermissionResourceMetadata("access-logs", "tenant-owner", "@tenant-owner"));
        // GET /api/platform/access-logs：查询平台级访问日志。
        // 处理器输入：h — 承载本次请求、响应和已认证主体的 HTTP 上下文；query — 页码、每页条数、搜索词及适用的时间区间。
        app.MapGet("/api/platform/access-logs", (HttpContext h, [AsParameters] PageQuery query, IActivityLogService activityLog) => RealtimeUseCases.PlatformAccessLog(store, h, query, activityLog))
            .WithMetadata(RealtimeSpecs.ListPlatformAccessLog, new ConsoleKit.Tenancy.PermissionResourceMetadata("platform", "platform-admin", "@platform-admin")).RequireAuthorization();
        // GET /online：按可见会话分页返回在线用户。
        // 处理器输入：h — 承载本次请求、响应和已认证主体的 HTTP 上下文；tenant — 操作所属租户的标识，也是读取和写入时的数据隔离键；directory — 保存本进程已登记实时连接的目录；query — 页码、每页条数、搜索词及适用的时间区间。
        group.MapGet("/online", (HttpContext h, string tenant, PresenceDirectory directory, [AsParameters] PageQuery query) => RealtimeUseCases.Online(store, h, tenant, directory, query))
            .WithMetadata(RealtimeSpecs.ListOnlineUsers, new ConsoleKit.Tenancy.PermissionResourceMetadata("online", "tenant-owner", "@tenant-owner"));
        // DELETE /online/{id}：撤销指定在线会话。
        // 处理器输入：h — 承载本次请求、响应和已认证主体的 HTTP 上下文；tenant — 操作所属租户的标识，也是读取和写入时的数据隔离键；id — 要操作的记录在当前资源范围内的标识；directory — 保存本进程已登记实时连接的目录；hub — 向当前租户分组或会话发送实时通知的 Hub 上下文；log — 记录当前模块运行与异常信息的日志服务。
        group.MapDelete("/online/{id}", async (HttpContext h, string tenant, string id, PresenceDirectory directory, IHubContext<AdminHub> hub, ILogger<AdminHub> log) => await RealtimeUseCases.ForceSignout(store, h, tenant, id, directory, hub, log))
            .WithMetadata(RealtimeSpecs.ForceOffline, new ConsoleKit.Tenancy.PermissionResourceMetadata("online", "tenant-owner", "@tenant-owner", "@mfa-recent"));
        // GET /announcements：分页读取公告。
        // 处理器输入：h — 承载本次请求、响应和已认证主体的 HTTP 上下文；tenant — 操作所属租户的标识，也是读取和写入时的数据隔离键；query — 页码、每页条数、搜索词及适用的时间区间。
        group.MapGet("/announcements", (HttpContext h, string tenant, [AsParameters] PageQuery query) => RealtimeUseCases.Announcements(store, h, tenant, query))
            .WithMetadata(RealtimeSpecs.ListAnnouncements, new ConsoleKit.Tenancy.PermissionResourceMetadata("tenancy", "tenant-member", "@tenant-member"));
        // POST /announcements：创建公告并通知订阅者。
        // 处理器输入：h — 承载本次请求、响应和已认证主体的 HTTP 上下文；tenant — 操作所属租户的标识，也是读取和写入时的数据隔离键；input — 本次操作需要解析的原始字段；hub — 向当前租户分组或会话发送实时通知的 Hub 上下文；log — 记录当前模块运行与异常信息的日志服务；ids — 为新增记录分配全局业务标识的生成器。
        group.MapPost("/announcements", async (HttpContext h, string tenant, RealtimeUseCases.AnnouncementInput input, IHubContext<AdminHub> hub, ILogger<AdminHub> log, SnowflakeId ids) => await RealtimeUseCases.Publish(store, h, tenant, input, hub, log, ids))
            .WithMetadata(RealtimeSpecs.PublishAnnouncement, new ConsoleKit.Tenancy.PermissionResourceMetadata("announcements", "tenant-permission", "announcements:write"));
        // PUT /announcements/{id}：编辑指定公告并广播变更。
        // 处理器输入：h — 承载本次请求、响应和已认证主体的 HTTP 上下文；tenant — 操作所属租户的标识，也是读取和写入时的数据隔离键；id — 要操作的记录在当前资源范围内的标识；input — 本次操作需要解析的原始字段；hub — 向当前租户分组或会话发送实时通知的 Hub 上下文；log — 记录当前模块运行与异常信息的日志服务。
        group.MapPut("/announcements/{id}", async (HttpContext h, string tenant, string id, RealtimeUseCases.AnnouncementInput input, IHubContext<AdminHub> hub, ILogger<AdminHub> log) => await RealtimeUseCases.Edit(store, h, tenant, id, input, hub, log))
            .WithMetadata(RealtimeSpecs.UpdateAnnouncement, new ConsoleKit.Tenancy.PermissionResourceMetadata("announcements", "tenant-permission", "announcements:write"));
        // DELETE /announcements/{id}：删除指定公告并广播变更。
        // 处理器输入：h — 承载本次请求、响应和已认证主体的 HTTP 上下文；tenant — 操作所属租户的标识，也是读取和写入时的数据隔离键；id — 要操作的记录在当前资源范围内的标识；hub — 向当前租户分组或会话发送实时通知的 Hub 上下文；log — 记录当前模块运行与异常信息的日志服务。
        group.MapDelete("/announcements/{id}", async (HttpContext h, string tenant, string id, IHubContext<AdminHub> hub, ILogger<AdminHub> log) => await RealtimeUseCases.Delete(store, h, tenant, id, hub, log))
            .WithMetadata(RealtimeSpecs.DeleteAnnouncement, new ConsoleKit.Tenancy.PermissionResourceMetadata("announcements", "tenant-permission", "announcements:write"));
    }

}
