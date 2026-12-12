namespace SteamPadBattery.App;

/// <summary>
/// 未处理异常守护：写入 %LOCALAPPDATA%\SteamPadBattery\error.log，
/// 便于事后排查，避免托盘程序出错时静默退出、无从追查。
/// </summary>
internal static class CrashLog
{
    public static void Write(Exception? ex)
    {
        try
        {
            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "SteamPadBattery");
            Directory.CreateDirectory(dir);
            File.AppendAllText(
                Path.Combine(dir, "error.log"),
                $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {ex}\r\n\r\n");
        }
        catch
        {
            /* 记日志本身失败时不再抛出，避免连锁异常 */
        }
    }
}