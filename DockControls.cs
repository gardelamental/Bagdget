using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Atelier;

sealed partial class DockControls : Window
{
    static DockControls? current;
    readonly DockControlStyle style;
    readonly StackPanel content = new();
    readonly TextBlock notice;
    readonly Border frame;
    readonly PanelMotion motion;
    readonly string panelName;
    bool closed;

    public static void Toggle(Theme theme, string panel, double dockTop, double anchor)
    {
        if (current is { } existing)
        {
            if (existing.panelName == panel) { existing.Dismiss(); return; }
            existing.Close();
        }
        Launcher.CloseForDock();
        current = new DockControls(theme, panel, dockTop, anchor);
        current.Show();
        current.Activate();
    }

    public static void CloseForDock() => current?.Close();

    internal DockControls(Theme theme, string panel, double dockTop, double anchor, bool initialize = true)
    {
        panelName = panel;
        style = new DockControlStyle(theme);
        var area = DisplayTarget.Selected.WorkArea;
        Width = Math.Min(408, area.Width - 16);
        Height = panel switch { "Son" => 335, "Date et heure" => 516, _ => 430 };
        Height = Math.Min(Height, area.Height - 16);
        Left = Math.Clamp(anchor - Width / 2, area.Left + 8, Math.Max(area.Left + 8, area.Right - Width - 8));
        Top = Math.Max(area.Top + 8, dockTop - Height - 8);
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = true;
        Background = Brushes.Transparent; Topmost = true; ShowInTaskbar = false;
        Title = $"Bagdget · {panel}";

        var layout = new DockPanel { Margin = new Thickness(19) };
        var title = style.Text(panel, 25, true);
        title.Margin = new Thickness(0, 0, 0, 14);
        DockPanel.SetDock(title, System.Windows.Controls.Dock.Top);
        layout.Children.Add(title);
        notice = style.Text("", 12);
        notice.Margin = new Thickness(0, 7, 0, 0);
        DockPanel.SetDock(notice, System.Windows.Controls.Dock.Bottom);
        layout.Children.Add(notice);
        var scroll = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        new ThemeChrome(theme).StyleScrollbar(scroll);
        layout.Children.Add(scroll);
        var face = new Grid();
        face.Children.Add(layout);
        GlassLight.Add(face, style.Palette.Accent, 20, sweep: true);
        BagdgetSnow.Overlay(face, 20, theme.IsLight);
        frame = new Border { Child = face, Background = style.Palette.Surface, BorderBrush = style.Palette.Edge, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(20) };
        Content = frame;
        motion = new PanelMotion(frame, layout, new Point(.5, 1), .78, .65, 12);
        Loaded += (_, _) =>
        {
            motion.Open();
            if (!initialize) return;
            if (panel == "Son") RefreshSound();
            else if (panel == "Wi-Fi") _ = RefreshWifi(false);
            else BuildCalendar();
        };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; Dismiss(); } };
        Deactivated += (_, _) => Dismiss();
        Closed += (_, _) => { closed = true; if (current == this) current = null; };
    }

    void Dismiss()
    {
        if (!closed) motion.Close(() => { if (!closed) Close(); });
    }

    void RefreshSound() => Attempt(() => DisplaySound(WindowsSound.Read()));

    internal void DisplaySound(SoundState sound)
    {
        content.Children.Clear();
        var volume = style.Text($"Volume · {sound.Volume:P0}", 14, true);
        content.Children.Add(volume);
        if (sound.Active is not null)
        {
            var slider = new Slider { Minimum = 0, Maximum = 100, Value = sound.Volume * 100, IsMoveToPointEnabled = true, Margin = new Thickness(0, 5, 0, 6) };
            System.Windows.Automation.AutomationProperties.SetName(slider, "Volume de la sortie audio");
            slider.ValueChanged += (_, e) => Attempt(() =>
            {
                WindowsSound.SetVolume((float)e.NewValue / 100);
                volume.Text = $"Volume · {e.NewValue:0} %";
            });
            content.Children.Add(slider);
            content.Children.Add(style.Button(sound.Muted ? "Rétablir le son" : "Couper le son", () => Attempt(() =>
            {
                WindowsSound.SetMute(!sound.Muted);
                RefreshSound();
            })));
        }
        else content.Children.Add(style.Text("Aucune sortie audio active.", 12));
        var heading = style.Text("Sortie audio", 15, true);
        heading.Margin = new Thickness(0, 10, 0, 3);
        content.Children.Add(heading);
        foreach (var output in sound.Outputs)
        {
            var row = style.Button(output.Name, () => Attempt(() =>
            {
                WindowsSound.SelectOutput(output.Id);
                RefreshSound();
            }), output.Id == sound.Active);
            content.Children.Add(row);
        }
        content.Children.Add(style.Button("Paramètres audio Windows", () => OpenWindows("ms-settings:sound")));
    }

    async Task RefreshWifi(bool scan)
    {
        notice.Text = "Recherche des réseaux…";
        try
        {
            if (scan)
            {
                await Task.Run(() => WindowsWifi.Read(true));
                await Task.Delay(1300);
            }
            var networks = await Task.Run(() => WindowsWifi.Read());
            if (closed) return;
            DisplayWifi(networks);
            notice.Text = networks.Length == 0 ? "Aucun réseau disponible." : "";
        }
        catch (Win32Exception error)
        {
            if (closed) return;
            DisplayWifi([]);
            notice.Text = error.NativeErrorCode == 5 ? "Windows exige l’accès à la localisation pour lister les réseaux." : error.Message;
            if (error.NativeErrorCode == 5) content.Children.Add(style.Button("Autorisations de localisation", () => OpenWindows("ms-settings:privacy-location")));
        }
    }

    internal void DisplayWifi(WifiNetwork[] networks)
    {
        content.Children.Clear();
        var toolbar = new WrapPanel();
        var scan = style.Button("Actualiser", () => _ = RefreshWifi(true));
        scan.Margin = new Thickness(0, 0, 7, 7);
        toolbar.Children.Add(scan);
        toolbar.Children.Add(style.Button("Paramètres Wi-Fi Windows", () => OpenWindows("ms-settings:network-wifi")));
        content.Children.Add(toolbar);
        foreach (var network in networks)
        {
            var row = style.Button($"{network.Name}   ·   {network.Signal} %", () => ChooseNetwork(network), network.Connected);
            row.ToolTip = network.Connected ? "Connecté" : network.Secured ? "Réseau sécurisé" : "Réseau ouvert";
            content.Children.Add(row);
        }
    }

    void ChooseNetwork(WifiNetwork network)
    {
        if (!network.Connectable && !network.Connected) { OpenWindows("ms-settings:network-wifi"); return; }
        if (network.Connected || network.Profile.Length > 0 || !network.Secured)
        {
            _ = ApplyNetwork(network, null);
            return;
        }
        if (network.Authentication != 7 || network.Cipher != 4) { OpenWindows("ms-settings:network-wifi"); return; }
        content.Children.Clear();
        content.Children.Add(style.Text(network.Name, 15, true));
        var password = new PasswordBox { Margin = new Thickness(0, 9, 0, 8), Padding = new Thickness(7) };
        System.Windows.Automation.AutomationProperties.SetName(password, "Mot de passe Wi-Fi");
        content.Children.Add(password);
        content.Children.Add(style.Button("Se connecter", () =>
        {
            string value = password.Password;
            if (value.Length is < 8 or > 63) { notice.Text = "Le mot de passe doit contenir 8 à 63 caractères."; return; }
            password.Clear();
            _ = ApplyNetwork(network, value);
        }, true));
        content.Children.Add(style.Button("Retour aux réseaux", () => _ = RefreshWifi(false)));
        password.Focus();
    }

    async Task ApplyNetwork(WifiNetwork network, string? password)
    {
        try
        {
            if (network.Connected) WindowsWifi.Disconnect(network.Adapter);
            else WindowsWifi.Connect(network, password);
            notice.Text = network.Connected ? "Déconnexion…" : "Connexion demandée à Windows…";
            await Task.Delay(1800);
            if (!closed) await RefreshWifi(false);
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException) { notice.Text = error.Message; }
    }

    void OpenWindows(string uri) => Attempt(() => { using var process = Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true }); });
    void Attempt(Action action)
    {
        try { notice.Text = ""; action(); }
        catch (Exception error) when (error is Win32Exception or COMException or InvalidOperationException) { notice.Text = error.Message; }
    }

    partial void BuildCalendar();
}

sealed class DockControlStyle(Theme theme)
{
    public DesktopFolderPaint Palette { get; } = DesktopFolderPaint.From(theme);

    public TextBlock Text(string text, double size, bool strong = false) => new()
    {
        Text = text, FontSize = size, Foreground = strong ? Palette.Ink : Palette.Muted,
        TextWrapping = TextWrapping.Wrap, FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal
    };

    public Button Button(string text, Action action, bool active = false)
    {
        var button = new Button
        {
            Content = Text(text, 13, true), Foreground = Palette.Ink, Template = MainWindow.ButtonTemplate,
            Background = active ? Palette.Card : Palette.Field, BorderBrush = active ? Palette.Edge : Palette.CardEdge,
            BorderThickness = new Thickness(1), MinHeight = 34, Padding = new Thickness(10, 3, 10, 3),
            Margin = new Thickness(0, 0, 0, 5), HorizontalContentAlignment = HorizontalAlignment.Left, Cursor = Cursors.Hand
        };
        button.Click += (_, _) => action();
        return button;
    }
}
