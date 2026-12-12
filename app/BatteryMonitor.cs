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

    public int Generation { get; init; }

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
    private BatterySnapshot _snapshot = new();
    private Thread? _thread;
    private volatile bool _running;
    private int _requestedGeneration;

    public BatterySnapshot Snapshot
    {
        get { lock (_lock) return _snapshot; }
    }

    private bool _disposed;
    private bool _runningWorker;

    public void Start()
    {
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_running) return;
            _runningWorker = true;
            _running = true;
            _thread = new Thread(Run) { IsBackground = true, Name = "BatteryMonitor" };
            _thread.Start();
        }
    }

    /// <summary>
    /// 用户点"刷新"：只置标志，由监控线程在循环内统一执行关闭与重新枚举。
    /// 不能在调用线程直接操作 _devices/句柄，否则与轮询线程竞争导致崩溃。
    /// </summary>
    public int Refresh() => Interlocked.Increment(ref _requestedGeneration);

    public void Dispose()
    {
        Thread? worker;
        lock (_lock)
        {
            if (_disposed) return;
            _disposed = true;
            _running = false;
            if (_runningWorker) _stopEvent.Set();
            worker = _thread;
        }
        if (worker == null) _stopEvent.Dispose();
        else if (!worker.Join(TimeSpan.FromSeconds(5)))
            CrashLog.Write(new TimeoutException("监控线程仍在退出，资源由该线程释放。"));
    }

    private void Run()
    {
        try { Poll(); }
        catch (Exception ex) { CrashLog.Write(ex); }
        finally
        {
            foreach (var device in _devices) device.Dispose();
            _devices.Clear();
            lock (_lock)
            {
                _runningWorker = false;
                _stopEvent.Dispose();
            }
        }
    }

    private void Poll()
    {
        while (_running)
        {
            Enumerate();
            int generation = Snapshot.Generation;
            using var round = new CancellationTokenSource();
            try
            {
                Parallel.ForEach(_devices, dev =>
                {
                    var buffer = new byte[64];
                    while (_running && !round.IsCancellationRequested &&
                           generation == Volatile.Read(ref _requestedGeneration))
                    {
                        bool? ok = Hid.TryRead(dev.Handle, buffer, ReadTimeoutMs, out var received);
                        if (ok == false)
                        {
                            round.Cancel();
                            break;
                        }
                        if (ok == true && received >= Hid.RptPowerLen && buffer[0] == Hid.RptPower)
                            Parse(buffer);
                    }
                });
                if (_devices.Count == 0) _stopEvent.Wait(NoDevicePollMs);
                else if (round.IsCancellationRequested) _stopEvent.Wait(300);
            }
            finally
            {
                foreach (var device in _devices) device.Dispose();
                _devices.Clear();
            }
        }
    }

    private void Enumerate()
    {
        int generation = Volatile.Read(ref _requestedGeneration);
        var all = Hid.EnumerateDevices();
        var valve = new List<Hid.DeviceInfo>();
        foreach (var d in all)
        {
            if (d.IsValveVendorCollection && d.Pid == Hid.DonglePid && d.Usage == Hid.UsageSlot) valve.Add(d);
            else d.Dispose(); // 非 Valve 设备立即释放句柄
        }
        lock (_lock)
        {
            _devices.Clear();
            _devices.AddRange(valve);
            _snapshot = new BatterySnapshot { DonglePresent = valve.Count > 0, Generation = generation };
        }
    }

    /// <summary>解析 0x43 电源报告（布局参考 fraustiz/steam-controller-battery 实机结论）。</summary>
    private void Parse(byte[] b)
    {
        if (b[2] > 100 || (b[1] == 0 && b[2] == 0 && b[3] == 0 && b[4] == 0)) return;
        int percent = b[2];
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