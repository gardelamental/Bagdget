using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Atelier;

partial class Launcher
{
    readonly Theme theme;
    readonly DockControlStyle style;
    readonly double dockTop, anchorX;
    readonly DockPanel applicationPane = new();
    readonly ContentControl section = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
    readonly Dictionary<string, Button> tabs = new();

    FrameworkElement CreateTabs()
    {
        var navigation = new UniformGrid { Rows = 1, Margin = new Thickness(0, 0, 0, 13) };
        foreach (var name in new[] { "Applications", "Réglages rapides", "Personnalisation", "Alimentation" })
        {
            var tab = style.Button(name, () => SelectTab(name));
            tab.HorizontalContentAlignment = HorizontalAlignment.Center;
            tab.Margin = new Thickness(2, 0, 2, 0);
            navigation.Children.Add(tab);
            tabs.Add(name, tab);
        }
        return navigation;
    }

    internal void SelectTab(string name)
    {
        var area = DisplayTarget.Selected.Bounds;
        double preferred = name switch { "Applications" => 550, "Personnalisation" => 404, _ => 302 };
        Height = Math.Min(preferred, Math.Max(1, dockTop - area.Top + 16));
        Top = Math.Max(area.Top, dockTop - Height + 18);
        foreach (var (label, button) in tabs)
        {
            bool selected = label == name;
            button.Background = selected ? style.Palette.Card : style.Palette.Field;
            button.BorderBrush = selected ? style.Palette.Edge : style.Palette.CardEdge;
            System.Windows.Automation.AutomationProperties.SetItemStatus(button, selected ? "Sélectionné" : "");
        }
        switch (name)
        {
            case "Applications":
                section.Content = applicationPane;
                if (IsLoaded) search.Focus();
                break;
            case "Réglages rapides":
                section.Content = Tiles(
                    ("Son", "\uE767", "Volume et sortie audio", () => OpenDockPanel("Son")),
                    ("Wi-Fi", "\uE701", "Réseaux et connexion", () => OpenDockPanel("Wi-Fi")),
                    ("Date et heure", "\uE787", "Calendrier mensuel", () => OpenDockPanel("Date et heure")));
                break;
            case "Personnalisation":
                section.Content = Tiles(
                    ("Thèmes", "\uE790", "Aurora, Ember et Ice", () => OpenSettings("Thèmes")),
                    ("Dock", "\uECAA", "Taille, verre et animation", () => OpenSettings("Barre des tâches")),
                    ("Widgets", "\uE8FD", "Lecteur Musique", () => OpenSettings("Widgets")),
                    ("Fonds animés", "\uEB9F", "Thèmes et vidéos", () => OpenSettings("Fonds animés")),
                    ("Bureau", "\uE8B7", "Raccourcis et taille du dossier", () => OpenSettings("Bureau")));
                break;
            case "Alimentation":
                section.Content = Tiles(
                    ("Verrouiller", "\uE72E", "Protéger la session", LockSession),
                    ("Redémarrer", "\uE777", "Relancer Windows", () => Shutdown(restart: true)),
                    ("Éteindre", "\uE7E8", "Arrêter ce PC", () => Shutdown(restart: false)));
                break;
        }
    }

    FrameworkElement Tiles(params (string Name, string Icon, string Detail, Action Action)[] items)
    {
        var grid = new UniformGrid { Columns = Width < 635 ? 2 : 3, VerticalAlignment = VerticalAlignment.Top };
        foreach (var item in items)
        {
            var face = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            face.Children.Add(MainWindow.Glyph(item.Icon, 22, style.Palette.Ink));
            var title = style.Text(item.Name, 15, true);
            title.Margin = new Thickness(0, 8, 0, 2);
            face.Children.Add(title);
            face.Children.Add(style.Text(item.Detail, 11));
            var button = style.Button("", item.Action);
            button.Content = face;
            button.Padding = new Thickness(13, 6, 8, 6);
            button.MinHeight = 99;
            button.Margin = new Thickness(3, 0, 5, 9);
            button.Background = style.Palette.Surface;
            System.Windows.Automation.AutomationProperties.SetName(button, item.Name);
            grid.Children.Add(button);
        }
        var scroll = new ScrollViewer { Content = grid, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        chrome.StyleScrollbar(scroll);
        return scroll;
    }

    void OpenDockPanel(string panel) => DockControls.Toggle(theme, panel, dockTop, anchorX);

    void OpenSettings(string page)
    {
        if (Application.Current?.MainWindow is not MainWindow settings)
        {
            if (Application.Current is not { } app) return;
            settings = new MainWindow();
            app.MainWindow = settings;
        }
        Dismiss();
        settings.OpenFromLauncher(page);
    }

    void LockSession()
    {
        if (LockWorkStation()) Dismiss();
        else MessageBox.Show(this, "Windows n’a pas pu verrouiller la session.", "Bagdget");
    }

    void Shutdown(bool restart)
    {
        string label = restart ? "Redémarrer" : "Éteindre";
        if (MessageBox.Show(this, $"{label} ce PC ?", "Bagdget", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        try
        {
            var start = new ProcessStartInfo(System.IO.Path.Combine(Environment.SystemDirectory, "shutdown.exe"))
            { UseShellExecute = false, CreateNoWindow = true };
            start.ArgumentList.Add(restart ? "/r" : "/s");
            start.ArgumentList.Add("/t");
            start.ArgumentList.Add("0");
            using var process = Process.Start(start);
            Dismiss();
        }
        catch (Win32Exception error) { MessageBox.Show(this, error.Message, "Bagdget"); }
    }

    [DllImport("user32.dll")] static extern bool LockWorkStation();
}
