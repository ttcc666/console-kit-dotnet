using System.Data.Common;

namespace ConsoleKit.Operations;

internal interface IActivityLogService
{
    int Count(DbConnection c, string tenant, long from, long until);
    List<ActivityLog.AccessItem> AccessRows(DbConnection c, string? tenant, string[] events, PageQuery query);
}

// 按时间区间统计活动，并为平台或租户读取访问日志。
internal static class ActivityLog
{
    private static IActivityLogService? _service;
    internal static void Register(IActivityLogService service) => _service = service;
    private static IActivityLogService Current => _service ?? throw new InvalidOperationException("ActivityLog service has not been registered.");

    internal static int Count(DbConnection c, string tenant, long from, long until) => Current.Count(c, tenant, from, until);
    internal static List<AccessItem> AccessRows(DbConnection c, string? tenant, string[] events, PageQuery query) => Current.AccessRows(c, tenant, events, query);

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
