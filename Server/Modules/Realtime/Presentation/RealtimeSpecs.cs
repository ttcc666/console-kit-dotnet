using ConsoleKit.Operations;
using static ConsoleKit.Infrastructure.Foundation.ApiSpec;

namespace ConsoleKit.Realtime;

internal static class RealtimeSpecs
{
    /// <summary>描述单日操作计数。</summary>
    internal sealed record Day(string Date, int Operations);

    /// <summary>描述控制台概览统计。</summary>
    internal sealed record Dashboard(int? Members, int? Roles, int? Online, int Announcements, int Unread, string? Title, Day[] Days);

    /// <summary>描述访问日志分页。</summary>
    internal sealed record AccessPage(ActivityLog.AccessItem[] Items, int Page, int PageSize, int Total, int TotalPages, bool HasNext, string Scope);

    /// <summary>描述在线用户与会话时间。</summary>
    internal sealed record OnlineUser(string Id, string Email, long ConnectedAt, long LastSeenAt, bool Current);

    /// <summary>描述在线用户分页。</summary>
    internal sealed record OnlinePage(OnlineUser[] Items, int Page, int PageSize, int Total, int TotalPages, bool HasNext, string Scope);

    /// <summary>描述租户公告。</summary>
    internal sealed record Announcement(string Id, string Title, string Body, long At, string Author);

    /// <summary>描述公告列表和发布能力。</summary>
    internal sealed record Announcements(Announcement[] Items, int Page, int PageSize, int Total, int TotalPages, bool HasNext, bool CanWrite, bool CanPublish);

    internal static readonly Operation GetDashboard = new("getDashboard", "Realtime", Json<Dashboard>(200), null, LegalErrors);
    internal static readonly Operation ListTenantAccessLog = new("listTenantAccessLog", "Realtime", Json<AccessPage>(200), null, LegalErrors);
    internal static readonly Operation ListPlatformAccessLog = new("listPlatformAccessLog", "Realtime", Json<AccessPage>(200), null, LegalErrors);
    internal static readonly Operation ListOnlineUsers = new("listOnlineUsers", "Realtime", Json<OnlinePage>(200), null, LegalErrors);
    internal static readonly Operation ForceOffline = new("forceOffline", "Realtime", Empty(204), null, LegalErrors);
    internal static readonly Operation ListAnnouncements = new("listAnnouncements", "Realtime", Json<Announcements>(200), null, LegalErrors);
    internal static readonly Operation PublishAnnouncement = new("publishAnnouncement", "Realtime", Json<IdResult>(201), null, LegalErrors);
    internal static readonly Operation UpdateAnnouncement = new("updateAnnouncement", "Realtime", Empty(204), null, LegalErrors);
    internal static readonly Operation DeleteAnnouncement = new("deleteAnnouncement", "Realtime", Empty(204), null, LegalErrors);
}
