using SteamPadBattery;

namespace SteamPadBattery.App;

/// <summary>0x43 报告状态字节（buffer[1]）的含义。</summary>
public enum ChargeState
{
    Unknown = 0,
    Discharging = 1, // 0x01 放电中
    Charging = 2,    // 0x02 充电中
    Full = 3,        // 0x04 已充满
}

/// <summary>电池状态快照（不可变；UI 线程通过 <see cref="BatteryMonitor.Snapshot"/> 读取）。</summary>
public readonly record struct BatterySnapshot
{
    /// <summary>接收器（VID 0x28DE 设备）当前是否插入。</summary>
    public bool DonglePresent { get; init; }

    /// <summary>电量百分比，-1 表示尚未收到任何数据。</summary>
    public int Percent { get; init; } = -1;

    /// <summary>充放电状态。</summary>
    public ChargeState Charge { get; init; } = ChargeState.Unknown;

    /// <summary>电芯电压（毫伏），0 表示未知。</summary>
    public int CellMillivolts { get; init; }

    /// <summary>最近一次收到 0x43 电源报告的 UTC 时间。</summary>
    public DateTime LastFrameUtc { get; init; } = DateTime.MinValue;

    /// <summary>最近 10 秒内收到过电源报告（手柄在线）。</summary>
    public bool HasPadData =>
        DonglePresent && (DateTime.UtcNow - LastFrameUtc).TotalSeconds < 10;

    public BatterySnapshot() { } // 结构体带初始化器需要显式无参构造函数
}

/// <summary>
/// 后台监控：枚举 Valve HID 接口，共享方式打开（不独占、不影响 Steam），
/// 轮询读取，解析 0x43 电源报告；设备拔出/重新插入时自动重新枚举。
/// 只读使用，绝不向设备写入。
/// </summary>
public sealed class BatteryMonitor : IDisposable
{
    private const int NoDevicePollMs = 3000;  // 无设备时的重试间隔
    private const int ReadTimeoutMs = 60;     // 单个接口的单次读超时
    private const int FloodThrottleMs = 3;    // 读到高频报告（0x42）后的限流间隔

    private readonly object _lock = new();
    private readonly ManualResetEventSlim _stopEvent = new(false);
    private readonly List<Hid.DeviceInfo> _devices = new();
    private BatterySnapshot _snapshot;
    private Thread? _thread;
    private volatile bool _running;

    public BatterySnapshot Snapshot
    {
        get { lock (_lock) return _snapshot; }
    }

    public void Start()
    {
        if (_running) return;
        _running = true;
        _thread = new Thread(Run) { IsBackground = true, Name = "BatteryMonitor" };
        _thread.Start();
    }

    /// <summary>用户点"刷新"：关闭全部句柄并立即重新枚举。</summary>
    public void Refresh()
    {
        lock (_lock)
        {
            foreach (var d in _devices) d.Dispose();
            _devices.Clear();
            _snapshot = _snapshot with { DonglePresent = false };
        }
        Enumerate();
    }

    public void Dispose()
    {
        _running = false;
        _stopEvent.Set();
        _thread?.Join(TimeSpan.FromSeconds(5));
        lock (_lock)
        {
            foreach (var d in _devices) d.Dispose();
            _devices.Clear();
        }
        _stopEvent.Dispose();
    }

    private void Run()
    {
        Enumerate(); // 启动时立即枚举一次
        var buffer = new byte[64];
        while (_running)
        {
            List<Hid.DeviceInfo> devices;
            lock (_lock) devices = _devices;

            if (devices.Count == 0)
            {
                lock (_lock)
                {
                    if (_snapshot.DonglePresent)
                        _snapshot = _snapshot with { DonglePresent = false };
                }
                _stopEvent.Wait(NoDevicePollMs); // 未插接收器，定时重试
                if (!_running) break;
                Enumerate();
                continue;
            }

            bool anyDead = false;
            foreach (var dev in devices)
            {
                if (!_running) break;
                bool? ok = Hid.TryRead(dev.Handle, buffer, ReadTimeoutMs);
                if (ok == false) // 设备错误/断开
                {
                    anyDead = true;
                    break;
                }
                if (ok != true) continue; // 超时，轮到下一个接口

                if (buffer[0] == Hid.RptPower && buffer.Length >= Hid.RptPowerLen)
                    Parse(buffer);
                else
                    Thread.Sleep(FloodThrottleMs); // 0x42 等高频报告：限流，保持低 CPU
            }

            if (anyDead)
            {
                // 拔出或接口失效：全部关闭后重新枚举（支持重连）
                lock (_lock)
                {
                    foreach (var d in _devices) d.Dispose();
                    _devices.Clear();
                }
                if (!_running) break;
                Enumerate();
            }
        }

        lock (_lock)
        {
            foreach (var d in _devices) d.Dispose();
            _devices.Clear();
        }
    }

    private void Enumerate()
    {
        var all = Hid.EnumerateDevices();
        var valve = new List<Hid.DeviceInfo>();
        foreach (var d in all)
        {
            if (d.Vid == Hid.ValveVid) valve.Add(d);
            else d.Dispose(); // 非 Valve 设备立即释放句柄
        }
        lock (_lock)
        {
            _devices.Clear();
            _devices.AddRange(valve);
            if (valve.Count > 0)
                _snapshot = _snapshot with { DonglePresent = true };
        }
    }

    /// <summary>解析 0x43 电源报告（布局参考 fraustiz/steam-controller-battery 实机结论）。</summary>
    private void Parse(byte[] b)
    {
        int percent = Math.Clamp((int)b[2], 0, 100);
        int cellMv = b[3] | (b[4] << 8);
        var charge = b[1] switch
        {
            0x01 => ChargeState.Discharging,
            0x02 => ChargeState.Charging,
            0x04 => ChargeState.Full,
            _ => ChargeState.Unknown,
        };
        lock (_lock)
        {
            _snapshot = _snapshot with
            {
                DonglePresent = true,
                Percent = percent,
                Charge = charge,
                CellMillivolts = cellMv,
                LastFrameUtc = DateTime.UtcNow,
            };
        }
    }
}