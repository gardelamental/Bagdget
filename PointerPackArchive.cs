using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;

namespace Atelier;

static class PointerPackArchive
{
    internal const string Extension = ".bagdget-cursors";
    const string ManifestPath = "manifest.json";
    const int ManifestLimit = 64 * 1024, MaximumAssets = 4;
    const int FileLimit = PointerLibrary.MaxFileSize * MaximumAssets + 1024 * 1024;
    sealed record Asset(Guid Id, string Name, string Extension, double ClickX, double ClickY)
    {
        internal string Key => $"import-{Id:N}";
        internal string Path => $"assets/{Id:N}{Extension}";
    }
    sealed record Manifest(int Version, string Name, PointerProfile Profile, Asset[] Assets);

    internal static void Export(string path, PointerPreset pack, Settings settings, string? folder = null)
    {
        var assets = new List<(Asset Entry, ImportedPointer Pointer)>();
        foreach (var (role, _) in PointerRoles.All)
        {
            string? key = pack.Profile.Get(role)?.Selection?.Key;
            if (key is null || PointerPack.Designs.Any(design => design.Key == key) || assets.Any(item => item.Entry.Key == key))
                continue;
            var pointer = settings.ImportedPointers?.FirstOrDefault(item => item?.Key == key)
                ?? throw new InvalidDataException("Un curseur personnel de ce pack manque dans la bibliothèque.");
            assets.Add((new Asset(pointer.Id, pointer.Name, PointerLibrary.Extension(pointer), pointer.ClickX, pointer.ClickY), pointer));
        }

        var manifest = new Manifest(1, pack.Name, pack.Profile, assets.Select(item => item.Entry).ToArray());
        Validate(manifest);
        string staging = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, $".bagdget-{Guid.NewGuid():N}.tmp");
        try
        {
            using (var file = new FileStream(staging, FileMode.CreateNew))
            using (var zip = new ZipArchive(file, ZipArchiveMode.Create))
            {
                using (var stream = zip.CreateEntry(ManifestPath).Open()) JsonSerializer.Serialize(stream, manifest);
                foreach (var (entry, pointer) in assets)
                {
                    using var stream = zip.CreateEntry(entry.Path).Open();
                    stream.Write(PointerLibrary.Export(pointer, folder));
                }
            }
            File.Move(staging, path, overwrite: true);
        }
        finally
        {
            File.Delete(staging);
        }
    }

    internal static (PointerPreset Pack, ImportedPointer[] Assets) Import(string path, Settings settings, string? folder = null)
    {
        using var file = File.OpenRead(path);
        if (file.Length > FileLimit) throw new InvalidDataException("Ce pack de curseurs est trop volumineux.");
        using var zip = new ZipArchive(file, ZipArchiveMode.Read);
        var entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.Ordinal);
        if (zip.Entries.Count is < 1 or > MaximumAssets + 1) throw Invalid();
        foreach (var entry in zip.Entries)
            if (!entries.TryAdd(entry.FullName, entry)) throw Invalid();
        if (!entries.TryGetValue(ManifestPath, out var metadata)) throw Invalid();

        Manifest? manifest;
        try { manifest = JsonSerializer.Deserialize<Manifest>(Read(metadata, ManifestLimit)); }
        catch (JsonException error) { throw new InvalidDataException("Les réglages du pack sont illisibles.", error); }
        if (manifest is null) throw Invalid();
        Validate(manifest);
        if (entries.Count != manifest.Assets.Length + 1 || manifest.Assets.Any(asset => !entries.ContainsKey(asset.Path)))
            throw Invalid();

        var imported = new List<ImportedPointer>(manifest.Assets.Length);
        var keys = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            foreach (var asset in manifest.Assets)
            {
                var pointer = PointerLibrary.Import(Read(entries[asset.Path], PointerLibrary.MaxFileSize), asset.Extension, asset.Name, folder);
                imported.Add(pointer with { ClickX = asset.ClickX, ClickY = asset.ClickY });
                keys.Add(asset.Key, pointer.Key);
            }
            var pack = new PointerPreset(Guid.NewGuid(), UniqueName(manifest.Name, settings), manifest.Profile.RemapKeys(keys));
            return (pack, imported.ToArray());
        }
        catch
        {
            foreach (var pointer in imported) PointerLibrary.Remove(pointer, folder);
            throw;
        }
    }

    static void Validate(Manifest manifest)
    {
        if (manifest.Version != 1 || string.IsNullOrWhiteSpace(manifest.Name) || manifest.Name.Length > 48 ||
            manifest.Profile is null || manifest.Assets is null || manifest.Assets.Length > MaximumAssets)
            throw Invalid();
        var assets = new Dictionary<string, Asset>(StringComparer.Ordinal);
        foreach (var asset in manifest.Assets)
        {
            if (asset is null || asset.Id == Guid.Empty || string.IsNullOrWhiteSpace(asset.Name) || asset.Name.Length > 80 ||
                asset.Extension is not (".ani" or ".cur" or ".png") ||
                !double.IsFinite(asset.ClickX) || asset.ClickX is < 0 or >= 32 ||
                !double.IsFinite(asset.ClickY) || asset.ClickY is < 0 or >= 32 || !assets.TryAdd(asset.Key, asset))
                throw Invalid();
        }
        var referenced = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (role, _) in PointerRoles.All)
        {
            var slot = manifest.Profile.Get(role);
            if (slot?.Selection is not { } choice || choice.Size is < PointerPack.MinSize or > PointerPack.MaxSize ||
                slot.Speed is < AnimatedPointer.MinSpeed or > AnimatedPointer.MaxSpeed)
                throw Invalid();
            if (choice.Key is not { } key || PointerPack.Designs.Any(design => design.Key == key)) continue;
            if (!assets.ContainsKey(key) || (referenced.TryGetValue(key, out int speed) && speed != slot.Speed)) throw Invalid();
            referenced[key] = slot.Speed;
        }
        if (referenced.Count != assets.Count) throw Invalid();
    }

    static byte[] Read(ZipArchiveEntry entry, int limit)
    {
        if (entry.Length is < 1 || entry.Length > limit) throw Invalid();
        var data = new byte[(int)entry.Length];
        using var stream = entry.Open();
        stream.ReadExactly(data);
        if (stream.ReadByte() != -1) throw Invalid();
        return data;
    }

    static string UniqueName(string original, Settings settings)
    {
        var names = (settings.PointerPresets ?? []).Where(pack => pack is not null).Select(pack => pack.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        string name = original.Trim();
        string candidate = name;
        for (int index = 2; names.Contains(candidate); index++)
        {
            string suffix = $" ({index})";
            candidate = name[..Math.Min(name.Length, 48 - suffix.Length)].TrimEnd() + suffix;
        }
        return candidate;
    }

    static InvalidDataException Invalid() => new("Ce fichier n’est pas un pack de curseurs Bagdget valide.");
}
