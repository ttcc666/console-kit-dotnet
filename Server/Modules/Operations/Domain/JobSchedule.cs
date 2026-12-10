using System.Text.RegularExpressions;
using TimeCrontab;

namespace ConsoleKit.Operations;

// 根据调度模式、时区和错过触发时刻的策略计算运行时间。
/// <summary>定义任务的触发模式、Cron 表达式、时区、错过触发策略及任务类型。</summary>
/// <param name="Mode">interval 按固定分钟间隔触发，cron 按指定时区的表达式触发。</param>
/// <param name="Cron">cron 模式要求填写分、时、日、月、星期五段表达式；interval 模式忽略此值。</param>
/// <param name="TimeZone">解析本地触发时刻所用的时区 ID。</param>
/// <param name="MisfirePolicy">错过计划触发时刻时采用的策略。</param>
/// <param name="TaskType">要调度的任务处理类型。</param>
internal sealed record JobSchedule(string Mode, string? Cron, string TimeZone, string MisfirePolicy, string TaskType)
{
    public static readonly JobSchedule Default = new("interval", null, "UTC", "coalesce", "notification");
    public static readonly string[] Modes = ["interval", "cron"];
    public static readonly string[] Policies = ["coalesce", "skip"];
    public static readonly string[] TaskTypes = ["notification", "tenant_summary", "readiness_check"];
    public static readonly Lazy<string[]> TimeZones = new(() => TimeZoneInfo.GetSystemTimeZones()
        .Select(z => TimeZoneInfo.TryConvertWindowsIdToIanaId(z.Id, out var iana) ? iana : z.Id)
        .OfType<string>().Where(z => z == "UTC" || z.Contains('/')).Append("UTC")
        .Distinct(StringComparer.Ordinal).OrderBy(z => z, StringComparer.Ordinal).ToArray());

    /// <summary>计算基准时间之后的下一次合法触发时刻；Cron 模式按指定时区处理夏令时边界。</summary>
    /// <param name="after">计算下一触发点的起始 Unix 秒。</param>
    /// <param name="minutes">任务间隔，单位分钟。</param>
    /// <returns>严格晚于基准时刻的下一次触发时间，以 Unix 秒表示。</returns>
    /// <exception cref="ArgumentException">Cron 设置无效或在搜索区间内找不到触发时间。</exception>
    public long Next(long after, int minutes)
    {
        if (Mode == "interval") return OperationRules.DueAt(after, minutes);
        if (Mode != "cron" || Cron is null || !ValidCronShape(Cron)) throw new ArgumentException("请输入 5 段 Cron 表达式：分、时、日、月、星期。");
        var zone = TimeZoneInfo.FindSystemTimeZoneById(TimeZone);
        var now = DateTimeOffset.FromUnixTimeSeconds(after);
        var start = TimeZoneInfo.ConvertTime(now, zone).DateTime;
        var cron = Crontab.Parse(Cron, CronStringFormat.Default);
        var bound = start.AddYears(5);
        // Spring-forward nonexistent wall times are skipped. At fall-back, only
        // the first occurrence is selected, preventing two sends for one wall time.
        for (var local = start; local < bound;)
        {
            var next = DateTime.SpecifyKind(cron.GetNextOccurrence(local, bound), DateTimeKind.Unspecified);
            if (next <= local || next >= bound) break;
            local = next;
            if (zone.IsInvalidTime(next)) continue;
            var offset = zone.IsAmbiguousTime(next) ? zone.GetAmbiguousTimeOffsets(next).Max() : zone.GetUtcOffset(next);
            var candidate = new DateTimeOffset(next, offset).ToUnixTimeSeconds();
            if (candidate > after) return candidate;
        }
        throw new ArgumentException("Cron 在未来五年内没有可执行的时间。");
    }

    // 正常轮询也可能晚于计划时刻；迟到窗口至少覆盖一个轮询周期。
    /// <summary>按 skip 策略判定是否错过计划；容许至少一分钟且覆盖正常轮询间隔的迟到窗口。</summary>
    /// <param name="planned">已记录的计划触发时刻，单位 Unix 秒。</param>
    /// <param name="now">执行判断时的 Unix 时间戳，单位秒。</param>
    /// <param name="pollSeconds">正常调度轮询周期，单位秒。</param>
    /// <returns>使用 skip 策略且延迟已达到跳过阈值时为 true。</returns>
    public bool Skip(long planned, long now, int pollSeconds) => MisfirePolicy == "skip" && now - planned >= Math.Max(60, pollSeconds + 1);
    /// <summary>检查 Cron 表达式是否符合本调度器支持的字段格式。</summary>
    /// <param name="value">待检查长度、字段数和字符范围的 Cron 表达式。</param>
    /// <returns>文本不超过 100 字符且包含五个符合允许字符规则的字段时为 true。</returns>
    static bool ValidCronShape(string value) => value.Length <= 100 &&
        Regex.IsMatch(value, @"^[0-9*/,\-]+( +[0-9*/,\-]+){4}$", RegexOptions.CultureInvariant);
}
