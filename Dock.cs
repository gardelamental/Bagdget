using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Shape = System.Windows.Shapes.Path;

namespace Atelier;

class Dock : Window
{
    record DockEntry(AppShortcut App, IntPtr Window, bool Pinned);
    static Dock? current;
    // 58 px dessinés × Size = 44 px, pour tenir dans les 48 px de la barre Windows.
    readonly double Size = Settings.Current.BarHeight / 58;
    public static void Start(Theme theme)
    {
        DockControls.CloseForDock();
        Launcher.CloseForDock();
        current?.Close();
        var dock = new Dock(theme);
        current = dock;
        try
        {
            dock.Show();
            dock.launcherKey = new LauncherKey(dock.Dispatcher, dock.OpenLauncher);
            ShowTaskbar(!Settings.Current.HideTaskbar);
        }
        catch
        {
            Stop();
            throw;
        }
        if (Settings.Current.DesktopFolder) DesktopFolder.Start(theme);
        else DesktopFolder.Stop();
    }
    public static void Stop()
    {
        DockControls.CloseForDock();
        try { Launcher.CloseForDock(); current?.Close(); DesktopFolder.Stop(); }
        finally { current = null; ShowTaskbar(true); }
    }
    public static void ShowTaskbar(bool show) => ShowWindow(FindWindow("Shell_TrayWnd", null), show ? 8 : 0);

    public static void MoveToDisplay()
    {
        DockControls.CloseForDock();
        Launcher.CloseForDock();
        if (current is not { } dock) return;
        dock.shown = null;
        dock.Refresh();
        dock.Place();
    }

    void Place()
    {
        var area = DisplayTarget.Selected.Bounds;
        Left = area.Left + (area.Width - Width) / 2;
        Top = area.Bottom - Height - 2;
    }

    readonly Brush text;
    readonly Theme skin;
    readonly ThemeChrome chrome;
    readonly PinnedApps pins;
    LauncherKey? launcherKey;
    readonly Canvas root = new() { Height = 90 };
    readonly Shape glass = new() { StrokeThickness = 1 };
    readonly Shape highlights = new() { StrokeThickness = 1.5, IsHitTestVisible = false };
    readonly BagdgetSnow snowfall;
    readonly RadialGradientBrush reflection = new() { MappingMode = BrushMappingMode.Absolute, RadiusX = 92, RadiusY = 38 };
    readonly StackPanel row = new() { Orientation = Orientation.Horizontal, Height = 58 };
    readonly TextBlock clock = new() { FontSize = 15, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(1) };
    double mouse, lightX, target, lift, light, pulseAge = 1, pulseX;
    bool hovering, animating;
    TimeSpan? lastFrame;
    DockEntry[]? shown;
    int pageIndex, pageCount;

    Dock(Theme theme, PinnedApps? pins = null)
    {
        skin = theme;
        chrome = new ThemeChrome(theme);
        this.pins = pins ?? PinnedApps.Current;
        bool ice = theme.IsLight;
        text = ice ? Brushes.Black : Brushes.White;
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
        Topmost = true; ShowInTaskbar = false; ShowActivated = false; ResizeMode = ResizeMode.NoResize; Height = 90 * Size;
        root.LayoutTransform = new ScaleTransform(Size, Size);
        var fill = (Color)ColorConverter.ConvertFromString(ice ? "#FFFFFF" : theme.Background);
        fill.A = (byte)(Settings.Current.Opacity * 255);
        var shine = ice ? Colors.White : Color.FromRgb(47, 56, 76);
        shine.A = fill.A;
        glass.Fill = new LinearGradientBrush(shine, fill, 90);
        glass.Stroke = new LinearGradientBrush(Color.FromArgb(140, 230, 235, 248), Color.FromArgb(60, 170, 179, 197), 90);
        var accent = (Color)ColorConverter.ConvertFromString(theme.Accent);
        reflection.GradientStops.Add(new GradientStop(Color.FromArgb(145, 245, 249, 255), 0));
        reflection.GradientStops.Add(new GradientStop(Color.FromArgb(57, accent.R, accent.G, accent.B), .54));
        reflection.GradientStops.Add(new GradientStop(Color.FromArgb(0, accent.R, accent.G, accent.B), 1));
        highlights.Fill = highlights.Stroke = reflection;
        highlights.Opacity = 0;
        clock.Foreground = text;
        snowfall = new BagdgetSnow(ice) { Height = 90 };
        root.Children.Add(glass); root.Children.Add(highlights); root.Children.Add(row);
        root.Children.Add(snowfall);
        Canvas.SetTop(row, 32);
        Content = root;
        root.MouseEnter += (_, e) => TrackPointer(e.GetPosition(root).X);
        root.MouseMove += (_, e) => TrackPointer(e.GetPosition(root).X);
        root.MouseLeave += (_, _) => { hovering = false; RequestFrame(); };
        root.MouseWheel += (_, e) =>
        {
            if (pageCount <= 1 || e.Delta == 0) return;
            ChangePage(e.Delta < 0 ? 1 : -1);
            e.Handled = true;
        };
        timer.Tick += (_, _) => Refresh();
        timer.Start();
        this.pins.Changed += PinsChanged;
        Closed += (_, _) => { this.pins.Changed -= PinsChanged; launcherKey?.Dispose(); timer.Stop(); StopFrames(); };
        Refresh();
        _ = WarmCatalogue();
    }

    static async System.Threading.Tasks.Task WarmCatalogue()
    {
        try { await AppCatalog.GetApps(); }
        catch (Exception) { /* les exécutables des fenêtres visibles restent disponibles */ }
    }

    void PinsChanged()
    {
        pageIndex = 0;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () => { if (IsLoaded) Refresh(); });
    }

    // La fenêtre ne prend jamais le focus. Ctrl+Alt+R = retour à Windows.
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var handle = new WindowInteropHelper(this).Handle;
        SetWindowLong(handle, -20, GetWindowLong(handle, -20) | 0x08000000 | 0x80);
        RegisterHotKey(handle, 1, 0x0003, 0x52);
        HwndSource.FromHwnd(handle).AddHook((IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled) =>
        {
            if (msg == 0x0312)
            {
                handled = true;
                Dispatcher.BeginInvoke(() =>
                {
                    try { Windows11.Restore(); }
                    finally { Stop(); }
                });
            }
            return IntPtr.Zero;
        });
    }

    void Refresh()
    {
        if (current == this)
        {
            if (!Windows11.IsActive) { Stop(); return; }
            if (Settings.Current.HideTaskbar) ShowTaskbar(false);
        }
        clock.Text = DateTime.Now.ToString("HH 'h' mm\nddd d MMM");
        if (row.Children.OfType<FrameworkElement>().Any(item => item.ContextMenu?.IsOpen == true)) return;
        var entries = MergeEntries(pins.Items, OpenApps());
        int slots = Math.Max(1, (int)(((DisplayTarget.Selected.Bounds.Width - 16) / Size - 80) / 48) - 4);
        bool paged = entries.Length > slots;
        int pageSize = paged ? Math.Max(1, slots - 1) : slots;
        int nextPageCount = Math.Max(1, (entries.Length + pageSize - 1) / pageSize);
        pageIndex = Math.Min(pageIndex, nextPageCount - 1);
        var page = entries.Skip(pageIndex * pageSize).Take(pageSize).ToArray();
        if (pageCount == nextPageCount && shown is not null && page.SequenceEqual(shown)) return;
        pageCount = nextPageCount;
        shown = page;
        row.Children.Clear();
        row.Children.Add(Item(Glyph("\uE71D"), "Applications", OpenLauncher));
        foreach (var entry in page) row.Children.Add(AppItem(entry));
        if (paged) row.Children.Add(Item(Glyph("\uE712"), $"Plus d’applications · {pageIndex + 1}/{pageCount}", () => ChangePage(1)));
        row.Children.Add(Item(Glyph("\uE701"), "Wi-Fi", () => OpenSystemPanel("Wi-Fi")));
        row.Children.Add(Item(Glyph("\uE767"), "Son", () => OpenSystemPanel("Son")));
        var timeButton = new Button
        {
            Content = clock, Background = Brushes.Transparent, BorderThickness = new Thickness(0),
            Padding = new Thickness(0, 0, 5, 0), Template = MainWindow.ButtonTemplate,
            Cursor = System.Windows.Input.Cursors.Hand, ToolTip = chrome.Tooltip("Date et heure")
        };
        System.Windows.Automation.AutomationProperties.SetName(timeButton, "Date et heure");
        timeButton.Click += (_, _) => OpenSystemPanel("Date et heure");
        row.Children.Add(timeButton);
        root.Width = row.Children.Count * 48 + 80;
        snowfall.Width = root.Width;
        Width = root.Width * Size;
        Canvas.SetLeft(row, 24);
        Place();
        Draw();
    }

    static DockEntry[] MergeEntries(IReadOnlyList<AppShortcut> pinned, IReadOnlyList<DockEntry> open) =>
        pinned.Select(pin => new DockEntry(pin, open.FirstOrDefault(entry => pin.Matches(entry.App))?.Window ?? IntPtr.Zero, true))
            .Concat(open.Where(entry => !pinned.Any(pin => pin.Matches(entry.App)))).ToArray();

    void ChangePage(int step)
    {
        pageIndex = (pageIndex + step + pageCount) % pageCount;
        shown = null;
        Refresh();
    }

    FrameworkElement AppItem(DockEntry entry)
    {
        var app = entry.App;
        var catalog = AppCatalog.Find(app.ShellId, app.Executable);
        var icon = catalog?.Icon ?? AppCatalog.Icon(app.ShellId) ?? (app.Executable is { } path ? AppIcon(path) : null);
        var content = new Grid();
        content.Children.Add(icon is null ? Glyph("\uECAA") : new Image
        {
            Source = icon, Width = 34, Height = 34, HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        });
        if (entry.Pinned && entry.Window != IntPtr.Zero)
        {
            content.Children.Add(new Border
            {
                Background = Windows11.Brush(skin.Accent), Width = 10, Height = 2,
                CornerRadius = new CornerRadius(1), HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 5)
            });
        }
        var item = Item(content, app.Name, () =>
        {
            if (entry.Window != IntPtr.Zero && IsWindow(entry.Window))
            {
                if (GetForegroundWindow() == entry.Window) ShowWindow(entry.Window, 6);
                else { if (IsIconic(entry.Window)) ShowWindow(entry.Window, 9); SetForegroundWindow(entry.Window); }
                return;
            }
            try { app.Launch(); }
            catch (Exception error) { MessageBox.Show(error.Message, "Bagdget"); }
        });
        item.ContextMenu = chrome.PinMenu(app, pins);
        return item;
    }

    TextBlock Glyph(string code) => new() { Text = code, FontFamily = new FontFamily("Segoe Fluent Icons"), FontSize = 22, Foreground = text, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };

    FrameworkElement Item(FrameworkElement child, string name, Action click)
    {
        var box = new Border
        {
            Width = 48, Height = 58, Background = Brushes.Transparent, Child = child, ToolTip = chrome.Tooltip(name),
            RenderTransformOrigin = new Point(.5, .52),
            RenderTransform = new TransformGroup { Children = { new ScaleTransform(1, 1), new TranslateTransform() } }
        };
        ToolTipService.SetInitialShowDelay(box, 320);
        box.MouseLeftButtonUp += (_, _) => click();
        return box;
    }

    void OpenSystemPanel(string name) => DockControls.Toggle(skin, name, Top + 32 * Size, Left + Width - 92 * Size);

    void OpenLauncher()
    {
        DockControls.CloseForDock();
        pulseX = Canvas.GetLeft(row) + 24;
        if (Settings.Current.Liquid && SystemParameters.ClientAreaAnimation)
        {
            pulseAge = 0;
            RequestFrame();
        }
        Launcher.Toggle(skin, Top + 32 * Size, Left + pulseX * Size, pins);
    }

    void TrackPointer(double position)
    {
        if (!SystemParameters.ClientAreaAnimation) return;
        target = Math.Clamp(position, 0, root.Width);
        if (!hovering && light < .04) mouse = lightX = target;
        hovering = true;
        RequestFrame();
    }

    void RequestFrame()
    {
        if (animating || !SystemParameters.ClientAreaAnimation) return;
        animating = true;
        lastFrame = null;
        CompositionTarget.Rendering += Animate;
    }

    void StopFrames()
    {
        if (!animating) return;
        CompositionTarget.Rendering -= Animate;
        animating = false;
    }

    static double Follow(double current, double target, double seconds, double response) =>
        current + (target - current) * (1 - Math.Exp(-seconds / response));

    void Animate(object? sender, EventArgs e)
    {
        if (e is not RenderingEventArgs frame || frame.RenderingTime == lastFrame) return;
        double dt = lastFrame is { } previous ? Math.Clamp((frame.RenderingTime - previous).TotalSeconds, 0, .05) : 1.0 / 60;
        lastFrame = frame.RenderingTime;
        if (!SystemParameters.ClientAreaAnimation)
        {
            lift = light = 0; pulseAge = 1;
            Draw(); StopFrames();
            return;
        }
        double wantLift = hovering && Settings.Current.Liquid ? 1 : 0;
        double wantLight = hovering ? 1 : 0;
        mouse = Follow(mouse, target, dt, .048);
        lightX = Follow(lightX, target, dt, .014);
        lift = Follow(lift, wantLift, dt, hovering ? .044 : .071);
        light = Follow(light, wantLight, dt, hovering ? .042 : .11);
        pulseAge = Math.Min(1, pulseAge + dt / .26);
        if (Math.Abs(mouse - target) < .18 && Math.Abs(lift - wantLift) < .006 && Math.Abs(light - wantLight) < .006 && pulseAge >= 1)
        {
            mouse = lightX = target; lift = wantLift; light = wantLight;
            StopFrames();
        }
        Draw();
    }

    void Draw()
    {
        static double Falloff(double distance, double radius) => Math.Exp(-Math.Pow(distance / radius, 2));
        double impulse = Math.Sin(Math.PI * pulseAge) * Math.Pow(1 - pulseAge, .5);
        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            double right = root.Width - 29;
            ctx.BeginFigure(new Point(0, 61), true, true);
            Arc(29, 180, 270);
            for (double x = 33; x < right; x += 4) Add(x, 32);
            Arc(right, 270, 450);
            Arc(29, 90, 180);

            void Arc(double cx, double from, double to)
            {
                for (int i = 0; i <= 22; i++)
                {
                    var a = (from + (to - from) * i / 22) * Math.PI / 180;
                    Add(cx + 29 * Math.Cos(a), 61 + 29 * Math.Sin(a));
                }
            }

            void Add(double x, double y)
            {
                var weight = Math.Clamp((61 - y) / 29, 0, 1);
                var rise = 9 * lift * Falloff(x - mouse, 48) + 12 * impulse * Falloff(x - pulseX, 37);
                ctx.LineTo(new Point(x, y - rise * weight), true, false);
            }
        }
        geometry.Freeze();
        glass.Data = highlights.Data = geometry;
        snowfall.Clip = geometry;
        double lightPosition = light < .05 && impulse > 0 ? pulseX : lightX;
        reflection.Center = reflection.GradientOrigin = new Point(lightPosition, 26);
        highlights.Opacity = Math.Min(1, .63 * light + .37 * impulse);
        double left = Canvas.GetLeft(row);
        foreach (FrameworkElement item in row.Children)
        {
            if (item.RenderTransform is not TransformGroup group) continue;
            double center = left + item.Width / 2;
            left += item.Width;
            double force = lift * Falloff(center - mouse, 44);
            var scale = (ScaleTransform)group.Children[0];
            scale.ScaleX = scale.ScaleY = 1 + .19 * force;
            ((TranslateTransform)group.Children[1]).Y = -7 * force;
        }
    }

    internal static AppShortcut[] OpenAppShortcuts() => OpenApps().Select(entry => entry.App).ToArray();

    static List<DockEntry> OpenApps()
    {
        var found = new List<DockEntry>();
        EnumWindows((window, _) =>
        {
            DwmGetWindowAttribute(window, 14, out int cloaked, 4);
            if (!IsWindowVisible(window) || cloaked != 0 || GetWindowTextLength(window) == 0
                || GetWindow(window, 4) != IntPtr.Zero || (GetWindowLong(window, -20) & 0x80) != 0) return true;
            GetWindowThreadProcessId(window, out int id);
            try
            {
                using var process = Process.GetProcessById(id);
                var path = WindowAppIdentity.ExecutablePath(id);
                bool hosted = AppShortcut.Identity.Equals(Path.GetFileName(path), "ApplicationFrameHost.exe");
                string? shellId = WindowAppIdentity.Read(window, id, hosted);
                if (shellId is null && AppShortcut.Identity.Equals(path, ExplorerPath)) shellId = "Microsoft.Windows.Explorer";
                if (hosted && shellId is null) return true;
                var registered = AppCatalog.Find(shellId, shellId is null ? path : null);
                AppShortcut app = registered?.Shortcut ?? new AppShortcut(
                    Path.GetFileNameWithoutExtension(path) ?? process.ProcessName, shellId, hosted ? null : path);
                // Keep the registered id and retain the actual executable as a fallback.
                if (app.Executable is null && !hosted) app = app with { Executable = path };
                int index = found.FindIndex(entry => entry.App.Matches(app));
                if (app.IsValid && index < 0) found.Add(new DockEntry(app, window, false));
                else if (index >= 0 && window == GetForegroundWindow()) found[index] = new DockEntry(app, window, false);
            }
            catch (Exception) { /* processus protégé : on l'ignore */ }
            return true;
        }, IntPtr.Zero);
        // Ordre stable : les icônes ne changent pas de place au changement de fenêtre.
        return found.OrderBy(entry => entry.App.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    static readonly string ExplorerPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");

    internal static BitmapSource? AppIcon(string path)
    {
        var info = new FileInfo();
        SHGetFileInfo(path, 0, ref info, Marshal.SizeOf<FileInfo>(), 0x100);
        if (info.icon == IntPtr.Zero) return null;
        var image = Imaging.CreateBitmapSourceFromHIcon(info.icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
        DestroyIcon(info.icon);
        return image;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct FileInfo
    {
        public IntPtr icon; public int index; public uint attributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string type;
    }
    delegate bool EnumProc(IntPtr window, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc proc, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string? title);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr w, int command);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr w);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr w);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr w);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr w, int command);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowTextLength(IntPtr w);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr w, int index);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr w, int index, int value);
    [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr w, out int id);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr w);
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr w, int id, uint mods, uint key);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr w, int attr, out int value, int size);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SHGetFileInfo(string path, uint attr, ref FileInfo info, int size, uint flags);
}
