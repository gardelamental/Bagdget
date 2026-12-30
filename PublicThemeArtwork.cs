using System;
using System.Windows;
using System.Windows.Media;

namespace Atelier;

static class PublicThemeArtwork
{
    const double Width = 1600, Height = 900;
    static readonly DrawingGroup Mercury = DrawMercury();
    static readonly DrawingGroup Spectre = DrawSpectre();

    internal static bool Draw(DrawingContext dc, Theme theme, Size view, double? phase)
    {
        bool signal = theme.Artwork == "spectre.gif";
        if (!signal && theme.Artwork != "mercure.png") return false;
        double t = phase ?? 0;
        var area = new Rect(view);
        dc.DrawRectangle(Windows11.Brush(theme.Background), null, area);
        double scale = Math.Max(view.Width / Width, view.Height / Height) * (phase.HasValue ? 1.035 : 1);
        double drift = phase.HasValue ? view.Width * .008 * Math.Sin(t * .62) : 0;
        dc.PushClip(new RectangleGeometry(area));
        dc.PushTransform(new TranslateTransform((view.Width - Width * scale) / 2 + drift,
            (view.Height - Height * scale) / 2));
        dc.PushTransform(new ScaleTransform(scale, scale));
        dc.DrawDrawing(signal ? Spectre : Mercury);
        if (phase.HasValue)
        {
            double y = (.5 + .32 * Math.Sin(.84 * t)) * Height;
            var glow = new RadialGradientBrush(Color.FromArgb(signal ? (byte)31 : (byte)46, 169, 210, 255), Colors.Transparent)
            {
                Center = new Point(.49 + .19 * Math.Sin(t * .43), y / Height),
                GradientOrigin = new Point(.49 + .19 * Math.Sin(t * .43), y / Height),
                RadiusX = .48,
                RadiusY = signal ? .07 : .34
            };
            dc.DrawRectangle(glow, null, new Rect(0, 0, Width, Height));
        }
        dc.Pop();
        dc.Pop();
        dc.Pop();
        return true;
    }

    static DrawingGroup DrawMercury()
    {
        var art = new DrawingGroup();
        using (var dc = art.Open())
        {
            dc.DrawRectangle(MainWindow.Metal("#111A2A", "#03060D"), null, new Rect(0, 0, Width, Height));
            dc.DrawRectangle(new RadialGradientBrush(Color.FromRgb(58, 68, 87), Colors.Transparent)
            {
                Center = new Point(.68, .47), GradientOrigin = new Point(.68, .47), RadiusX = .62, RadiusY = .67
            }, null, new Rect(0, 0, Width, Height));
            for (int band = 10; band >= 0; band--)
            {
                double dx = (band - 5) * 17, dy = (band - 5) * 24;
                var geometry = new StreamGeometry();
                using (var shape = geometry.Open())
                {
                    shape.BeginFigure(new Point(-135, 870 + dy), true, true);
                    shape.BezierTo(new Point(230 + dx, 820 + dy), new Point(380 + dx, 188 + dy), new Point(800 + dx, 245 + dy), true, false);
                    shape.BezierTo(new Point(1130 + dx, 291 + dy), new Point(1160 + dx, 630 + dy), new Point(1740, 125 + dy), true, false);
                    shape.BezierTo(new Point(1340 + dx, 580 + dy), new Point(1060 + dx, 765 + dy), new Point(780 + dx, 314 + dy), true, false);
                    shape.BezierTo(new Point(441 + dx, 213 + dy), new Point(280 + dx, 910 + dy), new Point(-135, 900 + dy), true, false);
                }
                var metal = new LinearGradientBrush
                {
                    StartPoint = new Point(.11, .13), EndPoint = new Point(.76, .9),
                    GradientStops =
                    {
                        new GradientStop(Color.FromRgb(10, 14, 23), 0),
                        new GradientStop(Color.FromRgb(109, 129, 155), .23),
                        new GradientStop(Color.FromRgb(228, 238, 249), .36),
                        new GradientStop(Color.FromRgb(33, 42, 59), .48),
                        new GradientStop(Color.FromRgb(89, 107, 129), .70),
                        new GradientStop(Color.FromRgb(8, 11, 18), 1)
                    }
                };
                metal.Opacity = .54 + .026 * (10 - band);
                dc.DrawGeometry(metal, new Pen(Windows11.Brush("#628C9CB5"), 1), geometry);
            }
        }
        art.Freeze();
        return art;
    }

    static DrawingGroup DrawSpectre()
    {
        var art = new DrawingGroup();
        using (var dc = art.Open())
        {
            var area = new Rect(0, 0, Width, Height);
            dc.DrawRectangle(Windows11.Brush("#03060C"), null, area);
            dc.DrawRectangle(new RadialGradientBrush(Color.FromRgb(22, 38, 53), Colors.Transparent)
            {
                Center = new Point(.56, .5), GradientOrigin = new Point(.56, .5), RadiusX = .56, RadiusY = .82
            }, null, area);

            var random = new Random(71);
            for (int y = 80; y < 821; y += 5)
            {
                double v = (y - 450) / 380d;
                double center = 810 + 58 * Math.Sin(y * .013);
                double radius = 396 * Math.Sqrt(Math.Max(0, 1 - v * v));
                double core = Math.Max(0, radius - 64 - 28 * Math.Sin(y * .041));
                for (int i = 0; i < 13; i++)
                {
                    double offset = (random.NextDouble() * 2 - 1) * (radius + 150);
                    double strength = 1 - Math.Clamp(Math.Abs(Math.Abs(offset) - core) / 180, 0, 1);
                    byte alpha = (byte)(13 + 190 * strength * random.NextDouble());
                    var stroke = new SolidColorBrush(Color.FromArgb(alpha, 159, 210, 242));
                    dc.DrawRectangle(stroke, null,
                        new Rect(center + offset, y, 4 + random.NextDouble() * (92 * strength + 15), 1 + strength));
                }
            }
        }
        art.Freeze();
        return art;
    }
}
