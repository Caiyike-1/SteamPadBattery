using Microsoft.Win32;

namespace SteamPadBattery.App;

/// <summary>开机自启：写 HKCU 的 Run 键（仅当前用户，无需管理员权限）。</summary>
internal static class Autostart
{
    private const string SubKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "SteamPadBattery";

    public static bool IsEnabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(SubKeyPath, writable: false);
            return key?.GetValue(ValueName) != null;
        }
    }

    public static void SetEnabled(bool enabled)
    {
        using var key = Registry.CurrentUser.OpenSubKey(SubKeyPath, writable: true)
            ?? Registry.CurrentUser.CreateSubKey(SubKeyPath, writable: true);
        if (enabled)
            key.SetValue(ValueName, $"\"{Application.ExecutablePath}\"");
        else
            key.DeleteValue(ValueName, throwOnMissingValue: false);
    }
}