using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Atelier;

sealed record ImageTheme(Guid Id, string Name, string Background, string Accent, string Second)
{
    public Theme AsTheme() => new(Name, Background, Accent, Second, ImageThemes.AssetName(Id), $"image:{Id:N}");
}

static class ImageThemes
{
    static readonly string Folder = Path.Combine(WallpaperPreferences.Library, "Thèmes personnels");
    static readonly string Index = Path.Combine(Folder, "themes.json");
    static ImageTheme[] themes = Load();
    public static IEnumerable<Theme> All => themes.Select(item => item.AsTheme());

    internal static string AssetName(Guid id) => $"image-{id:N}.png";

    internal static string? ImportedFile(string name)
    {
        if (name.Length != 42 || !name.StartsWith("image-", StringComparison.Ordinal) ||
            !name.EndsWith(".png", StringComparison.Ordinal) || !Guid.TryParseExact(name.AsSpan(6, 32), "N", out _)) return null;
        return Path.Combine(Folder, name);
    }

    public static ImageTheme Prepare(string source, IReadOnlyCollection<string> names)
    {
        string title = Path.GetFileNameWithoutExtension(source).Trim();
        if (title.Length == 0) title = "Image personnelle";
        if (title.Length > 54) title = title[..54];
        string unique = title;
        int suffix = 2;
        while (names.Contains(unique, StringComparer.CurrentCultureIgnoreCase)) unique = $"{title} ({suffix++})";
        Guid id = Guid.NewGuid();
        Directory.CreateDirectory(Folder);
        string path = Path.Combine(Folder, AssetName(id));
        var tones = PrepareImage(source, path);
        return new ImageTheme(id, unique, tones[0], tones[1], tones[2]);
    }

    public static void Register(ImageTheme item)
    {
        ImageTheme[] next = [.. themes, item];
        string temporary = Index + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(next));
            File.Move(temporary, Index, true);
            themes = next;
        }
        catch
        {
            if (File.Exists(temporary)) File.Delete(temporary);
            Discard(item);
            throw;
        }
    }

    public static void Discard(ImageTheme item)
    {
        try { File.Delete(Path.Combine(Folder, AssetName(item.Id))); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        { System.Diagnostics.Trace.TraceWarning(error.Message); }
    }

    static ImageTheme[] Load()
    {
        try
        {
            if (!File.Exists(Index)) return [];
            var items = JsonSerializer.Deserialize<ImageTheme[]>(File.ReadAllText(Index)) ?? [];
            return items.Where(item => item is not null && item.Id != Guid.Empty && !string.IsNullOrWhiteSpace(item.Name) &&
                Hex(item.Background) && Hex(item.Accent) && Hex(item.Second) &&
                File.Exists(Path.Combine(Folder, AssetName(item.Id)))).DistinctBy(item => item.Id).ToArray();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        { System.Diagnostics.Trace.TraceWarning(error.Message); return []; }

        static bool Hex(string value) => value is { Length: 7 } && value[0] == '#' && value.Skip(1).All(Uri.IsHexDigit);
    }

    internal static string[] PrepareImage(string sourcePath, string destination)
    {
        var image = Decode(sourcePath);
        var colors = Analyze(image);
        int longest = Math.Max(image.PixelWidth, image.PixelHeight);
        double scale = Math.Min(3, 2160d / longest);
        if (scale >= 1.18)
            image = ArtworkResampler.Enlarge(image, (int)Math.Round(image.PixelWidth * scale), (int)Math.Round(image.PixelHeight * scale));

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        string temporary = destination + ".tmp";
        try
        {
            using (var file = File.Create(temporary)) encoder.Save(file);
            File.Move(temporary, destination);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
        return colors;
    }

    static BitmapSource Decode(string path)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length is 0 or > 100 * 1024 * 1024)
            throw new InvalidDataException("Le fichier image doit peser entre 1 octet et 100 Mo.");

        var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
        var original = decoder.Frames[0];
        int width = original.PixelWidth, height = original.PixelHeight;
        if (width <= 0 || height <= 0 || (long)width * height > 100_000_000)
            throw new InvalidDataException("Les dimensions de cette image sont trop grandes pour un fond Bagdget.");
        ushort orientation = 1;
        if (original.Metadata is BitmapMetadata meta)
        {
            try
            {
                if (meta.GetQuery("/app1/ifd/{ushort=274}") is ushort exif) orientation = exif;
                else if (meta.GetQuery("/ifd/{ushort=274}") is ushort tiff) orientation = tiff;
            }
            catch (NotSupportedException) { }
        }

        stream.Position = 0;
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.StreamSource = stream;
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        if (Math.Max(width, height) > 6144)
        {
            if (width >= height) bitmap.DecodePixelWidth = 6144;
            else bitmap.DecodePixelHeight = 6144;
        }
        bitmap.EndInit();
        bitmap.Freeze();
        Transform? transform = orientation switch
        {
            2 => new ScaleTransform(-1, 1),
            3 => new RotateTransform(180),
            4 => new ScaleTransform(1, -1),
            5 => new TransformGroup { Children = { new ScaleTransform(-1, 1), new RotateTransform(270) } },
            6 => new RotateTransform(90),
            7 => new TransformGroup { Children = { new ScaleTransform(-1, 1), new RotateTransform(90) } },
            8 => new RotateTransform(270),
            _ => null
        };
        if (transform is null) return bitmap;
        var oriented = new TransformedBitmap(bitmap, transform);
        oriented.Freeze();
        return oriented;
    }

    readonly record struct Tone(double R, double G, double B)
    {
        public double Light => .213 * R + .715 * G + .072 * B;
        public double Distance(Tone other) => Square(R - other.R) + Square(G - other.G) + Square(B - other.B);
        public string Hex => $"#{(byte)Math.Round(R):X2}{(byte)Math.Round(G):X2}{(byte)Math.Round(B):X2}";
        public Tone Toward(double value, double amount) => new(R + (value - R) * amount, G + (value - G) * amount, B + (value - B) * amount);
        static double Square(double value) => value * value;
    }

    internal static string[] Analyze(BitmapSource image)
    {
        double factor = Math.Min(1, 108d / Math.Max(image.PixelWidth, image.PixelHeight));
        var sample = factor < 1 ? new TransformedBitmap(image, new ScaleTransform(factor, factor)) : image;
        var rgba = new FormatConvertedBitmap(sample, PixelFormats.Bgra32, null, 0);
        var pixels = new byte[rgba.PixelWidth * rgba.PixelHeight * 4];
        rgba.CopyPixels(pixels, rgba.PixelWidth * 4, 0);
        var histogram = new Dictionary<int, (Tone Color, int Weight)>();
        for (int i = 0; i < pixels.Length; i += 4)
        {
            int opacity = pixels[i + 3];
            if (opacity < 8) continue;
            var tone = new Tone(pixels[i + 2], pixels[i + 1], pixels[i]);
            int key = (pixels[i + 2] >> 4) * 256 + (pixels[i + 1] >> 4) * 16 + (pixels[i] >> 4);
            if (!histogram.TryGetValue(key, out var item)) histogram[key] = (tone, opacity);
            else
            {
                int n = item.Weight + opacity;
                var previous = item.Color;
                double weight = (double)opacity / n;
                histogram[key] = (new Tone(previous.R + (tone.R - previous.R) * weight, previous.G + (tone.G - previous.G) * weight,
                    previous.B + (tone.B - previous.B) * weight), n);
            }
        }
        if (histogram.Count == 0) throw new InvalidDataException("Cette image ne contient aucun pixel suffisamment opaque.");
        var samples = histogram.Values.OrderByDescending(item => item.Weight).ToArray();
        var centers = new List<Tone> { samples[0].Color };
        while (centers.Count < 3)
        {
            var choice = samples.MaxBy(item => Math.Sqrt(item.Weight) * centers.Min(seed => seed.Distance(item.Color)));
            if (centers.Min(seed => seed.Distance(choice.Color)) < 100) break;
            centers.Add(choice.Color);
        }

        for (int step = 0; step < 8; step++)
        {
            var sums = new (double R, double G, double B, int W)[centers.Count];
            foreach (var (color, weight) in samples)
            {
                int nearest = 0;
                for (int i = 1; i < centers.Count; i++)
                    if (color.Distance(centers[i]) < color.Distance(centers[nearest])) nearest = i;
                ref var sum = ref sums[nearest];
                sum.R += color.R * weight;
                sum.G += color.G * weight;
                sum.B += color.B * weight;
                sum.W += weight;
            }
            for (int i = 0; i < centers.Count; i++)
                if (sums[i].W > 0) centers[i] = new Tone(sums[i].R / sums[i].W, sums[i].G / sums[i].W, sums[i].B / sums[i].W);
        }
        if (centers.Count == 1) centers.Add(centers[0].Toward(centers[0].Light < 127 ? 255 : 0, .35));
        if (centers.Count == 2)
        {
            var darkest = centers.MinBy(item => item.Light);
            var brightest = centers.MaxBy(item => item.Light);
            centers.Add(new Tone((darkest.R + brightest.R) / 2, (darkest.G + brightest.G) / 2, (darkest.B + brightest.B) / 2));
        }
        return centers.OrderBy(tone => tone.Light).Select(tone => tone.Hex).ToArray();
    }
}
