# SteamPadBattery

[简体中文](#简体中文) · [English](#english)

## 简体中文

SteamPadBattery 是一个 Windows 托盘工具，用于显示 **2026 款 Steam Controller** 通过 **USB 无线接收器**上报的电量。程序启动后驻留在任务栏右下角的系统托盘。如果没看到图标，请检查隐藏图标区域 `^`。

- 托盘图标显示电量数字。悬停可查看电量、充电状态、电芯电压和接收器状态。
- 无有效读数时显示 `--`。电量低于 20% 和 10% 时分别使用橙色和红色提示。
- 右键菜单提供「刷新」「开机自启」和「退出」。启用自启后，请将 EXE 保留在固定位置。

**已验证环境**为 Windows 11 x64 和 Valve USB 无线接收器（VID `28DE`，PID `1304`）。Bluetooth 和 USB 有线直连尚未验证。

### 构建与运行

安装 .NET 8 SDK，在仓库根目录运行以下命令。仓库目前提供源码。

~~~powershell
dotnet run --project app -c Release
~~~

如需生成无需单独安装 .NET 运行时的 Windows x64 EXE：

~~~powershell
dotnet publish app/SteamPadBattery.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o dist
~~~

双击 `dist/SteamPadBattery.exe`。如果图标持续显示 `--`，请确认手柄已开机并与接收器连接，等待几秒，再尝试右键刷新。更多排查方法见[使用文档](docs/使用文档.md)。

## English

SteamPadBattery is a Windows notification-area utility that displays the battery level reported by the **2026 Steam Controller** over its **USB wireless receiver**. After launch, look for it near the clock. Check the hidden icons menu (`^`) if the icon is missing.

- The tray icon shows the battery percentage as a number. Hover over it for the percentage, charge state, cell voltage, and receiver status.
- The icon shows `--` while there is no valid reading. It turns orange below 20% and red below 10%.
- The context menu offers Refresh, Start with Windows, and Exit. Keep the executable at a fixed path if you enable startup. The current interface is in Simplified Chinese.

**Tested setup:** Windows 11 x64 and the Valve USB wireless receiver (VID `28DE`, PID `1304`). Bluetooth and direct USB connections are unverified.

### Build and run

Install the .NET 8 SDK and run the following from the repository root. The repository currently provides source code.

~~~powershell
dotnet run --project app -c Release
~~~

To build a self-contained Windows x64 executable:

~~~powershell
dotnet publish app/SteamPadBattery.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o dist
~~~

Double-click `dist/SteamPadBattery.exe`. If the icon keeps showing `--`, turn on the controller, check its connection to the receiver, and wait a few seconds. You can then right-click the icon and select Refresh (「刷新」).

## 技术参考 · Technical reference

程序共享打开接收器的 Windows HID 接口，并持续读取配对插槽上报的 `0x43` 电源报告。协议布局参考 [fraustiz/steam-controller-battery](https://github.com/fraustiz/steam-controller-battery)。

The app opens the receiver's Windows HID interfaces in shared mode and reads `0x43` power reports from the pairing slots. See the linked project for protocol details.

## 许可证 · License

本项目采用 [MIT 许可证](LICENSE)。 This project is licensed under the [MIT License](LICENSE).
