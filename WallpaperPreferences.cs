using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Atelier;

sealed record WallpaperClip(Guid Id, string Name)
{
    public string Video => Path.Combine(WallpaperPreferences.Library, $"{Id:N}.mp4");
    public string Poster => Path.Combine(WallpaperPreferences.Library, $"{Id:N}.png");
}

sealed record WallpaperPreferences(bool Enabled, string Theme, string? DisplayId,
    Guid? VideoId, WallpaperClip[] Videos, string[] Games, Dictionary<string, int>? ThemeRates = null)
{
    public static readonly int[] Rates = [30, 60, 144];
    internal static readonly string Library = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Atelier", "Fonds animés");
    static readonly string PreferencesFile = Path.Combine(Library, "réglages.json");
    public static WallpaperPreferences Current { get; private set; } = Load();

    public int FrameRate(Theme theme) => ThemeRates?.TryGetValue(theme.Key, out int rate) == true && Array.IndexOf(Rates, rate) >= 0
        ? rate : theme.Artwork is null ? 30 : 60;

    public WallpaperPreferences WithFrameRate(Theme theme, int rate)
    {
        if (Array.IndexOf(Rates, rate) < 0) throw new ArgumentOutOfRangeException(nameof(rate));
        var choices = ThemeRates is null ? new Dictionary<string, int>() : new Dictionary<string, int>(ThemeRates);
        choices[theme.Key] = rate;
        return this with { ThemeRates = choices };
    }

    static WallpaperPreferences Load()
    {
        try
        {
            var saved = JsonSerializer.Deserialize<WallpaperPreferences>(File.ReadAllText(PreferencesFile));
            if (saved is not null) return saved with { Videos = saved.Videos ?? [], Games = saved.Games ?? [] };
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        { System.Diagnostics.Trace.TraceWarning(error.Message); }
        return new(false, "Aurora", null, null, [], []);
    }

    public static void Save(WallpaperPreferences value)
    {
        Directory.CreateDirectory(Library);
        string temporary = PreferencesFile + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(value));
        File.Move(temporary, PreferencesFile, overwrite: true);
        Current = value;
    }

    public static async Task<WallpaperClip> Import(string path, CancellationToken token)
    {
        Directory.CreateDirectory(Library);
        var clip = new WallpaperClip(Guid.NewGuid(), Path.GetFileName(path));
        try
        {
            await WallpaperVideo.Encode(path, clip.Video, clip.Poster, token);
            return clip;
        }
        catch
        {
            DeleteIncomplete(clip.Video);
            DeleteIncomplete(clip.Poster);
            throw;
        }
    }

    static void DeleteIncomplete(string path)
    {
        try { File.Delete(path); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        { System.Diagnostics.Trace.TraceWarning(error.Message); }
    }
}
