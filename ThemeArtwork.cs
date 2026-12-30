using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Atelier;

static class ThemeArtwork
{
    sealed record Sequence(BitmapSource[] Frames, double[] Ends);
    static readonly Dictionary<string, Sequence> Assets = new(StringComparer.Ordinal);
    static readonly Dictionary<(string File, int Size), BitmapSource?> Imported = new();
    static readonly Queue<(string File, int Size)> ImportedOrder = new();
    static long importedPixels;

    public static bool Draw(DrawingContext dc, Theme theme, Size size, DpiScale dpi, double? phase = null, bool fit = false)
    {
        if (theme.Artwork is not { } name) return false;
        if (size.Width <= 0 || size.Height <= 0) return false;
        double t = phase ?? 0;
        BitmapSource? image;
        if (theme.CatalogId is not null)
        {
            double pixels = Math.Max(size.Width * dpi.DpiScaleX, size.Height * dpi.DpiScaleY);
            int budget = pixels switch { <= 640 => 720, <= 1250 => 1440, <= 2300 => 2560, <= 3600 => 3840, _ => 6144 };
            image = LoadImported(name, budget);
            if (image is null) return false;
        }
        else
        {
            if (!Assets.TryGetValue(name, out var art))
            {
                using var stream = typeof(ThemeArtwork).Assembly.GetManifestResourceStream("Bagdget.ThemeArt." + name);
                if (stream is null) return PublicThemeArtwork.Draw(dc, theme, size, phase);
                Assets.Add(name, art = Load(name, stream));
            }
            int index = Array.FindIndex(art.Ends, end => end > t % art.Ends[^1]);
            image = art.Frames[Math.Max(0, index)];
        }
        var area = new Rect(size);
        bool skull = name == "spectre.gif";
        bool framed = fit && skull || NeedsMatte(size, image.PixelWidth, image.PixelHeight);
        double zoom = !phase.HasValue ? 1 : skull ? 1.023 + .009 * Math.Sin(t * .93) : 1.039 + .017 * Math.Sin(t * .56);
        var picture = Placement(size, image.PixelWidth, image.PixelHeight, framed, zoom,
            Math.Sin(t * .55) * (skull ? .005 : .012), Math.Sin(t * .68) * (skull ? .005 : .012));
        Color tint = (Color)ColorConverter.ConvertFromString(theme.Accent);
        Color baseColor = (Color)ColorConverter.ConvertFromString(theme.Background);
        dc.PushClip(new RectangleGeometry(area));
        if (framed)
            dc.DrawRectangle(new RadialGradientBrush(Color.FromRgb((byte)(tint.R * .42), (byte)(tint.G * .42),
                (byte)(tint.B * .42)), baseColor) { RadiusX = .72, RadiusY = .85 }, null, area);
        else dc.DrawRectangle(new SolidColorBrush(baseColor), null, area);
        if (!skull && !framed && phase.HasValue)
        {
            dc.PushTransform(new SkewTransform(Math.Sin(t * .62) * 2.2, Math.Sin(t * .47) * 1.35,
                size.Width / 2, size.Height / 2));
            dc.DrawImage(image, picture);
            dc.Pop();
        }
        else dc.DrawImage(image, picture);
        if (phase.HasValue)
        {
            double lightY = (.5 + .55 * Math.Sin(t * (skull ? 1.14 : .55))) * size.Height;
            Color edge = (Color)ColorConverter.ConvertFromString(theme.Second);
            var glow = new RadialGradientBrush(Color.FromArgb(skull ? (byte)31 : (byte)43, edge.R, edge.G, edge.B), Colors.Transparent)
            {
                Center = new Point(.51 + Math.Cos(t * .48) * .28, lightY / size.Height),
                GradientOrigin = new Point(.51 + Math.Cos(t * .48) * .28, lightY / size.Height),
                RadiusX = skull ? .31 : .53, RadiusY = skull ? .14 : .41
            };
            dc.DrawRectangle(glow, null, area);
            if (skull)
            {
                var line = new LinearGradientBrush(Colors.Transparent, Color.FromArgb(83, 171, 224, 255), 0);
                line.GradientStops.Add(new GradientStop(Colors.Transparent, 1));
                line.GradientStops[1].Offset = .52;
                dc.DrawRectangle(line, null, new Rect(size.Width * .23, lightY, size.Width * .54, Math.Max(.7, size.Height / 620)));
            }
        }
        dc.Pop();
        return true;
    }

    internal static bool NeedsMatte(Size view, int width, int height)
    {
        double aspect = view.Width * height / (view.Height * width);
        return Math.Min(aspect, 1 / aspect) < .57;
    }

    internal static Rect Placement(Size view, int width, int height, bool fit, double zoom, double shiftX = 0, double shiftY = 0)
    {
        double sx = view.Width / width, sy = view.Height / height;
        double ratio = fit ? Math.Min(sx, sy) : Math.Max(sx, sy) * zoom;
        double scaledWidth = width * ratio, scaledHeight = height * ratio;
        double extraX = Math.Abs(view.Width - scaledWidth) / 2, extraY = Math.Abs(view.Height - scaledHeight) / 2;
        return new Rect((view.Width - scaledWidth) / 2 + Math.Clamp(view.Width * shiftX, -extraX, extraX),
            (view.Height - scaledHeight) / 2 + Math.Clamp(view.Height * shiftY, -extraY, extraY), scaledWidth, scaledHeight);
    }

    static BitmapSource? LoadImported(string name, int maximum)
    {
        var key = (name, maximum);
        if (Imported.TryGetValue(key, out var cached)) return cached;
        BitmapSource? image = null;
        if (ImageThemes.ImportedFile(name) is { } path)
        {
            try
            {
                using var stream = File.OpenRead(path);
                var header = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0];
                int width = header.PixelWidth, height = header.PixelHeight;
                stream.Position = 0;
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.StreamSource = stream;
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                if (Math.Max(width, height) > maximum)
                {
                    if (width >= height) bitmap.DecodePixelWidth = maximum;
                    else bitmap.DecodePixelHeight = maximum;
                }
                bitmap.EndInit();
                bitmap.Freeze();
                image = bitmap;
            }
            catch (Exception error) when (error is IOException or NotSupportedException or FormatException or UnauthorizedAccessException)
            { System.Diagnostics.Trace.TraceWarning(error.Message); }
        }
        Imported.Add(key, image);
        ImportedOrder.Enqueue(key);
        importedPixels += Pixels(image);
        while (ImportedOrder.Count > 10 || (ImportedOrder.Count > 2 && importedPixels > 34_000_000))
        {
            var oldest = ImportedOrder.Dequeue();
            importedPixels -= Pixels(Imported[oldest]);
            Imported.Remove(oldest);
        }
        return image;

        static long Pixels(BitmapSource? bitmap) => bitmap is null ? 0 : (long)bitmap.PixelWidth * bitmap.PixelHeight;
    }

    static Sequence Load(string name, Stream stream)
    {
        var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        var frames = new BitmapSource[decoder.Frames.Count];
        var ends = new double[frames.Length];
        double total = 0;
        for (int i = 0; i < frames.Length; i++)
        {
            BitmapFrame source = decoder.Frames[i];
            short delay = 6;
            if (name.EndsWith(".gif", StringComparison.Ordinal) && source.Metadata is BitmapMetadata meta &&
                meta.GetQuery("/grctlext/Delay") is ushort centiseconds)
                delay = (short)Math.Clamp((int)centiseconds, 2, 1000);
            total += delay / 100d;
            ends[i] = total;
            source.Freeze();
            frames[i] = source;
        }
        return new Sequence(frames, ends);
    }
}

sealed class ArtworkClock(Action<double> draw)
{
    readonly System.Diagnostics.Stopwatch time = new();
    TimeSpan previous = TimeSpan.MinValue;
    long lastSlot = -1;
    int rate = 30;

    public int Rate
    {
        get => rate;
        set
        {
            if (rate == value) return;
            rate = value;
            lastSlot = -1;
        }
    }

    public void Start()
    {
        if (time.IsRunning) return;
        time.Start();
        CompositionTarget.Rendering += Frame;
    }

    public void Stop(bool keepPosition)
    {
        if (time.IsRunning) CompositionTarget.Rendering -= Frame;
        if (keepPosition) time.Stop();
        else time.Reset();
        previous = TimeSpan.MinValue;
        lastSlot = -1;
    }

    internal static long Slot(double seconds, int rate) => (long)Math.Floor((seconds + .0007) * rate);

    void Frame(object? sender, EventArgs e)
    {
        if (e is not RenderingEventArgs frame || frame.RenderingTime == previous) return;
        previous = frame.RenderingTime;
        double seconds = time.Elapsed.TotalSeconds;
        long slot = Slot(seconds, rate);
        if (slot <= lastSlot) return;
        lastSlot = slot;
        draw(seconds);
    }
}
