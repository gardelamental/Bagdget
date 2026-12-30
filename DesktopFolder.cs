using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Atelier;

static class DesktopFolder
{
    static DesktopFolderTile? tile;

    public static void Start(Theme theme)
    {
        if (tile?.Theme == theme)
        {
            tile.ApplyAppearance();
            DesktopIconPreference.ForExplorer.Hide();
            return;
        }

        tile?.Close();
        try
        {
            var next = new DesktopFolderTile(theme);
            tile = next;
            next.Closed += (_, _) => { if (tile == next) tile = null; };
            next.Show();
            DesktopIconPreference.ForExplorer.Hide();
        }
        catch
        {
            try { Restore(); }
            finally { tile?.Close(); }
            throw;
        }
    }

    public static void Stop()
    {
        try { Restore(); }
        finally { tile?.Close(); }
    }

    public static void Restore() => DesktopIconPreference.ForExplorer.Restore();

    public static void MoveToDisplay() => tile?.ApplyAppearance();
}

record DesktopShortcut(string Name, string Path, BitmapSource? Icon)
{
    internal static IReadOnlyList<DesktopShortcut> Read()
    {
        var entries = new List<DesktopShortcut>();
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Load(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
        Load(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory));
        return entries.OrderBy(item => PathExtension(item.Path) == ".exe")
            .ThenBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();

        void Load(string root)
        {
            if (string.IsNullOrEmpty(root)) return;
            try
            {
                foreach (var file in Directory.EnumerateFiles(root))
                {
                    if (!paths.Add(file) ||
                        PathExtension(file) is not (".lnk" or ".url" or ".exe" or ".appref-ms" or ".website")) continue;
                    try
                    {
                        if ((File.GetAttributes(file) & (FileAttributes.Hidden | FileAttributes.System)) != 0) continue;
                        entries.Add(new DesktopShortcut(System.IO.Path.GetFileNameWithoutExtension(file), file, Dock.AppIcon(file)));
                    }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
    }

    static string PathExtension(string file) => System.IO.Path.GetExtension(file).ToLowerInvariant();

    internal void Open()
    {
        using var process = Process.Start(new ProcessStartInfo(Path) { UseShellExecute = true });
    }
}

sealed class DesktopFolderTile : Window
{
    readonly UniformGrid previews = new() { Columns = 4 };
    readonly TextBlock count;
    readonly Border surface;
    readonly Grid sheen;
    readonly ScaleTransform scale = new(1, 1);
    readonly DesktopFolderPaint palette;
    DesktopFolderPanel? panel;
    DesktopWallpaperHost? desktopHost;
    DisplayTarget? placement;
    bool attached;
    readonly DispatcherTimer desktopWatch = new() { Interval = TimeSpan.FromSeconds(1) };

    internal Theme Theme { get; }

    internal DesktopFolderTile(Theme theme)
    {
        Theme = theme;
        var chrome = new ThemeChrome(theme);
        palette = DesktopFolderPaint.From(theme, reworked: true);
        Title = "Bagdget · Bureau";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowActivated = false;
        ShowInTaskbar = false;

        var heading = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 0, 0, 11) };
        var mark = new Border
        {
            Width = 44, Height = 44, CornerRadius = new CornerRadius(13), Margin = new Thickness(0, 0, 12, 0),
            Background = palette.Card, BorderBrush = palette.Edge, BorderThickness = new Thickness(1),
            Child = MainWindow.Glyph("\uE8B7", 21, palette.Ink)
        };
        ((FrameworkElement)mark.Child).HorizontalAlignment = HorizontalAlignment.Center;
        DockPanel.SetDock(mark, System.Windows.Controls.Dock.Left);
        heading.Children.Add(mark);
        var arrow = new Border
        {
            Width = 34, Height = 34, CornerRadius = new CornerRadius(17), VerticalAlignment = VerticalAlignment.Center,
            Background = palette.Field, BorderBrush = palette.Edge, BorderThickness = new Thickness(1),
            Child = MainWindow.Glyph("\uE72A", 14, palette.Ink)
        };
        ((FrameworkElement)arrow.Child).HorizontalAlignment = HorizontalAlignment.Center;
        DockPanel.SetDock(arrow, System.Windows.Controls.Dock.Right);
        heading.Children.Add(arrow);
        var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        labels.Children.Add(new TextBlock { Text = "Bureau", Foreground = palette.Ink, FontSize = 23, FontWeight = FontWeights.SemiBold });
        count = new TextBlock { Foreground = palette.Muted, FontSize = 11 };
        labels.Children.Add(count);
        heading.Children.Add(labels);
        var content = new StackPanel { Margin = new Thickness(17, 15, 17, 15) };
        content.Children.Add(heading);
        content.Children.Add(previews);
        SetPreview(DesktopShortcut.Read());

        var open = new Button
        {
            Template = MainWindow.ButtonTemplate, Content = content, Cursor = Cursors.Hand,
            HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Center,
            Padding = new Thickness(0), Background = Brushes.Transparent, BorderThickness = new Thickness(0),
            ToolTip = chrome.Tooltip("Ouvrir les applications du Bureau")
        };
        System.Windows.Automation.AutomationProperties.SetName(open, "Applications du Bureau");
        open.Click += (_, _) => OpenFolder();
        var face = new Grid();
        face.Children.Add(open);
        sheen = GlassLight.Add(face, palette.Accent, 23);
        BagdgetSnow.Overlay(face, 23, theme.IsLight);
        surface = new Border
        {
            Child = face, Background = palette.Surface, BorderBrush = palette.Edge, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(23), Margin = new Thickness(1), LayoutTransform = scale
        };
        Content = surface;
        ApplyAppearance();
        desktopWatch.Tick += (_, _) =>
        {
            if (desktopHost?.IsAlive == true) desktopHost.MaintainOrder();
            else
            {
                try { Attach(); }
                catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception)
                { Trace.TraceWarning(error.Message); }
            }
        };
        Closed += (_, _) => { attached = false; desktopWatch.Stop(); desktopHost?.Dispose(); panel?.Dismiss(); };
    }

    internal new void Show()
    {
        attached = true;
        Content = null;
        Attach();
        desktopWatch.Start();
    }

    void Attach()
    {
        var monitor = DisplayTarget.Selected;
        double dpi = monitor.PixelWidth / monitor.Bounds.Width;
        var target = monitor with
        {
            Bounds = new Rect(Left, Top, Width, Height),
            PixelWidth = (int)Math.Round(Width * dpi), PixelHeight = (int)Math.Round(Height * dpi)
        };
        if (desktopHost?.IsAlive == true && placement == target) return;
        desktopHost?.Dispose();
        desktopHost = new DesktopWallpaperHost(surface, target, desktopControl: true, cornerRadius: surface.CornerRadius.TopLeft * scale.ScaleX);
        if (panel is not null) desktopHost.SetVisible(false);
        placement = target;
    }

    internal void ApplyAppearance()
    {
        var area = DisplayTarget.Selected.WorkArea;
        var ratio = Math.Min(Math.Clamp(Settings.Current.DesktopFolderScale, .8, 1.3), (area.Width - 16) / 466);
        scale.ScaleX = scale.ScaleY = ratio;
        Width = 466 * ratio;
        Height = 160 * ratio;
        Left = area.Left + (area.Width - Width) / 2;
        Top = area.Top + 35;
        double opacity = Math.Clamp(Settings.Current.DesktopFolderOpacity, .25, 1);
        surface.Background.Opacity = surface.BorderBrush.Opacity = sheen.Opacity = opacity;
        if (attached) Attach();
        panel?.ApplyAppearance();
    }

    void SetPreview(IReadOnlyList<DesktopShortcut> apps)
    {
        previews.Children.Clear();
        count.Text = apps.Count == 1 ? "1 raccourci" : $"{apps.Count} raccourcis";
        foreach (var entry in apps.Take(4))
        {
            var content = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            content.Children.Add(ShortcutIcon(entry.Icon, 29, palette.Ink));
            content.Children.Add(new TextBlock
            {
                Text = entry.Name, Foreground = palette.Ink, TextAlignment = TextAlignment.Center,
                FontSize = 11, Margin = new Thickness(4, 5, 4, 0), TextTrimming = TextTrimming.CharacterEllipsis
            });
            previews.Children.Add(new Border
            {
                Child = content, Height = 62, Margin = new Thickness(0, 0, 7, 0), Background = palette.Card,
                BorderBrush = palette.CardEdge, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(11)
            });
        }
    }

    void OpenFolder()
    {
        if (panel is { IsVisible: true } existing)
        {
            existing.Activate();
            return;
        }

        var apps = DesktopShortcut.Read();
        SetPreview(apps);
        var next = new DesktopFolderPanel(Theme, apps, this);
        panel = next;
        next.Closed += (_, _) =>
        {
            if (panel != next) return;
            panel = null;
            if (attached) desktopHost?.SetVisible(true);
        };
        desktopHost?.SetVisible(false);
        try { next.Show(); }
        catch
        {
            next.Close();
            throw;
        }
        next.Activate();
        next.FocusSearch();
    }

    internal static FrameworkElement ShortcutIcon(ImageSource? icon, int size, Brush fallback)
    {
        if (icon is null)
        {
            var glyph = MainWindow.Glyph("\uECAA", size, fallback);
            glyph.HorizontalAlignment = HorizontalAlignment.Center;
            return glyph;
        }
        return new Image
        {
            Source = icon, Width = size, Height = size, Stretch = Stretch.Uniform,
            VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center
        };
    }
}

sealed class DesktopFolderPanel : Window
{
    readonly DesktopFolderPaint palette;
    readonly ThemeChrome chrome;
    readonly IReadOnlyList<DesktopShortcut> apps;
    readonly TextBox search = new();
    readonly UniformGrid results = new();
    readonly TextBlock empty;
    readonly Border surface;
    readonly DesktopFolderTile anchor;
    DesktopShortcut? firstResult;
    bool dismissing;

    internal DesktopFolderPanel(Theme theme, IReadOnlyList<DesktopShortcut> apps, DesktopFolderTile tile)
    {
        this.apps = apps;
        anchor = tile;
        palette = DesktopFolderPaint.Satin(theme);
        chrome = new ThemeChrome(theme);
        Title = "Bagdget · Applications du Bureau";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;

        var layout = new Grid { Margin = new Thickness(23, 18, 23, 18) };
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition());
        var head = new Grid { Margin = new Thickness(0, 0, 0, 14) };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var close = Button(MainWindow.Glyph("\uE8BB", 15, palette.Ink), Dismiss, Brushes.Transparent);
        System.Windows.Automation.AutomationProperties.SetName(close, "Fermer");
        close.Margin = new Thickness(10, 0, 0, 0);
        close.Width = 36;
        close.Height = 36;
        close.BorderThickness = new Thickness(0);
        Grid.SetColumn(close, 2);
        head.Children.Add(close);

        var headerTitle = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var explore = Button(MainWindow.Glyph("\uE8B7", 23, palette.Ink), OpenInExplorer, Brushes.Transparent);
        System.Windows.Automation.AutomationProperties.SetName(explore, "Ouvrir dans l’Explorateur");
        explore.ToolTip = chrome.Tooltip("Ouvrir dans l’Explorateur");
        explore.BorderThickness = new Thickness(0);
        explore.Padding = new Thickness(5, 6, 5, 6);
        explore.Margin = new Thickness(0, 0, 10, 0);
        headerTitle.Children.Add(explore);
        headerTitle.Children.Add(new TextBlock
        {
            Text = "Bureau", Foreground = palette.Ink, FontSize = 28,
            FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center
        });
        head.Children.Add(headerTitle);
        layout.Children.Add(head);

        var searchLayout = new Grid { MaxWidth = 278, HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Center };
        var inputBorder = new Border
        {
            CornerRadius = new CornerRadius(11), BorderThickness = new Thickness(1), BorderBrush = palette.CardEdge,
            Background = palette.Field, Padding = new Thickness(36, 0, 12, 0), Height = 36
        };
        search.Background = Brushes.Transparent;
        search.Foreground = search.CaretBrush = palette.Ink;
        search.FontSize = 13;
        search.VerticalContentAlignment = VerticalAlignment.Center;
        search.BorderThickness = new Thickness(0);
        inputBorder.Child = search;
        System.Windows.Automation.AutomationProperties.SetName(search, "Rechercher une application du Bureau");
        searchLayout.Children.Add(inputBorder);
        var magnifier = MainWindow.Glyph("\uE721", 15, palette.Muted);
        magnifier.HorizontalAlignment = HorizontalAlignment.Left;
        magnifier.Margin = new Thickness(15, 0, 0, 0);
        magnifier.IsHitTestVisible = false;
        searchLayout.Children.Add(magnifier);
        var placeholder = new TextBlock
        {
            Text = "Rechercher une application", Foreground = palette.Muted, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(37, 0, 8, 0), TextTrimming = TextTrimming.CharacterEllipsis, IsHitTestVisible = false
        };
        searchLayout.Children.Add(placeholder);
        Grid.SetColumn(searchLayout, 1);
        head.Children.Add(searchLayout);
        var divider = new Border { Background = palette.CardEdge, Height = 1, Margin = new Thickness(0, 0, 0, 14) };
        Grid.SetRow(divider, 1);
        layout.Children.Add(divider);

        var scroll = new ScrollViewer
        {
            Content = results, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Margin = new Thickness(0, 0, -6, 0),
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        chrome.StyleScrollbar(scroll);
        Grid.SetRow(scroll, 2);
        layout.Children.Add(scroll);
        empty = new TextBlock
        {
            Foreground = palette.Muted, FontSize = 13, HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false
        };
        Grid.SetRow(empty, 2);
        layout.Children.Add(empty);

        var face = new Grid();
        face.Children.Add(layout);
        var sheen = GlassLight.Add(face, palette.Accent, 24);
        sheen.Opacity = .30;
        sheen.Height = 100;
        sheen.VerticalAlignment = VerticalAlignment.Top;
        var snow = BagdgetSnow.Overlay(face, 24);
        snow.Opacity = .5;
        face.SizeChanged += (_, e) => face.Clip = new RectangleGeometry(new Rect(e.NewSize), 23, 23);
        surface = new Border
        {
            Child = face, CornerRadius = new CornerRadius(24), Background = palette.Surface,
            BorderBrush = palette.Edge, BorderThickness = new Thickness(1)
        };
        Content = surface;
        ApplyAppearance();
        var motion = new PanelMotion(surface, layout, new Point(.5, 0), .82, .64, -8);
        Loaded += (_, _) => motion.Open();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { e.Handled = true; Dismiss(); }
            else if (e.Key == Key.Enter && search.IsKeyboardFocusWithin && firstResult is { } first)
            { e.Handled = true; Open(first); }
        };
        Deactivated += (_, _) => Dismiss();
        search.TextChanged += (_, _) =>
        {
            placeholder.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            Fill();
        };
        Fill();
    }

    internal void FocusSearch() => search.Focus();

    internal void ApplyAppearance()
    {
        var area = DisplayTarget.Selected.WorkArea;
        double ratio = Math.Clamp(Settings.Current.DesktopFolderScale, .8, 1.3);
        Width = Math.Min(798 * ratio, area.Width - 16);
        Height = Math.Min(525 * ratio, area.Height - 22);
        results.Columns = Math.Clamp((int)((Width - 48) / 130), 2, 4);
        Left = Math.Clamp(anchor.Left + (anchor.Width - Width) / 2, area.Left, area.Right - Width);
        Top = area.Top + (area.Height - Height) / 2;
    }

    internal void Dismiss()
    {
        if (dismissing) return;
        dismissing = true;
        Close();
    }

    void Fill()
    {
        results.Children.Clear();
        firstResult = null;
        string query = search.Text.Trim();
        foreach (var app in apps)
        {
            if (CultureInfo.CurrentCulture.CompareInfo.IndexOf(app.Name, query,
                    CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) < 0) continue;
            firstResult ??= app;
            var details = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            details.Children.Add(DesktopFolderTile.ShortcutIcon(app.Icon, 60, palette.Ink));
            details.Children.Add(new TextBlock
            {
                Text = app.Name, Foreground = palette.Ink, FontSize = 14, Margin = new Thickness(0, 10, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis, TextAlignment = TextAlignment.Center,
                FontWeight = FontWeights.SemiBold
            });
            var launch = Button(details, () => Open(app), Brushes.Transparent);
            System.Windows.Automation.AutomationProperties.SetName(launch, app.Name);
            launch.ToolTip = chrome.Tooltip(app.Name);
            launch.Height = 116;
            launch.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            launch.BorderThickness = new Thickness(0);
            launch.Padding = new Thickness(8, 0, 8, 0);
            launch.Margin = new Thickness(0, 0, 10, 10);
            results.Children.Add(launch);
        }
        empty.Text = apps.Count == 0 ? "Aucune application sur le Bureau." : "Aucune application trouvée.";
        empty.Visibility = firstResult is null ? Visibility.Visible : Visibility.Collapsed;
    }

    Button Button(object label, Action click, Brush background)
    {
        var button = new Button
        {
            Template = MainWindow.ButtonTemplate, Content = label, Cursor = Cursors.Hand, MinHeight = 28,
            Padding = new Thickness(8, 4, 8, 4), Background = background, Foreground = palette.Ink,
            BorderBrush = palette.Edge, BorderThickness = new Thickness(1)
        };
        button.Click += (_, _) => click();
        return button;
    }

    void Open(DesktopShortcut app)
    {
        try { app.Open(); Dismiss(); }
        catch (Exception error) when (error is IOException or System.ComponentModel.Win32Exception or InvalidOperationException)
        { Dismiss(); MessageBox.Show(error.Message, "Bagdget"); }
    }

    void OpenInExplorer()
    {
        try
        {
            var start = new ProcessStartInfo("explorer.exe");
            start.ArgumentList.Add("shell:Desktop");
            using var process = Process.Start(start);
            Dismiss();
        }
        catch (Exception error) when (error is IOException or System.ComponentModel.Win32Exception or InvalidOperationException)
        { Dismiss(); MessageBox.Show(error.Message, "Bagdget"); }
    }
}

record DesktopFolderPaint(Brush Surface, Brush Ink, Brush Muted, Brush Edge, Brush Field,
    Brush Card, Brush CardEdge, Color Accent)
{
    internal static DesktopFolderPaint Satin(Theme theme)
    {
        var accent = (Color)ColorConverter.ConvertFromString(theme.Accent);
        var baseTop = Color.FromRgb(37, 41, 49);
        var top = Color.FromRgb((byte)(baseTop.R * .86 + accent.R * .14),
            (byte)(baseTop.G * .86 + accent.G * .14), (byte)(baseTop.B * .86 + accent.B * .14));
        return new DesktopFolderPaint(
            new LinearGradientBrush(top, Color.FromRgb(18, 20, 26), 109),
            Windows11.Brush("#F3F4F7"), Windows11.Brush("#CCD2DE"),
            new LinearGradientBrush(Color.FromArgb(207, 181, 190, 204), Color.FromArgb(116, accent.R, accent.G, accent.B), 114),
            Windows11.Brush("#191D25"), Windows11.Brush("#2C313C"),
            Windows11.Brush("#586273"), accent);
    }

    internal static DesktopFolderPaint From(Theme theme, bool reworked = false)
    {
        bool ice = theme.IsLight;
        var accent = (Color)ColorConverter.ConvertFromString(theme.Accent);
        Brush background = reworked ? ice ? MainWindow.Metal("#FCF4F9FF", "#F9BDD2EA") :
            new LinearGradientBrush(Color.FromArgb(249, 40, 46, 61),
                (Color)ColorConverter.ConvertFromString("#F9" + theme.Background[1..]), 107)
            : ice ? MainWindow.Metal("#F8F9FBFF", "#F8E8F0FB") : new LinearGradientBrush(
            Color.FromArgb(245, 60, 63, 76), (Color)ColorConverter.ConvertFromString("#F1" + theme.Background[1..]), 112);
        var card = new LinearGradientBrush(
            ice ? Color.FromArgb(235, 248, 252, 255) : Color.FromArgb(205, 72, 76, 96),
            ice ? Color.FromArgb(235, 218, 231, 248) : Color.FromArgb(222, 30, 34, 50), 110);
        return new DesktopFolderPaint(background, Windows11.Brush(ice ? "#17233A" : "#F2F4FF"),
            Windows11.Brush(ice ? "#4A5972" : "#C7CEE8"),
            new SolidColorBrush(Color.FromArgb(139, accent.R, accent.G, accent.B)),
            Windows11.Brush(ice ? "#8AFFFFFF" : "#3471738E"), card,
            new SolidColorBrush(Color.FromArgb(ice ? (byte)92 : (byte)110,
                (byte)((accent.R + 255) / 2), (byte)((accent.G + 255) / 2), (byte)((accent.B + 255) / 2))), accent);
    }
}
