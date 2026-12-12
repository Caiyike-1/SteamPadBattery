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

        ApplicationConfiguration.Initialize();
        Application.Run(new TrayContext());
        return 0;
    }
}