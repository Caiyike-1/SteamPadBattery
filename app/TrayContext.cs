using System.Text;

namespace SteamPadBattery.App;

/// <summary>
/// 托盘应用主体：动态电量图标、悬停详情、低电量/插拔通知（去重）、
/// 右键菜单（刷新 / 开机自启 / 退出）。
/// </summary>
internal sealed class TrayContext : ApplicationContext
{
    private readonly BatteryMonitor _monitor = new();
    private readonly NotifyIcon _tray;
    private readonly System.Windows.Forms.Timer _timer;

    private IntPtr _iconHandle;
    private (bool Dongle, bool HasData, int Percent, ChargeState Charge) _lastKey;
    private BatterySnapshot _lastSnapshot;
    private bool _initialized;
    private bool _warned20;
    private bool _warned10;

    public TrayContext()
    {
        _tray = new NotifyIcon
        {
            Text = "SteamPad Battery",
            Visible = true,
            ContextMenuStrip = BuildMenu(),
        };
        Tick(force: true);
        _timer = new System.Windows.Forms.Timer { Interval = 1000 };
        _timer.Tick += (_, _) => Tick(force: false);
        _timer.Start();
        _monitor.Start();
    }

    private void Tick(bool force)
    {
        var s = _monitor.Snapshot;
        var key = (s.DonglePresent, s.HasPadData, s.Percent, s.Charge);
        if (force || key != _lastKey)
        {
            _lastKey = key;
            IntPtr h = BatteryIcon.CreateHandle(s);
            _tray.Icon = Icon.FromHandle(h);
            if (_iconHandle != IntPtr.Zero) Native.DestroyIcon(_iconHandle);
            _iconHandle = h;
        }
        _tray.Text = BuildTooltip(s);
        CheckNotifications(s);
        _lastSnapshot = s;
    }

    private static string BuildTooltip(BatterySnapshot s)
    {
        if (!s.DonglePresent)
            return "SteamPad 电池\n接收器未插入";

        var sb = new StringBuilder("SteamPad 电池\n");
        if (s.HasPadData)
        {
            sb.Append($"电量: {s.Percent}% · {ChargeText(s.Charge)}");
            if (s.CellMillivolts > 0) sb.Append($"\n电芯电压: {s.CellMillivolts} mV");
            sb.Append("\n接收器: 已插入");
        }
        else
        {
            sb.Append("电量: 暂无数据（手柄可能关机或超出范围）\n接收器: 已插入");
        }
        return sb.ToString();
    }

    private static string ChargeText(ChargeState charge) => charge switch
    {
        ChargeState.Discharging => "放电中",
        ChargeState.Charging => "充电中",
        ChargeState.Full => "已充满",
        _ => "状态未知",
    };

    /// <summary>插拔/低电量通知。全部基于状态迁移判断，同一事件只提醒一次。</summary>
    private void CheckNotifications(BatterySnapshot s)
    {
        var prev = _lastSnapshot;
        if (!_initialized)
        {
            _initialized = true; // 首次刷新不做迁移提醒，避免启动时误报
            return;
        }

        if (!s.DonglePresent)
        {
            if (prev.DonglePresent)
                Balloon("接收器已拔出", "SteamPad 接收器已拔出。", ToolTipIcon.Warning);
            _warned20 = _warned10 = false;
            return;
        }
        if (!prev.DonglePresent)
            Balloon("接收器已连接", "SteamPad 接收器已重新插入。", ToolTipIcon.Info);

        if (!s.HasPadData)
        {
            if (prev.HasPadData)
                Balloon("手柄连接已断开", "读取不到手柄电量，手柄可能已关机或超出范围。", ToolTipIcon.Warning);
            return;
        }
        if (!prev.HasPadData)
            Balloon("手柄已连接", "手柄连接已恢复。", ToolTipIcon.Info);

        // 低电量去重：每个充放电周期各提醒一次，电量回升后重置
        if (s.Percent <= 19)
        {
            if (!_warned20)
                Balloon("电量低", $"手柄电量 {s.Percent}%，请及时充电。", ToolTipIcon.Warning);
            _warned20 = true;
        }
        else if (s.Percent >= 25)
        {
            _warned20 = false;
        }

        if (s.Percent <= 9)
        {
            if (!_warned10)
                Balloon("电量严重不足", $"手柄电量仅剩 {s.Percent}%，请立即充电！", ToolTipIcon.Error);
            _warned10 = true;
        }
        else if (s.Percent >= 15)
        {
            _warned10 = false;
        }
    }

    private void Balloon(string title, string text, ToolTipIcon icon)
    {
        try { _tray.ShowBalloonTip(4000, title, text, icon); }
        catch { /* 通知失败不影响主功能 */ }
    }

    private ContextMenuStrip BuildMenu()
    {
        var menu = new ContextMenuStrip();

        var refreshItem = new ToolStripMenuItem("刷新");
        refreshItem.Click += (_, _) =>
        {
            _monitor.Refresh();
            Tick(force: true);
        };

        var autostartItem = new ToolStripMenuItem("开机自启") { CheckOnClick = true };
        try { autostartItem.Checked = Autostart.IsEnabled; }
        catch { autostartItem.Checked = false; }
        autostartItem.Click += (_, _) =>
        {
            try
            {
                Autostart.SetEnabled(autostartItem.Checked);
            }
            catch (Exception ex)
            {
                autostartItem.Checked = !autostartItem.Checked; // 回滚勾选状态
                Balloon("开机自启设置失败", ex.Message, ToolTipIcon.Error);
            }
        };

        var exitItem = new ToolStripMenuItem("退出");
        exitItem.Click += (_, _) => ExitThread();

        menu.Items.Add(refreshItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(autostartItem);
        menu.Items.Add(exitItem);
        return menu;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _timer.Dispose();
            _monitor.Dispose();
            _tray.Visible = false;
            _tray.Dispose();
            if (_iconHandle != IntPtr.Zero)
            {
                Native.DestroyIcon(_iconHandle);
                _iconHandle = IntPtr.Zero;
            }
        }
        base.Dispose(disposing);
    }
}