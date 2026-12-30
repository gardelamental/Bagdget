using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Atelier;

partial class Launcher : Window
{
    static Launcher? current;

    readonly TextBox search = new() { FontSize = 18, Padding = new Thickness(12, 8, 12, 8), BorderThickness = new Thickness(0) };
    readonly WrapPanel grid = new();
    readonly Brush text;
    readonly Brush hint;
    readonly TextBlock empty;
    readonly PanelMotion motion;
    readonly ThemeChrome chrome;
    readonly PinnedApps pins;
    CatalogApp[]? apps;
    bool closed;

    public static void Toggle(Theme theme, double dockTop, double anchorX, PinnedApps pins)
    {
        if (current is { } existing)
        {
            if (!existing.motion.IsLeaving) { existing.Dismiss(); return; }
            existing.Close();
        }
        try
        {
            current = new Launcher(theme, dockTop, anchorX, pins);
            current.Show();
            current.Activate();
            current.search.Focus();
        }
        catch (Exception e) { current?.Close(); MessageBox.Show(e.Message, "Bagdget"); }
    }

    public static void CloseForDock() => current?.Close();

    internal Launcher(Theme theme, double dockTop, double anchorX, PinnedApps pins)
    {
        this.pins = pins;
        this.theme = theme;
        this.dockTop = dockTop;
        this.anchorX = anchorX;
        style = new DockControlStyle(theme);
        chrome = new ThemeChrome(theme);
        bool ice = theme.IsLight;
        text = Windows11.Brush(ice ? "#17233A" : "#F2F4FF");
        hint = Windows11.Brush(ice ? "#465B75" : "#B8C0D8");
        const double tail = 24;
        var bounds = DisplayTarget.Selected.Bounds;
        Width = Math.Min(760, bounds.Width - 24);
        Height = Math.Min(526, Math.Max(1, dockTop - bounds.Top - 8)) + tail;
        Left = bounds.Left + (bounds.Width - Width) / 2;
        Top = Math.Max(bounds.Top, dockTop - Height + tail - 6);
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize; Topmost = true; ShowInTaskbar = false;

        var fill = (Color)ColorConverter.ConvertFromString(ice ? "#F0F6FF" : theme.Background);
        fill.A = 248;
        var panel = new DockPanel();
        var title = new DockPanel { Margin = new Thickness(1, 0, 0, 14) };
        var closeHint = new TextBlock { Text = "Échap pour fermer", Foreground = hint, VerticalAlignment = VerticalAlignment.Center };
        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (Application.Current?.MainWindow is MainWindow settings)
        {
            var notes = new Button
            {
                Content = "Patch Notes", Foreground = text, Template = MainWindow.ButtonTemplate,
                Background = Windows11.Brush("#11808080"), BorderBrush = Windows11.Brush("#38808080"),
                BorderThickness = new Thickness(1), Padding = new Thickness(8, 0, 8, 0),
                MinHeight = 28, Margin = new Thickness(0, 0, 10, 0), Cursor = Cursors.Hand
            };
            notes.Click += (_, _) =>
            {
                Dismiss();
                if (!settings.IsVisible) settings.Show();
                if (settings.WindowState == WindowState.Minimized) settings.WindowState = WindowState.Normal;
                settings.ShowReleaseNotes();
                settings.Activate();
            };
            actions.Children.Add(notes);
        }
        actions.Children.Add(closeHint);
        DockPanel.SetDock(actions, System.Windows.Controls.Dock.Right);
        title.Children.Add(actions);
        title.Children.Add(new TextBlock { Text = "Bagdget", FontSize = 27, FontWeight = FontWeights.SemiBold, Foreground = text });
        DockPanel.SetDock(title, System.Windows.Controls.Dock.Top);
        panel.Children.Add(title);
        var navigation = CreateTabs();
        DockPanel.SetDock(navigation, System.Windows.Controls.Dock.Top);
        panel.Children.Add(navigation);
        search.FontSize = 15;
        search.Background = Brushes.Transparent;
        search.Foreground = search.CaretBrush = text;
        System.Windows.Automation.AutomationProperties.SetName(search, "Rechercher une application");
        var field = new Grid();
        field.Children.Add(search);
        var placeholder = new TextBlock
        {
            Text = "Rechercher une application", Foreground = hint, FontSize = 15,
            Margin = new Thickness(12, 0, 0, 0), IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center
        };
        field.Children.Add(placeholder);
        var searchFrame = new Border
        {
            Child = field, CornerRadius = new CornerRadius(10), Background = Windows11.Brush(ice ? "#FFFFFF" : "#18FFFFFF"),
            BorderBrush = Windows11.Brush(theme.Accent), BorderThickness = new Thickness(1)
        };
        DockPanel.SetDock(searchFrame, System.Windows.Controls.Dock.Top);
        applicationPane.Children.Add(searchFrame);
        var results = new Grid { Margin = new Thickness(0, 12, 0, 0) };
        var scroll = new ScrollViewer
        {
            Content = grid, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        chrome.StyleScrollbar(scroll);
        results.Children.Add(scroll);
        empty = new TextBlock { Text = "Chargement des applications…", Foreground = hint, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        results.Children.Add(empty);
        applicationPane.Children.Add(results);
        panel.Children.Add(section);
        var face = new Grid();
        face.Children.Add(panel);
        GlassLight.Add(face, (Color)ColorConverter.ConvertFromString(theme.Accent), 22, sweep: true);
        BagdgetSnow.Overlay(face, 22, ice);
        var body = new Border
        {
            Child = face, CornerRadius = new CornerRadius(22), Margin = new Thickness(0, 0, 0, tail),
            Background = ice ? MainWindow.Metal("#FCF4F9FF", "#F9CADCF0") : new LinearGradientBrush(Color.FromArgb(249, 38, 44, 60), fill, 113),
            BorderBrush = ice ? Windows11.Brush("#828AA3BC") : MainWindow.Metal("#A4BDC7DE", "#6D4D5C82"), BorderThickness = new Thickness(1)
        };
        panel.Margin = new Thickness(21);
        Content = body;
        motion = new PanelMotion(body, panel, new Point(Math.Clamp((anchorX - Left) / Width, .03, .97), 1), .16, .08, 20);
        SelectTab("Applications");
        Loaded += async (_, _) => { motion.Open(); await ShowCatalogue(); };

        search.TextChanged += (_, _) =>
        {
            placeholder.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            Fill();
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { e.Handled = true; Dismiss(); }
            else if (e.Key == Key.Enter && search.IsKeyboardFocusWithin && Matches().FirstOrDefault() is { } first)
            { e.Handled = true; Launch(first); }
        };
        Deactivated += (_, _) =>
        {
            // The context menu can take focus while remaining part of this launcher.
            if (!PinMenuOpen()) Dismiss();
        };
        Closed += (_, _) => { closed = true; if (current == this) current = null; };
    }

    void Dismiss()
    {
        if (!closed) motion.Close(() => { if (!closed) Close(); });
    }

    bool PinMenuOpen() => grid.Children.OfType<Button>().Any(button => button.ContextMenu?.IsOpen == true);

    async Task ShowCatalogue()
    {
        try
        {
            apps = await AppCatalog.GetApps();
            if (!closed && !motion.IsLeaving) Fill();
        }
        catch (Exception)
        {
            if (!closed) empty.Text = "Le catalogue Windows est momentanément indisponible.";
        }
    }

    // La recherche ignore les majuscules et les accents.
    IEnumerable<CatalogApp> Matches() => (apps ?? []).Where(a => CultureInfo.CurrentCulture.CompareInfo.IndexOf(
        a.Shortcut.Name, search.Text.Trim(), CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0);

    void Fill()
    {
        if (apps is null) return;
        grid.Children.Clear();
        foreach (var app in Matches())
        {
            var cell = new StackPanel { Width = 100 };
            cell.Children.Add(new Image { Source = app.Icon, Width = 34, Height = 34, Margin = new Thickness(0, 0, 0, 7) });
            cell.Children.Add(new TextBlock { Text = app.Shortcut.Name, Foreground = text, FontSize = 12, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(4, 0, 4, 0) });
            var button = new Button
            {
                Content = cell, Template = MainWindow.ButtonTemplate, Width = 113, Height = 79,
                Background = Brushes.Transparent, BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(1), Cursor = Cursors.Hand, ToolTip = chrome.Tooltip(app.Shortcut.Name, PlacementMode.Bottom),
                Margin = new Thickness(0, 0, 4, 4),
                ContextMenu = chrome.PinMenu(app.Shortcut, pins)
            };
            System.Windows.Automation.AutomationProperties.SetName(button, app.Shortcut.Name);
            button.ContextMenu.Closed += (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
            {
                if (!closed && !IsActive && !PinMenuOpen()) Dismiss();
            });
            button.Click += (_, _) => Launch(app);
            grid.Children.Add(button);
        }
        empty.Text = "Aucune application trouvée";
        empty.Visibility = grid.Children.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    void Launch(CatalogApp app)
    {
        try { app.Shortcut.Launch(); Dismiss(); }
        catch (Exception error) { MessageBox.Show(this, error.Message, "Bagdget"); }
    }
}
