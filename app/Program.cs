using SteamPadBattery.App;

namespace SteamPadBattery;

internal static class Program
{
    /// <summary>0 = 正常；1 = 自检失败；2 = 参数错误。</summary>
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Contains("--selftest"))
            return SelfTest.Run();

        if (args.Contains("--monitor-test"))
            return MonitorTest.Run();

        ApplicationConfiguration.Initialize();
        // 全局异常守护：记录到日志文件，尽量避免程序静默崩溃退出
        Application.ThreadException += (_, e) => CrashLog.Write(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => CrashLog.Write(e.ExceptionObject as Exception);

        Application.Run(new TrayContext());
        return 0;
    }
}