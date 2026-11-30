using Glass.Core;
using Glass.Core.Logging;
using System.Runtime.InteropServices;

namespace Glass.Core;

public static class MonitorInfoHelper
{
    private const int MDT_EFFECTIVE_DPI = 0;

    [DllImport("User32.dll", SetLastError = true, CharSet = CharSet.Auto)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFOEX lpmi);

    [DllImport("Shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);

    [DllImport("User32.dll", SetLastError = true)]
    private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr lprcClip, MonitorEnumProc lpfnEnum, IntPtr dwData);

    [DllImport("User32.dll", SetLastError = true, CharSet = CharSet.Auto)]
    private static extern bool EnumDisplayDevices(string? lpDevice, uint iDevNum, ref DISPLAY_DEVICE lpDisplayDevice, uint dwFlags);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MONITORINFOEX
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string szDevice;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct DISPLAY_DEVICE
    {
        public int cb;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string DeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string DeviceString;
        public uint StateFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string DeviceID;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string DeviceKey;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int left;
        public int top;
        public int right;
        public int bottom;
    }

    private delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdcMonitor, IntPtr lprcMonitor, IntPtr dwData);

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // GetDpiScaleAndDeviceName
    //
    // Returns the DPI scale, device name, and pixel dimensions for a given monitor handle.
    //
    // hMonitor:  The monitor handle to query.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public static (float dpiScale, string deviceName, int width, int height) GetDpiScaleAndDeviceName(IntPtr hMonitor)
    {
        int result = GetDpiForMonitor(hMonitor, MDT_EFFECTIVE_DPI, out uint dpiX, out uint dpiY);
        if (result != 0)
        {
            throw new System.ComponentModel.Win32Exception(result);
        }

        MONITORINFOEX mi = new MONITORINFOEX();
        mi.cbSize = Marshal.SizeOf(mi);
        if (!GetMonitorInfo(hMonitor, ref mi))
        {
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        }

        int width = mi.rcMonitor.right - mi.rcMonitor.left;
        int height = mi.rcMonitor.bottom - mi.rcMonitor.top;
        return (dpiX / 96.0f, mi.szDevice, width, height);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // EnumerateMonitors
    //
    // Enumerates all connected logical monitors and invokes the provided action for each.
    //
    // monitorAction:  Called for each monitor with handle, DPI scale, device name, width, height.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public static void EnumerateMonitors(Action<IntPtr, float, string, int, int> monitorAction)
    {
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (hMonitor, hdcMonitor, lprcMonitor, dwData) =>
        {
            (float dpiScale, string deviceName, int width, int height) = GetDpiScaleAndDeviceName(hMonitor);
            monitorAction(hMonitor, dpiScale, deviceName, width, height);
            return true;
        }, IntPtr.Zero);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // EnumerateDisplayDevices
    //
    // Enumerates all display adapters and their attached monitors via EnumDisplayDevices.
    // Returns a dictionary keyed by adapter device name (e.g. "\\.\DISPLAY1") mapping to
    // the list of monitors attached to that adapter.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public static Dictionary<string, List<DisplayDeviceInfo>> EnumerateDisplayDevices()
    {
        Dictionary<string, List<DisplayDeviceInfo>> result = new Dictionary<string, List<DisplayDeviceInfo>>();

        DISPLAY_DEVICE adapter = new DISPLAY_DEVICE();
        adapter.cb = Marshal.SizeOf(adapter);

        uint adapterIndex = 0;
        while (EnumDisplayDevices(null, adapterIndex, ref adapter, 0))
        {
            string adapterName = adapter.DeviceName.Trim();
            string adapterString = adapter.DeviceString.Trim();
            uint adapterFlags = adapter.StateFlags;

            List<DisplayDeviceInfo> monitors = new List<DisplayDeviceInfo>();

            DISPLAY_DEVICE monitor = new DISPLAY_DEVICE();
            monitor.cb = Marshal.SizeOf(monitor);

            uint monitorIndex = 0;
            while (EnumDisplayDevices(adapterName, monitorIndex, ref monitor, 0))
            {
                monitors.Add(new DisplayDeviceInfo
                {
                    AdapterName = adapterName,
                    AdapterString = adapterString,
                    AdapterFlags = adapterFlags,
                    MonitorName = monitor.DeviceName.Trim(),
                    MonitorString = monitor.DeviceString.Trim(),
                    MonitorID = monitor.DeviceID.Trim(),
                    MonitorKey = monitor.DeviceKey.Trim(),
                    MonitorFlags = monitor.StateFlags
                });

                monitor.cb = Marshal.SizeOf(monitor);
                monitorIndex++;
            }

            result[adapterName] = monitors;

            adapter.cb = Marshal.SizeOf(adapter);
            adapterIndex++;
        }

        return result;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // FindMonitorBounds
    //
    // Finds the one active monitor whose hardware model code matches the given PnP id, and returns its rectangle on the
    // virtual desktop in physical pixels with its DPI scale.  The PnP id is the segment after MONITOR\ in the monitor's
    // hardware id (e.g. SAM1015).  It identifies a model, not a unit, so more than one monitor can match.  The comparison
    // ignores case.
    //
    // pnpId:  The PnP model code of the monitor to find.
    //
    // Returns the monitor's bounds, or null when the PnP id is empty, when no monitor matches, when more than one monitor
    // matches, or when the matching monitor's DPI cannot be read.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public static MonitorBounds? FindMonitorBounds(string pnpId)
    {
        if (string.IsNullOrWhiteSpace(pnpId))
        {
            DebugLog.Write(LogChannel.UI, "MonitorInfoHelper.FindMonitorBounds: no PnP id given, no monitor found.",
                LogLevel.Error);
            return null;
        }

        Dictionary<string, List<DisplayDeviceInfo>> devices = EnumerateDisplayDevices();
        uint matchCount = 0;
        IntPtr matchedMonitor = IntPtr.Zero;
        RECT matchedRect = new RECT();

        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (hMonitor, hdcMonitor, lprcMonitor, dwData) =>
        {
            MONITORINFOEX info = new MONITORINFOEX();
            info.cbSize = Marshal.SizeOf(info);
            if (!GetMonitorInfo(hMonitor, ref info))
            {
                DebugLog.Write(LogChannel.UI, "MonitorInfoHelper.FindMonitorBounds: monitor handle 0x"
                    + hMonitor.ToString("X") + " cannot be read, Win32 error " + Marshal.GetLastWin32Error()
                    + "; skipped.", LogLevel.Error);
                return true;
            }

            if (!devices.TryGetValue(info.szDevice, out List<DisplayDeviceInfo>? attached))
            {
                DebugLog.Write(LogChannel.UI, "MonitorInfoHelper.FindMonitorBounds: adapter '" + info.szDevice
                    + "' has no display device entry; skipped.", LogLevel.Trace);
                return true;
            }

            foreach (DisplayDeviceInfo device in attached)
            {
                string[] parts = device.MonitorID.Split('\\');
                if (parts.Length >= 2 && string.Equals(parts[1], pnpId, StringComparison.OrdinalIgnoreCase))
                {
                    matchCount++;
                    matchedMonitor = hMonitor;
                    matchedRect = info.rcMonitor;
                    DebugLog.Write(LogChannel.UI, "MonitorInfoHelper.FindMonitorBounds: adapter '" + info.szDevice
                        + "' has PnP id '" + parts[1] + "', a match.", LogLevel.Trace);
                    return true;
                }
            }

            DebugLog.Write(LogChannel.UI, "MonitorInfoHelper.FindMonitorBounds: adapter '" + info.szDevice
                + "' does not have PnP id '" + pnpId + "'.", LogLevel.Trace);
            return true;
        }, IntPtr.Zero);

        if (matchCount == 0)
        {
            DebugLog.Write(LogChannel.UI, "MonitorInfoHelper.FindMonitorBounds: no active monitor has PnP id '"
                + pnpId + "'.", LogLevel.Error);
            return null;
        }

        if (matchCount > 1)
        {
            DebugLog.Write(LogChannel.UI, "MonitorInfoHelper.FindMonitorBounds: " + matchCount
                + " active monitors have PnP id '" + pnpId + "'; cannot tell which one is meant.", LogLevel.Error);
            return null;
        }

        int dpiResult = GetDpiForMonitor(matchedMonitor, MDT_EFFECTIVE_DPI, out uint dpiX, out uint dpiY);
        if (dpiResult != 0)
        {
            DebugLog.Write(LogChannel.UI, "MonitorInfoHelper.FindMonitorBounds: DPI of the monitor with PnP id '"
                + pnpId + "' cannot be read, HRESULT 0x" + dpiResult.ToString("X8") + ".", LogLevel.Error);
            return null;
        }

        MonitorBounds bounds = new MonitorBounds
        {
            Left = matchedRect.left,
            Top = matchedRect.top,
            Width = (uint)(matchedRect.right - matchedRect.left),
            Height = (uint)(matchedRect.bottom - matchedRect.top),
            DpiScale = dpiX / 96.0f
        };

        DebugLog.Write(LogChannel.UI, "MonitorInfoHelper.FindMonitorBounds: PnP id '" + pnpId + "' is at ("
            + bounds.Left + "," + bounds.Top + ") pixels, " + bounds.Width + " by " + bounds.Height
            + " pixels, DPI scale " + bounds.DpiScale.ToString("F2") + ".", LogLevel.Trace);
        return bounds;
    }

}

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// DisplayDeviceInfo
//
// Plain data record holding the combined output of EnumDisplayDevices for one
// monitor attached to one adapter.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
public class DisplayDeviceInfo
{
    public string AdapterName { get; set; } = string.Empty;
    public string AdapterString { get; set; } = string.Empty;
    public uint AdapterFlags { get; set; }
    public string MonitorName { get; set; } = string.Empty;
    public string MonitorString { get; set; } = string.Empty;
    public string MonitorID { get; set; } = string.Empty;
    public string MonitorKey { get; set; } = string.Empty;
    public uint MonitorFlags { get; set; }
}

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// MonitorBounds
//
// Plain data record holding one monitor's rectangle on the virtual desktop in physical pixels, and the monitor's DPI
// scale (1.0 at 96 DPI).  Left and Top are negative for a monitor placed left of or above the primary monitor.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
public class MonitorBounds
{
    public int Left { get; set; }
    public int Top { get; set; }
    public uint Width { get; set; }
    public uint Height { get; set; }
    public float DpiScale { get; set; }
}