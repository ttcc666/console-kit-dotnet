using ConsoleKit.Infrastructure.Foundation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using System.Collections.Concurrent;
using Xunit;

namespace ConsoleKit.IntegrationTests;

// 用边界输入验证 ID 唯一性、分页规则、任务迟到窗口和在线计数。
public sealed class FoundationTests
{
    /// <summary>在固定 UTC 时刻让两个节点并发生成 12,000 个 ID，验证跨线程和节点的唯一性以及文本格式。</summary>
    /// <remarks>两个生成器共用固定时钟，测试不依赖下一毫秒到来。</remarks>
    [Fact]
    public void SnowflakeUniqueAcrossThreadsAndNodes()
    {
        var clock = new FixedClock();
        var a = new SnowflakeId(3, clock);
        var b = new SnowflakeId(4, clock);
        var ids = new ConcurrentBag<long>();
        Parallel.For(0, 12_000, i => ids.Add((i % 2 == 0 ? a : b).Next()));
        Assert.Equal(12_000, ids.Distinct().Count());
        Assert.All(ids, x => Assert.True(SnowflakeId.IsEntityId(x.ToString(System.Globalization.CultureInfo.InvariantCulture))));
    }

    /// <summary>验证无效的分页和日期组合会被拒绝，并核对有效页的偏移量及总页数。</summary>
    /// <remarks>五条记录按每页两条分为三页，第二页从偏移量二开始。</remarks>
    [Fact]
    public void DatesAndPaginationAreValidated()
    {
        var v = new PageQueryValidator();
        Assert.False(v.Validate(new PageQuery { Page = 0, PageSize = 200, From = 10, To = 1 }).IsValid);
        var valid = new PageQuery { Page = 2, PageSize = 2, From = 1, To = 10 };
        Assert.True(v.Validate(valid).IsValid);
        valid.Total = 5;
        Assert.Equal(3, valid.TotalPages);
        Assert.Equal(2, valid.Offset);
    }

    /// <summary>验证跳过策略允许一次正常轮询的迟到，并在错过多个周期后跳过执行。</summary>
    /// <remarks>同时检查短轮询下的一分钟边界，以及默认合并策略在相同迟到条件下仍会执行。</remarks>
    [Fact]
    public void SkipAllowsOneNormalPollButHonorsMissedSchedules()
    {
        var skip = ConsoleKit.Operations.JobSchedule.Default with { MisfirePolicy = "skip" };
        Assert.False(skip.Skip(1060, 1300, 300));
        Assert.False(skip.Skip(1000, 1300, 300));
        Assert.True(skip.Skip(1000, 1600, 300));
        Assert.True(skip.Skip(1000, 1060, 1));
        Assert.False(ConsoleKit.Operations.JobSchedule.Default.Skip(1000, 1600, 300));
    }

    /// <summary>让 100 个连接竞争同一会话的两个名额，验证并发累计和重复离开后的计数。</summary>
    /// <remarks>释放后可用原连接 ID 再次进入；另一个会话使用相同 ID 被拒后，其会话目录应保持为空。</remarks>
    [Fact]
    public void PresenceLimitsRemainAccurateAcrossConcurrentAdmissionsAndRepeatedLeaves()
    {
        var cfg = new Microsoft.Extensions.Configuration.ConfigurationManager();
        cfg["Realtime:MaxConnections"] = "4";
        cfg["Realtime:MaxSessionsPerBrowser"] = "2";
        var directory = new ConsoleKit.Realtime.PresenceDirectory(cfg);
        var admitted = new ConcurrentBag<string>();
        Parallel.For(0, 100, i =>
        {
            string id = i.ToString();
            if (directory.Enter(new(id, "t", "u", "first", "u@test", 0, () => { }))) admitted.Add(id);
        });
        Assert.Equal(2, admitted.Count);
        string leaving = admitted.First();
        Assert.NotNull(directory.Leave(leaving));
        Assert.Null(directory.Leave(leaving));
        Assert.True(directory.Enter(new(leaving, "t", "u", "first", "u@test", 0, () => { })));
        Assert.False(directory.Enter(new(leaving, "t", "u", "other", "u@test", 0, () => { })));
        Assert.Empty(directory.ForSession("other"));
        Assert.Equal(2, directory.ForTenant("t").Length);
    }

    [Fact]
    public void SharedResourceAndLocalizedExportsSupportZhCnAndEnUs()
    {
        Assert.True(SharedResource.IsSupported("zh-CN"));
        Assert.True(SharedResource.IsSupported("en-US"));
        Assert.False(SharedResource.IsSupported("fr-FR"));
        Assert.Equal(SharedResource.SupportedLocales.Select(x => x.Key), SharedResource.SupportedCultures.Select(x => x.Name));
        Assert.True(ConsoleKit.Configuration.MenuNodeContract.LabelsEqual(
            new Dictionary<string, string> { ["zh-CN"] = "财务", ["en-US"] = "Finance" },
            new Dictionary<string, string> { ["en-US"] = "Finance", ["zh-CN"] = "财务" }));
        Assert.True(ConsoleKit.Configuration.MenuNodeContract.LabelsEqual(new Dictionary<string, string>(), null));
        Assert.False(ConsoleKit.Configuration.MenuNodeContract.LabelsEqual(
            new Dictionary<string, string> { ["en-US"] = "Finance" },
            new Dictionary<string, string> { ["en-US"] = "Billing" }));
        Assert.Equal("当前租户：启用成员 3 位，角色 2 个，启用任务 1 个。", SharedResource.Get("zh-CN", "jobs.summary.body", 3, 2, 1));
        Assert.Equal("Current tenant: 3 active members, 2 roles, 1 enabled jobs.", SharedResource.Get("en-US", "jobs.summary.body", 3, 2, 1));
        Assert.Equal("数据应包含 1–50 行。", SharedResource.Get("zh-CN", "transfer.error.row_range", 50));
        Assert.Equal("The file must contain 1–50 data rows.", SharedResource.Get("en-US", "transfer.error.row_range", 50));

        string[] zhHeaders = [
            SharedResource.Get("zh-CN", "transfer.dictionary.group"),
            SharedResource.Get("zh-CN", "transfer.dictionary.key"),
            SharedResource.Get("zh-CN", "transfer.dictionary.label"),
            SharedResource.Get("zh-CN", "transfer.dictionary.active")];
        string[] enHeaders = [
            SharedResource.Get("en-US", "transfer.dictionary.group"),
            SharedResource.Get("en-US", "transfer.dictionary.key"),
            SharedResource.Get("en-US", "transfer.dictionary.label"),
            SharedResource.Get("en-US", "transfer.dictionary.active")];

        var zhCsv = ConsoleKit.Files.TransferFileCodec.Csv(zhHeaders, [["status", "open", "启用", "true"]]);
        using var zhStream = new MemoryStream(zhCsv);
        var parsed = ConsoleKit.Files.TransferFileCodec.ReadCsv(zhStream, ["Group", "Key", "Label", "Active"], [zhHeaders, enHeaders]).ToList();
        Assert.Single(parsed);
        Assert.Equal(["status", "open", "启用", "true"], parsed[0].Cells);

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddLocalization();
        using var provider = services.BuildServiceProvider();
        var localizer = provider.GetRequiredService<IStringLocalizer<SharedResource>>();
        var originalCulture = System.Globalization.CultureInfo.CurrentUICulture;
        try
        {
            System.Globalization.CultureInfo.CurrentUICulture = System.Globalization.CultureInfo.GetCultureInfo("en-US");
            var csv = System.Text.Encoding.UTF8.GetString(ConsoleKit.Operations.FieldAudit.Csv([], localizer)).TrimStart('\uFEFF');
            Assert.StartsWith("\"ID\",\"UTC Time\",\"Module\",\"Action\",\"Outcome\",\"Actor\",\"Target\",\"Changes\"", csv);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentUICulture = originalCulture;
        }
    }

    sealed class FixedClock : TimeProvider
    {
        /// <summary>为 ID 并发测试提供恒定时刻，使所有请求在相同的物理时间上竞争序列。</summary>
        /// <returns>固定的 2026 年 1 月 1 日零时 UTC。</returns>
        public override DateTimeOffset GetUtcNow() => new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    }
}
