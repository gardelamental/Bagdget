using System;
using System.Buffers.Binary;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Atelier;

sealed record ImportedPointer(Guid Id, string Name, bool FromPng, double ClickX, double ClickY, bool FromAni = false,
    int SpeedPercent = AnimatedPointer.DefaultSpeed)
{
    internal string Key => $"import-{Id:N}";
}

static class PointerLibrary
{
    internal const int MaxFileSize = 8 * 1024 * 1024;
    const int MaxImageSize = 1024;
    const int DirectoryHeader = 6, EntryLength = 16;
    static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Atelier", "Curseurs");

    internal static ImportedPointer? Find(Settings settings, PointerRole role = PointerRole.Arrow)
    {
        string? key = PointerRoles.Get(settings, role).Key;
        return key is null ? null : settings.ImportedPointers?.FirstOrDefault(item => item?.Key == key);
    }

    internal static ImportedPointer Import(string source, string? folder = null) =>
        Import(ReadFile(source), Path.GetExtension(source).ToLowerInvariant(), Path.GetFileNameWithoutExtension(source), folder);

    internal static ImportedPointer Import(byte[] data, string extension, string name, string? folder = null)
    {
        if (data.Length is < DirectoryHeader or > MaxFileSize || extension is not (".ani" or ".cur" or ".png"))
            throw new InvalidDataException("Choisis un fichier ANI, CUR ou PNG valide de 8 Mo maximum.");
        var pointer = new ImportedPointer(Guid.NewGuid(), name.Length <= 80 ? name : name[..80],
            extension == ".png", 0, 0, extension == ".ani");
        var path = PathFor(pointer, folder);
        if (pointer.FromAni) AnimatedPointer.Decode(data, path);
        else
        {
            var (bitmap, tip) = pointer.FromPng ? DecodePng(data) : DecodeCursor(data);
            tip = NormalizeHotspot(bitmap, tip);
            pointer = pointer with { ClickX = tip.X, ClickY = tip.Y };
        }
        Directory.CreateDirectory(folder ?? Folder);
        try
        {
            using var output = new FileStream(path, FileMode.CreateNew);
            output.Write(data);
        }
        catch
        {
            File.Delete(path);
            throw;
        }
        return pointer;
    }

    internal static PointerArtwork Load(ImportedPointer pointer, string? folder = null)
    {
        string path = PathFor(pointer, folder);
        if (pointer.FromAni)
        {
            var animation = AnimatedPointer.Decode(ReadFile(path), path);
            return animation.Steps[0].Frame with { Animation = animation };
        }
        var bitmap = !pointer.FromPng && File.Exists(path) ? DecodeCursor(ReadFile(path)).Bitmap :
            ReadPng(pointer.FromPng ? path : LegacyPath(pointer, folder));
        return DrawArtwork(bitmap, new Point(Math.Clamp(pointer.ClickX, 0, 31.9), Math.Clamp(pointer.ClickY, 0, 31.9)));
    }

    static BitmapSource ReadPng(string path)
    {
        using var file = File.OpenRead(path);
        var bitmap = new PngBitmapDecoder(file, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
        return bitmap;
    }

    internal static PointerArtwork ToArtwork(BitmapSource bitmap, Point tip) => DrawArtwork(bitmap, NormalizeHotspot(bitmap, tip));

    static Point NormalizeHotspot(BitmapSource bitmap, Point tip)
    {
        var bounds = ImageBounds(bitmap);
        return new Point(bounds.Left + tip.X * bounds.Width / bitmap.PixelWidth, bounds.Top + tip.Y * bounds.Height / bitmap.PixelHeight);
    }

    static PointerArtwork DrawArtwork(BitmapSource bitmap, Point tip)
    {
        var drawing = new DrawingGroup();
        using (var draw = drawing.Open())
        {
            draw.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, 32, 32));
            draw.DrawImage(bitmap, ImageBounds(bitmap));
        }
        drawing.Freeze();
        return new(drawing, tip);
    }

    internal static string Extension(ImportedPointer pointer) => pointer.FromAni ? ".ani" : pointer.FromPng ? ".png" : ".cur";

    internal static byte[] Export(ImportedPointer pointer, string? folder = null)
    {
        var path = PathFor(pointer, folder);
        if (pointer.FromAni || pointer.FromPng || File.Exists(path)) return ReadFile(path);

        // Earlier versions stored only the decoded PNG for CUR imports. Rebuild a CUR with its original click point.
        var legacy = LegacyPath(pointer, folder);
        var bitmap = ReadPng(legacy);
        var png = ReadFile(legacy);
        var bounds = ImageBounds(bitmap);
        var cursor = new byte[DirectoryHeader + EntryLength + png.Length];
        cursor[2] = 2;
        cursor[4] = 1;
        cursor[6] = (byte)(bitmap.PixelWidth % 256);
        cursor[7] = (byte)(bitmap.PixelHeight % 256);
        BinaryPrimitives.WriteUInt16LittleEndian(cursor.AsSpan(10), ToPixel(pointer.ClickX, bounds.Left, bounds.Width, bitmap.PixelWidth));
        BinaryPrimitives.WriteUInt16LittleEndian(cursor.AsSpan(12), ToPixel(pointer.ClickY, bounds.Top, bounds.Height, bitmap.PixelHeight));
        BinaryPrimitives.WriteInt32LittleEndian(cursor.AsSpan(14), png.Length);
        BinaryPrimitives.WriteInt32LittleEndian(cursor.AsSpan(18), DirectoryHeader + EntryLength);
        png.CopyTo(cursor, DirectoryHeader + EntryLength);
        return cursor;

        static ushort ToPixel(double click, double start, double span, int pixels) =>
            (ushort)Math.Clamp((int)Math.Round((click - start) * pixels / span), 0, pixels - 1);
    }

    internal static void Remove(ImportedPointer pointer, string? folder = null) => File.Delete(PathFor(pointer, folder));

    static string PathFor(ImportedPointer pointer, string? folder) =>
        Path.Combine(folder ?? Folder, $"{pointer.Id:N}" + Extension(pointer));

    static string LegacyPath(ImportedPointer pointer, string? folder) =>
        Path.Combine(folder ?? Folder, $"{pointer.Id:N}.png");

    static byte[] ReadFile(string path)
    {
        using var file = File.OpenRead(path);
        if (file.Length is < DirectoryHeader or > MaxFileSize)
            throw new InvalidDataException("Choisis un fichier valide de 8 Mo maximum.");
        var data = new byte[(int)file.Length];
        file.ReadExactly(data);
        return data;
    }

    static Rect ImageBounds(BitmapSource bitmap)
    {
        double scale = 32.0 / Math.Max(bitmap.PixelWidth, bitmap.PixelHeight);
        double width = bitmap.PixelWidth * scale, height = bitmap.PixelHeight * scale;
        return new Rect((32 - width) / 2, (32 - height) / 2, width, height);
    }

    static (BitmapSource Bitmap, Point Tip) DecodePng(byte[] bytes)
    {
        if (bytes.Length < 24 || !bytes.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }) ||
            BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(16)) is 0 or > MaxImageSize ||
            BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(20)) is 0 or > MaxImageSize)
            throw new InvalidDataException("Choisis une image PNG valide de 1 024 × 1 024 pixels maximum.");
        using var input = new MemoryStream(bytes, writable: false);
        var decoded = new PngBitmapDecoder(input, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
        var bitmap = new FormatConvertedBitmap(decoded, PixelFormats.Pbgra32, null, 0);
        int stride = bitmap.PixelWidth * 4;
        var pixels = new byte[stride * bitmap.PixelHeight];
        bitmap.CopyPixels(pixels, stride, 0);
        Point tip = new();
        int distance = int.MaxValue;
        for (int y = 0; y < bitmap.PixelHeight && y < distance; y++)
        {
            for (int x = 0; x < bitmap.PixelWidth && x + y < distance; x++)
            {
                if (pixels[y * stride + x * 4 + 3] < 32) continue;
                distance = x + y;
                tip = new Point(x, y);
                break;
            }
        }
        if (distance == int.MaxValue) throw new InvalidDataException("Cette image ne contient pas de pointeur visible.");
        return (bitmap, tip);
    }

    internal static (BitmapSource Bitmap, Point Tip) DecodeCursor(ReadOnlySpan<byte> data, bool allowIcon = false)
    {
        var invalid = new InvalidDataException("Une image du curseur est illisible.");
        if (data.Length < DirectoryHeader) throw invalid;
        ushort type = BinaryPrimitives.ReadUInt16LittleEndian(data[2..]);
        bool isCursor = type == 2;
        int entries = BinaryPrimitives.ReadUInt16LittleEndian(data[4..]);
        int tableEnd = DirectoryHeader + entries * EntryLength;
        if (BinaryPrimitives.ReadUInt16LittleEndian(data) != 0 ||
            (!isCursor && !(allowIcon && type == 1)) || entries == 0 || tableEnd > data.Length)
            throw invalid;
        int bestArea = 0, entryIndex = 0, offset = 0, length = 0, hotX = 0, hotY = 0;
        for (int index = DirectoryHeader; index < tableEnd; index += EntryLength)
        {
            var entry = data.Slice(index, EntryLength);
            int width = entry[0] == 0 ? 256 : entry[0], height = entry[1] == 0 ? 256 : entry[1];
            int x = isCursor ? BinaryPrimitives.ReadUInt16LittleEndian(entry[4..]) : width / 2;
            int y = isCursor ? BinaryPrimitives.ReadUInt16LittleEndian(entry[6..]) : height / 2;
            uint size = BinaryPrimitives.ReadUInt32LittleEndian(entry[8..]), start = BinaryPrimitives.ReadUInt32LittleEndian(entry[12..]);
            int area = width * height;
            if (area <= bestArea || x >= width || y >= height ||
                start < tableEnd || start > data.Length || size < 12 || size > data.Length - start) continue;
            (bestArea, entryIndex, offset, length, hotX, hotY) = (area, index, (int)start, (int)size, x, y);
        }
        if (bestArea == 0) throw invalid;

        // ICO shares the CUR bitmap encoding. Convert the selected directory entry and keep its click point separately.
        int imageStart = DirectoryHeader + EntryLength;
        var icon = new byte[imageStart + length];
        icon[2] = 1;
        icon[4] = 1;
        data.Slice(entryIndex, EntryLength).CopyTo(icon.AsSpan(DirectoryHeader));
        if (isCursor)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(icon.AsSpan(10), 1);
            BinaryPrimitives.WriteUInt16LittleEndian(icon.AsSpan(12), 0);
        }
        BinaryPrimitives.WriteInt32LittleEndian(icon.AsSpan(18), imageStart);
        data.Slice(offset, length).CopyTo(icon.AsSpan(imageStart));
        using var input = new MemoryStream(icon, writable: false);
        var bitmap = new IconBitmapDecoder(input, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
        if (bitmap.PixelWidth > 256 || bitmap.PixelHeight > 256 || hotX >= bitmap.PixelWidth || hotY >= bitmap.PixelHeight) throw invalid;
        return (bitmap, new Point(hotX, hotY));
    }
}
