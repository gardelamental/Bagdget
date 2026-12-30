using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace Atelier;

sealed record PointerAppRule(AppShortcut App, Guid PackId)
{
    internal static Settings Link(Settings settings, AppShortcut app, Guid packId)
    {
        if (!app.IsValid || !(settings.PointerPresets ?? []).Any(pack => pack?.Id == packId))
            throw new InvalidOperationException("Choisis une application et un pack de curseurs.");
        var rules = settings.PointerAppRules ?? [];
        return settings with { PointerAppRules = [.. rules.Where(rule => rule?.App is { } target && !target.Matches(app)), new(app, packId)] };
    }

    internal static PointerPreset? Match(Settings settings, AppShortcut? foreground)
    {
        if (!settings.PointerAutoSwitch || foreground is null) return null;
        var rules = settings.PointerAppRules ?? [];
        foreach (var rule in rules.Where(rule => rule?.App is not null).OrderByDescending(rule => rule.App.ShellId is not null))
        {
            if (!rule.App.Matches(foreground)) continue;
            var pack = settings.PointerPresets?.FirstOrDefault(candidate => candidate?.Id == rule.PackId);
            if (pack?.Profile is not null) return pack;
        }
        return null;
    }
}

sealed class PointerAutomation(Action<Settings, bool> apply)
{
    PointerPreset? applied, rejected;
    bool needsRestore;
    DateTime retryAfter;
    internal string? Error { get; private set; }
    internal bool NeedsRestore => applied is not null || needsRestore;

    internal void Update(Settings usual, AppShortcut? foreground)
    {
        var target = PointerAppRule.Match(usual, foreground);
        if (target != rejected) rejected = null;
        if (needsRestore)
        {
            if (DateTime.UtcNow < retryAfter) return;
            if (!RestoreUsual(usual)) return;
        }

        if (target == applied) { if (rejected is null) Error = null; return; }
        if (target is null) { RestoreUsual(usual); return; }
        if (target == rejected) return;
        try
        {
            apply(target.Profile.Apply(usual), true);
            applied = target;
            Error = null;
        }
        catch (Exception error) when (IsPointerError(error))
        {
            Trace.TraceWarning(error.Message);
            rejected = target;
            Error = $"Le pack « {target.Name} » n’a pas pu être appliqué.";
            RestoreUsual(usual, clearError: false);
        }
    }

    bool RestoreUsual(Settings usual, bool clearError = true)
    {
        try
        {
            apply(usual, false);
            applied = null;
            needsRestore = false;
            if (clearError && rejected is null) Error = null;
            return true;
        }
        catch (Exception error) when (IsPointerError(error))
        {
            Trace.TraceWarning(error.Message);
            Error = "Bagdget réessaie de remettre les curseurs habituels.";
            needsRestore = true;
            retryAfter = DateTime.UtcNow.AddSeconds(2);
            return false;
        }
    }

    internal static bool IsPointerError(Exception error) => error is IOException or UnauthorizedAccessException or
        InvalidOperationException or Win32Exception or NotSupportedException or System.IO.FileFormatException or COMException;
}

sealed class PointerForeground
{
    nint window;
    uint processId;
    AppShortcut? last;

    internal AppShortcut? Read()
    {
        nint foreground = GetForegroundWindow();
        uint pid = 0;
        if (foreground != 0) GetWindowThreadProcessId(foreground, out pid);
        if (window == foreground && processId == pid) return last;
        (window, processId) = (foreground, pid);
        last = Identify(foreground, pid);
        return last;
    }

    static AppShortcut? Identify(nint window, uint pid)
    {
        if (window == 0 || pid == 0 || pid == Environment.ProcessId) return null;
        try
        {
            var path = WindowAppIdentity.ExecutablePath((int)pid);
            bool hosted = AppShortcut.Identity.Equals(Path.GetFileName(path), "ApplicationFrameHost.exe");
            string? identity = WindowAppIdentity.Read(window, (int)pid, hosted);
            if (hosted) path = null;
            var app = new AppShortcut(Path.GetFileNameWithoutExtension(path) ?? identity ?? "", identity, path);
            return app.IsValid ? app : null;
        }
        catch (Exception error) when (error is COMException or InvalidOperationException or ArgumentException or Win32Exception)
        {
            return null;
        }
    }

    [DllImport("user32.dll")] static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint window, out uint pid);
}
