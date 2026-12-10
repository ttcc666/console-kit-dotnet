namespace ConsoleKit.Operations;

// 集中判定任务间隔、重试资格和审计查询时间范围。
static class OperationRules
{
    /// <summary>检查间隔分钟数是否位于 1 至 43200 之间。</summary>
    /// <param name="minutes">任务间隔，单位分钟。</param>
    /// <returns>分钟数在 1 至 43200 的闭区间内时为 true。</returns>
    public static bool ValidInterval(int minutes) => minutes is >= 1 and <= 43200;
    /// <summary>以 Unix 秒为基准加上间隔分钟数；算术溢出会抛出异常。</summary>
    /// <param name="now">执行判断时的 Unix 时间戳，单位秒。</param>
    /// <param name="minutes">任务间隔，单位分钟。</param>
    /// <returns>计划执行的 Unix 秒数。</returns>
    /// <exception cref="OverflowException">计算的执行时刻超出 Int64 范围。</exception>
    public static long DueAt(long now, int minutes) => checked(now + minutes * 60L);
    /// <summary>判断任务是否处于允许手动重试的失败状态。</summary>
    /// <param name="state">用于判定或写回的业务状态。</param>
    /// <returns>运行状态为 failed 时为 true。</returns>
    public static bool CanRetry(string state) => state == "failed";
    /// <summary>校验审计操作者、动作名及时间区间的长度和顺序。</summary>
    /// <param name="actor">触发操作的账号标识，供归属检查或审计记录使用。</param>
    /// <param name="action">持久化到审计或版本记录的动作标识。</param>
    /// <param name="from">查询时间范围的 Unix 秒边界。</param>
    /// <param name="to">查询时间范围的 Unix 秒边界。</param>
    /// <returns>操作者与动作名符合长度限制，时间非负且起点不晚于终点时为 true。</returns>
    public static bool ValidAuditRange(string? actor, string? action, long? from, long? to)
        => (actor?.Length ?? 0) <= 254 && (action?.Length ?? 0) <= 160 && !(from < 0) && !(to < 0)
          && (!from.HasValue || !to.HasValue || from <= to);
}
