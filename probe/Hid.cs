using System.Runtime.InteropServices;

namespace SteamPadBattery;

/// <summary>
/// 最小 Win32 HID 封装：枚举设备、打开（共享读写，不独占）、读取输入报告。
/// 协议参考 fraustiz/steam-controller-battery（MIT/Apache-2.0）的实机探测结论。
/// </summary>
internal static class Hid
{
    public const ushort ValveVid = 0x28DE;
    public const ushort DonglePid = 0x1304;
    public const ushort ControllerPid = 0x1302;
    public const ushort VendorUsagePage = 0xFF00;
    public const ushort UsageSlot = 0x0001;    // 配对插槽：输入报告从这里出来
    public const ushort UsageControl = 0x0002; // 控制接口

    public const byte RptPower = 0x43;         // 电源状态报告
    public const int RptPowerLen = 15;

    [StructLayout(LayoutKind.Sequential)]
    private struct SP_DEVICE_INTERFACE_DATA
    {
        public int cbSize;
        public Guid InterfaceClassGuid;
        public uint Flags;
        public IntPtr Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HIDD_ATTRIBUTES
    {
        public int cbSize;
        public ushort VendorID;
        public ushort ProductID;
        public ushort VersionNumber;
    }

    /// <summary>winnt.h 的 HIDP_CAPS：5 个长度字段 + 17 个保留 + 10 个计数，共 32 个 ushort。</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct HIDP_CAPS
    {
        public ushort Usage, UsagePage, InputReportByteLength, OutputReportByteLength,
            FeatureReportByteLength,
            Reserved00, Reserved01, Reserved02, Reserved03, Reserved04,
            Reserved05, Reserved06, Reserved07, Reserved08, Reserved09,
            Reserved10, Reserved11, Reserved12, Reserved13, Reserved14,
            Reserved15, Reserved16,
            NumberLinkCollectionNodes, NumberInputButtonCaps, NumberInputValueCaps,
            NumberInputDataIndices, NumberOutputButtonCaps, NumberOutputValueCaps,
            NumberOutputDataIndices, NumberFeatureButtonCaps, NumberFeatureValueCaps,
            NumberFeatureDataIndices;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct OVERLAPPED
    {
        public IntPtr Internal, InternalHigh;
        public uint Offset, OffsetHigh;
        public IntPtr hEvent;
    }

    [DllImport("hid.dll", SetLastError = true)]
    private static extern void HidD_GetHidGuid(out Guid guid);

    [DllImport("hid.dll", SetLastError = true)]
    private static extern bool HidD_GetAttributes(IntPtr handle, ref HIDD_ATTRIBUTES attrs);

    [DllImport("hid.dll", SetLastError = true)]
    private static extern bool HidD_GetPreparsedData(IntPtr handle, out IntPtr preparsedData);

    [DllImport("hid.dll")]
    private static extern bool HidD_FreePreparsedData(IntPtr preparsedData);

    [DllImport("hid.dll", SetLastError = true)]
    private static extern uint HidP_GetCaps(IntPtr preparsedData, out HIDP_CAPS caps);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr SetupDiGetClassDevs(ref Guid classGuid, IntPtr Enumerator,
        IntPtr HwndParent, uint Flags);

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern bool SetupDiEnumDeviceInterfaces(IntPtr deviceInfoSet, IntPtr deviceInfoData,
        ref Guid interfaceClassGuid, uint memberIndex, ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr deviceInfoSet,
        ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData, IntPtr deviceInterfaceDetailData,
        uint deviceInterfaceDetailDataSize, out uint requiredSize, IntPtr deviceInfoData);

    [DllImport("setupapi.dll")]
    private static extern bool SetupDiDestroyDeviceInfoList(IntPtr deviceInfoSet);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateFileW(string fileName, uint access, uint share,
        IntPtr securityAttributes, uint creationDisposition, uint flagsAndAttributes, IntPtr templateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool ReadFile(IntPtr file, IntPtr buffer, uint numberOfBytesToRead,
        out uint numberOfBytesRead, ref OVERLAPPED overlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CancelIoEx(IntPtr file, ref OVERLAPPED overlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetOverlappedResult(IntPtr file, ref OVERLAPPED overlapped,
        out uint numberOfBytesTransferred, bool wait);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateEventW(IntPtr sec, bool manual, bool initial, string? name);

    private const uint DIGCF_PRESENT = 0x00000002;
    private const uint DIGCF_INTERFACEDEVICE = 0x00000010;
    private const uint GENERIC_READ = 0x80000000;
    private const uint FILE_SHARE_READ = 0x00000001;
    private const uint FILE_SHARE_WRITE = 0x00000002;
    private const uint FILE_SHARE_DELETE = 0x00000004;
    private const uint OPEN_EXISTING = 3;
    private const uint FILE_FLAG_OVERLAPPED = 0x40000000;
    private const uint WAIT_OBJECT_0 = 0;
    private const uint ERROR_IO_PENDING = 997;
    private const uint HIDP_STATUS_SUCCESS = 0x00110000;

    public sealed record DeviceInfo(IntPtr Handle, string Path, ushort Vid, ushort Pid,
        ushort UsagePage, ushort Usage) : IDisposable
    {
        public bool IsValveVendorCollection => Vid == ValveVid && UsagePage == VendorUsagePage;

        public void Dispose()
        {
            if (Handle != IntPtr.Zero) CloseHandle(Handle);
        }
    }

    /// <summary>枚举当前存在的所有 HID 接口设备（句柄保持打开，由调用方释放）。</summary>
    public static List<DeviceInfo> EnumerateDevices()
    {
        var result = new List<DeviceInfo>();
        HidD_GetHidGuid(out Guid guid);
        IntPtr set = SetupDiGetClassDevs(ref guid, IntPtr.Zero, IntPtr.Zero,
            DIGCF_PRESENT | DIGCF_INTERFACEDEVICE);
        if (set == new IntPtr(-1)) return result;
        try
        {
            for (uint i = 0; ; i++)
            {
                var ifd = new SP_DEVICE_INTERFACE_DATA
                {
                    cbSize = Marshal.SizeOf<SP_DEVICE_INTERFACE_DATA>()
                };
                if (!SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref guid, i, ref ifd))
                    break;

                // 第一次调用（空缓冲区）必然失败并返回所需大小，这是预期行为
                if (!SetupDiGetDeviceInterfaceDetail(set, ref ifd, IntPtr.Zero, 0,
                        out uint required, IntPtr.Zero))
                {
                    if (Marshal.GetLastWin32Error() != 122 /* ERROR_INSUFFICIENT_BUFFER */
                        || required == 0) continue;
                }
                IntPtr buffer = Marshal.AllocHGlobal((int)required);
                try
                {
                    // SP_DEVICE_INTERFACE_DETAIL_DATA_W：首 DWORD 为 cbSize（64 位下为 8），
                    // DevicePath（WCHAR）位于偏移 4。
                    Marshal.WriteInt32(buffer, IntPtr.Size == 8 ? 8 : 6);
                    if (!SetupDiGetDeviceInterfaceDetail(set, ref ifd, buffer, required,
                            out _, IntPtr.Zero))
                        continue;
                    string path = Marshal.PtrToStringUni(buffer + 4)!;

                    // 先只读打开；若被拒（错误 5），按 hidapi 惯例改用读写共享模式重试。
                    // 读写共享打开不会独占设备，也不会影响 Steam 正常使用。
                    const uint GENERIC_WRITE = 0x40000000;
                    IntPtr handle = CreateFileW(path, GENERIC_READ,
                        FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE,
                        IntPtr.Zero, OPEN_EXISTING, FILE_FLAG_OVERLAPPED, IntPtr.Zero);
                    if (handle == new IntPtr(-1) && Marshal.GetLastWin32Error() == 5)
                    {
                        handle = CreateFileW(path, GENERIC_READ | GENERIC_WRITE,
                            FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE,
                            IntPtr.Zero, OPEN_EXISTING, FILE_FLAG_OVERLAPPED, IntPtr.Zero);
                    }
                    if (handle == new IntPtr(-1)) continue;

                    var attrs = new HIDD_ATTRIBUTES { cbSize = Marshal.SizeOf<HIDD_ATTRIBUTES>() };
                    ushort usagePage = 0, usage = 0;
                    if (HidD_GetAttributes(handle, ref attrs)
                        && HidD_GetPreparsedData(handle, out IntPtr ppd))
                    {
                        try
                        {
                            // 注意：HidP_GetCaps 在本机某些接口上返回异常值，
                            // usagePage/usage 仅尽力获取，不作为读取判据。
                            uint capsRet = HidP_GetCaps(ppd, out HIDP_CAPS caps);
                            if (capsRet == HIDP_STATUS_SUCCESS)
                            {
                                usagePage = caps.UsagePage;
                                usage = caps.Usage;
                            }
                        }
                        finally { HidD_FreePreparsedData(ppd); }
                    }
                    result.Add(new DeviceInfo(handle, path, attrs.VendorID, attrs.ProductID,
                        usagePage, usage));
                }
                finally { Marshal.FreeHGlobal(buffer); }
            }
        }
        finally { SetupDiDestroyDeviceInfoList(set); }
        return result;
    }

    /// <summary>
    /// 异步读取一个输入报告。
    /// true = 读到数据；false = 设备错误/断开；null = 超时。
    /// </summary>
    public static bool? TryRead(IntPtr handle, byte[] buffer, int timeoutMs) =>
        TryRead(handle, buffer, timeoutMs, out _);

    public static bool? TryRead(IntPtr handle, byte[] buffer, int timeoutMs, out uint received)
    {
        received = 0;
        IntPtr eventHandle = CreateEventW(IntPtr.Zero, false, false, null);
        if (eventHandle == IntPtr.Zero) return null;
        try
        {
            var o = new OVERLAPPED { hEvent = eventHandle };
            GCHandle pin = GCHandle.Alloc(buffer, GCHandleType.Pinned);
            try
            {
                uint bytesRead = 0;
                if (!ReadFile(handle, pin.AddrOfPinnedObject(), (uint)buffer.Length,
                        out bytesRead, ref o))
                {
                    int err = Marshal.GetLastWin32Error();
                    if (err != ERROR_IO_PENDING) return false;
                    uint wait = WaitForSingleObject(eventHandle, (uint)timeoutMs);
                    if (wait != WAIT_OBJECT_0)
                    {
                        CancelIoEx(handle, ref o);
                        GetOverlappedResult(handle, ref o, out bytesRead, true);
                        return null; // 超时
                    }
                    if (!GetOverlappedResult(handle, ref o, out bytesRead, false)) return false;
                }
                received = bytesRead;
                return bytesRead > 0;
            }
            finally { pin.Free(); }
        }
        finally { CloseHandle(eventHandle); }
    }
}
