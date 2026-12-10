using System.Data.Common;

namespace ConsoleKit.Operations;

internal interface IActivityLogService
{
    int Count(DbConnection c, string tenant, long from, long until);
    List<ActivityLog.AccessItem> AccessRows(DbConnection c, string? tenant, string[] events, PageQuery query);
}

// 定义活动日志传输模型。
internal static class ActivityLog
{
    internal sealed class AccessItem
    {
        [System.Text.Json.Serialization.JsonIgnore] public long Sequence { get; set; }
        public string id => Sequence.ToString(System.Globalization.CultureInfo.InvariantCulture);
        public string @event { get; set; } = "";
        public long at { get; set; }
        public string actor { get; set; } = "";
        public string? ip { get; set; }
        public string? ipLocation { get; set; }
    }
}
