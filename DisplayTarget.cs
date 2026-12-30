using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;

namespace Atelier;

sealed record DisplayTarget(string Id, Rect Bounds, Rect WorkArea, int PixelWidth, int PixelHeight, bool Primary)
{
    static DisplayTarget[] displays = Read();

    public static IReadOnlyList<DisplayTarget> All => displays;

    public static DisplayTarget Selected =>
        displays.FirstOrDefault(display => display.Id == Settings.Current.DisplayId)
        ?? displays.FirstOrDefault(display => display.Primary) ?? displays[0];

    public static void Refresh() => displays = Read();

    static DisplayTarget[] Read()
    {
        double dpiScale = Math.Max(96u, GetDpiForSystem()) / 96.0;
        var result = new List<DisplayTarget>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (monitor, _, _, _) =>
        {
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>(), Device = string.Empty };
            if (GetMonitorInfo(monitor, ref info) && info.Monitor.Right > info.Monitor.Left && info.Monitor.Bottom > info.Monitor.Top)
                result.Add(new DisplayTarget(info.Device, info.Monitor.ToRect(dpiScale), info.Work.ToRect(dpiScale),
                    info.Monitor.Right - info.Monitor.Left, info.Monitor.Bottom - info.Monitor.Top, (info.Flags & 1) != 0));
            return true;
        }, IntPtr.Zero);
        if (result.Count > 0) return result.OrderByDescending(item => item.Primary).ThenBy(item => item.Id).ToArray();
        return [new DisplayTarget("", new Rect(0, 0, SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight),
            SystemParameters.WorkArea, (int)SystemParameters.PrimaryScreenWidth, (int)SystemParameters.PrimaryScreenHeight, true)];
    }

    delegate bool MonitorCallback(IntPtr monitor, IntPtr dc, IntPtr rect, IntPtr data);

    [DllImport("user32.dll")]
    static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorCallback callback, IntPtr data);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    [DllImport("user32.dll")]
    static extern uint GetDpiForSystem();

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct MonitorInfo
    {
        public int Size;
        public ScreenRect Monitor;
        public ScreenRect Work;
        public int Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string Device;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct ScreenRect
    {
        public int Left, Top, Right, Bottom;

        public Rect ToRect(double scale) => new(Left / scale, Top / scale, (Right - Left) / scale, (Bottom - Top) / scale);
    }
}
