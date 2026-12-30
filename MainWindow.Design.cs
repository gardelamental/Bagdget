using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;

namespace Atelier;

partial class MainWindow
{
    static readonly ControlTemplate ShellButtonTemplate = (ControlTemplate)XamlReader.Parse("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
          xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Button">
          <Border x:Name="Frame" CornerRadius="11" BorderThickness="{TemplateBinding BorderThickness}"
              BorderBrush="{TemplateBinding BorderBrush}" Background="{TemplateBinding Background}">
            <Grid>
              <Border x:Name="Light" Background="Transparent" CornerRadius="10"/>
              <ContentPresenter Margin="{TemplateBinding Padding}" VerticalAlignment="{TemplateBinding VerticalContentAlignment}"
                                HorizontalAlignment="{TemplateBinding HorizontalContentAlignment}" RecognizesAccessKey="True"/>
            </Grid>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="Light" Property="Background" Value="#14DAE6FF"/></Trigger>
            <Trigger Property="IsPressed" Value="True"><Setter TargetName="Light" Property="Background" Value="#28D5DFFF"/></Trigger>
            <Trigger Property="IsKeyboardFocused" Value="True">
              <Setter TargetName="Frame" Property="BorderBrush" Value="#BFD8FF"/>
              <Setter TargetName="Frame" Property="BorderThickness" Value="1"/>
            </Trigger>
            <Trigger Property="IsEnabled" Value="False"><Setter Property="Opacity" Value=".46"/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
        """);

    static readonly ControlTemplate ShellToggleTemplate = (ControlTemplate)XamlReader.Parse("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
          xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="CheckBox">
          <DockPanel Background="Transparent">
            <Border x:Name="Track" DockPanel.Dock="Left" Width="36" Height="20" CornerRadius="10"
                    Margin="0,0,9,0" Background="#2A3043" BorderBrush="#73829D" BorderThickness="1">
              <Ellipse x:Name="Thumb" Width="12" Height="12" Margin="3,0" HorizontalAlignment="Left"
                       Fill="#AFBBD1" VerticalAlignment="Center"/>
            </Border>
            <ContentPresenter VerticalAlignment="Center" RecognizesAccessKey="True"/>
          </DockPanel>
          <ControlTemplate.Triggers>
            <Trigger Property="IsChecked" Value="True">
              <Setter TargetName="Track" Property="Background" Value="{Binding Background, RelativeSource={RelativeSource TemplatedParent}}"/>
              <Setter TargetName="Thumb" Property="HorizontalAlignment" Value="Right"/>
              <Setter TargetName="Thumb" Property="Fill" Value="#F2F6FF"/>
            </Trigger>
            <Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="Track" Property="BorderBrush" Value="#E3ECFF"/></Trigger>
            <Trigger Property="IsEnabled" Value="False"><Setter Property="Opacity" Value=".42"/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
        """);

    readonly TextBlock sectionLabel = Label("", 13, Muted, FontWeights.SemiBold);
    Border? railSurface;
    Grid? workSurface;
    Button? snowSwitch;
    Theme? paintedTheme;

    void StyleShellInputs(Color accent)
    {
        var slider = new Style(typeof(Slider));
        slider.Setters.Add(new Setter(Control.TemplateProperty, CrosshairSliderTemplate));
        slider.Setters.Add(new Setter(Control.BackgroundProperty, new SolidColorBrush(MixDesign(Color.FromRgb(71, 84, 111), accent, .56))));
        slider.Setters.Add(new Setter(Slider.IsMoveToPointEnabledProperty, true));
        Resources[typeof(Slider)] = slider;

        var toggle = new Style(typeof(CheckBox));
        toggle.Setters.Add(new Setter(Control.TemplateProperty, ShellToggleTemplate));
        toggle.Setters.Add(new Setter(Control.BackgroundProperty, new SolidColorBrush(MixDesign(Color.FromRgb(59, 71, 108), accent, .60))));
        Resources[typeof(CheckBox)] = toggle;
    }

    static readonly (string Group, (string Page, string Icon)[] Items)[] Sections =
    [
        ("", [("Accueil", "\uE80F"), ("Visuel PC", "\uE7F4")]),
        ("Personnalisation", [("Thèmes", "\uE790"), ("Fonds animés", "\uEB9F"), ("Barre des tâches", "\uECAA"),
            ("Widgets", "\uE8FD"), ("Bureau", "\uE8B7")]),
        ("Affichage", [("Écran", "\uE7F4"), ("Curseur", "\uE962"), ("Crosshair", "\uE7B5"), ("Filtre de couleur", "\uE790")]),
        ("Assistance", [("Guide vidéo", "\uE714"), ("Patch Notes", "\uE8A5")])
    ];

    static Color AccentColor => (Color)ColorConverter.ConvertFromString(Selected.Accent);

    static Brush SelectionMetal()
    {
        Color accent = AccentColor;
        return new LinearGradientBrush(MixDesign(Color.FromRgb(32, 36, 54), accent, .38),
            MixDesign(Color.FromRgb(23, 24, 35), accent, .14), 110);
    }

    static Color MixDesign(Color a, Color b, double weight) =>
        Color.FromRgb((byte)(a.R + (b.R - a.R) * weight), (byte)(a.G + (b.G - a.G) * weight),
            (byte)(a.B + (b.B - a.B) * weight));

    void RefreshDesign(string selected)
    {
        Color accent = AccentColor;
        if (paintedTheme != Selected)
        {
            paintedTheme = Selected;
            if (railSurface is not null)
                railSurface.Background = new LinearGradientBrush(MixDesign(Color.FromRgb(25, 28, 40), accent, .10), Color.FromRgb(12, 14, 21), 112);
            if (workSurface is not null)
                workSurface.Background = new RadialGradientBrush
                {
                    Center = new Point(.79, .10), GradientOrigin = new Point(.79, .10), RadiusX = .85, RadiusY = .81,
                    GradientStops =
                    {
                        new GradientStop(MixDesign(Color.FromRgb(27, 31, 45), accent, .16), 0),
                        new GradientStop(Color.FromRgb(15, 17, 26), .87)
                    }
                };
            if (pageScroll is not null) new ThemeChrome(Selected).StyleScrollbar(pageScroll);
            StyleShellInputs(accent);
        }

        navigation.Children.Clear();
        foreach (var group in Sections)
        {
            if (group.Group.Length > 0)
            {
                var heading = Label(group.Group, 11, Muted, FontWeights.SemiBold);
                heading.Margin = new Thickness(11, 12, 3, 5);
                navigation.Children.Add(heading);
            }
            foreach (var item in group.Items)
            {
                bool active = item.Page == selected;
                var button = NavigationButton(item.Page, item.Icon, active);
                button.Margin = new Thickness(0, 0, 0, 2);
                button.MinHeight = 34;
                button.BorderBrush = active ? new SolidColorBrush(Color.FromArgb(141, accent.R, accent.G, accent.B)) : Brushes.Transparent;
                System.Windows.Automation.AutomationProperties.SetItemStatus(button, active ? "Page active" : "");
                navigation.Children.Add(button);
                if (active) sectionLabel.Text = group.Group.Length > 0 ? group.Group : "Espace Bagdget";
            }
        }
        UpdateSnowSwitch();
    }

    void ToggleSnow()
    {
        Settings.Current = Settings.Current with { HomeSnow = !Settings.Current.HomeSnow };
        UpdateSnowSwitch();
        BagdgetSnow.Refresh();
        Settings.Save();
    }

    void UpdateSnowSwitch()
    {
        if (snowSwitch is null) return;
        bool enabled = Settings.Current.HomeSnow;
        var flake = Label("❄", 14, Windows11.Brush(enabled ? "#D5DFFF" : "#949BB1"), FontWeights.SemiBold);
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        line.Children.Add(flake);
        var text = Label(enabled ? "Flocons activés" : "Flocons désactivés", 12, enabled ? Ink : Muted, FontWeights.SemiBold);
        text.Margin = new Thickness(7, 0, 0, 0);
        text.VerticalAlignment = VerticalAlignment.Center;
        line.Children.Add(text);
        snowSwitch.Content = line;
        snowSwitch.Background = enabled ? SelectionMetal() : Surface;
        System.Windows.Automation.AutomationProperties.SetItemStatus(snowSwitch, enabled ? "Activés" : "Désactivés");
    }

    Button MusicSourceCard(string name, string detail, Action connect)
    {
        var face = new Grid();
        var labels = new StackPanel { Margin = new Thickness(0, 3, 25, 3) };
        labels.Children.Add(Label(name, 15, Ink, FontWeights.SemiBold));
        var subtitle = Label(detail, 12, Muted);
        subtitle.Margin = new Thickness(0, 3, 0, 0);
        labels.Children.Add(subtitle);
        face.Children.Add(labels);
        var arrow = Glyph("\uE72A", 13, Muted);
        arrow.HorizontalAlignment = HorizontalAlignment.Right;
        face.Children.Add(arrow);
        var card = ButtonFor(face, connect, Metal("#303749", "#232838"), $"Connexion {name}");
        card.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        card.MinHeight = 65;
        card.Margin = new Thickness(0, 0, 8, 0);
        return card;
    }
}
