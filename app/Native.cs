using System.Runtime.InteropServices;

namespace SteamPadBattery.App;

/// <summary>托盘图标与自检需要的小量 Win32 调用。</summary>
internal static class Native
{
    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool DestroyIcon(IntPtr hIcon);

    private const uint ATTACH_PARENT_PROCESS = 0xFFFFFFFF;

    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(uint processId);

    /// <summary>自检模式下从控制台启动时，附加到父控制台以便输出。</summary>
    public static void AttachParentConsole()
    {
        try { AttachConsole(ATTACH_PARENT_PROCESS); }
        catch { /* 无控制台时忽略 */ }
    }
}