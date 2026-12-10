using System.Globalization;
using SqlSugar;
namespace ConsoleKit.Infrastructure.Foundation;

// 用节点号和序列区分同一毫秒内生成的 ID，时钟和并发处理集中在此处。
internal sealed class SnowflakeId
{
    private static readonly object Sync = new();
    private static readonly DateTimeOffset Epoch = new(2024, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private readonly TimeProvider clock;
    private readonly int node;
    private long last = -1;
    private int sequence;
    /// <summary>初始化当前节点的 ID 生成状态，校验节点编号并接入时钟。</summary>
    /// <param name="node">生成标识所使用的节点编号，范围为 0 到 1023。</param>
    /// <param name="clock">计算当前时间的时钟来源。</param>
    /// <exception cref="System.ArgumentOutOfRangeException">节点号不在 0 到 1023 的范围内。</exception>
    internal SnowflakeId(int node, TimeProvider? clock = null)
    {
        if (node is < 0 or > 1023) throw new ArgumentOutOfRangeException(nameof(node));
        this.node = node;
        this.clock = clock ?? TimeProvider.System;
    }
    /// <summary>在锁内组合时间戳、节点号及序列号生成唯一 ID。</summary>
    /// <returns>包含时间、节点及序列位的整数标识。</returns>
    public long Next()
    {
        lock (Sync)
        {
            var ms = (clock.GetUtcNow() - Epoch).Ticks / TimeSpan.TicksPerMillisecond;
            if (ms < 0 || ms >= 1L << 41) throw new InvalidOperationException("Snowflake epoch range exceeded.");
            if (last >= 0 && last - ms > 5000) throw new InvalidOperationException("Snowflake clock moved backwards.");
            ms = Math.Max(last, ms);
            if (ms == last && sequence == 4095) { ms = last + 1; sequence = 0; }
            else sequence = ms == last ? sequence + 1 : 0;
            last = ms;
            return ((ms << 22) | ((long)node << 12) | (uint)sequence) + 1;
        }
    }
    /// <summary>判断文本是否为规范的正整数业务标识；拒绝前导零和非十进制字符。</summary>
    /// <param name="id">本次操作定位的业务标识。</param>
    /// <returns>文本为规范且在范围内的正整数业务 ID 时为 true。</returns>
    public static bool IsEntityId(string? id) =>
        id is { Length: > 0 and <= 19 } && long.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var val)
            && val > 0 && id == val.ToString(CultureInfo.InvariantCulture);
    /// <summary>用固定区域将下一个 Snowflake ID 转为十进制字符串。</summary>
    /// <returns>适合传输给浏览器的十进制字符串标识。</returns>
    public string NextString() => Next().ToString(CultureInfo.InvariantCulture);
}

internal abstract class EntityFields
{
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true)] public long Id { get; set; }
    [SugarColumn(ColumnName = "tenant", Length = 64)] public string Tenant { get; set; } = "";
    [SugarColumn(ColumnName = "created_at")] public long CreatedAt { get; set; }
    [SugarColumn(ColumnName = "created_by", Length = 80)] public string CreatedBy { get; set; } = "";
    [SugarColumn(ColumnName = "updated_at")] public long UpdatedAt { get; set; }
    [SugarColumn(ColumnName = "updated_by", Length = 80)] public string UpdatedBy { get; set; } = "";
    [SugarColumn(ColumnName = "version")] public long Version { get; set; }
    [SugarColumn(ColumnName = "deleted_at", IsNullable = true)] public long? DeletedAt { get; set; }
    /// <summary>初始化新实体的标识、租户、创建和更新审计字段及初始版本。</summary>
    /// <param name="ids">用于分配业务标识的 Snowflake 生成器。</param>
    /// <param name="tenant">路由或已校验上下文中的租户标识，限定本次数据范围。</param>
    /// <param name="actor">执行本次变更的账号标识，供审计关联。</param>
    /// <param name="now">当前时刻的 Unix 秒数，供有效期比较。</param>
    public void Created(SnowflakeId ids, string tenant, string actor, long now)
    {
        Id = ids.Next(); Tenant = tenant; CreatedBy = UpdatedBy = actor; CreatedAt = UpdatedAt = now; Version = 1;
    }
}
