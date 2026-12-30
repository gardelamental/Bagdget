using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Atelier;

record MusicQueueTrack(string Title, int? Seconds, [property: System.Text.Json.Serialization.JsonIgnore] Uri? SpotifyLink = null)
{
    internal string Duration => Seconds switch
    {
        >= 3600 and var seconds => $"{seconds / 3600}:{seconds % 3600 / 60:00}:{seconds % 60:00}",
        { } seconds => $"{seconds / 60}:{seconds % 60:00}",
        _ => "—"
    };

    internal bool IsCurrent(PlayingTrack current)
    {
        const CompareOptions comparison = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;
        var compare = CultureInfo.CurrentCulture.CompareInfo;
        bool Same(string a, string b) => compare.Compare(a.Trim(), b.Trim(), comparison) == 0;
        return Same(Title, current.Title) ||
            (!string.IsNullOrWhiteSpace(current.Artist) && Same(Title, $"{current.Artist} - {current.Title}"));
    }
}

static class MusicQueueImport
{
    internal const int MaximumCharacters = 150_000;
    internal const int MaximumTracks = 500;

    internal static MusicQueueTrack[] ReadFile(string path)
    {
        if (new FileInfo(path).Length > MaximumCharacters * 4)
            throw new InvalidDataException("Le fichier dépasse la taille maximale.");
        string text = File.ReadAllText(path);
        string extension = Path.GetExtension(path);
        return Parse(extension.Equals(".m3u", StringComparison.OrdinalIgnoreCase) || extension.Equals(".m3u8", StringComparison.OrdinalIgnoreCase)
            ? "#EXTM3U\n" + text : text);
    }

    internal static MusicQueueTrack[] Parse(string input)
    {
        if (input.Length > MaximumCharacters)
            throw new InvalidDataException("La liste dépasse la taille maximale.");

        var tracks = new List<MusicQueueTrack>();
        using var lines = new StringReader(input);
        MusicQueueTrack? pending = null;
        bool m3u = false;
        while (lines.ReadLine() is { } line)
        {
            string entry = line.Trim().TrimStart('\uFEFF');
            if (entry.Length == 0) continue;
            if (entry.StartsWith("#EXTINF:", StringComparison.OrdinalIgnoreCase))
            {
                m3u = true;
                var fields = entry[8..].Split(',', 2);
                pending = new MusicQueueTrack(fields.Length == 2 ? fields[1].Trim() : "", ReadSeconds(fields[0]));
            }
            else if (entry.StartsWith('#'))
            {
                m3u |= entry.StartsWith("#EXTM3U", StringComparison.OrdinalIgnoreCase);
            }
            else if (m3u)
            {
                // Lines that point to media are used only for a display label. No files or links are opened.
                string name = pending?.Title ?? "";
                if (name.Length == 0 && (!Uri.TryCreate(entry, UriKind.Absolute, out var address) || address.IsFile))
                    name = Path.GetFileNameWithoutExtension(entry);
                Add(name, pending?.Seconds);
                pending = null;
            }
            else
            {
                var fields = entry.Split('\t', 2);
                Add(fields[0], fields.Length == 2 ? ReadDuration(fields[1]) : null);
            }
        }
        if (pending is not null) Add(pending.Title, pending.Seconds);
        return tracks.ToArray();

        void Add(string title, int? seconds)
        {
            title = title.Trim();
            if (title.Length == 0) return;
            if (tracks.Count == MaximumTracks)
                throw new InvalidDataException($"La liste dépasse {MaximumTracks} titres.");
            tracks.Add(new MusicQueueTrack(title.Length <= 250 ? title : title[..250], seconds));
        }
    }

    static int? ReadDuration(string duration)
    {
        if (!duration.Contains(':')) return ReadSeconds(duration);
        string[] fields = duration.Trim().Split(':');
        if (fields.Length is < 2 or > 3) return null;
        if (!int.TryParse(fields[0], NumberStyles.None, CultureInfo.InvariantCulture, out int first) ||
            !int.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out int second) ||
            second >= 60) return null;
        if (fields.Length == 2) return first > (int.MaxValue - second) / 60 ? null : first * 60 + second;
        if (!int.TryParse(fields[2], NumberStyles.None, CultureInfo.InvariantCulture, out int last) || last >= 60) return null;
        long total = (long)first * 3600 + second * 60 + last;
        return total <= int.MaxValue ? (int)total : null;
    }

    static int? ReadSeconds(string item) =>
        double.TryParse(item.Trim(), NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,
            CultureInfo.InvariantCulture, out double seconds) && seconds is >= 0 and <= int.MaxValue
            ? (int)seconds : null;

    internal static string Format(IEnumerable<MusicQueueTrack> tracks) =>
        string.Join(Environment.NewLine, tracks.Select(item => item.Seconds is null ? item.Title : $"{item.Title}\t{item.Duration}"));
}
