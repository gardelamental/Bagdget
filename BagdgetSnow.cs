using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Atelier;

sealed class BagdgetSnow : FrameworkElement
{
    static readonly HashSet<BagdgetSnow> Attached = [];
    static readonly DispatcherTimer Frames = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(34) };
    static readonly DispatcherTimer Presence = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(550) };
    static readonly Stopwatch Motion = new();
    static readonly WallpaperGame Foreground = new();
    static readonly Flake[] Flakes = CreateFlakes();
    readonly bool bright;
    Window? owner;

    static BagdgetSnow()
    {
        Presence.Tick += (_, _) => CheckPlayback();
        Frames.Tick += (_, _) =>
        {
            foreach (var layer in Attached)
                if (layer.CanDraw) layer.InvalidateVisual();
        };
    }

    internal BagdgetSnow(bool bright = false)
    {
        this.bright = bright;
        IsHitTestVisible = false;
        Focusable = false;
        Loaded += (_, _) =>
        {
            owner = Window.GetWindow(this);
            if (owner is not null) owner.StateChanged += VisibilityChanged;
            Attached.Add(this);
            Sync();
        };
        Unloaded += (_, _) =>
        {
            Attached.Remove(this);
            if (owner is not null) owner.StateChanged -= VisibilityChanged;
            owner = null;
            Sync();
        };
        IsVisibleChanged += (_, _) => { if (IsLoaded) Sync(); };
    }

    internal static BagdgetSnow Overlay(Grid parent, double corner, bool bright = false)
    {
        var layer = new BagdgetSnow(bright);
        layer.SizeChanged += (_, e) => layer.Clip = new RectangleGeometry(new Rect(e.NewSize), corner, corner);
        parent.Children.Add(layer);
        return layer;
    }

    internal static Grid Dialog(UIElement content, Color accent)
    {
        var face = new Grid();
        face.Children.Add(content);
        GlassLight.Add(face, accent, 0);
        Overlay(face, 0);
        return face;
    }

    bool CanDraw => IsVisible && owner?.WindowState != WindowState.Minimized;

    internal static void Refresh()
    {
        foreach (var layer in Attached) layer.InvalidateVisual();
        Sync();
    }

    void VisibilityChanged(object? sender, EventArgs args) => Sync();

    static void Sync()
    {
        bool watching = ShouldWatch();
        if (watching && !Presence.IsEnabled) Presence.Start();
        if (!watching) Presence.Stop();
        CheckPlayback();
    }

    static bool ShouldWatch() => Settings.Current.HomeSnow && SystemParameters.ClientAreaAnimation &&
        Application.Current?.MainWindow?.WindowState != WindowState.Minimized && Attached.Any(layer => layer.CanDraw);

    static void CheckPlayback()
    {
        bool animate = ShouldWatch() && !Foreground.RequiresStillFrame(WallpaperPreferences.Current.Games);
        if (animate && !Frames.IsEnabled) { Motion.Start(); Frames.Start(); }
        else if (!animate && Frames.IsEnabled) { Frames.Stop(); Motion.Stop(); }
    }

    readonly record struct Flake(double X, double Y, double Radius, double Speed, int Shade);

    static Flake[] CreateFlakes()
    {
        var random = new Random(85);
        var result = new Flake[88];
        for (int i = 0; i < result.Length; i++)
            result[i] = new Flake(random.NextDouble(), random.NextDouble(), .65 + random.NextDouble() * 2.8,
                11 + random.NextDouble() * 22, i % 3);
        return result;
    }

    static readonly Brush[] Night = Palette("#BADFEAFF", "#82CBD8F8", "#54B8C6ED");
    static readonly Brush[] Day = Palette("#AEFFFFFF", "#5F547DAA", "#46638EB9");
    static Brush[] Palette(params string[] values)
    {
        return Array.ConvertAll(values, value =>
        {
            var brush = Windows11.Brush(value);
            brush.Freeze();
            return (Brush)brush;
        });
    }

    static readonly Geometry Crystal = Geometry.Parse("M -1,0 L 1,0 M -0.5,-0.87 L 0.5,0.87 M -0.5,0.87 L 0.5,-0.87");

    protected override void OnRender(DrawingContext dc)
    {
        if (!Settings.Current.HomeSnow || ActualWidth < 1 || ActualHeight < 1) return;
        var palette = bright ? Day : Night;
        double phase = Motion.Elapsed.TotalSeconds;
        int count = Math.Clamp((int)(ActualWidth * ActualHeight / 11000), 5, Flakes.Length);
        for (int i = 0; i < count; i++)
        {
            var flake = Flakes[i];
            double x = flake.X * ActualWidth + Math.Sin(phase * .73 + flake.X * 18) * 9;
            double y = (flake.Y * ActualHeight + phase * flake.Speed) % ActualHeight;
            double radius = ActualHeight < 120 ? flake.Radius * .62 : flake.Radius;
            if (radius < 2.3)
                dc.DrawEllipse(palette[flake.Shade], null, new Point(x, y), radius, radius);
            else
            {
                dc.PushTransform(new MatrixTransform(radius * 1.65, 0, 0, radius * 1.65, x, y));
                dc.DrawGeometry(null, new Pen(palette[flake.Shade], .29), Crystal);
                dc.Pop();
            }
        }
    }
}
