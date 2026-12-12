using SteamPadBattery.Probe;

// 最小验证程序：枚举 VID 0x28DE 的 HID 设备，从 usage 0x0001 的配对插槽
// 接口读取 0x43 电源报告（约 3.5 秒一帧），打印真实电量。只读，不写入。

Console.OutputEncoding = System.Text.Encoding.UTF8;
Console.WriteLine("=== SteamPad Battery 电量读取探测 ===");
Console.WriteLine();

List<Hid.DeviceInfo> devices;
try
{
    devices = Hid.EnumerateDevices();
}
catch (Exception ex)
{
    Console.WriteLine("枚举设备失败: " + ex.Message);
    return 1;
}

var valve = devices.Where(d => d.Vid == Hid.ValveVid).ToList();
Console.WriteLine($"共枚举 {devices.Count} 个 HID 设备，其中 Valve (VID 0x28DE) {valve.Count} 个：");
foreach (var d in valve)
{
    Console.WriteLine($"  PID=0x{d.Pid:X4} usagePage=0x{d.UsagePage:X4} usage=0x{d.Usage:X4}  {d.Path}");
}
Console.WriteLine();

// 候选：Valve 的 0xFF00 集合（配对插槽 usage 0x0001）或直连手柄
var candidates = valve.Where(d => d.IsValveVendorCollection).ToList();
if (candidates.Count == 0)
{
    Console.WriteLine("未找到 VID 0x28DE / usagePage 0xFF00 的设备。接收器是否插好？");
    foreach (var d in valve) d.Dispose();
    return 2;
}

const int timeoutMs = 300;
const int totalWaitMs = 15000; // 0x43 约 3.5 秒一帧，留足余量
var buffer = new byte[64];
var started = Environment.TickCount;
int framesSeen = 0;
bool gotPower = false;
bool disconnected = false;

foreach (var dev in candidates)
{
    Console.WriteLine($"尝试设备 PID=0x{dev.Pid:X4} usage=0x{dev.Usage:X4} ...");
    while (Environment.TickCount - started < totalWaitMs && !gotPower)
    {
        bool? ok = Hid.TryRead(dev.Handle, buffer, timeoutMs);
        if (ok == false)
        {
            Console.WriteLine("  设备读取失败（可能已断开）。");
            disconnected = true;
            break;
        }
        if (ok != true) continue; // 超时，继续等
        byte reportId = buffer[0];
        if (reportId == Hid.RptPower && buffer.Length >= Hid.RptPowerLen)
        {
            gotPower = true;
            framesSeen++;
            byte state = buffer[1];
            int percent = buffer[2];
            ushort cellMv = (ushort)(buffer[3] | (buffer[4] << 8));
            ushort supplyMv = (ushort)(buffer[7] | (buffer[8] << 8));
            ushort currentMa = (ushort)(buffer[9] | (buffer[10] << 8));

            string stateText = state switch
            {
                0x01 => "放电中",
                0x02 => "充电中",
                0x04 => "已充满",
                _ => $"未知(0x{state:X2})"
            };
            Console.WriteLine();
            Console.WriteLine(">>> 成功读取真实硬件数据！");
            Console.WriteLine($"    报告 ID   : 0x{reportId:X2}");
            Console.WriteLine($"    电量      : {percent}%");
            Console.WriteLine($"    状态      : {stateText}");
            Console.WriteLine($"    电芯电压  : {cellMv} mV");
            Console.WriteLine($"    供电电压  : {supplyMv} mV");
            Console.WriteLine($"    充电电流  : {currentMa} mA");
            Console.WriteLine($"    原始数据  : {Convert.ToHexString(buffer, 0, Hid.RptPowerLen)}");
        }
        else
        {
            framesSeen++;
            // 其他报告（如 0x42 高频状态流）直接跳过
        }
    }
    if (gotPower || disconnected) break;
}

Console.WriteLine();
if (gotPower)
{
    Console.WriteLine($"验证完成：共处理 {framesSeen} 帧输入报告。");
    foreach (var d in devices) d.Dispose();
    return 0;
}
Console.WriteLine(disconnected ? "验证失败：设备在等待期间断开。" : "验证失败：15 秒内未收到 0x43 电源报告。");
foreach (var d in devices) d.Dispose();
return 3;