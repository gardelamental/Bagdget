using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;

namespace Atelier;

sealed class WallpaperGame
{
    nint previous;
    string? executable;
    string windowClass = "";

    public bool RequiresStillFrame(string[] games)
    {
        nint foreground = GetForegroundWindow();
        if (foreground == 0) return false;
        GetWindowThreadProcessId(foreground, out uint pid);
        if (pid == Environment.ProcessId) return false;
        if (foreground != previous)
        {
            previous = foreground;
            var name = new StringBuilder(128);
            GetClassName(foreground, name, name.Capacity);
            windowClass = name.ToString();
            executable = ProcessPath(pid);
        }
        if (windowClass is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") return false;
        if (executable is not null && games.Contains(executable, StringComparer.OrdinalIgnoreCase)) return true;
        if (windowClass is "UnityWndClass" or "UnrealWindow" or "CryENGINE") return true;
        if (SHQueryUserNotificationState(out int state) == 0 && state == 3) return true;
        const int borderAndTitleBar = 0x00C00000;
        if (IsZoomed(foreground) && (GetWindowLong(foreground, -16) & borderAndTitleBar) != 0) return false;
        nint monitor = MonitorFromWindow(foreground, 0);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (monitor == 0 || !GetMonitorInfo(monitor, ref info)) return false;
        if (DwmGetWindowAttribute(foreground, 9, out NativeRect window, Marshal.SizeOf<NativeRect>()) != 0 &&
            !GetWindowRect(foreground, out window)) return false;
        return CoversDisplay(window.Rect, info.Monitor.Rect);
    }

    internal static bool CoversDisplay(Rect window, Rect screen)
    {
        const double tolerance = 2;
        return !window.IsEmpty && !screen.IsEmpty && window.Left <= screen.Left + tolerance &&
            window.Top <= screen.Top + tolerance && window.Right >= screen.Right - tolerance &&
            window.Bottom >= screen.Bottom - tolerance;
    }

    static string? ProcessPath(uint pid)
    {
        if (pid == 0) return null;
        try
        {
            using var process = Process.GetProcessById((int)pid);
            return process.MainModule?.FileName;
        }
        catch (Exception error) when (error is InvalidOperationException or ArgumentException or Win32Exception)
        { return null; }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct NativeRect
    {
        public int Left, Top, Right, Bottom;
        public Rect Rect => Right > Left && Bottom > Top ? new(Left, Top, Right - Left, Bottom - Top) : Rect.Empty;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct MonitorInfo { public int Size; public NativeRect Monitor, Work; public uint Flags; }
    [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
    [DllImport("user32.dll")] static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool IsZoomed(nint window);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] static extern int GetWindowLong(nint window, int index);
    [DllImport("user32.dll")] static extern nint MonitorFromWindow(nint window, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(nint monitor, ref MonitorInfo info);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(nint window, StringBuilder name, int maximum);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint window, out uint pid);
    [DllImport("user32.dll")] static extern bool GetWindowRect(nint window, out NativeRect rect);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(nint window, uint attribute, out NativeRect rect, int size);
}
