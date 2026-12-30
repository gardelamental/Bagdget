using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace Atelier;

sealed record PointerDesign(string Key, string Name, string Silhouette, string Light, string Shade, string Edge)
{
    internal PointerArtwork Artwork()
    {
        var drawing = new DrawingGroup();
        using (var draw = drawing.Open())
        {
            draw.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, 32, 32));
            var arrow = Geometry.Parse(Silhouette);
            draw.DrawGeometry(null, new Pen(Windows11.Brush("#11141C"), 3)
                { LineJoin = PenLineJoin.Round }, arrow);
            draw.DrawGeometry(MainWindow.Metal(Light, Shade), new Pen(Windows11.Brush(Edge), 1.15)
                { LineJoin = PenLineJoin.Round }, arrow);
        }
        drawing.Freeze();
        return new(drawing, new Point(4, 4));
    }
}

sealed record PointerArtwork(DrawingGroup Drawing, Point Hotspot, AnimatedPointer? Animation = null)
{
    internal ImageSource Preview()
    {
        var image = new DrawingImage(Drawing);
        image.Freeze();
        return image;
    }
}

static class PointerPack
{
    internal const int MinSize = 50, MaxSize = 200;
    internal static readonly PointerDesign[] Designs =
    [
        new("graphite", "Graphite", "M4,4 L24,17 L15,18 L12,27 Z", "#737C89", "#242934", "#D1DFEA"),
        new("mercury", "Mercure", "M4,4 L24,17 L17,18 L20,25 L16,27 L12,20 L8,25 Z",
            "#FFFFFF", "#8393AC", "#F2F7FC"),
        new("aurora", "Aurora", "M4,4 L25,16 L16,19 L13,28 L10,19 L7,22 Z",
            "#C2A5FF", "#6652D7", "#EAE0FF"),
        new("ember", "Ember", "M4,4 L25,20 L15,19 L11,27 L8,21 Z",
            "#FFD8AA", "#BE6440", "#FFF0D7"),
        new("ice", "Ice", "M4,4 L24,14 L17,17 L22,24 L18,27 L12,20 L8,25 Z",
            "#E6FAFF", "#5CABD0", "#D7F9FF")
    ];

    const uint ImageCursor = 2, ReloadSystemCursors = 0x0057, LoadFile = 0x0010, DefaultSize = 0x0040;
    static readonly Dictionary<PointerRole, nint> Originals = new();

    internal static PointerArtwork? Resolve(Settings settings, PointerRole role = PointerRole.Arrow)
    {
        string? key = PointerRoles.Get(settings, role).Key;
        var design = Designs.FirstOrDefault(choice => choice.Key == key);
        if (design is not null) return design.Artwork();
        var custom = PointerLibrary.Find(settings, role);
        return custom is null ? null : PointerLibrary.Load(custom);
    }

    internal static void Apply(PointerArtwork? artwork, int percent, int speed = AnimatedPointer.DefaultSpeed,
        PointerRole role = PointerRole.Arrow)
    {
        lock (Originals)
        {
            if (artwork is null)
            {
                if (!RestoreRole(role)) throw new Win32Exception();
                return;
            }
            if (!Originals.ContainsKey(role))
            {
                var original = CaptureOriginal(role);
                if (original == 0) throw new Win32Exception();
                Originals.Add(role, original);
            }
            var (width, height) = NativeSize(percent);
            nint pointer = artwork.Animation is { } animation
                ? LoadAnimatedPointer(animation, width, height, speed)
                : CreatePointer(artwork, width, height);
            Replace(pointer, role);
        }
    }

    static nint LoadAnimatedPointer(AnimatedPointer animation, int width, int height, int speed)
    {
        if (AnimatedPointer.LimitSpeed(speed) == AnimatedPointer.DefaultSpeed) return Load(animation.Path);
        var temporary = Path.Combine(Path.GetTempPath(), $"Bagdget-cursor-{Guid.NewGuid():N}.ani");
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew))
                animation.WriteRetimed(stream, speed);
            return Load(temporary);
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                Trace.TraceWarning(error.Message);
            }
        }

        nint Load(string path)
        {
            var handle = LoadImage(0, path, ImageCursor, width, height, LoadFile);
            return handle != 0 ? handle :
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows n’a pas pu ouvrir ce curseur animé.");
        }
    }

    static nint CaptureOriginal(PointerRole role)
    {
        string value = role switch
        {
            PointerRole.Link => "Hand",
            PointerRole.Text => "IBeam",
            PointerRole.Busy => "Wait",
            _ => "Arrow"
        };
        // CopyImage can flatten an animated cursor. Reload ANI originals from the user's Windows scheme.
        using var scheme = Registry.CurrentUser.OpenSubKey(@"Control Panel\Cursors");
        if (scheme?.GetValue(value) is string path &&
            Path.GetExtension(path).Equals(".ani", StringComparison.OrdinalIgnoreCase))
        {
            var animation = LoadImage(0, Environment.ExpandEnvironmentVariables(path), ImageCursor, 0, 0, LoadFile | DefaultSize);
            if (animation != 0) return animation;
        }
        return CopyImage(LoadCursor(0, (nint)role), ImageCursor, 0, 0, 0);
    }

    internal static void Restore()
    {
        lock (Originals)
        {
            bool restored = true;
            foreach (var role in Originals.Keys.ToArray()) restored &= RestoreRole(role);
            if (restored) return;
            Reload();
            foreach (var saved in Originals.Values) DestroyCursor(saved);
            Originals.Clear();
        }
    }

    static bool RestoreRole(PointerRole role)
    {
        if (!Originals.TryGetValue(role, out var saved)) return true;
        // Keep the original until Windows has accepted it, so a failed reset can be retried.
        if (!SetSystemCursor(saved, (uint)role)) return false;
        Originals.Remove(role);
        return true;
    }

    internal static void Reload()
    {
        if (!SystemParametersInfo(ReloadSystemCursors, 0, 0, 0)) throw new Win32Exception();
    }

    static void Replace(nint cursor, PointerRole role)
    {
        if (SetSystemCursor(cursor, (uint)role)) return;
        int error = Marshal.GetLastWin32Error();
        DestroyCursor(cursor);
        throw new Win32Exception(error, "Windows n’a pas pu appliquer le pointeur.");
    }

    static (int Width, int Height) NativeSize(int percent)
    {
        double ratio = Math.Clamp(percent, MinSize, MaxSize) / 100.0;
        int width = Math.Clamp((int)Math.Round(Math.Max(32, GetSystemMetrics(13)) * ratio), 16, 512);
        int height = Math.Clamp((int)Math.Round(Math.Max(32, GetSystemMetrics(14)) * ratio), 16, 512);
        return (width, height);
    }

    static nint CreatePointer(PointerArtwork artwork, int width, int height)
    {
        double scale = Math.Min(width, height) / 32.0;
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        var visual = new DrawingVisual();
        using (var draw = visual.RenderOpen())
        {
            draw.PushTransform(new ScaleTransform(scale, scale));
            draw.DrawDrawing(artwork.Drawing);
            draw.Pop();
        }
        bitmap.Render(visual);
        var pixels = new byte[width * height * 4];
        bitmap.CopyPixels(pixels, width * 4, 0);
        var header = new BitmapHeader
        {
            Size = (uint)Marshal.SizeOf<BitmapHeader>(), Width = width, Height = -height,
            Planes = 1, BitCount = 32
        };
        nint color = CreateDIBSection(0, ref header, 0, out var bits, 0, 0);
        if (color == 0) throw new Win32Exception();
        nint mask = 0;
        try
        {
            Marshal.Copy(pixels, 0, bits, pixels.Length);
            mask = CreateBitmap(width, height, 1, 1, new byte[((width + 15) / 16 * 2) * height]);
            if (mask == 0) throw new Win32Exception();
            var info = new CursorInfo
            {
                X = (uint)Math.Clamp((int)Math.Round(artwork.Hotspot.X * scale), 0, width - 1),
                Y = (uint)Math.Clamp((int)Math.Round(artwork.Hotspot.Y * scale), 0, height - 1),
                Mask = mask, Color = color
            };
            nint cursor = CreateIconIndirect(ref info);
            return cursor != 0 ? cursor : throw new Win32Exception();
        }
        finally
        {
            if (mask != 0) DeleteObject(mask);
            DeleteObject(color);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct BitmapHeader
    {
        public uint Size;
        public int Width, Height;
        public ushort Planes, BitCount;
        public uint Compression, ImageSize;
        public int PixelsPerMeterX, PixelsPerMeterY;
        public uint ColorsUsed, ImportantColors;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct CursorInfo
    {
        public int IsIcon;
        public uint X, Y;
        public nint Mask, Color;
    }

    [DllImport("user32.dll", EntryPoint = "LoadCursorW", SetLastError = true)]
    static extern nint LoadCursor(nint instance, nint name);
    [DllImport("user32.dll", EntryPoint = "LoadImageW", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern nint LoadImage(nint instance, string name, uint type, int width, int height, uint flags);
    [DllImport("user32.dll", SetLastError = true)]
    static extern nint CopyImage(nint image, uint type, int width, int height, uint flags);
    [DllImport("user32.dll", SetLastError = true)]
    static extern bool SetSystemCursor(nint cursor, uint id);
    [DllImport("user32.dll")]
    static extern bool DestroyCursor(nint cursor);
    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
    static extern bool SystemParametersInfo(uint action, uint value, nint data, uint flags);
    [DllImport("user32.dll")]
    static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll", SetLastError = true)]
    static extern nint CreateIconIndirect(ref CursorInfo info);
    [DllImport("gdi32.dll", SetLastError = true)]
    static extern nint CreateDIBSection(nint dc, ref BitmapHeader header, uint usage, out nint bits, nint section, uint offset);
    [DllImport("gdi32.dll", SetLastError = true)]
    static extern nint CreateBitmap(int width, int height, uint planes, uint bitsPerPixel, byte[] bits);
    [DllImport("gdi32.dll")]
    static extern bool DeleteObject(nint handle);
}
