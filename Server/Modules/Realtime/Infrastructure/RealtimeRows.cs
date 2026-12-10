using SqlSugar;
using System.Data.Common;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Realtime;

// 映射公告的租户键、发布者和发布时间。
[SugarTable("announcements")]
internal sealed class AnnouncementRow : ITenantRow
{
    [SugarColumn(ColumnName = "t", IsPrimaryKey = true)] public string Tenant { get; set; } = "";
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true)] public string Id { get; set; } = "";
    [SugarColumn(ColumnName = "title")] public string Title { get; set; } = "";
    [SugarColumn(ColumnName = "body")] public string Body { get; set; } = "";
    [SugarColumn(ColumnName = "author", IsNullable = true)] public string? Author { get; set; }
    [SugarColumn(ColumnName = "at")] public long At { get; set; }
}
