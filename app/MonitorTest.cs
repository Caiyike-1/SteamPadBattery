using System.Diagnostics;
using System.Text;

namespace SteamPadBattery.App;

/// <summary>
/// 隐藏自检（--monitor-test）：启动监控后从主线程反复调用 Refresh()，
/// 模拟用户点击托盘"刷新"，验证刷新与轮询线程之间无竞争、数据读取正常。
/// </summary>
internal static class MonitorTest
{
    /// <summary>结果同时写 UTF-8 日志文件，避免控制台重定向编码不可控导致无法判读。</summary>
    private static readonly List<string> _log = new();

    public static int Run()
    {
        try { Console.OutputEncoding = Encoding.UTF8; } catch { /* 无控制台时忽略 */ }

        using var monitor = new BatteryMonitor();
        monitor.Start();

        int generation = 0;
        bool first = WaitForData(monitor, generation, 20000);
        Print("刷新前", monitor.Snapshot);

        // 连续刷新 5 次：旧版实现在此场景下必现"集合已修改"崩溃
        for (int i = 0; i < 5; i++)
        {
            generation = monitor.Refresh();
            Thread.Sleep(300);
        }

        bool ok = WaitForData(monitor, generation, 20000);
        Print("刷新后", monitor.Snapshot);

        if (!first)
            Say("注意：刷新前未读到数据（请确认接收器已插入且手柄在线）。");
        Say(ok && first
            ? "监控自检通过：连续刷新未崩溃，电量数据读取正常。"
            : "监控自检未通过：请检查接收器/手柄状态后重试。");

        WriteLogFile(ok && first);
        return ok && first ? 0 : 1;
    }

    private static void WriteLogFile(bool passed)
    {
        try
        {
            _log.Add(passed ? "结果：通过" : "结果：未通过");
            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "SteamPadBattery");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "monitor-test.log"),
                string.Join(Environment.NewLine, _log), Encoding.UTF8);
        }
        catch { /* 日志失败不影响自检结论 */ }
    }

    private static bool WaitForData(BatteryMonitor monitor, int generation, int timeoutMs)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            var s = monitor.Snapshot;
            if (s.Generation >= generation && s.HasPadData && s.Percent is >= 0 and <= 100) return true;
            Thread.Sleep(200);
        }
        return false;
    }

    private static void Say(string line)
    {
        _log.Add(line);
        Console.WriteLine(line);
    }

    private static void Print(string label, BatterySnapshot s)
    {
        Say($"{label}: 接收器={(s.DonglePresent ? "已插入" : "未插入")} " +
            $"电量={s.Percent}% 状态={s.Charge} 电芯={s.CellMillivolts}mV 代次={s.Generation} 报告={s.LastFrameUtc:O}");
    }
}