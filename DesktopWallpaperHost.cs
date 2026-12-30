using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Atelier;

sealed class DesktopWallpaperHost : IDisposable
{
    const uint CreateWallpaperLayer = 0x052C;
    const uint DoNotActivate = 0x0010, Show = 0x0040;
    const int ChildWindow = 0x40000000, ClipSiblings = 0x04000000, Visible = 0x10000000;
    const int Layered = 0x00080000, IgnoreInput = 0x20, NoActivate = 0x08000000;
    const int NoRedirectionBitmap = 0x00200000, ExtendedStyle = -20;
    readonly HwndSource source;
    readonly nint container;
    readonly nint parent;
    readonly nint insertAfter;
    readonly bool desktopControl;
    bool disposed;

    public DesktopWallpaperHost(FrameworkElement root, DisplayTarget display, bool desktopControl = false, double cornerRadius = 0,
        bool passThrough = false)
    {
        this.desktopControl = desktopControl;
        nint programManager = FindWindow("Progman", null);
        if (programManager == 0) throw new InvalidOperationException("Le bureau Windows n’est pas disponible.");

        bool modern = (GetWindowLong(programManager, ExtendedStyle) & NoRedirectionBitmap) != 0;
        if (!modern || FindWindowEx(programManager, 0, "WorkerW", null) == 0)
            SendMessageTimeout(programManager, CreateWallpaperLayer, 0xD, 1, 2, 500, out _);
        nint iconView = FindWindowEx(programManager, 0, "SHELLDLL_DefView", null);
        if (modern)
        {
            if (iconView == 0)
                throw new InvalidOperationException("Le calque des icônes Windows n’est pas encore disponible.");
            parent = programManager;
            insertAfter = iconView;
        }
        else
        {
            nint owner = iconView != 0 ? programManager : FindTopLevelIconHost();
            parent = desktopControl ? owner : owner == 0 ? 0 : FindWallpaperBehind(owner);
            if (parent == 0 && iconView != 0)
            {
                parent = programManager;
                insertAfter = iconView;
            }
        }
        if (parent == 0) throw new InvalidOperationException("Impossible de trouver le calque du fond d’écran Windows.");

        // Explorer composites a native layered child on the raised desktop. Keep the WPF
        // surface inside that child so it does not manage the shell-facing layer itself.
        bool useLayer = modern || desktopControl;
        int inputStyle = !desktopControl || passThrough ? IgnoreInput : 0;
        container = CreateWindowEx((useLayer ? Layered : 0) | inputStyle | NoActivate, "Static", "",
            ChildWindow | ClipSiblings | 4, 0, 0, display.PixelWidth, display.PixelHeight, parent, 0, 0, 0);
        if (container == 0) throw new Win32Exception(Marshal.GetLastWin32Error());
        HwndSource? visual = null;
        try
        {
            if (useLayer && !SetLayeredWindowAttributes(container, 0, 255, 2))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows n’a pas pu afficher le calque du fond d’écran derrière les icônes.");
            visual = new HwndSource(new HwndSourceParameters("Bagdget · Fond d’écran")
            {
                ParentWindow = container, WindowStyle = ChildWindow | Visible, ExtendedWindowStyle = inputStyle,
                Width = display.PixelWidth, Height = display.PixelHeight
            });
            source = visual;
            source.RootVisual = root;
            if (desktopControl && cornerRadius > 0) ClipCorners(display, cornerRadius);
            Place(display);
        }
        catch
        {
            visual?.Dispose();
            DestroyWindow(container);
            throw;
        }
    }

    void ClipCorners(DisplayTarget target, double radius)
    {
        double dpi = target.PixelWidth / target.Bounds.Width;
        int inset = Math.Max(1, (int)Math.Round(dpi));
        int diameter = (int)Math.Round(radius * dpi * 2);
        nint region = CreateRoundRectRgn(inset, inset, target.PixelWidth - inset, target.PixelHeight - inset, diameter, diameter);
        if (region == 0) throw new Win32Exception(Marshal.GetLastWin32Error());
        // Windows owns the region once SetWindowRgn succeeds.
        if (SetWindowRgn(container, region, true) != 0) return;
        int error = Marshal.GetLastWin32Error();
        DeleteObject(region);
        throw new Win32Exception(error);
    }

    public bool IsAlive => !source.IsDisposed && IsWindow(source.Handle) && IsWindow(container) &&
        IsWindow(parent) && (insertAfter == 0 || IsWindow(insertAfter));

    internal void SetVisible(bool visible)
    {
        const uint keepPositionSizeAndOrder = 0x0007, hide = 0x0080;
        if (IsAlive)
            SetWindowPos(container, 0, 0, 0, 0, 0, keepPositionSizeAndOrder | DoNotActivate | (visible ? Show : hide));
    }

    public void MaintainOrder()
    {
        const uint keepPositionAndSize = 0x0003;
        nint order = desktopControl ? 0 : insertAfter;
        if ((desktopControl || insertAfter != 0) && GetWindow(container, 3) != order)
            SetWindowPos(container, order, 0, 0, 0, 0, DoNotActivate | keepPositionAndSize);
    }

    void Place(DisplayTarget display)
    {
        double scale = display.PixelWidth / display.Bounds.Width;
        var point = new NativePoint { X = (int)Math.Round(display.Bounds.Left * scale), Y = (int)Math.Round(display.Bounds.Top * scale) };
        if (!ScreenToClient(parent, ref point) ||
            !SetWindowPos(container, desktopControl ? 0 : insertAfter == 0 ? 1 : insertAfter, point.X, point.Y,
                display.PixelWidth, display.PixelHeight, DoNotActivate | Show))
            throw new Win32Exception(Marshal.GetLastWin32Error());
    }

    static nint FindTopLevelIconHost()
    {
        nint candidate = 0;
        while ((candidate = FindWindowEx(0, candidate, "WorkerW", null)) != 0)
            if (FindWindowEx(candidate, 0, "SHELLDLL_DefView", null) != 0) return candidate;
        return 0;
    }

    static nint FindWallpaperBehind(nint owner)
    {
        for (nint candidate = owner; (candidate = FindWindowEx(0, candidate, "WorkerW", null)) != 0;)
            if (IsWindowVisible(candidate) && FindWindowEx(candidate, 0, "SHELLDLL_DefView", null) == 0) return candidate;
        return 0;
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        source.Dispose();
        DestroyWindow(container);
    }

    [DllImport("gdi32.dll", SetLastError = true)]
    static extern nint CreateRoundRectRgn(int left, int top, int right, int bottom, int ellipseWidth, int ellipseHeight);
    [DllImport("gdi32.dll")]
    static extern bool DeleteObject(nint handle);
    [DllImport("user32.dll", SetLastError = true)]
    static extern int SetWindowRgn(nint window, nint region, bool redraw);

    [StructLayout(LayoutKind.Sequential)]
    struct NativePoint { public int X, Y; }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern nint FindWindow(string windowClass, string? windowName);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern nint FindWindowEx(nint parent, nint after, string windowClass, string? windowName);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern nint SendMessageTimeout(nint window, uint message, nint wParam, nint lParam,
        uint flags, uint milliseconds, out nuint result);
    [DllImport("user32.dll")]
    static extern bool IsWindow(nint window);
    [DllImport("user32.dll")]
    static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll", SetLastError = true)]
    static extern bool ScreenToClient(nint window, ref NativePoint point);
    [DllImport("user32.dll", SetLastError = true)]
    static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll", SetLastError = true)]
    static extern bool SetLayeredWindowAttributes(nint window, uint key, byte alpha, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern nint CreateWindowEx(int extendedStyle, string windowClass, string title, int style, int x, int y,
        int width, int height, nint parent, nint menu, nint instance, nint parameters);
    [DllImport("user32.dll")]
    static extern bool DestroyWindow(nint window);
    [DllImport("user32.dll")]
    static extern nint GetWindow(nint window, uint command);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    static extern int GetWindowLong(nint window, int index);
}
