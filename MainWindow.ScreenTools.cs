using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Atelier;

partial class MainWindow
{
    readonly ScreenEffects screenEffects = new();
    readonly DispatcherTimer effectSave = new() { Interval = TimeSpan.FromMilliseconds(250) };

    void RefreshDisplays(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(() =>
        {
            if (!IsLoaded) return;
            var before = DisplayTarget.Selected;
            DisplayTarget.Refresh();
            if (before != DisplayTarget.Selected) PlaceScreenTools();
            else RefreshWallpaper();
            if (current is "Écran" or "Fonds animés") ShowPage(current);
        });
    }

    void PlaceScreenTools()
    {
        Dock.MoveToDisplay();
        DesktopFolder.MoveToDisplay();
        musicWidget?.MoveToDisplay();
        RefreshDesktopClock();
        ApplyScreenEffects();
        RefreshWallpaper();
    }

    void ApplyScreenEffects() => screenEffects.Apply(Settings.Current, DisplayTarget.Selected.Bounds);

    void DisplayPage()
    {
        page.Children.Add(Label("Choisis l’écran du dock, du menu Windows, des widgets et des effets.", 14, Muted));
        var choices = new WrapPanel { Margin = new Thickness(0, 17, 0, 0) };
        page.Children.Add(choices);
        var active = DisplayTarget.Selected;
        foreach (var display in DisplayTarget.All)
        {
            bool selected = display == active;
            string number = new(display.Id.Reverse().TakeWhile(char.IsDigit).Reverse().ToArray());
            string caption = number.Length > 0 ? $"Écran {number}" : "Écran principal";
            var card = new StackPanel { Margin = new Thickness(17) };
            card.Children.Add(Glyph("\uE7F4", 34, Windows11.Brush(Selected.Accent)));
            var heading = Label(caption, 22, Ink, FontWeights.SemiBold);
            heading.Margin = new Thickness(0, 12, 0, 3);
            card.Children.Add(heading);
            card.Children.Add(Label($"{display.PixelWidth} × {display.PixelHeight}", 13, Muted));
            var state = Label(selected ? "Écran sélectionné" : display.Primary ? "Écran principal Windows" : "Sélectionner", 12,
                selected ? Windows11.Brush("#A8DFD6") : Muted);
            state.Margin = new Thickness(0, 10, 0, 0);
            card.Children.Add(state);
            var button = ButtonFor(card, () =>
            {
                Settings.Current = Settings.Current with { DisplayId = display.Id };
                Settings.Save();
                PlaceScreenTools();
                ShowPage("Écran");
            }, selected ? SelectedSurface : Surface, caption);
            button.MinWidth = 205;
            button.Padding = new Thickness(0);
            button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            button.Margin = new Thickness(0, 0, 12, 12);
            if (selected) button.BorderBrush = Windows11.Brush(Selected.Accent);
            choices.Children.Add(button);
        }
    }

    void ColorFilterPage()
    {
        var settings = Settings.Current;
        var layout = new Grid { Margin = new Thickness(0, 4, 0, 0) };
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5, GridUnitType.Star) });
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4, GridUnitType.Star) });
        page.Children.Add(layout);

        var preview = new Grid { Height = 248, ClipToBounds = true };
        preview.Children.Add(new AuroraArtwork(Selected));
        var badge = Label("Aperçu", 12, Ink, FontWeights.SemiBold);
        badge.Margin = new Thickness(15, 11, 0, 0);
        badge.VerticalAlignment = VerticalAlignment.Top;
        var frame = new Border
        {
            CornerRadius = new CornerRadius(14), BorderBrush = Line, BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 0, 17, 0), Child = preview
        };
        preview.SizeChanged += (_, e) => preview.Clip = new RectangleGeometry(new Rect(e.NewSize), 13, 13);
        layout.Children.Add(frame);

        var options = new StackPanel { Margin = new Thickness(18) };
        var settingsCard = new Border
        {
            CornerRadius = new CornerRadius(14), Background = Surface, BorderBrush = Line,
            BorderThickness = new Thickness(1), Child = options
        };
        Grid.SetColumn(settingsCard, 1);
        layout.Children.Add(settingsCard);
        bool enabled = settings.ColorFilter;
        options.Children.Add(Label("Teinte appliquée à l’écran choisi.", 14, Muted));
        var toggle = ButtonFor(enabled ? "Désactiver" : "Activer", () =>
        {
            SaveEffect(Settings.Current with { ColorFilter = !enabled });
            ShowPage(current);
        }, enabled ? SelectedSurface : Surface);
        toggle.Margin = new Thickness(0, 12, 0, 13);
        options.Children.Add(toggle);
        options.Children.Add(Label("Couleur", 13, Ink, FontWeights.SemiBold));
        var palette = new WrapPanel { Margin = new Thickness(0, 7, 0, 12) };
        options.Children.Add(palette);
        string currentTone = settings.FilterColor;
        foreach (string tone in ScreenEffects.FilterColors)
        {
            var fill = new SolidColorBrush(ScreenEffects.FilterTone(tone));
            var swatch = new Border { Background = fill, Width = 12, Height = 12, CornerRadius = new CornerRadius(6) };
            var button = ButtonFor(swatch, () =>
            {
                SaveEffect(Settings.Current with { FilterColor = tone });
                ShowPage(current);
            }, tone == currentTone ? SelectedSurface : Surface, tone);
            button.ToolTip = new ThemeChrome(Selected).Tooltip(tone);
            button.MinHeight = button.Width = 36;
            button.Padding = new Thickness(0);
            button.Margin = new Thickness(0, 0, 6, 0);
            if (tone == currentTone) button.BorderBrush = Windows11.Brush(Selected.Accent);
            palette.Children.Add(button);
        }
        var valueLabel = Label("", 13, Ink, FontWeights.SemiBold);
        options.Children.Add(valueLabel);
        var slider = new Slider
        {
            Minimum = 0, Maximum = 60,
            Value = settings.FilterStrength * 100,
            IsSnapToTickEnabled = true, TickFrequency = 1, Margin = new Thickness(0, 8, 0, 0)
        };
        System.Windows.Automation.AutomationProperties.SetName(slider, "Intensité du filtre");
        options.Children.Add(slider);
        var sample = new Grid();
        preview.Children.Add(sample);
        preview.Children.Add(badge);
        void DrawPreview(double value)
        {
            valueLabel.Text = $"Intensité · {value:0} %";
            sample.Background = new SolidColorBrush(ScreenEffects.FilterTone(currentTone)) { Opacity = value / 100 };
        }
        DrawPreview(slider.Value);
        slider.ValueChanged += (_, e) =>
        {
            DrawPreview(e.NewValue);
            Report(() => SaveEffect(Settings.Current with { FilterStrength = e.NewValue / 100 }));
        };
    }

    void SaveEffect(Settings settings)
    {
        Settings.Current = settings;
        ApplyScreenEffects();
        effectSave.Stop();
        effectSave.Start();
    }
}
