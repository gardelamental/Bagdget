using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Microsoft.Win32;

namespace Atelier;

partial class MainWindow
{
    List<Button>? pointerPresetButtons;
    Button? savePointerPresetChanges;

    void AddPointerPresets()
    {
        var saved = Settings.Current;
        var packs = saved.PointerPresets ?? [];
        var content = new StackPanel { Margin = new Thickness(18, 14, 18, 14) };
        var header = new DockPanel();
        var title = Label("Packs de curseurs", 20, Ink, FontWeights.SemiBold);
        title.VerticalAlignment = VerticalAlignment.Center;
        var input = new DockPanel { Margin = new Thickness(0, 10, 0, 0), Visibility = Visibility.Collapsed };
        var name = new TextBox { MaxLength = 48, MinHeight = 34, VerticalContentAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0) };
        System.Windows.Automation.AutomationProperties.SetName(name, "Nom du pack de curseurs");
        var error = Label("", 12, Windows11.Brush("#FAC0AE"));
        error.Margin = new Thickness(0, 6, 0, 0);
        error.Visibility = Visibility.Collapsed;
        var confirmation = new DockPanel { Margin = new Thickness(0, 10, 0, 0), Visibility = Visibility.Collapsed };
        var deleteLabel = Label("", 13, Ink, FontWeights.SemiBold);
        deleteLabel.VerticalAlignment = VerticalAlignment.Center;
        deleteLabel.Margin = new Thickness(0, 0, 8, 0);
        Guid? renamedPack = null, pendingDelete = null;

        void OpenEditor(PointerPreset? pack)
        {
            confirmation.Visibility = error.Visibility = Visibility.Collapsed;
            pendingDelete = null;
            renamedPack = pack?.Id;
            name.Text = pack?.Name ?? "";
            input.Visibility = Visibility.Visible;
            name.Focus();
            name.SelectAll();
        }

        void CloseEditor()
        {
            input.Visibility = error.Visibility = Visibility.Collapsed;
            renamedPack = null;
            name.Clear();
        }

        void RequestDelete(PointerPreset pack)
        {
            CloseEditor();
            pendingDelete = pack.Id;
            deleteLabel.Text = $"Supprimer « {pack.Name} » ?";
            confirmation.Visibility = Visibility.Visible;
        }

        void CancelDelete()
        {
            pendingDelete = null;
            confirmation.Visibility = Visibility.Collapsed;
        }

        void ConfirmDelete()
        {
            if (pendingDelete is Guid id)
                SavePointerPresetSettings(PointerPreset.Remove(Settings.Current, id));
        }

        void SavePreset()
        {
            var settings = Settings.Current;
            var existing = settings.PointerPresets ?? [];
            var label = name.Text.Trim();
            if (PointerPreset.NameError(settings, label, renamedPack) is { } problem)
            {
                error.Text = problem;
                error.Visibility = Visibility.Visible;
                name.Focus();
                return;
            }
            if (renamedPack is Guid existingId)
            {
                SavePointerPresetSettings(PointerPreset.Rename(settings, existingId, label));
                return;
            }
            var preset = new PointerPreset(Guid.NewGuid(), label, PointerProfile.Capture(settings));
            SavePointerPresetSettings(settings with
                { PointerPresets = [.. existing, preset], ActivePointerPreset = preset.Id });
        }

        var create = ButtonFor("Nouveau pack", () => OpenEditor(null), SelectionMetal());
        create.MinHeight = 34;
        DockPanel.SetDock(create, System.Windows.Controls.Dock.Right);
        header.Children.Add(create);
        var import = ButtonFor("Importer un pack", ImportPointerPreset, Surface);
        import.MinHeight = 34;
        import.Margin = new Thickness(0, 0, 6, 0);
        DockPanel.SetDock(import, System.Windows.Controls.Dock.Right);
        header.Children.Add(import);
        var update = ButtonFor("Enregistrer les changements", () =>
        {
            if (Settings.Current.ActivePointerPreset is Guid id) UpdatePointerPreset(id);
        }, SelectedSurface);
        update.Visibility = Visibility.Collapsed;
        update.MinHeight = 34;
        update.Margin = new Thickness(0, 0, 6, 0);
        DockPanel.SetDock(update, System.Windows.Controls.Dock.Right);
        header.Children.Add(update);
        savePointerPresetChanges = update;
        header.Children.Add(title);
        content.Children.Add(header);
        var buttons = new WrapPanel { Margin = new Thickness(0, 5, 0, 0) };
        var selectors = new List<Button>();
        pointerPresetButtons = selectors;
        content.Unloaded += (_, _) =>
        {
            if (pointerPresetButtons != selectors) return;
            pointerPresetButtons = null;
            savePointerPresetChanges = null;
        };
        var chrome = new ThemeChrome(Selected);
        foreach (var pack in packs)
        {
            if (pack?.Profile is null) continue;
            var label = Label(pack.Name, 13, Ink, FontWeights.SemiBold);
            label.TextWrapping = TextWrapping.NoWrap;
            label.TextTrimming = TextTrimming.CharacterEllipsis;
            label.MaxWidth = 205;
            var button = ButtonFor(label, () => ApplyPointerPreset(pack), Surface, $"Appliquer le pack {pack.Name}");
            button.Tag = pack;
            button.MinHeight = 34;
            selectors.Add(button);
            var group = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 5, 10, 0) };
            group.Children.Add(button);
            var export = ButtonFor(Glyph("\uE72D", 14, Muted), () => ExportPointerPreset(pack), Surface, $"Exporter le pack {pack.Name}");
            export.MinHeight = 34;
            export.Padding = new Thickness(9, 0, 9, 0);
            export.Margin = new Thickness(4, 0, 0, 0);
            export.ToolTip = chrome.Tooltip("Exporter le pack");
            group.Children.Add(export);
            var menu = chrome.CreateMenu();
            menu.Placement = PlacementMode.Bottom;
            var rename = chrome.CreateMenuItem("Renommer");
            rename.Click += (_, _) => Report(() => OpenEditor(pack));
            menu.Items.Add(rename);
            var replace = chrome.CreateMenuItem("Enregistrer les réglages actuels dans ce pack");
            replace.Click += (_, _) => Report(() => UpdatePointerPreset(pack.Id));
            menu.Items.Add(replace);
            var delete = chrome.CreateMenuItem("Supprimer");
            delete.Click += (_, _) => Report(() => RequestDelete(pack));
            menu.Items.Add(delete);
            var manage = ButtonFor(Glyph("\uE712", 14, Muted), () =>
            {
                menu.IsOpen = true;
            }, Surface, $"Gérer le pack {pack.Name}");
            manage.ContextMenu = menu;
            menu.PlacementTarget = manage;
            manage.MinHeight = 34;
            manage.Padding = new Thickness(9, 0, 9, 0);
            manage.Margin = new Thickness(4, 0, 0, 0);
            manage.ToolTip = chrome.Tooltip("Gérer le pack");
            group.Children.Add(manage);
            buttons.Children.Add(group);
        }
        if (buttons.Children.Count > 0) content.Children.Add(buttons);
        var cancel = ButtonFor("Annuler", CloseEditor, Surface);
        cancel.MinHeight = 34;
        DockPanel.SetDock(cancel, System.Windows.Controls.Dock.Right);
        input.Children.Add(cancel);
        var save = ButtonFor("Enregistrer", SavePreset, SelectedSurface);
        save.MinHeight = 34;
        save.Margin = new Thickness(0, 0, 6, 0);
        DockPanel.SetDock(save, System.Windows.Controls.Dock.Right);
        input.Children.Add(save);
        input.Children.Add(name);
        name.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { e.Handled = true; Report(SavePreset); }
            else if (e.Key == Key.Escape) { e.Handled = true; CloseEditor(); }
        };
        content.Children.Add(input);
        content.Children.Add(error);
        var cancelDelete = ButtonFor("Annuler", CancelDelete, Surface);
        cancelDelete.MinHeight = 34;
        DockPanel.SetDock(cancelDelete, System.Windows.Controls.Dock.Right);
        confirmation.Children.Add(cancelDelete);
        var confirmDelete = ButtonFor("Supprimer le pack", ConfirmDelete, Metal("#663745", "#412733"));
        confirmDelete.MinHeight = 34;
        confirmDelete.Margin = new Thickness(0, 0, 6, 0);
        DockPanel.SetDock(confirmDelete, System.Windows.Controls.Dock.Right);
        confirmation.Children.Add(confirmDelete);
        confirmation.Children.Add(deleteLabel);
        content.Children.Add(confirmation);
        RefreshPointerPresetSelection();
        var card = CrosshairCard(content);
        card.Margin = new Thickness(0, 0, 0, 13);
        page.Children.Add(card);
    }

    void UpdatePointerPreset(Guid id) => SavePointerPresetSettings(PointerPreset.UpdateProfile(Settings.Current, id));

    void SavePointerPresetSettings(Settings settings)
    {
        ChangePointerSettings(settings, [], saveNow: true);
        ShowPage("Curseur");
    }

    void ApplyPointerPreset(PointerPreset pack, bool saveNow = true)
    {
        var config = pack.Profile.Apply(Settings.Current) with { ActivePointerPreset = pack.Id };
        ChangePointerSettings(config, PointerRoles.All.Select(entry => entry.Role).ToArray(), saveNow);
        ShowPage("Curseur");
    }

    static string PointerPackFilter => $"Packs de curseurs Bagdget (*{PointerPackArchive.Extension})|*{PointerPackArchive.Extension}";

    void ExportPointerPreset(PointerPreset pack)
    {
        var invalid = Path.GetInvalidFileNameChars();
        string name = new(pack.Name.Select(ch => invalid.Contains(ch) ? '_' : ch).ToArray());
        var dialog = new SaveFileDialog
        {
            Title = "Exporter un pack de curseurs",
            Filter = PointerPackFilter, DefaultExt = PointerPackArchive.Extension,
            FileName = name.TrimEnd('.', ' '), AddExtension = true
        };
        if (dialog.ShowDialog(this) == true)
            PointerPackArchive.Export(dialog.FileName, pack, Settings.Current);
    }

    void ImportPointerPreset()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Importer un pack de curseurs",
            Filter = PointerPackFilter, CheckFileExists = true
        };
        if (dialog.ShowDialog(this) != true) return;
        var settings = Settings.Current;
        var (pack, assets) = PointerPackArchive.Import(dialog.FileName, settings);
        try
        {
            ChangePointerSettings(settings with
            {
                PointerPresets = [.. settings.PointerPresets ?? [], pack],
                ImportedPointers = [.. settings.ImportedPointers ?? [], .. assets]
            }, [], saveNow: true);
        }
        catch
        {
            foreach (var asset in assets) PointerLibrary.Remove(asset);
            throw;
        }
        ShowPage("Curseur");
    }

    void RefreshPointerPresetSelection()
    {
        if (pointerPresetButtons is null || pointerPresetButtons.Count == 0) return;
        var settings = Settings.Current;
        var profile = PointerProfile.Capture(settings);
        bool changed = false;
        foreach (var button in pointerPresetButtons)
        {
            var pack = (PointerPreset)button.Tag;
            bool selected = pack.Id == settings.ActivePointerPreset;
            bool active = selected && pack.Profile == profile;
            changed |= selected && !active;
            button.Background = active ? SelectedSurface : Surface;
            button.BorderBrush = selected ? Windows11.Brush(Selected.Accent) : Line;
            System.Windows.Automation.AutomationProperties.SetItemStatus(button, active ? "Pack actif" :
                selected ? "Changements à enregistrer" : "");
        }
        if (savePointerPresetChanges is not null)
            savePointerPresetChanges.Visibility = changed ? Visibility.Visible : Visibility.Collapsed;
    }
}
