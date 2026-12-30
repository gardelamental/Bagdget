using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Media;
using Microsoft.Win32;

namespace Atelier;

partial class MainWindow
{
    static readonly ControlTemplate CrosshairSliderTemplate = (ControlTemplate)XamlReader.Parse("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                         xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Slider">
          <Grid Height="21">
            <Border x:Name="Rail" Height="5" Margin="6,0" CornerRadius="2.5" Background="{TemplateBinding Background}"/>
            <Track x:Name="PART_Track">
              <Track.DecreaseRepeatButton>
                <RepeatButton Command="{x:Static Slider.DecreaseLarge}" Focusable="False">
                  <RepeatButton.Template><ControlTemplate TargetType="RepeatButton"><Border Background="Transparent"/></ControlTemplate></RepeatButton.Template>
                </RepeatButton>
              </Track.DecreaseRepeatButton>
              <Track.IncreaseRepeatButton>
                <RepeatButton Command="{x:Static Slider.IncreaseLarge}" Focusable="False">
                  <RepeatButton.Template><ControlTemplate TargetType="RepeatButton"><Border Background="Transparent"/></ControlTemplate></RepeatButton.Template>
                </RepeatButton>
              </Track.IncreaseRepeatButton>
              <Track.Thumb>
                <Thumb Width="14" Height="14">
                  <Thumb.Template>
                    <ControlTemplate TargetType="Thumb">
                      <Border x:Name="Knob" Background="#F0EBFF" BorderBrush="#9A88D3" BorderThickness="1" CornerRadius="7"/>
                      <ControlTemplate.Triggers>
                        <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="Knob" Property="Background" Value="White"/></Trigger>
                      </ControlTemplate.Triggers>
                    </ControlTemplate>
                  </Thumb.Template>
                </Thumb>
              </Track.Thumb>
            </Track>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property="IsKeyboardFocused" Value="True">
              <Setter TargetName="Rail" Property="BorderBrush" Value="#F0EBFF"/>
              <Setter TargetName="Rail" Property="BorderThickness" Value="1"/>
            </Trigger>
            <Trigger Property="IsEnabled" Value="False"><Setter Property="Opacity" Value=".38"/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
        """);

    void CrosshairPage()
    {
        Action? refresh = null;
        var layout = new Grid();
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5, GridUnitType.Star) });
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4, GridUnitType.Star) });
        page.Children.Add(layout);

        var left = new StackPanel { Margin = new Thickness(0, 0, 16, 0) };
        layout.Children.Add(left);
        var right = new StackPanel();
        Grid.SetColumn(right, 1);
        layout.Children.Add(right);

        var preview = new Grid { Height = 218 };
        preview.Children.Add(new AuroraArtwork(Selected));
        var drawing = new Grid { IsHitTestVisible = false };
        preview.Children.Add(drawing);
        var caption = Label("Aperçu en direct", 12, Ink, FontWeights.SemiBold);
        caption.Margin = new Thickness(14, 11, 0, 0);
        caption.VerticalAlignment = VerticalAlignment.Top;
        preview.Children.Add(caption);
        var state = ButtonFor("", () => Update(Settings.Current with { Crosshair = !Settings.Current.Crosshair }));
        state.HorizontalAlignment = HorizontalAlignment.Right;
        state.VerticalAlignment = VerticalAlignment.Top;
        state.Margin = new Thickness(8);
        state.MinHeight = 32;
        preview.Children.Add(state);
        preview.SizeChanged += (_, e) => preview.Clip = new RectangleGeometry(new Rect(e.NewSize), 13, 13);
        left.Children.Add(CrosshairCard(preview));

        var shapes = new StackPanel { Margin = new Thickness(12) };
        shapes.Children.Add(Label("Forme", 15, Ink, FontWeights.SemiBold));
        var gallery = new UniformGrid { Rows = 1, Margin = new Thickness(0, 9, 0, 7) };
        shapes.Children.Add(gallery);
        foreach (var shape in ScreenEffects.CrosshairShapes)
        {
            var item = new StackPanel();
            if (shape == "Image")
                item.Children.Add(new TextBlock
                {
                    Text = "\uEB9F", FontFamily = new FontFamily("Segoe Fluent Icons"), FontSize = 17,
                    Foreground = Ink, Height = 30, TextAlignment = TextAlignment.Center
                });
            else
                item.Children.Add(new ScreenEffects.Reticle(new Settings(CrosshairShape: shape, CrosshairSize: 17,
                    CrosshairThickness: 1.5, CrosshairGap: 28)) { Width = 27, Height = 30 });
            var name = Label(shape, 12, Ink, FontWeights.SemiBold);
            name.HorizontalAlignment = HorizontalAlignment.Center;
            item.Children.Add(name);
            var choice = ButtonFor(item, () =>
            {
                if (shape == "Image" && CrosshairArtwork.Current is null) Import();
                else Update(Settings.Current with { CrosshairShape = shape });
            }, accessibleName: shape);
            choice.MinHeight = 62;
            choice.Padding = new Thickness(2);
            choice.Margin = new Thickness(2, 0, 2, 0);
            choice.Tag = shape;
            gallery.Children.Add(choice);
        }
        var import = ButtonFor("Importer une image…", Import);
        import.HorizontalAlignment = HorizontalAlignment.Left;
        import.MinHeight = 36;
        shapes.Children.Add(import);
        var tint = new CheckBox { Content = "Teinter l’image avec la palette RGB", Foreground = Ink, Margin = new Thickness(0, 10, 0, 2) };
        tint.Click += (_, _) => Update(Settings.Current with { CrosshairTintImage = tint.IsChecked == true });
        shapes.Children.Add(tint);
        left.Children.Add(CrosshairCard(shapes));

        var geometry = new StackPanel { Margin = new Thickness(14) };
        geometry.Children.Add(Label("Dimensions et opacité", 15, Ink, FontWeights.SemiBold));
        var settings = Settings.Current;
        CrosshairSlider(geometry, "Taille", " px", 12, 160, settings.CrosshairSize,
            value => Update(Settings.Current with { CrosshairSize = value }));
        var thickness = CrosshairSlider(geometry, "Épaisseur", " px", 1, 12, settings.CrosshairThickness,
            value => Update(Settings.Current with { CrosshairThickness = value }));
        var gap = CrosshairSlider(geometry, "Écart au centre", " %", 0, 100, settings.CrosshairGap,
            value => Update(Settings.Current with { CrosshairGap = value }));
        CrosshairSlider(geometry, "Opacité", " %", 0, 100, settings.CrosshairOpacity * 100,
            value => Update(Settings.Current with { CrosshairOpacity = value / 100 }));
        right.Children.Add(CrosshairCard(geometry));

        var rgb = new StackPanel { Margin = new Thickness(14) };
        var colorHeading = new DockPanel();
        colorHeading.Children.Add(Label("Palette RGB", 15, Ink, FontWeights.SemiBold));
        var swatch = new Border
        {
            MinWidth = 82, Height = 26, CornerRadius = new CornerRadius(6), HorizontalAlignment = HorizontalAlignment.Right
        };
        var hex = Label("", 12, Ink, FontWeights.SemiBold);
        hex.HorizontalAlignment = HorizontalAlignment.Center;
        hex.VerticalAlignment = VerticalAlignment.Center;
        swatch.Child = hex;
        colorHeading.Children.Add(swatch);
        rgb.Children.Add(colorHeading);
        Color tone = ScreenEffects.CrosshairTone(settings.CrosshairColor);
        var red = CrosshairSlider(rgb, "Rouge", "", 0, 255, tone.R, value => SetTone(0, (byte)value), Windows11.Brush("#FFA7AD"));
        var green = CrosshairSlider(rgb, "Vert", "", 0, 255, tone.G, value => SetTone(1, (byte)value), Windows11.Brush("#A7E6AD"));
        var blue = CrosshairSlider(rgb, "Bleu", "", 0, 255, tone.B, value => SetTone(2, (byte)value), Windows11.Brush("#A9C6FF"));
        right.Children.Add(CrosshairCard(rgb));
        refresh = Refresh;
        Refresh();

        void SetTone(int channel, byte value)
        {
            var color = ScreenEffects.CrosshairTone(Settings.Current.CrosshairColor);
            if (channel == 0) color.R = value;
            if (channel == 1) color.G = value;
            if (channel == 2) color.B = value;
            Update(Settings.Current with { CrosshairColor = Hex(color) });
        }

        void Update(Settings options)
        {
            Report(() => SaveEffect(options));
            refresh?.Invoke();
        }

        void Import()
        {
            var dialog = new OpenFileDialog
            {
                Title = "Importer un crosshair",
                Filter = "Images PNG, JPEG ou BMP|*.png;*.jpg;*.jpeg;*.bmp",
                CheckFileExists = true
            };
            if (dialog.ShowDialog(this) != true) return;
            Report(() =>
            {
                CrosshairArtwork.Import(dialog.FileName);
                Update(Settings.Current with { CrosshairShape = "Image" });
            });
        }

        void Refresh()
        {
            var current = Settings.Current;
            bool image = current.CrosshairShape == "Image";
            bool colorEnabled = !image || current.CrosshairTintImage;
            tint.Visibility = image ? Visibility.Visible : Visibility.Collapsed;
            tint.IsChecked = current.CrosshairTintImage;
            thickness.IsEnabled = !image;
            gap.IsEnabled = current.CrosshairShape == "Croix";
            red.IsEnabled = green.IsEnabled = blue.IsEnabled = colorEnabled;
            state.Content = current.Crosshair ? "Désactiver sur l’écran" : "Afficher sur l’écran";
            foreach (Button item in gallery.Children)
            {
                bool selected = Equals(item.Tag, current.CrosshairShape);
                item.Background = selected ? SelectedSurface : Surface;
                item.BorderBrush = selected ? Windows11.Brush(Selected.Accent) : Line;
            }
            Color color = ScreenEffects.CrosshairTone(current.CrosshairColor);
            swatch.Background = new SolidColorBrush(color);
            hex.Text = Hex(color);
            hex.Foreground = .2126 * color.R + .7152 * color.G + .0722 * color.B > 145 ? Brushes.Black : Brushes.White;
            red.Background = new LinearGradientBrush(Color.FromRgb(0, color.G, color.B), Color.FromRgb(255, color.G, color.B), 0);
            green.Background = new LinearGradientBrush(Color.FromRgb(color.R, 0, color.B), Color.FromRgb(color.R, 255, color.B), 0);
            blue.Background = new LinearGradientBrush(Color.FromRgb(color.R, color.G, 0), Color.FromRgb(color.R, color.G, 255), 0);
            drawing.Children.Clear();
            drawing.Children.Add(new ScreenEffects.Reticle(current));
        }

        static string Hex(Color color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";
    }

    static Border CrosshairCard(UIElement content) => new()
    {
        Background = Surface, BorderBrush = Line, BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(14), Child = content, Margin = new Thickness(0, 0, 0, 10)
    };

    static Slider CrosshairSlider(StackPanel parent, string name, string unit, double min, double max, double value,
        Action<double> changed, Brush? accent = null)
    {
        var line = new DockPanel { Margin = new Thickness(0, 8, 0, 1) };
        var displayValue = Label("", 12, Muted);
        DockPanel.SetDock(displayValue, System.Windows.Controls.Dock.Right);
        line.Children.Add(displayValue);
        line.Children.Add(Label(name, 12, accent ?? Ink));
        parent.Children.Add(line);
        var slider = new Slider
        {
            Minimum = min, Maximum = max, Value = value, TickFrequency = 1,
            IsSnapToTickEnabled = true, IsMoveToPointEnabled = true,
            Template = CrosshairSliderTemplate, Background = Windows11.Brush("#75678D"),
            Margin = new Thickness(0, 2, 0, 0)
        };
        System.Windows.Automation.AutomationProperties.SetName(slider, name);
        parent.Children.Add(slider);
        displayValue.Text = $"{slider.Value:0}{unit}";
        slider.ValueChanged += (_, e) =>
        {
            displayValue.Text = $"{e.NewValue:0}{unit}";
            changed(e.NewValue);
        };
        return slider;
    }
}
