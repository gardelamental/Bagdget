using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Shell;
using System.Windows.Threading;

namespace Atelier;

record Theme(string Name, string Background, string Accent, string Second, string? Artwork = null, string? CatalogId = null)
{
    public string Key => CatalogId ?? Name;
    public bool IsLight
    {
        get
        {
            var color = (Color)ColorConverter.ConvertFromString(Background);
            return color.R * .213 + color.G * .715 + color.B * .072 > 145;
        }
    }
}

// Les réglages d'origine. null = la valeur n'existait pas.
record Backup(string? Wallpaper, string? Style, string? Tile, int? Apps, int? System, int? Transparency);

static class Windows11
{
    const string Desktop = @"Control Panel\Desktop";
    const string Personalize = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Atelier");
    static readonly string BackupFile = Path.Combine(Folder, "sauvegarde.json");

    public static bool IsActive => File.Exists(BackupFile);

    public static void Apply(Theme theme)
    {
        Directory.CreateDirectory(Folder);
        // On ne sauvegarde qu'une fois : changer de thème ne doit pas écraser l'original.
        if (!IsActive)
        {
            var backup = new Backup(
                Read<string>(Desktop, "Wallpaper"), Read<string>(Desktop, "WallpaperStyle"),
                Read<string>(Desktop, "TileWallpaper"), ReadInt("AppsUseLightTheme"),
                ReadInt("SystemUsesLightTheme"), ReadInt("EnableTransparency"));
            File.WriteAllText(BackupFile + ".tmp", JsonSerializer.Serialize(backup));
            File.Move(BackupFile + ".tmp", BackupFile);
        }

        int light = theme.IsLight ? 1 : 0;
        Write(Personalize, "AppsUseLightTheme", light);
        Write(Personalize, "SystemUsesLightTheme", light);
        Write(Personalize, "EnableTransparency", 1);
        Write(Desktop, "WallpaperStyle", "10");
        Write(Desktop, "TileWallpaper", "0");
        SetWallpaper(CreateWallpaper(theme));
        Notify();
    }

    public static void Restore()
    {
        if (!IsActive) return;
        var b = JsonSerializer.Deserialize<Backup>(File.ReadAllText(BackupFile))
                ?? throw new InvalidDataException("Sauvegarde illisible.");
        Write(Personalize, "AppsUseLightTheme", b.Apps);
        Write(Personalize, "SystemUsesLightTheme", b.System);
        Write(Personalize, "EnableTransparency", b.Transparency);
        Write(Desktop, "WallpaperStyle", b.Style);
        Write(Desktop, "TileWallpaper", b.Tile);
        SetWallpaper(b.Wallpaper ?? "");
        Notify();
        File.Delete(BackupFile); // seulement si tout a réussi
    }

    static T? Read<T>(string path, string name) where T : class
    {
        using var key = Registry.CurrentUser.OpenSubKey(path);
        return key?.GetValue(name) as T;
    }

    static int? ReadInt(string name)
    {
        using var key = Registry.CurrentUser.OpenSubKey(Personalize);
        return key?.GetValue(name) as int?;
    }

    static void Write(string path, string name, object? value)
    {
        using var key = Registry.CurrentUser.CreateSubKey(path);
        if (value is null) key.DeleteValue(name, false);
        else key.SetValue(name, value);
    }

    static string CreateWallpaper(Theme t)
    {
        var target = DisplayTarget.Selected;
        double scale = Math.Min(1, 7680d / Math.Max(target.PixelWidth, target.PixelHeight));
        int w = Math.Max(1, (int)Math.Round(target.PixelWidth * scale));
        int h = Math.Max(1, (int)Math.Round(target.PixelHeight * scale));
        var artwork = new AuroraArtwork(t);
        artwork.Measure(new Size(w, h));
        artwork.Arrange(new Rect(0, 0, w, h));
        var bitmap = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(artwork);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        var file = Path.Combine(Folder, t.Key.Replace(':', '-') + ".png");
        using var stream = File.Create(file);
        encoder.Save(stream);
        return file;
    }

    public static SolidColorBrush Brush(string hex) =>
        new((Color)ColorConverter.ConvertFromString(hex));

    static void SetWallpaper(string file)
    {
        if (!SystemParametersInfo(0x0014, 0, file, 3))
            throw new InvalidOperationException("Impossible de changer le fond d'écran.");
    }

    static void Notify() =>
        SendMessageTimeout(0xFFFF, 0x001A, 0, "ImmersiveColorSet", 2, 2000, out _);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool SystemParametersInfo(int action, int param, string value, int flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr SendMessageTimeout(IntPtr window, int message, IntPtr w, string l,
        int flags, int timeout, out IntPtr result);
}

record Settings(string Theme = "Aurora", double Opacity = .75, double BarHeight = 44, bool Liquid = true,
    bool HideTaskbar = true, bool DesktopFolder = true, double DesktopFolderScale = 1, double DesktopFolderOpacity = .94,
    string? DisplayId = null, bool Crosshair = false, double CrosshairSize = 30, string CrosshairColor = "Blanc",
    bool ColorFilter = false, string FilterColor = "Ambre", double FilterStrength = .18,
    string CrosshairShape = "Croix", double CrosshairThickness = 2, double CrosshairGap = 28,
    double CrosshairOpacity = 1, bool CrosshairTintImage = false, bool HomeSnow = true, bool ClockOnDesktop = false,
    string? PointerDesign = null, int PointerSize = 100, ImportedPointer[]? ImportedPointers = null,
    PointerSelection? LinkCursor = null, PointerSelection? TextCursor = null, PointerSelection? BusyCursor = null,
    PointerPreset[]? PointerPresets = null, Guid? ActivePointerPreset = null,
    bool PointerAutoSwitch = false, PointerAppRule[]? PointerAppRules = null)
{
    static readonly string File_ = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Atelier", "reglages.json");
    public static Settings Current = Load();
    static Settings Load()
    {
        try { return JsonSerializer.Deserialize<Settings>(File.ReadAllText(File_)) ?? new(); }
        catch (Exception) { return new(); }
    }
    public static void Save()
    {
        var folder = Path.GetDirectoryName(File_)!;
        Directory.CreateDirectory(folder);
        var staging = Path.Combine(folder, $".reglages-{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(staging, JsonSerializer.Serialize(Current));
            File.Move(staging, File_, overwrite: true);
        }
        finally
        {
            if (File.Exists(staging)) File.Delete(staging);
        }
    }
}

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        // Keep the existing mutex to avoid two versions applying their desktop settings at once.
        using var once = new System.Threading.Mutex(true, "Bagdad", out bool first);
        if (!first && args.Length == 0) return;
        var app = new Application();
        // Secours : "Bagdget.exe --restore" remet tout sans ouvrir la fenêtre.
        if (args.Length > 0 && args[0] == "--restore")
        {
            try
            {
                Windows11.Restore();
                if (PointerRoles.All.Any(entry => PointerRoles.Get(Settings.Current, entry.Role).Key is not null))
                    PointerPack.Reload();
            }
            finally { RestoreWindowsUi(); }
            return;
        }
        if (!Windows11.IsActive) RestoreDesktopVisibility();
        app.Exit += (_, _) => { YouTubeQueueBridge.Instance.Stop(); RestoreWindowsUi(); };
        AppDomain.CurrentDomain.UnhandledException += (_, _) => RestoreWindowsUi();
        app.ShutdownMode = ShutdownMode.OnMainWindowClose;
        app.Run(new MainWindow());
    }

    static void RestoreWindowsUi()
    {
        try { PointerPack.Restore(); }
        finally
        {
            try { RestoreDesktopVisibility(); }
            finally { Dock.ShowTaskbar(true); }
        }
    }

    static void RestoreDesktopVisibility()
    {
        try { DesktopFolder.Restore(); }
        catch (Exception error) { System.Diagnostics.Trace.TraceError(error.ToString()); }
    }
}
