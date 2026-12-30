using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Atelier;

record AppShortcut(string Name, string? ShellId, string? Executable)
{
    internal static readonly StringComparer Identity = StringComparer.OrdinalIgnoreCase;

    internal static bool IsExecutable(string? path) => path is not null &&
        Path.IsPathFullyQualified(path) && Identity.Equals(Path.GetExtension(path), ".exe") &&
        path.IndexOfAny(Path.GetInvalidPathChars()) < 0;

    static bool IsShellId(string? id) => !string.IsNullOrWhiteSpace(id) &&
        id.IndexOfAny(['"', '\\', '/', '\r', '\n', '\0']) < 0;

    internal bool IsValid => !string.IsNullOrWhiteSpace(Name) && (IsShellId(ShellId) || IsExecutable(Executable));

    internal bool Matches(AppShortcut other) =>
        IsShellId(ShellId) && IsShellId(other.ShellId) ? Identity.Equals(ShellId, other.ShellId)
            : IsExecutable(Executable) && IsExecutable(other.Executable) &&
              (AppCatalog.SameExecutable(Executable, other.Executable!) || AppCatalog.SameExecutable(other.Executable, Executable!));

    internal void Launch()
    {
        if (IsShellId(ShellId))
        {
            var target = AppCatalog.ShellPath(ShellId!);
            if (AppCatalog.CanResolve(ShellId!))
            {
                var explorer = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"));
                explorer.ArgumentList.Add(target);
                using var process = Process.Start(explorer);
                return;
            }
        }
        if (IsExecutable(Executable) && File.Exists(Executable))
        {
            using var process = Process.Start(new ProcessStartInfo(Executable!) { UseShellExecute = true });
            return;
        }
        throw new InvalidOperationException($"Windows ne trouve plus « {Name} ».");
    }
}

sealed class PinnedApps
{
    internal static PinnedApps Current { get; } = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Atelier", "epingles.json"));

    readonly string file;
    AppShortcut[] pins;

    internal PinnedApps(string file)
    {
        this.file = file;
        pins = Load(file);
    }

    internal IReadOnlyList<AppShortcut> Items => pins;
    internal event Action? Changed;

    internal bool Contains(AppShortcut app) => pins.Any(pin => pin.Matches(app));

    internal void Toggle(AppShortcut app)
    {
        if (!app.IsValid) return;
        AppShortcut[] next = Contains(app) ? pins.Where(pin => !pin.Matches(app)).ToArray() : [.. pins, app];

        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        string temporary = file + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(next));
        File.Move(temporary, file, overwrite: true);
        pins = next;
        Changed?.Invoke();
    }

    static AppShortcut[] Load(string file)
    {
        try
        {
            var items = JsonSerializer.Deserialize<AppShortcut[]>(File.ReadAllText(file));
            var valid = new List<AppShortcut>();
            foreach (var item in items ?? [])
            {
                if (item is { IsValid: true } && !valid.Any(pin => pin.Matches(item))) valid.Add(item);
            }
            return valid.ToArray();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return [];
        }
    }
}
