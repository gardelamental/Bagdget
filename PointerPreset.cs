using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Atelier;

sealed record PointerPresetSlot(PointerSelection Selection, int Speed);

sealed record PointerProfile(PointerPresetSlot Arrow, PointerPresetSlot Link, PointerPresetSlot Text, PointerPresetSlot Busy)
{
    internal static PointerProfile Capture(Settings settings)
    {
        return new(CaptureRole(PointerRole.Arrow), CaptureRole(PointerRole.Link),
            CaptureRole(PointerRole.Text), CaptureRole(PointerRole.Busy));

        PointerPresetSlot CaptureRole(PointerRole role)
        {
            var selection = PointerRoles.Get(settings, role);
            var imported = PointerLibrary.Find(settings, role);
            int speed = imported?.FromAni == true
                ? AnimatedPointer.LimitSpeed(imported.SpeedPercent) : AnimatedPointer.DefaultSpeed;
            return new(selection with { Size = Math.Clamp(selection.Size, PointerPack.MinSize, PointerPack.MaxSize) }, speed);
        }
    }

    internal PointerPresetSlot Get(PointerRole role) => role switch
    {
        PointerRole.Link => Link,
        PointerRole.Text => Text,
        PointerRole.Busy => Busy,
        _ => Arrow
    };

    internal PointerProfile RemapKeys(IReadOnlyDictionary<string, string> keys) =>
        new(Remap(Arrow, keys), Remap(Link, keys), Remap(Text, keys), Remap(Busy, keys));

    static PointerPresetSlot Remap(PointerPresetSlot slot, IReadOnlyDictionary<string, string> keys) =>
        slot.Selection.Key is { } key && keys.TryGetValue(key, out var replacement)
            ? slot with { Selection = slot.Selection with { Key = replacement } } : slot;

    internal Settings Apply(Settings settings)
    {
        var speeds = new Dictionary<string, int>();
        var imports = settings.ImportedPointers ?? [];
        foreach (var (role, label) in PointerRoles.All)
        {
            var slot = Get(role);
            if (slot?.Selection is not { } choice)
                throw new InvalidDataException($"Le rôle « {label} » est absent de ce pack.");
            if (choice.Key is string key)
            {
                var asset = imports.FirstOrDefault(item => item?.Key == key);
                if (asset is null && !PointerPack.Designs.Any(design => design.Key == key))
                    throw new InvalidDataException($"Le curseur du rôle « {label} » n’est plus dans la bibliothèque.");
                if (asset?.FromAni == true) speeds[key] = AnimatedPointer.LimitSpeed(slot.Speed);
            }
            settings = PointerRoles.With(settings, role,
                choice with { Size = Math.Clamp(choice.Size, PointerPack.MinSize, PointerPack.MaxSize) });
        }

        if (speeds.Count == 0) return settings;
        return settings with
        {
            ImportedPointers = imports.Select(item => item is not null && speeds.TryGetValue(item.Key, out int speed)
                ? item with { SpeedPercent = speed } : item!).ToArray()
        };
    }
}

sealed record PointerPreset(Guid Id, string Name, PointerProfile Profile)
{
    internal static string? NameError(Settings settings, string name, Guid? except = null)
    {
        if (string.IsNullOrWhiteSpace(name)) return "Donne un nom à ton pack.";
        if (name.Length > 48) return "Le nom du pack doit faire au maximum 48 caractères.";
        return (settings.PointerPresets ?? []).Any(pack => pack is not null && pack.Id != except &&
            string.Equals(pack.Name, name, StringComparison.OrdinalIgnoreCase))
            ? "Ce nom existe déjà. Choisis-en un autre." : null;
    }

    internal static Settings Rename(Settings settings, Guid id, string name)
    {
        name = name.Trim();
        if (NameError(settings, name, id) is { } error) throw new InvalidOperationException(error);
        return Replace(settings, id, pack => pack with { Name = name });
    }

    internal static Settings UpdateProfile(Settings settings, Guid id) =>
        Replace(settings, id, pack => pack with { Profile = PointerProfile.Capture(settings) }) with { ActivePointerPreset = id };

    internal static Settings Remove(Settings settings, Guid id) => settings with
    {
        PointerPresets = (settings.PointerPresets ?? []).Where(pack => pack is not null && pack.Id != id).ToArray(),
        PointerAppRules = settings.PointerAppRules?.Where(rule => rule is not null && rule.PackId != id).ToArray(),
        ActivePointerPreset = settings.ActivePointerPreset == id ? null : settings.ActivePointerPreset
    };

    static Settings Replace(Settings settings, Guid id, Func<PointerPreset, PointerPreset> update)
    {
        var packs = settings.PointerPresets ?? [];
        int index = Array.FindIndex(packs, pack => pack?.Id == id);
        if (index < 0) throw new InvalidOperationException("Ce pack n’est plus dans Bagdget.");
        var revised = (PointerPreset[])packs.Clone();
        revised[index] = update(packs[index]);
        return settings with { PointerPresets = revised };
    }
}
