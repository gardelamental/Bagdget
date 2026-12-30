using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Atelier;

sealed class PanelMotion
{
    readonly FrameworkElement surface;
    readonly FrameworkElement content;
    readonly ScaleTransform scale = new(1, 1);
    readonly TranslateTransform offset = new();
    readonly double startWidth, startHeight, rise;

    public PanelMotion(FrameworkElement surface, FrameworkElement content, Point origin,
        double startWidth, double startHeight, double rise)
    {
        this.surface = surface;
        this.content = content;
        this.startWidth = startWidth;
        this.startHeight = startHeight;
        this.rise = rise;
        surface.RenderTransformOrigin = origin;
        surface.RenderTransform = new TransformGroup { Children = { scale, offset } };
    }

    public bool IsLeaving { get; private set; }

    public void Open()
    {
        if (IsLeaving) return;
        if (SystemParameters.ClientAreaAnimation)
        {
            scale.ScaleX = startWidth;
            scale.ScaleY = startHeight;
            offset.Y = rise;
            surface.Opacity = 0;
            content.Opacity = 0;
        }
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        Move(1, 1, 0, SystemParameters.ClientAreaAnimation ? 245 : 0, ease);
        Animate(surface, UIElement.OpacityProperty, 1, 145, ease);
        Animate(content, UIElement.OpacityProperty, 1, 170, ease, delay: 75);
    }

    public void Close(Action finished)
    {
        if (IsLeaving) return;
        IsLeaving = true;
        surface.IsHitTestVisible = false;
        if (!SystemParameters.ClientAreaAnimation || surface.Opacity <= .02)
        {
            finished();
            return;
        }

        var ease = new QuadraticEase { EasingMode = EasingMode.EaseIn };
        Move(startWidth, startHeight, rise, 155, ease);
        Animate(content, UIElement.OpacityProperty, 0, 76, ease);
        Animate(surface, UIElement.OpacityProperty, 0, 155, ease, finished: finished);
    }

    void Move(double width, double height, double y, int duration, IEasingFunction ease)
    {
        Animate(scale, ScaleTransform.ScaleXProperty, width, duration, ease);
        Animate(scale, ScaleTransform.ScaleYProperty, height, duration, ease);
        Animate(offset, TranslateTransform.YProperty, y, duration, ease);
    }

    static void Animate(IAnimatable target, DependencyProperty property, double value, int duration,
        IEasingFunction ease, int delay = 0, Action? finished = null)
    {
        var element = (DependencyObject)target;
        var current = (double)element.GetValue(property);
        target.BeginAnimation(property, null);
        if (!SystemParameters.ClientAreaAnimation || duration == 0)
        {
            element.SetValue(property, value);
            finished?.Invoke();
            return;
        }
        var animation = new DoubleAnimation(current, value, TimeSpan.FromMilliseconds(duration))
        {
            EasingFunction = ease, BeginTime = TimeSpan.FromMilliseconds(delay), FillBehavior = FillBehavior.HoldEnd
        };
        // A delayed clock has no value before BeginTime. Keep the content hidden during that interval.
        element.SetValue(property, current);
        animation.Completed += (_, _) =>
        {
            element.SetValue(property, value);
            target.BeginAnimation(property, null);
            finished?.Invoke();
        };
        target.BeginAnimation(property, animation, HandoffBehavior.SnapshotAndReplace);
    }

    public static void ChangePage(FrameworkElement page)
    {
        if (!SystemParameters.ClientAreaAnimation) return;
        var shift = new TranslateTransform();
        page.RenderTransform = shift;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        page.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(.25, 1, TimeSpan.FromMilliseconds(185)) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
        shift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(9, 0, TimeSpan.FromMilliseconds(210)) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
    }
}

sealed class GlassLight
{
    static readonly Point MetalRest = new(.72, .12);
    static readonly Point TintRest = new(.88, .8);
    readonly RadialGradientBrush metal;
    readonly RadialGradientBrush tint;
    Point metalTarget = MetalRest;
    Point tintTarget = TintRest;
    TimeSpan? lastFrame;
    bool tracking, rendering;

    GlassLight(RadialGradientBrush metal, RadialGradientBrush tint)
    {
        this.metal = metal;
        this.tint = tint;
    }

    public static Grid Add(Grid surface, Color accent, double radius, bool sweep = false)
    {
        var metal = new RadialGradientBrush
        {
            Center = MetalRest, GradientOrigin = MetalRest,
            RadiusX = .42, RadiusY = .38,
            GradientStops =
            {
                new GradientStop(Color.FromArgb(53, 242, 245, 255), 0),
                new GradientStop(Color.FromArgb(26, 201, 210, 230), .33),
                new GradientStop(Color.FromArgb(0, 201, 210, 230), 1)
            }
        };
        var tint = new RadialGradientBrush
        {
            Center = TintRest, GradientOrigin = TintRest,
            RadiusX = .48, RadiusY = .61,
            GradientStops =
            {
                new GradientStop(Color.FromArgb(35, accent.R, accent.G, accent.B), 0),
                new GradientStop(Color.FromArgb(0, accent.R, accent.G, accent.B), 1)
            }
        };
        var reflection = new Grid { IsHitTestVisible = false };
        reflection.Children.Add(new Rectangle { Fill = tint });
        reflection.Children.Add(new Rectangle { Fill = metal });
        surface.SizeChanged += (_, e) => reflection.Clip = new RectangleGeometry(new Rect(e.NewSize), radius, radius);
        surface.Children.Add(reflection);

        var light = new GlassLight(metal, tint);
        surface.MouseMove += (_, e) =>
        {
            if (!SystemParameters.ClientAreaAnimation || surface.ActualWidth <= 0 || surface.ActualHeight <= 0) return;
            var p = e.GetPosition(surface);
            light.Track(new Point(Math.Clamp(p.X / surface.ActualWidth, 0, 1), Math.Clamp(p.Y / surface.ActualHeight, 0, 1)));
        };
        surface.MouseLeave += (_, _) => light.Rest();
        surface.Unloaded += (_, _) => light.Stop();
        if (sweep)
        {
            surface.Loaded += (_, _) =>
            {
                if (!SystemParameters.ClientAreaAnimation || light.tracking) return;
                metal.Center = metal.GradientOrigin = new Point(.1, .6);
                light.Rest();
            };
        }
        return reflection;
    }

    void Track(Point pointer)
    {
        tracking = true;
        metalTarget = pointer;
        tintTarget = new Point(pointer.X * .72 + .24, pointer.Y * .7 + .28);
        RequestFrame();
    }

    void Rest()
    {
        tracking = false;
        metalTarget = MetalRest;
        tintTarget = TintRest;
        RequestFrame();
    }

    void RequestFrame()
    {
        if (rendering || !SystemParameters.ClientAreaAnimation ||
            (metal.Center == metalTarget && tint.Center == tintTarget)) return;
        rendering = true;
        lastFrame = null;
        CompositionTarget.Rendering += Render;
    }

    void Render(object? sender, EventArgs e)
    {
        if (e is not RenderingEventArgs frame || frame.RenderingTime == lastFrame) return;
        if (!SystemParameters.ClientAreaAnimation)
        {
            metal.Center = metal.GradientOrigin = MetalRest;
            tint.Center = tint.GradientOrigin = TintRest;
            Stop();
            return;
        }
        double seconds = lastFrame is { } previous
            ? Math.Clamp((frame.RenderingTime - previous).TotalSeconds, 0, .05) : 1.0 / 60;
        lastFrame = frame.RenderingTime;
        // Pointer events only set the destination. Both reflections advance once per display frame.
        Step(metal, metalTarget, seconds, tracking ? .014 : .105);
        Step(tint, tintTarget, seconds, tracking ? .024 : .105);
        if (metal.Center == metalTarget && tint.Center == tintTarget) Stop();
    }

    static void Step(RadialGradientBrush brush, Point target, double seconds, double response)
    {
        var difference = target - brush.Center;
        var remaining = difference * Math.Exp(-seconds / response);
        var next = remaining.LengthSquared < .000001 ? target : target - remaining;
        brush.Center = brush.GradientOrigin = next;
    }

    void Stop()
    {
        if (!rendering) return;
        CompositionTarget.Rendering -= Render;
        rendering = false;
    }
}
