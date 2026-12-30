namespace Atelier;

enum PointerRole : uint { Arrow = 32512, Link = 32649, Text = 32513, Busy = 32514 }

sealed record PointerSelection(string? Key = null, int Size = 100);

static class PointerRoles
{
    internal static readonly (PointerRole Role, string Label)[] All =
        [(PointerRole.Arrow, "Flèche normale"), (PointerRole.Link, "Liens"),
         (PointerRole.Text, "Texte"), (PointerRole.Busy, "Chargement")];

    internal static PointerSelection Get(Settings settings, PointerRole role) => role switch
    {
        PointerRole.Link => settings.LinkCursor ?? new(),
        PointerRole.Text => settings.TextCursor ?? new(),
        PointerRole.Busy => settings.BusyCursor ?? new(),
        _ => new(settings.PointerDesign, settings.PointerSize)
    };

    internal static Settings With(Settings settings, PointerRole role, PointerSelection choice) => role switch
    {
        PointerRole.Link => settings with { LinkCursor = choice },
        PointerRole.Text => settings with { TextCursor = choice },
        PointerRole.Busy => settings with { BusyCursor = choice },
        _ => settings with { PointerDesign = choice.Key, PointerSize = choice.Size }
    };
}
