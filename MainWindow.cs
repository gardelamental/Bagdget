using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;

namespace Atelier;

partial class MainWindow : Window
{
    static readonly Theme[] Themes =
    {
        new("Aurora", "#0B1026", "#7C5CFF", "#2DD4BF"),
        new("Ember", "#120C0A", "#FF6A2B", "#FFB627"),
        new("Ice", "#DFE8F2", "#2F80D1", "#8FD3FF"),
        new("Mercure", "#06080F", "#8F94A0", "#F7F8FD", "mercure.png"),
        new("Spectre", "#020408", "#657D91", "#EDFAFF", "spectre.gif"),
    };
    static IEnumerable<Theme> AllThemes => Themes.Concat(ImageThemes.All);
    static Theme ResolveTheme(string key) => AllThemes.FirstOrDefault(theme => theme.Key == key) ?? Themes[0];
    static Theme Selected => ResolveTheme(Settings.Current.Theme);
    static readonly Brush Ink = Windows11.Brush("#F5F5FC");
    static readonly Brush Muted = Windows11.Brush("#B6BBD0");
    static readonly Brush Line = Windows11.Brush("#3DA4B2D3");
    static readonly Brush Surface = Metal("#282B39", "#181A23");
    static Brush SelectedSurface => SelectionMetal();
    internal static readonly ControlTemplate ButtonTemplate = (ControlTemplate)XamlReader.Parse("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                         xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Button">
          <Border x:Name="Frame" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}"
                  BorderThickness="{TemplateBinding BorderThickness}" CornerRadius="10">
            <Grid>
              <Border x:Name="Hover" CornerRadius="10" Background="#00FFFFFF" />
              <ContentPresenter Margin="{TemplateBinding Padding}" VerticalAlignment="Center"
                                HorizontalAlignment="{TemplateBinding HorizontalContentAlignment}" />
            </Grid>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="Hover" Property="Background" Value="#16FFFFFF"/></Trigger>
            <Trigger Property="IsPressed" Value="True"><Setter TargetName="Hover" Property="Background" Value="#28FFFFFF"/></Trigger>
            <Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="Frame" Property="BorderBrush" Value="#E2DCFF"/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
        """);

    readonly DispatcherTimer delay = new() { Interval = TimeSpan.FromMilliseconds(250) };
    readonly StackPanel page = new();
    readonly StackPanel navigation = new();
    readonly TextBlock status = Label("", 12, Muted);
    ScrollViewer? pageScroll;
    Border? previewDock;
    string current = "Accueil";

    public MainWindow()
    {
        Title = "Bagdget";
        Width = 1240; Height = 820; MinWidth = 790; MinHeight = 550;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.CanResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = Windows11.Brush("#11121B");
        Foreground = Ink;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        UseLayoutRounding = true;
        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            CaptionHeight = 62, GlassFrameThickness = new Thickness(0),
            ResizeBorderThickness = new Thickness(6), CornerRadius = new CornerRadius(0)
        });
        delay.Tick += (_, _) => { delay.Stop(); SaveDock(); };
        effectSave.Tick += (_, _) => { effectSave.Stop(); Report(Settings.Save); };
        pointerFocusTimer.Tick += (_, _) => RefreshPointerAutomation();
        liveWallpaper.StatusChanged += value => { if (wallpaperStatus is not null) wallpaperStatus.Text = value; };
        Closing += (_, _) =>
        {
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= RefreshDisplays;
            wallpaperImport?.Cancel();
            liveWallpaper.Dispose();
            screenEffects.Close();
            desktopClock.Dispose();
            pointerFocusTimer.Stop();
            CloseGuideVideo();
            CloseMusicWidget();
            if (delay.IsEnabled || effectSave.IsEnabled)
            {
                delay.Stop();
                effectSave.Stop();
                Report(Settings.Save);
            }
        };
        Loaded += (_, _) =>
        {
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += RefreshDisplays;
            if (Windows11.IsActive) Report(() => Dock.Start(Selected));
            Report(ApplyScreenEffects);
            Report(RefreshDesktopClock);
            ApplySavedPointers();
            RefreshPointerAutomation();
            Report(RefreshWallpaper);
            Report(() => YouTubeQueueBridge.Instance.Start(MusicPreferences.Current.YouTubePairingCode));
            if (MusicPreferences.Current.ShowWidget) Report(() => ShowMusicWidget());
        };
        Activated += (_, _) => { UpdateStatus(); RefreshPointerAutomation(); };
        BuildShell();
        ShowPage("Accueil");
    }

    static TextBlock Label(string text, double size, Brush? brush = null, FontWeight? weight = null) =>
        new() { Text = text, FontSize = size, Foreground = brush ?? Ink, FontWeight = weight ?? FontWeights.Normal, TextWrapping = TextWrapping.Wrap };

    internal static LinearGradientBrush Metal(string highlight, string shadow)
    {
        var top = (Color)ColorConverter.ConvertFromString(highlight);
        var bottom = (Color)ColorConverter.ConvertFromString(shadow);
        return new LinearGradientBrush(top, bottom, 111);
    }

    internal static TextBlock Glyph(string glyph, double size, Brush? brush = null) =>
        new() { Text = glyph, FontFamily = new FontFamily("Segoe Fluent Icons"), FontSize = size, Foreground = brush ?? Ink, VerticalAlignment = VerticalAlignment.Center };

    void Report(Action action)
    {
        try { action(); }
        catch (Exception error) { MessageBox.Show(this, error.Message, "Bagdget"); }
    }

    Button ButtonFor(object content, Action action, Brush? background = null, string? accessibleName = null)
    {
        var button = new Button
        {
            Content = content, Template = ShellButtonTemplate, Background = background ?? Surface,
            BorderBrush = Line, BorderThickness = new Thickness(1), Foreground = Ink,
            Padding = new Thickness(15, 0, 15, 0), MinHeight = 42, FontSize = 13,
            VerticalContentAlignment = VerticalAlignment.Center,
            FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand
        };
        if (accessibleName is not null) System.Windows.Automation.AutomationProperties.SetName(button, accessibleName);
        button.Click += (_, _) => Report(action);
        WindowChrome.SetIsHitTestVisibleInChrome(button, true);
        return button;
    }

    void BuildShell()
    {
        var shell = new Grid { Background = Background, ClipToBounds = true };
        shell.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(208) });
        shell.ColumnDefinitions.Add(new ColumnDefinition());
        shell.RowDefinitions.Add(new RowDefinition { Height = new GridLength(62) });
        shell.RowDefinitions.Add(new RowDefinition());
        var rail = new Grid();
        rail.RowDefinitions.Add(new RowDefinition { Height = new GridLength(74) });
        rail.RowDefinitions.Add(new RowDefinition());
        rail.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var brand = new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(18, 0, 0, 0)
        };
        brand.Children.Add(BrandMark());
        var wordmark = Label("Bagdget", 24, Ink, FontWeights.SemiBold);
        wordmark.Margin = new Thickness(10, 0, 0, 0);
        wordmark.VerticalAlignment = VerticalAlignment.Center;
        brand.Children.Add(wordmark);
        rail.Children.Add(brand);
        navigation.Margin = new Thickness(10, 4, 10, 14);
        var railScroll = new ScrollViewer
        {
            Content = navigation, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        Grid.SetRow(railScroll, 1);
        rail.Children.Add(railScroll);
        status.Margin = new Thickness(17, 12, 12, 16);
        Grid.SetRow(status, 2);
        rail.Children.Add(status);
        railSurface = new Border
        {
            Child = rail, BorderBrush = Line, BorderThickness = new Thickness(0, 0, 1, 0)
        };
        Grid.SetRowSpan(railSurface, 2);
        shell.Children.Add(railSurface);

        var header = new Grid { Background = Metal("#1B1D29", "#141620") };
        Grid.SetColumn(header, 1);
        shell.Children.Add(header);
        sectionLabel.Margin = new Thickness(28, 0, 0, 0);
        sectionLabel.VerticalAlignment = VerticalAlignment.Center;
        header.Children.Add(sectionLabel);
        var controls = new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0)
        };
        snowSwitch = ButtonFor("", ToggleSnow, accessibleName: "Flocons dans Bagdget");
        snowSwitch.Margin = new Thickness(0, 0, 12, 0);
        snowSwitch.MinHeight = 34;
        controls.Children.Add(snowSwitch);
        UpdateSnowSwitch();
        foreach (var (symbol, name, action) in new (string, string, Action)[]
        {
            ("\uE921", "Réduire", () => WindowState = WindowState.Minimized),
            ("\uE922", "Agrandir ou restaurer", () => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized),
            ("\uE8BB", "Fermer", Close)
        })
        {
            var control = ButtonFor(Glyph(symbol, 11), action, Brushes.Transparent, name);
            control.Width = 38; control.Height = 36; control.MinHeight = 0; control.Padding = new Thickness(0);
            control.BorderThickness = new Thickness(0);
            controls.Children.Add(control);
        }
        header.Children.Add(controls);
        var rule = new Border { Height = 1, Background = Line, VerticalAlignment = VerticalAlignment.Bottom };
        header.Children.Add(rule);
        pageScroll = new ScrollViewer
        {
            Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        page.Margin = new Thickness(29, 25, 30, 28);
        var content = new Grid { ClipToBounds = true };
        workSurface = content;
        content.Children.Add(pageScroll);
        GlassLight.Add(content, Color.FromRgb(158, 163, 209), 0);
        Grid.SetColumn(content, 1);
        Grid.SetRow(content, 1);
        shell.Children.Add(content);
        var snow = BagdgetSnow.Overlay(shell, 0);
        Grid.SetColumnSpan(snow, 2);
        Grid.SetRowSpan(snow, 2);
        Content = new Border { Child = shell, BorderBrush = Line, BorderThickness = new Thickness(1) };
    }

    void UpdateStatus()
    {
        status.Text = Windows11.IsActive ? $"●  {Selected.Name} · Actif" : "○  Thème Windows d’origine";
        status.Foreground = Windows11.IsActive ? Windows11.Brush("#77DBCC") : Muted;
    }

    void ShowPage(string name)
    {
        bool changingPage = current != name;
        if (changingPage) CloseGuideVideo();
        wallpaperStatus = null;
        current = name;
        UpdateStatus();
        RefreshDesign(name);

        page.Children.Clear();
        var title = Label(name, 41, Ink, FontWeights.SemiBold);
        title.FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI");
        title.Margin = new Thickness(0, 0, 0, 18);
        page.Children.Add(title);
        switch (name)
        {
            case "Accueil": Home(); break;
            case "Visuel PC": VisualHome(); break;
            case "Barre des tâches": DockSettings(); break;
            case "Thèmes": ThemePicker(); break;
            case "Widgets": MusicPage(); break;
            case "Bureau": DesktopSettings(); break;
            case "Crosshair": CrosshairPage(); break;
            case "Écran": DisplayPage(); break;
            case "Curseur": PointerPage(); break;
            case "Filtre de couleur": ColorFilterPage(); break;
            case "Fonds animés": WallpaperPage(); break;
            case "Guide vidéo": GuidePage(); break;
            case "Patch Notes": PatchNotes(); break;
        }
        if (changingPage) pageScroll?.ScrollToHome();
        if (changingPage && IsLoaded) PanelMotion.ChangePage(page);
    }

    internal void OpenFromLauncher(string page)
    {
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        ShowPage(page);
        Activate();
    }

    void VisualHome()
    {
        page.Children.Add(Preview(Selected, 306));
        page.Children.Add(ThemeActions());
        ThemePicker();
    }

    FrameworkElement ThemeActions()
    {
        var actions = new StackPanel { Orientation = Orientation.Horizontal };
        var apply = ButtonFor("Activer le thème", () =>
        {
            Windows11.Apply(Selected);
            Dock.Start(Selected);
            UpdateStatus();
        }, SelectionMetal());
        apply.Margin = new Thickness(0, 0, 8, 0);
        actions.Children.Add(apply);
        actions.Children.Add(ButtonFor("Revenir à Windows", () =>
        {
            try { Windows11.Restore(); }
            finally
            {
                Dock.Stop();
                if (WallpaperPreferences.Current.Enabled)
                    ConfigureWallpaper(WallpaperPreferences.Current with { Enabled = false });
                UpdateStatus();
            }
        }));
        var actionRow = new DockPanel { Margin = new Thickness(0, 14, 0, 20) };
        DockPanel.SetDock(actions, System.Windows.Controls.Dock.Left);
        actionRow.Children.Add(actions);
        var shortcut = Label("Retour rapide · Ctrl + Alt + R", 12, Muted);
        shortcut.Margin = new Thickness(12, 0, 0, 0);
        shortcut.HorizontalAlignment = HorizontalAlignment.Right;
        shortcut.VerticalAlignment = VerticalAlignment.Center;
        actionRow.Children.Add(shortcut);
        return actionRow;
    }

    FrameworkElement Preview(Theme theme, double height)
    {
        var view = new Grid { Background = Windows11.Brush(theme.Background) };
        view.SizeChanged += (_, e) => view.Clip = new RectangleGeometry(new Rect(e.NewSize), 15, 15);
        view.Children.Add(new AuroraArtwork(theme));
        var caption = new StackPanel { Margin = new Thickness(22, 16, 0, 0), VerticalAlignment = VerticalAlignment.Top };
        var color = theme.IsLight ? Windows11.Brush("#18263F") : Ink;
        caption.Children.Add(Label("Aperçu du bureau", 12, color));
        caption.Children.Add(Label(theme.Name, 33, color, FontWeights.SemiBold));
        view.Children.Add(caption);

        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(Glyph("\uE71D", 16));
        foreach (var exe in new[] { "explorer.exe", @"System32\notepad.exe", @"System32\msconfig.exe" })
        {
            var icon = new Image { Source = Dock.AppIcon(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), exe)), Width = 21, Height = 21, Margin = new Thickness(12, 0, 0, 0) };
            row.Children.Add(icon);
        }
        row.Children.Add(new Border { Background = Line, Width = 1, Height = 19, Margin = new Thickness(13, 0, 12, 0) });
        row.Children.Add(Glyph("\uE701", 14));
        var audio = Glyph("\uE767", 14);
        audio.Margin = new Thickness(10, 0, 12, 0);
        row.Children.Add(audio);
        var time = Label(DateTime.Now.ToString("HH:mm"), 12, Ink, FontWeights.SemiBold);
        time.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(time);
        previewDock = new Border
        {
            Child = row, CornerRadius = new CornerRadius(30), Padding = new Thickness(15, 0, 15, 0),
            BorderBrush = Windows11.Brush("#60DEE7FF"), BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 13)
        };
        UpdateDockPreview();
        view.Children.Add(previewDock);
        return new Border { Child = view, Height = height, BorderBrush = Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(16), ClipToBounds = true };
    }

    void UpdateDockPreview()
    {
        if (previewDock is null) return;
        previewDock.Height = Settings.Current.BarHeight;
        byte alpha = (byte)(255 * Settings.Current.Opacity);
        previewDock.Background = new LinearGradientBrush(Color.FromArgb(alpha, 67, 69, 82), Color.FromArgb(alpha, 20, 22, 29), 90);
    }

    void ThemePicker()
    {
        if (current == "Visuel PC")
        {
            var heading = Label("Thèmes", 17, Ink, FontWeights.SemiBold);
            heading.Margin = new Thickness(0, 0, 0, 9);
            page.Children.Add(heading);
        }
        var cards = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3 };
        foreach (var theme in AllThemes)
        {
            bool selected = theme == Selected;
            var content = new StackPanel();
            content.Children.Add(new Border
            {
                Height = current == "Visuel PC" ? 60 : 105, CornerRadius = new CornerRadius(6), ClipToBounds = true,
                Background = Windows11.Brush(theme.Background), Child = new AuroraArtwork(theme)
            });
            var caption = new DockPanel { Margin = new Thickness(0, 7, 0, 0) };
            var indicator = Label(selected ? "●" : "○", 12, Windows11.Brush(selected ? "#C9B7FF" : "#7E869F"));
            DockPanel.SetDock(indicator, System.Windows.Controls.Dock.Right);
            caption.Children.Add(indicator);
            caption.Children.Add(Label(theme.Name, 13, Ink, FontWeights.SemiBold));
            content.Children.Add(caption);
            if (theme.Artwork is not null)
            {
                var colors = ThemeSwatches(theme);
                colors.Margin = new Thickness(0, 6, 0, 0);
                content.Children.Add(colors);
            }
            var card = ButtonFor(content, () =>
            {
                Settings.Current = Settings.Current with { Theme = theme.Key };
                Settings.Save();
                if (Windows11.IsActive) { Windows11.Apply(theme); Dock.Start(theme); }
                RefreshMusicWidgetTheme();
                RefreshDesktopClock();
                ShowPage(current);
            }, selected ? SelectedSurface : Surface, theme.Name + (selected ? ", sélectionné" : ""));
            card.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            card.BorderBrush = selected ? Windows11.Brush(theme.Accent) : Line;
            card.Padding = new Thickness(7); card.Margin = new Thickness(0, 0, 9, 8);
            cards.Children.Add(card);
        }
        page.Children.Add(cards);
        if (current == "Thèmes")
        {
            page.Children.Add(ImageThemeImportButton());
            var preview = Preview(Selected, 270);
            preview.Margin = new Thickness(0, 16, 0, 0);
            page.Children.Add(preview);
        }
    }

    void SaveDock() => Report(() =>
    {
        Settings.Save();
        if (Windows11.IsActive) Dock.Start(Selected);
    });

    void DockSettings()
    {
        page.Children.Add(Preview(Selected, 195));
        var settings = Settings.Current;
        Range("Opacité du verre", .3, 1, settings.Opacity, v => $"{v:P0}", v => Settings.Current = Settings.Current with { Opacity = v });
        Range("Hauteur du dock", 36, 58, settings.BarHeight, v => $"{v:F0} px", v => Settings.Current = Settings.Current with { BarHeight = v });
        Toggle("Effet liquide", settings.Liquid, v => Settings.Current = Settings.Current with { Liquid = v });
        Toggle("Masquer la barre Windows", settings.HideTaskbar, v => Settings.Current = Settings.Current with { HideTaskbar = v });
    }

    void SettingRow(string name, FrameworkElement control)
    {
        var row = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(control, System.Windows.Controls.Dock.Right);
        row.Children.Add(control);
        var label = Label(name, 14, Ink, FontWeights.SemiBold);
        label.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(label);
        System.Windows.Automation.AutomationProperties.SetName(control, name);
        page.Children.Add(new Border
        {
            Child = row, Background = Surface, BorderBrush = Line, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(13), Padding = new Thickness(16, 8, 16, 8), Margin = new Thickness(0, 8, 0, 0), MinHeight = 52
        });
    }

    void Range(string label, double min, double max, double value, Func<double, string> format, Action<double> set)
    {
        var controls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var range = new Slider { Minimum = min, Maximum = max, Value = value, Width = 125, VerticalAlignment = VerticalAlignment.Center };
        System.Windows.Automation.AutomationProperties.SetName(range, label);
        var readout = Label(format(value), 12, Muted);
        readout.Width = 55; readout.TextAlignment = TextAlignment.Right;
        range.ValueChanged += (_, e) =>
        {
            set(e.NewValue);
            readout.Text = format(e.NewValue);
            UpdateDockPreview();
            delay.Stop();
            delay.Start();
        };
        controls.Children.Add(range);
        controls.Children.Add(readout);
        SettingRow(label, controls);
    }

    void Toggle(string label, bool value, Action<bool> set)
    {
        var toggle = new CheckBox { Content = value ? "Activé" : "Désactivé", Foreground = Ink, IsChecked = value, VerticalAlignment = VerticalAlignment.Center };
        void Changed(object sender, RoutedEventArgs args)
        {
            bool enabled = toggle.IsChecked == true;
            set(enabled);
            toggle.Content = enabled ? "Activé" : "Désactivé";
            SaveDock();
        }
        toggle.Checked += Changed;
        toggle.Unchecked += Changed;
        SettingRow(label, toggle);
    }
}

sealed class AuroraArtwork : FrameworkElement
{
    readonly Theme theme;
    readonly bool showWaves;

    public AuroraArtwork(Theme theme, bool showWaves = true)
    {
        this.theme = theme;
        this.showWaves = showWaves;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
    }
    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        if (ThemeArtwork.Draw(dc, theme, new Size(w, h), VisualTreeHelper.GetDpi(this))) return;
        var bounds = new Rect(0, 0, w, h);
        dc.PushClip(new RectangleGeometry(bounds, 6, 6));
        var ink = (Color)ColorConverter.ConvertFromString(theme.Background);
        var accent = (Color)ColorConverter.ConvertFromString(theme.Accent);
        var second = (Color)ColorConverter.ConvertFromString(theme.Second);
        dc.DrawRectangle(new LinearGradientBrush(ink, Mix(ink, accent, .28), 135), null, bounds);
        Glow(accent, .66, .35, .58, .92, 175);
        Glow(second, .96, .67, .49, .85, 130);
        Glow(ink, 0, 1, .84, 1.27, 255);

        for (int i = 0; showWaves && i < 21; i++)
        {
            double spread = i / 20.0;
            double offset = (.025 + .155 * spread) * spread;
            var ribbon = new StreamGeometry();
            using (var ctx = ribbon.Open())
            {
                ctx.BeginFigure(new Point(-.10 * w, (.92 + offset) * h), false, false);
                ctx.BezierTo(new Point(.30 * w, (.97 + offset) * h), new Point(.28 * w, (.21 + offset) * h), new Point(.52 * w, (.35 + offset) * h), true, false);
                ctx.BezierTo(new Point(.70 * w, (.46 + offset) * h), new Point(.77 * w, (.90 + offset) * h), new Point(1.11 * w, (.14 + offset) * h), true, false);
            }
            byte opacity = (byte)(100 - 70 * spread);
            var tint = Mix(accent, Colors.White, .38);
            var stroke = new LinearGradientBrush(Color.FromArgb(0, tint.R, tint.G, tint.B), Color.FromArgb(opacity, second.R, second.G, second.B), 12);
            stroke.GradientStops.Insert(1, new GradientStop(Color.FromArgb(opacity, tint.R, tint.G, tint.B), .53));
            dc.DrawGeometry(null, new Pen(stroke, i == 0 ? 1.6 : .8), ribbon);
        }
        dc.Pop();

        void Glow(Color color, double x, double y, double rx, double ry, byte intensity)
        {
            var glow = new RadialGradientBrush(Color.FromArgb(intensity, color.R, color.G, color.B), Color.FromArgb(0, color.R, color.G, color.B))
            { Center = new Point(x, y), GradientOrigin = new Point(x, y), RadiusX = rx, RadiusY = ry };
            dc.DrawRectangle(glow, null, bounds);
        }
    }

    static Color Mix(Color a, Color b, double t) => Color.FromRgb(
        (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
}
