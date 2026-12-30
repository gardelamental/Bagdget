using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;

namespace Atelier;

sealed class DesktopClock : IDisposable
{
    readonly DispatcherTimer timer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
    DesktopWallpaperHost? host;
    DesktopClockFace? face;
    DisplayTarget? monitor;
    Theme? theme;
    int retry;

    public DesktopClock() => timer.Tick += (_, _) => Tick();

    public void Apply(bool enabled, Theme skin, DisplayTarget display)
    {
        if (!enabled) { Dispose(); return; }
        if (theme != skin || monitor != display)
        {
            host?.Dispose();
            host = null;
            face = null;
            monitor = display;
            theme = skin;
        }
        retry = 0;
        Tick();
        timer.Start();
    }

    void Tick()
    {
        if (monitor is not { } display || theme is not { } skin) return;
        if (host?.IsAlive != true)
        {
            if (retry > 0) { retry--; return; }
            host?.Dispose();
            host = null;
            var placement = Placement(display);
            face = new DesktopClockFace(skin, placement.Bounds.Width / 390);
            try
            {
                host = new DesktopWallpaperHost(face, placement, desktopControl: true,
                    cornerRadius: 28 * placement.Bounds.Width / 390, passThrough: true);
            }
            catch (Exception error) when (error is InvalidOperationException or Win32Exception)
            {
                Trace.TraceWarning(error.Message);
                retry = 4;
            }
        }
        face?.Update(DateTime.Now);
    }

    internal static DisplayTarget Placement(DisplayTarget monitor)
    {
        var area = monitor.Bounds;
        double scale = Math.Min(1, Math.Min(area.Width / 440, area.Height / 310));
        double dpi = monitor.PixelWidth / area.Width;
        int width = (int)Math.Round(390 * scale * dpi);
        int height = (int)Math.Round(174 * scale * dpi);
        double dipWidth = width / dpi, dipHeight = height / dpi;
        return monitor with
        {
            Bounds = new Rect(area.Left + (area.Width - dipWidth) / 2, area.Top + (area.Height - dipHeight) / 2, dipWidth, dipHeight),
            PixelWidth = width, PixelHeight = height
        };
    }

    public void Dispose()
    {
        timer.Stop();
        host?.Dispose();
        host = null;
        face = null;
        monitor = null;
        theme = null;
    }
}

sealed class DesktopClockFace : Border
{
    static readonly CultureInfo French = CultureInfo.GetCultureInfo("fr-FR");
    readonly TextBlock time = new()
    {
        TextAlignment = TextAlignment.Center, FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI"),
        FontWeight = FontWeights.SemiBold
    };
    readonly TextBlock date = new()
    {
        TextAlignment = TextAlignment.Center, FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
        FontWeight = FontWeights.SemiBold
    };
    DateTime? lastMinute;

    public DesktopClockFace(Theme theme, double scale = 1)
    {
        var skin = DesktopFolderPaint.From(theme, reworked: true);
        CornerRadius = new CornerRadius(28 * scale);
        BorderThickness = new Thickness(1);
        BorderBrush = skin.Edge;
        Background = theme.IsLight ? MainWindow.Metal("#F4F4F9FF", "#E0C1D4ED") :
            new LinearGradientBrush(Color.FromArgb(248, 39, 45, 59),
                (Color)ColorConverter.ConvertFromString("#EF" + theme.Background[1..]), 112);
        IsHitTestVisible = false;
        var face = new Grid();
        var layout = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10 * scale, 0, 10 * scale, 4 * scale) };
        time.FontSize = 74 * scale;
        time.Foreground = skin.Ink;
        Typography.SetNumeralAlignment(time, FontNumeralAlignment.Tabular);
        layout.Children.Add(time);
        layout.Children.Add(new Border
        {
            Height = Math.Max(1, scale), Width = 60 * scale, Margin = new Thickness(0, 4 * scale, 0, 9 * scale),
            Background = new SolidColorBrush(skin.Accent), Opacity = theme.IsLight ? .65 : .85
        });
        date.FontSize = 14 * scale;
        date.Foreground = skin.Muted;
        date.TextTrimming = TextTrimming.CharacterEllipsis;
        layout.Children.Add(date);
        face.Children.Add(layout);
        GlassLight.Add(face, skin.Accent, 28 * scale);
        BagdgetSnow.Overlay(face, 28 * scale, theme.IsLight);
        Child = face;
        Update(DateTime.Now);
    }

    internal void Update(DateTime now)
    {
        var minute = now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMinute));
        if (lastMinute == minute) return;
        lastMinute = minute;
        time.Text = now.ToString("HH:mm", French);
        date.Text = French.TextInfo.ToUpper(now.ToString("dddd d MMMM yyyy", French));
    }
}
