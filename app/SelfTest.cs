using SteamPadBattery;

namespace SteamPadBattery.App;

/// <summary>
/// 命令行自检（--selftest）：不开托盘、不弹通知，直接枚举 Valve 设备、
/// 读取 0x43 电源报告并打印原始字节与解析结果，供实机验证。
/// </summary>
internal static class SelfTest
{
    public static int Run()
    {
        Native.AttachParentConsole();
        try { Console.OutputEncoding = System.Text.Encoding.UTF8; }
        catch { /* 无控制台时忽略 */ }

        Console.WriteLine("== SteamPad Battery 自检 ==");
        Console.WriteLine("枚举 HID 设备…");
        var devices = Hid.EnumerateDevices();
        var valve = devices.Where(d => d.Vid == Hid.ValveVid).ToList();
        foreach (var d in devices.Where(d => d.Vid != Hid.ValveVid)) d.Dispose();

        Console.WriteLine($"共 {devices.Count} 个 HID 设备，其中 Valve({Hid.ValveVid:X4}) 接口 {valve.Count} 个：");
        foreach (var d in valve)
            Console.WriteLine($"  - {d.Path}  PID={d.Pid:X4} usage=0x{d.UsagePage:X4}/0x{d.Usage:X4}");

        if (valve.Count == 0)
        {
            Console.WriteLine("未找到接收器。请确认已插入 VID 28DE:PID 1304 的接收器。");
            return 1;
        }

        var buffer = new byte[64];
        DateTime start = DateTime.UtcNow;
        const int readTimeoutMs = 300;      // 单次读超时（与探测程序一致）
        const int ifaceWindowMs = 12000;   // 每个接口最多等 12 秒（0x43 约 0.3Hz，需覆盖多个周期）
        const int totalWindowMs = 70000;   // 全部接口总时间上限

        bool anyPower = false, anyValidPower = false;

        foreach (var dev in valve)
        {
            if ((DateTime.UtcNow - start).TotalMilliseconds > totalWindowMs)
            {
                Console.WriteLine("已达总时间上限，跳过剩余接口。");
                break;
            }
            using (dev)
            {
                Console.WriteLine($"尝试读取接口: {dev.Path}");
                var reportIds = new SortedSet<byte>();
                int frames = 0, powerFrames = 0, validPowerFrames = 0;
                string? firstPowerHex = null;
                var ifaceStart = Environment.TickCount;
                while (Environment.TickCount - ifaceStart < ifaceWindowMs)
                {
                    bool? ok = Hid.TryRead(dev.Handle, buffer, readTimeoutMs);
                    if (ok == false)
                    {
                        Console.WriteLine("  读取失败（设备断开）。");
                        break;
                    }
                    if (ok != true) continue; // 超时，继续等
                    frames++;
                    reportIds.Add(buffer[0]); // 0x42 等高频流只计数，不逐帧打印

                    if (buffer[0] == Hid.RptPower && buffer.Length >= Hid.RptPowerLen)
                    {
                        powerFrames++;
                        int percent = Math.Clamp((int)buffer[2], 0, 100);
                        int cellMv = buffer[3] | (buffer[4] << 8);
                        string charge = buffer[1] switch
                        {
                            0x01 => "放电中",
                            0x02 => "充电中",
                            0x04 => "已充满",
                            _ => $"未知(0x{buffer[1]:X2})",
                        };
                        bool valid = cellMv > 0; // 电芯电压为 0 的 0x43 帧视为无效
                        if (valid) validPowerFrames++;
                        if (firstPowerHex == null)
                            firstPowerHex = Convert.ToHexString(buffer, 0, Hid.RptPowerLen);
                        Console.WriteLine($"  0x43 帧 #{powerFrames}: 电量={percent}% 状态={charge} " +
                            $"电芯={cellMv}mV 原始={firstPowerHex}{(valid ? "" : "（无效帧：电芯电压为 0）")}");
                    }
                }
                Console.WriteLine($"  本接口共 {frames} 帧、{reportIds.Count} 种报告 ID" +
                    (reportIds.Count > 0 ? "（" + string.Join(", ", reportIds.Select(id => "0x" + id.ToString("X2"))) + "）" : "") +
                    $"，其中 0x43 电源帧 {powerFrames} 个（有效 {validPowerFrames} 个）。");

                if (powerFrames > 0) anyPower = true;
                if (validPowerFrames > 0) anyValidPower = true;
            }
        }

        Console.WriteLine();
        if (anyValidPower)
        {
            Console.WriteLine("自检成功：已读取到手柄真实电量。");
            return 0;
        }
        if (anyPower)
        {
            Console.WriteLine("自检警告：只收到电芯电压为 0 的无效 0x43 帧，未读到有效电量数据。");
            return 1;
        }
        Console.WriteLine($"超时：每个接口最多 {ifaceWindowMs / 1000} 秒、共 {valve.Count} 个接口内未读到 0x43 电源报告。");
        return 1;
    }
}