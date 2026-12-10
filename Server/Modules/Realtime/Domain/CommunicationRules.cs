namespace ConsoleKit.Realtime;

// 发布前统一修剪公告标题与正文，并校验两者各自的长度限制。
/// <summary>保存已规范化的公告内容。</summary>
/// <param name="Title">消息或公告标题。</param>
/// <param name="Body">待提交或展示的正文。</param>
internal sealed record AnnouncementContent(string Title, string Body)
{
    /// <summary>修剪标题与正文并检查各自长度。</summary>
    /// <param name="title">消息或公告标题。</param>
    /// <param name="body">待提交或展示的正文。</param>
    /// <returns>合法公告内容；校验失败时为 null。</returns>
    internal static AnnouncementContent? Create(string? title, string? body)
    {
        string t = (title ?? "").Trim(), b = (body ?? "").Trim();
        return t.Length is >= 1 and <= 120 && b.Length is >= 1 and <= 5000 ? new(t, b) : null;
    }
}
