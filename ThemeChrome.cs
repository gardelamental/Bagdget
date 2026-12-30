using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Media;

namespace Atelier;

sealed class ThemeChrome
{
    static readonly ControlTemplate MenuTemplate = (ControlTemplate)XamlReader.Parse("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" TargetType="ContextMenu">
          <Border CornerRadius="10" Background="{TemplateBinding Background}"
                  BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="1" Padding="4">
            <ScrollViewer VerticalScrollBarVisibility="Auto" HorizontalScrollBarVisibility="Disabled">
              <ItemsPresenter/>
            </ScrollViewer>
          </Border>
        </ControlTemplate>
        """);

    static readonly ControlTemplate MenuItemTemplate = (ControlTemplate)XamlReader.Parse("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                         xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="MenuItem">
          <Border x:Name="Row" Background="Transparent" CornerRadius="6" Padding="10,7">
            <ContentPresenter ContentSource="Header" RecognizesAccessKey="True"/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsHighlighted" Value="True">
              <Setter TargetName="Row" Property="Background" Value="{Binding Background, RelativeSource={RelativeSource TemplatedParent}}"/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
        """);

    static readonly ControlTemplate TipTemplate = (ControlTemplate)XamlReader.Parse("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" TargetType="ToolTip">
          <Border CornerRadius="8" Padding="{TemplateBinding Padding}"
                  Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="1"
                  SnapsToDevicePixels="True">
            <ContentPresenter ContentSource="Content" VerticalAlignment="Center"/>
          </Border>
        </ControlTemplate>
        """);

    static readonly ControlTemplate ScrollTemplate = (ControlTemplate)XamlReader.Parse("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                         xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="ScrollBar">
          <ControlTemplate.Resources>
            <ControlTemplate x:Key="PageArea" TargetType="RepeatButton">
              <Border Background="Transparent"/>
            </ControlTemplate>
          </ControlTemplate.Resources>
          <Grid Background="Transparent" SnapsToDevicePixels="True">
            <Border Width="5" CornerRadius="3" Margin="0,2" Background="{TemplateBinding Background}"
                    HorizontalAlignment="Center" IsHitTestVisible="False"/>
            <Track x:Name="PART_Track" Margin="1,2" Orientation="Vertical" IsDirectionReversed="True"
                   Minimum="{TemplateBinding Minimum}" Maximum="{TemplateBinding Maximum}"
                   Value="{Binding Value, RelativeSource={RelativeSource TemplatedParent}, Mode=TwoWay}"
                   ViewportSize="{TemplateBinding ViewportSize}">
              <Track.DecreaseRepeatButton>
                <RepeatButton Command="ScrollBar.PageUpCommand" Template="{StaticResource PageArea}" Focusable="False"/>
              </Track.DecreaseRepeatButton>
              <Track.IncreaseRepeatButton>
                <RepeatButton Command="ScrollBar.PageDownCommand" Template="{StaticResource PageArea}" Focusable="False"/>
              </Track.IncreaseRepeatButton>
              <Track.Thumb>
                <Thumb MinHeight="19" Background="{TemplateBinding Foreground}" BorderBrush="{TemplateBinding BorderBrush}">
                  <Thumb.Template>
                    <ControlTemplate TargetType="Thumb">
                      <Grid Background="Transparent">
                        <Border x:Name="Pill" Width="6" HorizontalAlignment="Center" CornerRadius="3"
                                Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}"
                                BorderThickness="1" Opacity=".76"/>
                      </Grid>
                      <ControlTemplate.Triggers>
                        <Trigger Property="IsMouseOver" Value="True">
                          <Setter TargetName="Pill" Property="Opacity" Value="1"/>
                          <Setter TargetName="Pill" Property="Width" Value="8"/>
                        </Trigger>
                        <Trigger Property="IsDragging" Value="True">
                          <Setter TargetName="Pill" Property="Opacity" Value="1"/>
                          <Setter TargetName="Pill" Property="Width" Value="8"/>
                        </Trigger>
                      </ControlTemplate.Triggers>
                    </ControlTemplate>
                  </Thumb.Template>
                </Thumb>
              </Track.Thumb>
            </Track>
          </Grid>
        </ControlTemplate>
        """);

    readonly Brush ink, surface, edge, track, thumb, thumbEdge;

    public ThemeChrome(Theme theme)
    {
        bool ice = theme.IsLight;
        var accent = (Color)ColorConverter.ConvertFromString(theme.Accent);
        var baseColor = (Color)ColorConverter.ConvertFromString(theme.Background);
        var tint = Blend(ice ? Colors.White : Color.FromRgb(54, 57, 68), accent, ice ? .12 : .24);
        ink = Windows11.Brush(ice ? "#19283F" : "#F2F1F8");
        surface = new LinearGradientBrush(tint, Blend(baseColor, tint, ice ? .62 : .21), 105);
        edge = new SolidColorBrush(Blend(tint, accent, .63));
        track = new SolidColorBrush(Color.FromArgb(ice ? (byte)51 : (byte)64, accent.R, accent.G, accent.B));
        thumb = new LinearGradientBrush(Blend(accent, Colors.White, ice ? .36 : .49), accent, 90);
        thumbEdge = new SolidColorBrush(Blend(accent, Colors.White, .46));

        static Color Blend(Color a, Color b, double fraction) => Color.FromRgb(
            (byte)(a.R + (b.R - a.R) * fraction), (byte)(a.G + (b.G - a.G) * fraction), (byte)(a.B + (b.B - a.B) * fraction));
    }

    public ToolTip Tooltip(string label, PlacementMode placement = PlacementMode.Top) => new()
    {
        Template = TipTemplate, Background = surface, BorderBrush = edge, Foreground = ink,
        FontFamily = new FontFamily("Segoe UI"), FontSize = 12, FontWeight = FontWeights.SemiBold,
        Content = label, Padding = new Thickness(9, 4, 9, 5), Placement = placement,
        VerticalOffset = placement == PlacementMode.Top ? -5 : 6,
        HasDropShadow = false
    };

    internal ContextMenu CreateMenu() => new()
    {
        Template = MenuTemplate, Background = surface, Foreground = ink, BorderBrush = edge,
        FontFamily = new FontFamily("Segoe UI"), FontSize = 13, HasDropShadow = false
    };

    internal MenuItem CreateMenuItem(string? label = null) =>
        new() { Template = MenuItemTemplate, Background = track, Foreground = ink, Header = label };

    public ContextMenu PinMenu(AppShortcut app, PinnedApps pins)
    {
        var menu = CreateMenu();
        var option = CreateMenuItem();
        menu.Opened += (_, _) => option.Header = pins.Contains(app) ? "Désépingler du dock" : "Épingler au dock";
        option.Click += (_, _) =>
        {
            try { pins.Toggle(app); }
            catch (Exception error) when (error is System.IO.IOException or UnauthorizedAccessException)
            {
                MessageBox.Show($"Impossible d’enregistrer les épingles.\n{error.Message}", "Bagdget");
            }
        };
        menu.Items.Add(option);
        return menu;
    }

    public void StyleScrollbar(ScrollViewer viewer)
    {
        var style = new Style(typeof(ScrollBar));
        var vertical = new Trigger { Property = ScrollBar.OrientationProperty, Value = Orientation.Vertical };
        vertical.Setters.Add(new Setter(Control.TemplateProperty, ScrollTemplate));
        vertical.Setters.Add(new Setter(FrameworkElement.WidthProperty, 13d));
        vertical.Setters.Add(new Setter(Control.BackgroundProperty, track));
        vertical.Setters.Add(new Setter(Control.ForegroundProperty, thumb));
        vertical.Setters.Add(new Setter(Control.BorderBrushProperty, thumbEdge));
        style.Triggers.Add(vertical);
        viewer.Resources[typeof(ScrollBar)] = style;
    }
}
