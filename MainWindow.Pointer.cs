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
using Microsoft.Win32;

namespace Atelier;

partial class MainWindow
{
    PointerRole pointerRole = PointerRole.Arrow;

    void PointerPage()
    {
        var saved = Settings.Current;
        AddPointerPresets();
        AddPointerAutomation();
        var roles = new UniformGrid { Columns = 4, Margin = new Thickness(-4, 0, -4, 13) };
        foreach (var (role, label) in PointerRoles.All)
        {
            bool selected = role == pointerRole;
            string? key = PointerRoles.Get(saved, role).Key;
            var name = PointerLibrary.Find(saved, role)?.Name
                ?? PointerPack.Designs.FirstOrDefault(design => design.Key == key)?.Name ?? "Windows";
            var text = new StackPanel();
            text.Children.Add(Label(label, 14, Ink, FontWeights.SemiBold));
            var currentName = Label(name, 12, selected ? Ink : Muted);
            currentName.TextWrapping = TextWrapping.NoWrap;
            currentName.TextTrimming = TextTrimming.CharacterEllipsis;
            currentName.Margin = new Thickness(0, 3, 0, 0);
            text.Children.Add(currentName);
            var button = ButtonFor(text, () =>
            {
                if (pointerRole == role) return;
                pointerRole = role;
                ShowPage("Curseur");
            }, selected ? SelectedSurface : Surface, label);
            button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            button.Padding = new Thickness(12, 8, 12, 8);
            button.Margin = new Thickness(4, 0, 4, 0);
            if (selected) button.BorderBrush = Windows11.Brush(Selected.Accent);
            System.Windows.Automation.AutomationProperties.SetItemStatus(button, selected ? "Rôle sélectionné" : "");
            roles.Children.Add(button);
        }
        page.Children.Add(roles);

        string? active = PointerRoles.Get(saved, pointerRole).Key;
        var collection = new StackPanel { Margin = new Thickness(18) };
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 16) };
        var original = ButtonFor("Pointeur Windows", () => SelectPointer(null),
            active is null ? SelectedSurface : Surface);
        original.MinHeight = 36;
        original.VerticalAlignment = VerticalAlignment.Center;
        AutomationStatus(original, active is null);
        DockPanel.SetDock(original, System.Windows.Controls.Dock.Right);
        header.Children.Add(original);
        var heading = Label("Modèles Bagdget", 23, Ink, FontWeights.SemiBold);
        heading.VerticalAlignment = VerticalAlignment.Center;
        header.Children.Add(heading);
        collection.Children.Add(header);

        var choices = new UniformGrid { Columns = 5, Margin = new Thickness(-4, 0, -4, 0) };
        foreach (var design in PointerPack.Designs)
        {
            bool selected = active == design.Key;
            var sample = design.Artwork().Preview();
            var backgrounds = new UniformGrid { Columns = 2 };
            backgrounds.Children.Add(PointerSwatch(sample, "#0E1119", "#222839"));
            backgrounds.Children.Add(PointerSwatch(sample, "#EBF0F7", "#B6BECC"));
            var face = new StackPanel { Margin = new Thickness(8) };
            face.Children.Add(backgrounds);
            var name = Label(design.Name, 14, Ink, FontWeights.SemiBold);
            name.Margin = new Thickness(3, 10, 3, 2);
            face.Children.Add(name);
            var state = Label(selected ? "Actif" : "Appliquer", 12, selected ? Windows11.Brush("#A8DFD6") : Muted);
            state.Margin = new Thickness(3, 0, 3, 2);
            face.Children.Add(state);
            var button = ButtonFor(face, () => SelectPointer(design.Key),
                selected ? SelectionMetal() : Metal("#303645", "#242733"), $"Pointeur {design.Name}");
            button.Margin = new Thickness(4, 0, 4, 0);
            button.Padding = new Thickness(0);
            button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            if (selected) button.BorderBrush = Windows11.Brush(Selected.Accent);
            AutomationStatus(button, selected);
            choices.Children.Add(button);
        }
        collection.Children.Add(choices);
        var note = Label("Le choix est mémorisé et s’applique tant que Bagdget est ouvert.", 12, Muted);
        note.Margin = new Thickness(0, 14, 0, 0);
        collection.Children.Add(note);
        page.Children.Add(CrosshairCard(collection));
        AddPointerSizing(pointerRole);
        AddPointerImports();
    }

    void AddPointerSizing(PointerRole role)
    {
        var saved = Settings.Current;
        var imported = PointerLibrary.Find(saved, role);
        PointerArtwork? artwork = null;
        try { artwork = PointerPack.Resolve(saved, role); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException) { }
        var content = new Grid { Margin = new Thickness(18) };
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5, GridUnitType.Star) });
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4, GridUnitType.Star) });
        var controls = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 18, 0) };
        controls.Children.Add(Label("Taille du pointeur", 20, Ink, FontWeights.SemiBold));
        var value = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        int initial = Math.Clamp(PointerRoles.Get(saved, role).Size, PointerPack.MinSize, PointerPack.MaxSize);
        var percent = Label($"{initial} %", 14, Ink, FontWeights.SemiBold);
        percent.Width = 58;
        percent.TextAlignment = TextAlignment.Right;
        percent.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(percent, System.Windows.Controls.Dock.Right);
        value.Children.Add(percent);
        var size = new Slider
        {
            Minimum = PointerPack.MinSize, Maximum = PointerPack.MaxSize, TickFrequency = 5, IsSnapToTickEnabled = true,
            SmallChange = 5, LargeChange = 25, Value = initial, IsEnabled = artwork is not null,
            VerticalAlignment = VerticalAlignment.Center
        };
        System.Windows.Automation.AutomationProperties.SetName(size, "Taille du pointeur");
        value.Children.Add(size);
        controls.Children.Add(value);
        var note = Label(artwork is null ? "Choisis un modèle Bagdget ou importe un fichier pour régler sa taille."
            : imported?.FromPng == true ? "Clique sur le pointeur dans l’aperçu pour placer le point de clic."
            : imported?.FromAni == true ? "L’animation tourne aussi sur le pointeur Windows."
            : "Le point de clic suit la taille du pointeur.", 12, Muted);
        note.Margin = new Thickness(0, 7, 0, 0);
        controls.Children.Add(note);
        content.Children.Add(controls);

        var preview = new UniformGrid { Columns = 2 };
        Grid.SetColumn(preview, 1);
        content.Children.Add(preview);
        var sample = artwork?.Preview();
        int speed = AnimationSpeed(imported);
        var animation = artwork?.Animation?.PreviewTimeline(speed);
        var animationImages = new List<Image>(2);
        var transforms = new[] { new ScaleTransform(), new ScaleTransform() };
        for (int i = 0; i < transforms.Length; i++)
        {
            var image = new Image { Source = sample, Width = 48, Height = 48 };
            if (animation is not null)
            {
                animationImages.Add(image);
                image.Loaded += (_, _) => image.BeginAnimation(Image.SourceProperty, animation);
                image.Unloaded += (_, _) => image.BeginAnimation(Image.SourceProperty, null);
            }
            var stage = new Grid
            {
                Width = 48, Height = 48, HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center, RenderTransformOrigin = new Point(.5, .5),
                RenderTransform = transforms[i]
            };
            stage.Children.Add(image);
            if (imported?.FromPng == true && artwork is not null)
            {
                var marker = new Border
                {
                    Width = 6, Height = 6, CornerRadius = new CornerRadius(3), BorderThickness = new Thickness(1),
                    BorderBrush = Brushes.White, Background = Windows11.Brush("#296AF8"), IsHitTestVisible = false
                };
                var position = new Canvas { IsHitTestVisible = false };
                Canvas.SetLeft(marker, artwork.Hotspot.X * 1.5 - 3);
                Canvas.SetTop(marker, artwork.Hotspot.Y * 1.5 - 3);
                position.Children.Add(marker);
                stage.Children.Add(position);
                image.Cursor = Cursors.Cross;
                image.MouseLeftButtonUp += (_, e) => Report(() => SetPointerHotspot(imported, e.GetPosition(image)));
            }
            if (sample is null)
                stage.Children.Add(new TextBlock { Text = "—", Foreground = Windows11.Brush(i == 0 ? "#9DAAC0" : "#596578"),
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
            preview.Children.Add(new Border
            {
                Background = i == 0 ? Metal("#1D2433", "#0E1119") : Metal("#EDF3FC", "#B6BECC"),
                Height = 110, CornerRadius = new CornerRadius(10), Margin = new Thickness(3, 0, 3, 0), Child = stage
            });
        }
        void SizePreview(double percentValue)
        {
            foreach (var transform in transforms) transform.ScaleX = transform.ScaleY = percentValue / 100;
            percent.Text = $"{percentValue:F0} %";
        }
        SizePreview(initial);
        size.ValueChanged += (_, e) => Report(() =>
        {
            var previous = Settings.Current;
            var config = PointerRoles.With(previous, role, PointerRoles.Get(previous, role) with { Size = (int)e.NewValue });
            ChangePointerSettings(config, [role], saveNow: false, artwork);
            SizePreview(e.NewValue);
        });
        if (artwork?.Animation is { } animated && imported is not null)
        {
            AddPointerSpeed(controls, speed, next =>
            {
                var preferences = Settings.Current;
                var config = preferences with
                {
                    ImportedPointers = preferences.ImportedPointers?.Select(entry => entry?.Id == imported.Id
                        ? entry with { SpeedPercent = next } : entry!).ToArray()
                };
                ChangePointerSettings(config, RolesFor(config, imported.Key), saveNow: false, artwork);
                animation = animated.PreviewTimeline(next);
                foreach (var image in animationImages)
                    if (image.IsLoaded) image.BeginAnimation(Image.SourceProperty, animation);
            });
        }
        var card = CrosshairCard(content);
        card.Margin = new Thickness(0, 12, 0, 0);
        page.Children.Add(card);
    }

    void AddPointerSpeed(StackPanel controls, int initial, Action<int> apply)
    {
        var heading = Label("Vitesse de l’animation", 14, Ink, FontWeights.SemiBold);
        heading.Margin = new Thickness(0, 12, 0, 6);
        controls.Children.Add(heading);
        var row = new DockPanel();
        string Format(double value) => (value / 100).ToString("0.##", CultureInfo.GetCultureInfo("fr-FR")) + "×";
        var value = Label(Format(initial), 14, Ink, FontWeights.SemiBold);
        value.Width = 58;
        value.TextAlignment = TextAlignment.Right;
        value.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(value, System.Windows.Controls.Dock.Right);
        row.Children.Add(value);
        var speed = new Slider
        {
            Minimum = AnimatedPointer.MinSpeed, Maximum = AnimatedPointer.MaxSpeed, Value = initial,
            TickFrequency = 25, SmallChange = 25, LargeChange = 50, IsSnapToTickEnabled = true,
            VerticalAlignment = VerticalAlignment.Center
        };
        System.Windows.Automation.AutomationProperties.SetName(speed, "Vitesse de l’animation");
        speed.ValueChanged += (_, e) => Report(() =>
        {
            apply((int)e.NewValue);
            value.Text = Format(e.NewValue);
        });
        row.Children.Add(speed);
        controls.Children.Add(row);
    }

    void QueuePointerSave()
    {
        effectSave.Stop();
        effectSave.Start();
    }

    void AddPointerImports()
    {
        var content = new StackPanel { Margin = new Thickness(18) };
        var header = new DockPanel();
        var import = ButtonFor("Importer un curseur", ImportPointer, SelectionMetal());
        import.MinHeight = 36;
        DockPanel.SetDock(import, System.Windows.Controls.Dock.Right);
        header.Children.Add(import);
        var details = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
        details.Children.Add(Label("Mes curseurs", 20, Ink, FontWeights.SemiBold));
        details.Children.Add(Label("Fichiers .ani, .cur ou images .png", 12, Muted));
        header.Children.Add(details);
        content.Children.Add(header);
        var choices = new WrapPanel();
        foreach (var item in Settings.Current.ImportedPointers ?? [])
        {
            if (item is null) continue;
            bool selected = item.Key == PointerRoles.Get(Settings.Current, pointerRole).Key;
            var name = Label(item.Name, 13, Ink, FontWeights.SemiBold);
            name.TextWrapping = TextWrapping.NoWrap;
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            name.MaxWidth = 210;
            var button = ButtonFor(name, () => SelectPointer(item.Key), selected ? SelectionMetal() : Surface, item.Name);
            if (item.FromAni) button.ToolTip = "Curseur animé (.ani)";
            button.MinHeight = 34;
            button.Margin = new Thickness(0, 9, 6, 0);
            AutomationStatus(button, selected);
            choices.Children.Add(button);
        }
        content.Children.Add(choices);
        var card = CrosshairCard(content);
        card.Margin = new Thickness(0, 12, 0, 0);
        page.Children.Add(card);
    }

    static Border PointerSwatch(ImageSource art, string light, string dark) => new()
    {
        Height = 68, Margin = new Thickness(1, 0, 1, 0), Background = Metal(light, dark),
        CornerRadius = new CornerRadius(8),
        Child = new Image { Source = art, Width = 38, Height = 38 }
    };

    static void AutomationStatus(Button button, bool selected) =>
        System.Windows.Automation.AutomationProperties.SetItemStatus(button, selected ? "Pointeur actif" : "");

    void SelectPointer(string? key)
    {
        var previous = Settings.Current;
        var selection = PointerRoles.Get(previous, pointerRole);
        if (selection.Key == key) return;
        ChangePointerSettings(PointerRoles.With(previous, pointerRole, selection with { Key = key }), [pointerRole], saveNow: true);
        ShowPage("Curseur");
    }

    void ImportPointer()
    {
        var picker = new OpenFileDialog
        {
            Title = "Importer un curseur", Filter = "Curseurs et images PNG (*.ani;*.cur;*.png)|*.ani;*.cur;*.png",
            CheckFileExists = true
        };
        if (picker.ShowDialog(this) != true) return;
        var item = PointerLibrary.Import(picker.FileName);
        var settings = Settings.Current;
        try
        {
            var selection = PointerRoles.Get(settings, pointerRole) with { Key = item.Key };
            var config = PointerRoles.With(settings, pointerRole, selection) with
                { ImportedPointers = [.. settings.ImportedPointers ?? [], item] };
            ChangePointerSettings(config, [pointerRole], saveNow: true);
        }
        catch
        {
            PointerLibrary.Remove(item);
            throw;
        }
        ShowPage("Curseur");
    }

    void SetPointerHotspot(ImportedPointer item, Point position)
    {
        var settings = Settings.Current;
        var updated = item with { ClickX = Math.Clamp(position.X / 1.5, 0, 31.9), ClickY = Math.Clamp(position.Y / 1.5, 0, 31.9) };
        var config = settings with { ImportedPointers = settings.ImportedPointers?.Select(entry => entry == item ? updated : entry).ToArray() };
        ChangePointerSettings(config, RolesFor(config, item.Key), saveNow: true);
        ShowPage("Curseur");
    }

    static int AnimationSpeed(ImportedPointer? pointer) =>
        AnimatedPointer.LimitSpeed(pointer?.SpeedPercent ?? AnimatedPointer.DefaultSpeed);

    static PointerRole[] RolesFor(Settings settings, string key) =>
        PointerRoles.All.Where(entry => PointerRoles.Get(settings, entry.Role).Key == key).Select(entry => entry.Role).ToArray();

    static void ApplyPointerSettings(Settings settings, PointerRole role, PointerArtwork? resolved = null) =>
        PointerPack.Apply(resolved ?? PointerPack.Resolve(settings, role), PointerRoles.Get(settings, role).Size,
            AnimationSpeed(PointerLibrary.Find(settings, role)), role);

    void ApplySavedPointers()
    {
        var saved = Settings.Current;
        foreach (var (role, _) in PointerRoles.All) Report(() => ApplyPointerSettings(saved, role));
    }

    void ChangePointerSettings(Settings settings, PointerRole[] roles, bool saveNow, PointerArtwork? resolved = null)
    {
        var previous = Settings.Current;
        var applied = new List<PointerRole>(roles.Length);
        try
        {
            foreach (var role in roles)
            {
                ApplyPointerSettings(settings, role, resolved);
                applied.Add(role);
            }
            Settings.Current = settings;
            if (saveNow) Settings.Save();
            else QueuePointerSave();
        }
        catch
        {
            Settings.Current = previous;
            foreach (var role in applied)
            {
                try { ApplyPointerSettings(previous, role); }
                catch (Exception error) { Trace.TraceWarning(error.Message); }
            }
            throw;
        }
        RefreshPointerPresetSelection();
        RefreshPointerAutomation();
    }
}
