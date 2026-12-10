using System.Diagnostics;
using System.Globalization;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Security;

namespace ConsoleKit.Operations;

// 采集服务器指标并计算相邻采样之间的变化率。
/// <summary>描述进程内存、线程、运行时长及 CPU 用量。</summary>
/// <param name="Pid">被监控进程的系统标识。</param>
/// <param name="UptimeSeconds">从进程开始运行到采样时刻经过的秒数。</param>
/// <param name="CpuPercent">采样间隔内的 CPU 使用率百分比。</param>
/// <param name="WorkingSetBytes">进程当前驻留物理内存的工作集大小，单位字节；系统无法读取时为空。</param>
/// <param name="PrivateBytes">当前进程独占的内存大小，单位字节；系统无法读取时为空。</param>
/// <param name="GcHeapBytes">最近一次垃圾回收报告的托管堆大小，单位字节。</param>
/// <param name="ManagedBytes">本次采样时 GC.GetTotalMemory(false) 估计的已分配托管内存，单位字节。</param>
/// <param name="ThreadCount">采样点记录的进程线程数。</param>
/// <param name="EffectiveLogicalProcessors">运行时向当前进程报告的可用逻辑处理器数，用于归一化进程 CPU 使用率。</param>
sealed record ProcessMonitor(int Pid, double UptimeSeconds, double? CpuPercent, long? WorkingSetBytes,
    long? PrivateBytes, long GcHeapBytes, long ManagedBytes, int? ThreadCount, int EffectiveLogicalProcessors);
/// <summary>保存主机 CPU、负载、内存以及指标适用范围。</summary>
/// <param name="LogicalProcessors">相应主机或进程可用的逻辑处理器数。</param>
/// <param name="CpuPercent">采样间隔内的 CPU 使用率百分比。</param>
/// <param name="Load1m">Linux 最近 1 分钟的平均负载；无法读取时为空。</param>
/// <param name="Load5m">Linux 最近 5 分钟的平均负载；无法读取时为空。</param>
/// <param name="Load15m">Linux 最近 15 分钟的平均负载；无法读取时为空。</param>
/// <param name="TotalMemoryBytes">系统报告的物理内存总量，单位字节；平台未提供时为空。</param>
/// <param name="AvailableMemoryBytes">系统报告的可用物理内存，单位字节；平台未提供时为空。</param>
/// <param name="Scope">当前指标适用的采集范围。</param>
sealed record HostMonitor(int? LogicalProcessors, double? CpuPercent, double? Load1m, double? Load5m, double? Load15m,
    long? TotalMemoryBytes, long? AvailableMemoryBytes, string Scope);
/// <summary>保存单个网络接口的累计收发字节和区间速率。</summary>
/// <param name="Name">供存储或展示的名称。</param>
/// <param name="ReceivedBytes">采样时网络接口的累计字节计数。</param>
/// <param name="SentBytes">采样时网络接口的累计字节计数。</param>
/// <param name="ReceiveBytesPerSecond">相邻采样换算的网络吞吐量，单位字节每秒。</param>
/// <param name="SendBytesPerSecond">相邻采样换算的网络吞吐量，单位字节每秒。</param>
sealed record InterfaceMonitor(string Name, long ReceivedBytes, long SentBytes,
    double? ReceiveBytesPerSecond, double? SendBytesPerSecond);
/// <summary>汇总各网络接口的累计字节及可计算的收发速率。</summary>
/// <param name="ReceivedBytes">采样时网络接口的累计字节计数。</param>
/// <param name="SentBytes">采样时网络接口的累计字节计数。</param>
/// <param name="ReceiveBytesPerSecond">相邻采样换算的网络吞吐量，单位字节每秒。</param>
/// <param name="SendBytesPerSecond">相邻采样换算的网络吞吐量，单位字节每秒。</param>
/// <param name="Interfaces">各网卡的采样记录。</param>
/// <param name="RateInterfaceCount">具有可计算速率基线的网卡数量。</param>
/// <param name="Scope">当前指标适用的采集范围。</param>
sealed record NetworkMonitor(long? ReceivedBytes, long? SentBytes, double? ReceiveBytesPerSecond,
    double? SendBytesPerSecond, InterfaceMonitor[] Interfaces, int RateInterfaceCount, string Scope);
/// <summary>组合一次采样的时间、进程、主机和网络视图。</summary>
/// <param name="SampledAt">创建此次监控快照的采样时间。</param>
/// <param name="SampleSeconds">连续两次采样之间的实际秒数，保留三位小数；首次采样或间隔非正时为空。</param>
/// <param name="Os">运行时报告的操作系统描述。</param>
/// <param name="Machine">运行采样服务的主机名称。</param>
/// <param name="Process">本次采样的服务进程 CPU、线程和内存指标。</param>
/// <param name="Host">本轮采集的平台 CPU、负载和物理内存指标。</param>
/// <param name="Network">本轮可见非回环网络接口的累计流量、速率及逐接口明细。</param>
sealed record MonitorSnapshot(DateTimeOffset SampledAt, double? SampleSeconds, string Os, string Machine,
    ProcessMonitor Process, HostMonitor Host, NetworkMonitor Network);

/// <summary>初始化监控采样周期和日志依赖。</summary>
/// <param name="configuration">当前应用配置，从对应模块配置节读取所需选项。</param>
/// <param name="log">记录当前模块运行与异常信息的日志服务。</param>
sealed class MonitorSampler(IConfiguration configuration, ILogger<MonitorSampler> log) : BackgroundService
{
    MonitorSnapshot? latest;
    /// <summary>原子读取最近完成的采样快照；首次采样前为 null。</summary>
    /// <value>最新的完整快照；没有样本时为 null。</value>
    public MonitorSnapshot? Latest => Volatile.Read(ref latest);

    /// <summary>周期采集主机与进程指标并发布只读快照，响应主机停止信号。</summary>
    /// <param name="stop">由调用方传入的取消信号，在等待或读写期间传递给底层操作。</param>
    /// <returns>在采样循环响应停止信号后结束的任务。</returns>
    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        using var p = System.Diagnostics.Process.GetCurrentProcess();
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Clamp(configuration.RequireValue<int>("Console:MonitorSampleSeconds"), 1, 30)));
        var started = Safe(() => p.StartTime.ToUniversalTime()) ?? DateTime.UtcNow;
        Sample? previous = null;
        try
        {
            do
            {
                try
                {
                    var sample = Capture(p);
                    Volatile.Write(ref latest, Snapshot(p.Id, started, sample, previous));
                    previous = sample;
                }
                catch (Exception ex) when (!stop.IsCancellationRequested && IsUnavailable(ex))
                {
                    log.LogDebug("Resource monitor sample was unavailable ({ErrorType}).", ex.GetType().Name);
                }
            } while (await timer.WaitForNextTickAsync(stop));
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
    }

    /// <summary>刷新进程状态并读取平台可用的 CPU、内存和网卡原始计数。</summary>
    /// <param name="p">当前宿主进程，用于刷新 CPU、线程和内存计数。</param>
    /// <returns>本次进程、主机和网络接口的原始采样计数，供两次采样间计算利用率。</returns>
    static Sample Capture(System.Diagnostics.Process p)
    {
        p.Refresh();
        Cpu? hostCpu = null;
        int? hostLogical = null;
        long? total = null, available = null;
        double? load1 = null, load5 = null, load15 = null;
        if (OperatingSystem.IsLinux())
        {
            var cpu = Read("/proc/stat", lines =>
            {
                var global = lines.FirstOrDefault(l => l.StartsWith("cpu ", StringComparison.Ordinal));
                if (global is null) return (Cpu: (Cpu?)null, Logical: (int?)null);
                var fields = Words(global);
                var values = fields.Skip(1).Take(8).Select(x => long.Parse(x, CultureInfo.InvariantCulture)).ToArray();
                var cpus = lines.Count(l => l.Length > 4 && l.StartsWith("cpu", StringComparison.Ordinal) && char.IsAsciiDigit(l[3]));
                return (Cpu: values.Length < 4 ? null : new Cpu(values.Sum(), values[3] + (values.ElementAtOrDefault(4))), Logical: cpus > 0 ? cpus : (int?)null);
            });
            if (cpu is { } lc) { hostCpu = lc.Cpu; hostLogical = lc.Logical; }
            var memory = Read("/proc/meminfo", lines =>
            {
                var wanted = new Dictionary<string, long>(StringComparer.Ordinal);
                foreach (var line in lines)
                {
                    var parts = Words(line);
                    if (parts.Length >= 3 && (parts[0] is "MemTotal:" or "MemAvailable:") && parts[2] == "kB")
                        wanted[parts[0]] = checked(long.Parse(parts[1], CultureInfo.InvariantCulture) * 1024);
                }
                return (Total: wanted.TryGetValue("MemTotal:", out var t) ? t : (long?)null, Available: wanted.TryGetValue("MemAvailable:", out var a) ? a : (long?)null);
            });
            if (memory is { } lm) { total = lm.Total; available = lm.Available; }
            var load = Read("/proc/loadavg", lines =>
            {
                var f = Words(lines[0]); return (double.Parse(f[0], CultureInfo.InvariantCulture), double.Parse(f[1], CultureInfo.InvariantCulture), double.Parse(f[2], CultureInfo.InvariantCulture));
            });
            if (load is { } ll) { load1 = ll.Item1; load5 = ll.Item2; load15 = ll.Item3; }
        }
        else if (OperatingSystem.IsWindows())
        {
            hostLogical = Safe(() => checked((int)GetActiveProcessorCount(0xffff)));
            // On hosts with multiple processor groups, GetSystemTimes is group-scoped;
            // do not present it as an all-system percentage.
            hostCpu = hostLogical is > 64 ? null : Safe(ReadWindowsCpu);
            var memory = Safe(ReadWindowsMemory);
            if (memory is { } wm) { total = wm.Total; available = wm.Available; }
        }
        return new(DateTimeOffset.UtcNow, Stopwatch.GetTimestamp(), Safe(() => p.TotalProcessorTime.Ticks),
            Safe(() => p.WorkingSet64), Safe(() => p.PrivateMemorySize64), Safe(() => p.Threads.Count),
            GC.GetGCMemoryInfo().HeapSizeBytes, GC.GetTotalMemory(false),
            hostCpu, hostLogical, total, available, load1, load5, load15, ReadInterfaces());
    }

    /// <summary>根据当前与前一次原始计数计算监控视图，首轮缺乏基线的速率留空。</summary>
    /// <param name="pid">被监控进程的系统标识。</param>
    /// <param name="began">进程启动时刻。</param>
    /// <param name="now">本次采样快照，用于计算时间差和计数差。</param>
    /// <param name="previous">上一轮采样值；首次采样时为空。</param>
    /// <returns>整合进程、主机和网络指标的监控快照。</returns>
    static MonitorSnapshot Snapshot(int pid, DateTime began, Sample now, Sample? previous)
    {
        var interval = previous is null ? (double?)null : Stopwatch.GetElapsedTime(previous.Tick, now.Tick).TotalSeconds;
        double? processCpu = null, hostCpu = null;
        if (interval is > 0 && previous?.CpuTimeTicks is long oldCpu && now.CpuTimeTicks is long newCpu && newCpu >= oldCpu)
        {
            processCpu = Rounded(100 * TimeSpan.FromTicks(newCpu - oldCpu).TotalSeconds / (interval.Value * Environment.ProcessorCount));
        }
        if (previous?.HostCpu is Cpu old && now.HostCpu is Cpu next && next.Total > old.Total && next.Idle >= old.Idle)
        {
            var total = next.Total - old.Total;
            hostCpu = Rounded(100d * (total - (next.Idle - old.Idle)) / total);
        }
        var interfaces = now.Nics.Values.Select(row =>
        {
            var oldNic = previous?.Nics.GetValueOrDefault(row.Id);
            return new InterfaceMonitor(row.Name, row.Received, row.Sent, Rate(oldNic?.Received, row.Received, interval), Rate(oldNic?.Sent, row.Sent, interval));
        }).OrderBy(x => x.Name, StringComparer.Ordinal).ToArray();
        var observed = interfaces.Where(i => i.ReceiveBytesPerSecond.HasValue && i.SendBytesPerSecond.HasValue).ToArray();
        return new(now.At, interval is > 0 ? Math.Round(interval.Value, 3) : null, RuntimeInformation.OSDescription, Environment.MachineName,
            new(pid, Math.Max(0, (now.At.UtcDateTime - began).TotalSeconds), processCpu, now.Working, now.Private, now.Heap, now.Managed, now.Threads, Environment.ProcessorCount),
            new(now.HostLogical, hostCpu, now.Load1, now.Load5, now.Load15, now.Total, now.Available,
                OperatingSystem.IsLinux() ? "linux-procfs" : OperatingSystem.IsWindows() ? "windows-system" : "unavailable"),
            new(interfaces.Length == 0 ? null : interfaces.Sum(x => x.ReceivedBytes), interfaces.Length == 0 ? null : interfaces.Sum(x => x.SentBytes),
                observed.Length == 0 ? null : Math.Round(observed.Sum(x => x.ReceiveBytesPerSecond!.Value), 2),
                observed.Length == 0 ? null : Math.Round(observed.Sum(x => x.SendBytesPerSecond!.Value), 2),
                interfaces, observed.Length, "non-loopback-interfaces-visible-to-server"));
    }

    /// <summary>读取网络接口及其累计收发字节，以接口 ID 关联前后采样。</summary>
    /// <returns>按网络接口 ID 索引的累计发送和接收字节样本。</returns>
    static Dictionary<string, Nic> ReadInterfaces()
    {
        var result = new Dictionary<string, Nic>(StringComparer.Ordinal);
        try
        {
            foreach (var net in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (net.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                try
                {
                    var stats = net.GetIPStatistics();
                    if (stats.BytesReceived >= 0 && stats.BytesSent >= 0)
                        result[net.Id] = new(net.Id, net.Name, stats.BytesReceived, stats.BytesSent);
                }
                catch (Exception ex) when (IsUnavailable(ex)) { }
            }
        }
        catch (Exception ex) when (IsUnavailable(ex)) { }
        return result;
    }

    /// <summary>根据两次累计计数差和秒数计算速率。</summary>
    /// <param name="before">上一轮累计计数，首次采样时为空。</param>
    /// <param name="after">本轮累计计数。</param>
    /// <param name="seconds">采样或运行时间长度，单位秒。</param>
    /// <returns>每秒速率；无基线、计数回退或间隔非正时为 null。</returns>
    static double? Rate(long? before, long after, double? seconds)
        => before is long b && after >= b && seconds is > 0 ? Math.Round((after - b) / seconds.Value, 2) : null;
    /// <summary>将有限百分比限制在 0 到 100 并保留两位小数。</summary>
    /// <param name="x">尚未裁剪的百分比。</param>
    /// <returns>处理后的值；非有限数为 null。</returns>
    static double? Rounded(double x) => double.IsFinite(x) ? Math.Round(Math.Clamp(x, 0, 100), 2) : null;
    /// <summary>按空白字符切分系统指标文本，供平台采样器解析。</summary>
    /// <param name="text">要处理的原始文本。</param>
    /// <returns>按空白分隔并排除空项的字段数组。</returns>
    static string[] Words(string text) => text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
    /// <summary>从文件读取行并调用解析函数，平台指标不可用时返回 null。</summary>
    /// <typeparam name="T">由采样源解析出的值类型。</typeparam>
    /// <param name="path">待访问或校验的资源路径。</param>
    /// <param name="parse">把系统文件内容转换为指标值的解析函数。</param>
    /// <returns>文件解析结果；已识别的系统或数据源不可用异常返回 null。</returns>
    static T? Read<T>(string path, Func<string[], T> parse) where T : struct
        => Safe(() => parse(File.ReadAllLines(path)));
    /// <summary>读取可选平台指标；将已知的不可用异常转换为缺失值。</summary>
    /// <typeparam name="T">由采样源解析出的值类型。</typeparam>
    /// <param name="read">采集单个可选平台指标的委托。</param>
    /// <returns>读取到的采样值；遇到已识别的数据源不可用异常时为 null。</returns>
    static T? Safe<T>(Func<T> read) where T : struct
    {
        try { return read(); } catch (Exception ex) when (IsUnavailable(ex)) { return null; }
    }
    /// <summary>判断异常是否属于当前平台或数据源无法提供指标的可预期情况。</summary>
    /// <param name="ex">当前异常；正常断开连接时可为空。</param>
    /// <returns>异常属于可转换为缺失样本的系统访问、格式、平台或计数异常时为 true。</returns>
    static bool IsUnavailable(Exception ex) => ex is IOException or UnauthorizedAccessException or SecurityException or FormatException or OverflowException
        or IndexOutOfRangeException or InvalidOperationException or PlatformNotSupportedException or System.ComponentModel.Win32Exception
        or DllNotFoundException or EntryPointNotFoundException;

    /// <summary>读取 Windows 系统 CPU 总量和空闲时间。</summary>
    /// <returns>Windows 内核返回的 CPU 累计总时间和空闲时间样本。</returns>
    static Cpu ReadWindowsCpu()
    {
        if (!GetSystemTimes(out var idle, out var kernel, out var user)) throw new InvalidOperationException();
        return new(checked(Value(kernel) + Value(user)), Value(idle));
    }
    /// <summary>读取 Windows 的物理内存总量与可用量。</summary>
    /// <returns>物理内存总字节数与当前可用字节数。</returns>
    static (long Total, long Available) ReadWindowsMemory()
    {
        var memory = new WindowsMemory { Length = (uint)Marshal.SizeOf<WindowsMemory>() };
        if (!GlobalMemoryStatusEx(ref memory)) throw new InvalidOperationException();
        return (checked((long)memory.TotalPhysical), checked((long)memory.AvailablePhysical));
    }
    /// <summary>合并 FILETIME 高低位为计数器值，使用受检转换。</summary>
    /// <param name="ft">Windows API 返回的 FILETIME 高低位。</param>
    /// <returns>将两个 32 位分量合并后的 64 位时间计数。</returns>
    static long Value(System.Runtime.InteropServices.ComTypes.FILETIME ft)
        => checked((long)(((ulong)(uint)ft.dwHighDateTime << 32) | (uint)ft.dwLowDateTime));
    /// <summary>调用 Windows 内核读取系统空闲、内核及用户 CPU 时间。</summary>
    /// <param name="idle">由系统填充的累计 CPU 时间。</param>
    /// <param name="kernel">由系统填充的累计 CPU 时间。</param>
    /// <param name="user">接收用户态 CPU 时间的 FILETIME 输出参数。</param>
    /// <returns>系统成功填写空闲、内核和用户时间三个输出参数时为 true。</returns>
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GetSystemTimes(out System.Runtime.InteropServices.ComTypes.FILETIME idle,
        out System.Runtime.InteropServices.ComTypes.FILETIME kernel, out System.Runtime.InteropServices.ComTypes.FILETIME user);
    /// <summary>按处理器组查询 Windows 的活动逻辑处理器数量。</summary>
    /// <param name="group">Windows 处理器组编号。</param>
    /// <returns>指定处理器组中的活动逻辑处理器数。</returns>
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern uint GetActiveProcessorCount(ushort group);
    /// <summary>使用 Windows 内存状态结构读取物理内存信息。</summary>
    /// <param name="state">调用前填写长度，成功后由系统填入内存信息。</param>
    /// <returns>系统成功填充物理内存状态结构时为 true。</returns>
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GlobalMemoryStatusEx(ref WindowsMemory state);
    [StructLayout(LayoutKind.Sequential)]
    struct WindowsMemory
    {
        public uint Length, MemoryLoad;
        public ulong TotalPhysical, AvailablePhysical, TotalPageFile, AvailablePageFile, TotalVirtual, AvailableVirtual, AvailableExtendedVirtual;
    }
    /// <summary>保存主机 CPU 的累计总时间和空闲时间。</summary>
    /// <param name="Total">采样取得的对应累计值。</param>
    /// <param name="Idle">由系统填充的累计 CPU 时间。</param>
    readonly record struct Cpu(long Total, long Idle);
    /// <summary>保存按网卡 ID 匹配的累计收发计数。</summary>
    /// <param name="Id">要操作的记录在当前资源范围内的标识。</param>
    /// <param name="Name">供存储或展示的名称。</param>
    /// <param name="Received">采样时网络接口的累计字节计数。</param>
    /// <param name="Sent">采样时网络接口的累计字节计数。</param>
    sealed record Nic(string Id, string Name, long Received, long Sent);
    /// <summary>收集单个采样时刻的原始指标，供下一轮差量计算。</summary>
    /// <param name="At">记录对应事件的 Unix 时间戳，单位秒。</param>
    /// <param name="Tick">用于计算间隔的单调时钟采样值。</param>
    /// <param name="CpuTimeTicks">进程累计 CPU 时间，以 tick 表示。</param>
    /// <param name="Working">采样取得的对应累计值。</param>
    /// <param name="Private">采样取得的对应累计值。</param>
    /// <param name="Threads">采样点记录的进程线程数。</param>
    /// <param name="Heap">采样取得的对应累计值。</param>
    /// <param name="Managed">采样取得的对应累计值。</param>
    /// <param name="HostCpu">主机 CPU 原始计数。</param>
    /// <param name="HostLogical">相应主机或进程可用的逻辑处理器数。</param>
    /// <param name="Total">采样取得的对应累计值。</param>
    /// <param name="Available">采样取得的对应累计值。</param>
    /// <param name="Load1">对应分钟窗口内的系统平均负载。</param>
    /// <param name="Load5">对应分钟窗口内的系统平均负载。</param>
    /// <param name="Load15">对应分钟窗口内的系统平均负载。</param>
    /// <param name="Nics">各网卡的采样记录。</param>
    sealed record Sample(DateTimeOffset At, long Tick, long? CpuTimeTicks, long? Working, long? Private, int? Threads,
        long Heap, long Managed, Cpu? HostCpu, int? HostLogical, long? Total, long? Available, double? Load1, double? Load5, double? Load15,
        Dictionary<string, Nic> Nics);
}
