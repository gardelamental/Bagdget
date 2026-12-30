using System;
using System.IO;
using System.Windows.Media.Imaging;

namespace Atelier;

static class CrosshairArtwork
{
    static readonly string FilePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Atelier", "crosshair.png");
    const int MaxFileLength = 16 * 1024 * 1024;
    const int MaxSize = 512;
    static BitmapSource? current;
    static bool loaded;

    public static BitmapSource? Current
    {
        get
        {
            if (loaded) return current;
            loaded = true;
            if (!File.Exists(FilePath)) return null;
            try { current = Decode(FilePath); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException or
                ArgumentException or FormatException or InvalidOperationException)
            { System.Diagnostics.Trace.TraceWarning(error.Message); }
            return current;
        }
    }

    public static void Import(string path)
    {
        var image = Decode(path);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        string temporary = FilePath + ".tmp";
        try
        {
            using (var output = File.Create(temporary)) encoder.Save(output);
            File.Move(temporary, FilePath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
        current = image;
        loaded = true;
    }

    internal static BitmapSource Decode(string path)
    {
        using var source = File.OpenRead(path);
        if (source.Length == 0 || source.Length > MaxFileLength)
            throw new InvalidDataException("Choisis une image PNG, JPEG ou BMP de 16 Mo maximum.");
        var decoder = BitmapDecoder.Create(source, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
        var frame = decoder.Frames[0];
        int width = frame.PixelWidth, height = frame.PixelHeight;
        if (width <= 0 || height <= 0 || width > 8192 || height > 8192)
            throw new InvalidDataException("L’image doit mesurer au maximum 8192 pixels par côté.");
        source.Position = 0;
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.StreamSource = source;
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        if (width >= height && width > MaxSize) bitmap.DecodePixelWidth = MaxSize;
        if (height > width && height > MaxSize) bitmap.DecodePixelHeight = MaxSize;
        bitmap.EndInit();
        bitmap.Freeze();
        return bitmap;
    }
}
