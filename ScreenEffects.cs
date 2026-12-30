using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Atelier;

sealed class ScreenEffects
{
    public static readonly string[] CrosshairShapes = ["Point", "Croix", "Cercle", "Image"];
    public static readonly string[] FilterColors = ["Ambre", "Bleu", "Violet", "Fumé"];
    OverlayWindow? filter;
    OverlayWindow? crosshair;

    public void Apply(Settings settings, Rect bounds)
    {
        bool newFilter = settings.ColorFilter && filter is null;
        if (settings.ColorFilter)
        {
            filter ??= new OverlayWindow("Filtre de couleur");
            filter.Background = new SolidColorBrush(FilterTone(settings.FilterColor))
            {
                Opacity = Math.Clamp(settings.FilterStrength, 0, .6)
            };
            filter.Place(bounds);
        }
        else Close(ref filter);

        if (settings.Crosshair)
        {
            crosshair ??= new OverlayWindow("Crosshair");
            var reticle = new Reticle(settings);
            crosshair.Content = reticle;
            double span = reticle.Span;
            crosshair.Place(new Rect(bounds.Left + (bounds.Width - span) / 2,
                bounds.Top + (bounds.Height - span) / 2, span, span));
            if (newFilter)
            {
                crosshair.Topmost = false;
                crosshair.Topmost = true;
            }
        }
        else Close(ref crosshair);
    }

    public void Close()
    {
        Close(ref crosshair);
        Close(ref filter);
    }

    static void Close(ref OverlayWindow? window)
    {
        window?.Close();
        window = null;
    }

    public static Color CrosshairTone(string name)
    {
        if (name is { Length: 7 } && name[0] == '#' &&
            uint.TryParse(name.AsSpan(1), System.Globalization.NumberStyles.HexNumber, null, out uint rgb))
            return Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        return name switch
        {
            "Cyan" => Color.FromRgb(117, 244, 255),
            "Vert" => Color.FromRgb(164, 255, 125),
            "Rose" => Color.FromRgb(255, 129, 199),
            _ => Colors.White
        };
    }

    public static Color FilterTone(string name) => name switch
    {
        "Bleu" => Color.FromRgb(67, 117, 244),
        "Violet" => Color.FromRgb(142, 79, 205),
        "Fumé" => Color.FromRgb(25, 29, 42),
        _ => Color.FromRgb(243, 149, 49)
    };

    sealed class OverlayWindow : Window
    {
        public OverlayWindow(string title)
        {
            Title = $"Bagdget · {title}";
            WindowStyle = WindowStyle.None;
            WindowStartupLocation = WindowStartupLocation.Manual;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ShowActivated = false;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;
        }

        public void Place(Rect bounds)
        {
            Left = bounds.Left;
            Top = bounds.Top;
            Width = bounds.Width;
            Height = bounds.Height;
            if (!IsVisible) Show();
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            var handle = new WindowInteropHelper(this).Handle;
            const int extendedStyle = -20;
            const int passThrough = 0x20, toolWindow = 0x80, noActivate = 0x08000000;
            SetWindowLong(handle, extendedStyle, GetWindowLong(handle, extendedStyle) | passThrough | toolWindow | noActivate);
        }

        [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
        static extern int SetWindowLong(IntPtr window, int index, int style);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
        static extern int GetWindowLong(IntPtr window, int index);
    }

    internal sealed class Reticle(Settings settings, BitmapSource? image = null) : FrameworkElement
    {
        readonly double size = Math.Clamp(settings.CrosshairSize, 12, 160);
        public double Span => size + Math.Clamp(settings.CrosshairThickness, 1, 12) + 4;

        protected override void OnRender(DrawingContext dc)
        {
            var center = new Point(ActualWidth / 2, ActualHeight / 2);
            double reach = size / 2;
            double thickness = Math.Clamp(settings.CrosshairThickness, 1, 12);
            var tone = new SolidColorBrush(CrosshairTone(settings.CrosshairColor));
            dc.PushOpacity(Math.Clamp(settings.CrosshairOpacity, 0, 1));
            if (settings.CrosshairShape == "Image" && (image ?? CrosshairArtwork.Current) is { } artwork)
            {
                double scale = size / Math.Max(artwork.PixelWidth, artwork.PixelHeight);
                double width = artwork.PixelWidth * scale, height = artwork.PixelHeight * scale;
                var area = new Rect(center.X - width / 2, center.Y - height / 2, width, height);
                if (settings.CrosshairTintImage)
                {
                    dc.PushOpacityMask(new ImageBrush(artwork));
                    // Bound the mask to the same rectangle as the imported image.
                    dc.DrawRectangle(tone, null, area);
                    dc.Pop();
                }
                else dc.DrawImage(artwork, area);
                dc.Pop();
                return;
            }

            var shadow = new SolidColorBrush(Color.FromArgb(230, 15, 16, 24));
            if (settings.CrosshairShape == "Point")
            {
                double radius = size / 14 + thickness / 2;
                dc.DrawEllipse(tone, new Pen(shadow, 1), center, radius, radius);
                dc.Pop();
                return;
            }
            double strokeWidth = Math.Min(thickness, reach);
            double gap = Math.Clamp(settings.CrosshairGap, 0, 100) / 100 * (reach - strokeWidth);
            var outline = new Pen(shadow, strokeWidth + 2.5);
            var stroke = new Pen(tone, strokeWidth);
            foreach (var pen in new[] { outline, stroke })
            {
                if (settings.CrosshairShape == "Cercle")
                    dc.DrawEllipse(null, pen, center, reach - strokeWidth / 2, reach - strokeWidth / 2);
                else
                {
                    dc.DrawLine(pen, center - new Vector(reach, 0), center - new Vector(gap, 0));
                    dc.DrawLine(pen, center + new Vector(gap, 0), center + new Vector(reach, 0));
                    dc.DrawLine(pen, center - new Vector(0, reach), center - new Vector(0, gap));
                    dc.DrawLine(pen, center + new Vector(0, gap), center + new Vector(0, reach));
                }
            }
            dc.Pop();
        }
    }
}
