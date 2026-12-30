using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Atelier;

partial class MainWindow
{
    readonly DispatcherTimer pointerFocusTimer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(200) };
    readonly PointerForeground pointerForeground = new();
    PointerAutomation? pointerAutomation;
    TextBlock? pointerAutomationError;

    void RefreshPointerAutomation()
    {
        if (!IsLoaded) return;
        var saved = Settings.Current;
        bool watching = saved.PointerAutoSwitch && saved.PointerAppRules is { Length: > 0 };
        if (watching || pointerAutomation is not null)
        {
            pointerAutomation ??= new(ApplyAutomaticPointerSettings);
            pointerAutomation.Update(saved, watching ? pointerForeground.Read() : null);
        }
        bool keepWatching = watching || pointerAutomation?.NeedsRestore == true;
        if (keepWatching != pointerFocusTimer.IsEnabled)
        {
            if (keepWatching) pointerFocusTimer.Start();
            else pointerFocusTimer.Stop();
        }
        if (pointerAutomationError is { } message)
        {
            message.Text = pointerAutomation?.Error ?? "";
            message.Visibility = message.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    static void ApplyAutomaticPointerSettings(Settings settings, bool temporary)
    {
        var cache = new Dictionary<string, PointerArtwork?>(StringComparer.Ordinal);
        var pointers = PointerRoles.All.Select(entry =>
        {
            var selection = PointerRoles.Get(settings, entry.Role);
            if (selection.Key is not { } key) return (entry.Role, Artwork: (PointerArtwork?)null, selection.Size, Speed: AnimatedPointer.DefaultSpeed);
            if (!cache.TryGetValue(key, out var artwork))
            {
                try { artwork = PointerPack.Resolve(settings, entry.Role); }
                catch (Exception error) when (!temporary && PointerAutomation.IsPointerError(error))
                {
                    Trace.TraceWarning(error.Message);
                }
                cache.Add(key, artwork);
            }
            return (entry.Role, Artwork: artwork, selection.Size, Speed: AnimationSpeed(PointerLibrary.Find(settings, entry.Role)));
        }).ToArray();
        foreach (var pointer in pointers)
            PointerPack.Apply(pointer.Artwork, pointer.Size, pointer.Speed, pointer.Role);
    }

    void AddPointerAutomation()
    {
        var saved = Settings.Current;
        var packs = (saved.PointerPresets ?? []).Where(pack => pack?.Profile is not null).ToArray();
        var rules = (saved.PointerAppRules ?? []).Where(rule => rule?.App is { IsValid: true }).ToArray();
        var body = new StackPanel { Margin = new Thickness(18, 14, 18, 14) };
        var header = new DockPanel();
        var toggle = new CheckBox
        {
            Content = saved.PointerAutoSwitch ? "Activé" : "Désactivé",
            IsChecked = saved.PointerAutoSwitch, Foreground = Ink, VerticalAlignment = VerticalAlignment.Center
        };
        System.Windows.Automation.AutomationProperties.SetName(toggle, "Changement automatique des packs de curseurs");
        toggle.Click += (_, _) => Report(() => SavePointerPresetSettings(Settings.Current with { PointerAutoSwitch = toggle.IsChecked == true }));
        DockPanel.SetDock(toggle, System.Windows.Controls.Dock.Right);
        header.Children.Add(toggle);
        header.Children.Add(Label("Packs par application", 20, Ink, FontWeights.SemiBold));
        body.Children.Add(header);
        var hint = Label(packs.Length == 0 ? "Enregistre un pack pour l’associer à une application ou à un jeu."
            : "Le pack suit la fenêtre au premier plan. Ailleurs, Bagdget remet tes réglages habituels.", 12, Muted);
        hint.Margin = new Thickness(0, 4, 0, 0);
        body.Children.Add(hint);

        var theme = new ThemeChrome(Selected);
        if (packs.Length > 0)
        {
            var controls = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            AppShortcut? selectedApp = null;
            PointerPreset? selectedPack = null;
            var add = ButtonFor("Associer", () =>
            {
                if (selectedApp is not null && selectedPack is not null)
                    SavePointerPresetSettings(PointerAppRule.Link(Settings.Current, selectedApp, selectedPack.Id));
            }, SelectionMetal());
            add.IsEnabled = false;
            add.MinHeight = 32;

            var appText = Label("Choisir une application", 13, Ink, FontWeights.SemiBold);
            var appMenu = theme.CreateMenu();
            var app = ButtonFor(appText, () => { appMenu.IsOpen = true; }, Surface, "Choisir une application à associer");
            void SelectApp(AppShortcut choice)
            {
                selectedApp = choice;
                appText.Text = choice.Name;
                add.IsEnabled = selectedPack is not null;
            }
            appMenu.Opened += (_, _) =>
            {
                appMenu.Items.Clear();
                var browse = theme.CreateMenuItem("Parcourir les fichiers .exe…");
                browse.Click += (_, _) => Report(() =>
                {
                    var picker = new OpenFileDialog
                    {
                        Title = "Choisir l’exécutable de l’application ou du jeu",
                        Filter = "Applications Windows (*.exe)|*.exe", CheckFileExists = true
                    };
                    if (picker.ShowDialog(this) == true)
                        SelectApp(new AppShortcut(Path.GetFileNameWithoutExtension(picker.FileName), null, picker.FileName));
                });
                appMenu.Items.Add(browse);
                foreach (var running in Dock.OpenAppShortcuts().Where(item =>
                    !AppShortcut.Identity.Equals(item.Executable, Environment.ProcessPath)))
                {
                    var option = theme.CreateMenuItem(running.Name);
                    option.Click += (_, _) => SelectApp(running);
                    appMenu.Items.Add(option);
                }
            };
            SetupChoice(app, appText, appMenu);
            controls.Children.Add(app);

            var packText = Label("Choisir un pack", 13, Ink, FontWeights.SemiBold);
            var packMenu = theme.CreateMenu();
            var pickPack = ButtonFor(packText, () => { packMenu.IsOpen = true; }, Surface, "Choisir un pack à associer");
            foreach (var pack in packs)
            {
                var option = theme.CreateMenuItem(pack.Name);
                option.Click += (_, _) =>
                {
                    selectedPack = pack;
                    packText.Text = pack.Name;
                    add.IsEnabled = selectedApp is not null;
                };
                packMenu.Items.Add(option);
            }
            SetupChoice(pickPack, packText, packMenu);
            controls.Children.Add(pickPack);
            controls.Children.Add(add);
            body.Children.Add(controls);
        }

        foreach (var rule in rules)
        {
            var pack = packs.FirstOrDefault(candidate => candidate.Id == rule.PackId);
            if (pack is null) continue;
            var row = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
            var unlink = ButtonFor("Délier", () => SavePointerPresetSettings(Settings.Current with
            {
                PointerAppRules = Settings.Current.PointerAppRules?.Where(other => other != rule).ToArray()
            }), Surface, $"Délier {rule.App.Name}");
            unlink.MinHeight = 30;
            unlink.Padding = new Thickness(10, 0, 10, 0);
            DockPanel.SetDock(unlink, System.Windows.Controls.Dock.Right);
            row.Children.Add(unlink);
            var label = Label($"{rule.App.Name}  →  {pack.Name}", 13, Ink, FontWeights.SemiBold);
            label.VerticalAlignment = VerticalAlignment.Center;
            label.TextWrapping = TextWrapping.NoWrap;
            label.TextTrimming = TextTrimming.CharacterEllipsis;
            label.ToolTip = theme.Tooltip(rule.App.Executable ?? rule.App.Name);
            row.Children.Add(label);
            body.Children.Add(row);
        }
        var error = Label(pointerAutomation?.Error ?? "", 12, Windows11.Brush("#FAC0AE"));
        error.Margin = new Thickness(0, 7, 0, 0);
        error.Visibility = error.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        pointerAutomationError = error;
        body.Unloaded += (_, _) => { if (pointerAutomationError == error) pointerAutomationError = null; };
        body.Children.Add(error);
        var card = CrosshairCard(body);
        card.Margin = new Thickness(0, 0, 0, 13);
        page.Children.Add(card);

        static void SetupChoice(Button button, TextBlock label, ContextMenu menu)
        {
            label.MaxWidth = 210;
            label.TextWrapping = TextWrapping.NoWrap;
            label.TextTrimming = TextTrimming.CharacterEllipsis;
            button.MinHeight = 32;
            button.Margin = new Thickness(0, 0, 6, 0);
            button.ContextMenu = menu;
            menu.PlacementTarget = button;
            menu.Placement = PlacementMode.Bottom;
            menu.MaxHeight = 420;
        }
    }
}
