using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;

namespace Atelier;

/// <summary>Temporarily uses Explorer's own "Show desktop icons" command and remembers the original state.</summary>
sealed class DesktopIconPreference(string marker, Func<bool> read, Action<bool> write)
{
    internal static DesktopIconPreference ForExplorer { get; } = new(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Atelier", "icones-bureau.json"),
        ExplorerDesktopIcons.Read, ExplorerDesktopIcons.Write);

    internal void Hide()
    {
        if (!File.Exists(marker))
        {
            bool visible = read();
            Directory.CreateDirectory(Path.GetDirectoryName(marker)!);
            string temporary = marker + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(visible));
            File.Move(temporary, marker);
        }
        write(false);
    }

    internal void Restore()
    {
        if (!File.Exists(marker)) return;
        bool original = JsonSerializer.Deserialize<bool>(File.ReadAllText(marker));
        write(original);
        File.Delete(marker);
    }
}

static class ExplorerDesktopIcons
{
    const int WindowStyleIndex = -16;
    const int VisibleStyle = 0x10000000;
    const uint WindowCommand = 0x0111;
    const int ToggleDesktopIcons = 0x7402;

    internal static bool Read()
    {
        var (_, icons) = FindDesktopView();
        return IsVisible(icons);
    }

    internal static void Write(bool visible)
    {
        var (view, icons) = FindDesktopView();
        if (IsVisible(icons) == visible) return;
        if (SendMessageTimeout(view, WindowCommand, ToggleDesktopIcons, 0, 0x0002, 1000, out _) == 0)
            throw new InvalidOperationException("L’Explorateur Windows ne répond pas.");

        // Some Explorer builds replace the list view while updating its visibility.
        for (int attempt = 0; attempt < 6; attempt++)
        {
            try { if (Read() == visible) return; }
            catch (InvalidOperationException) when (attempt < 5) { }
            Thread.Sleep(20);
        }
        throw new InvalidOperationException("Impossible de modifier l’affichage des icônes du Bureau.");
    }

    static bool IsVisible(nint window) => (GetWindowLong(window, WindowStyleIndex) & VisibleStyle) != 0;

    static (nint View, nint Icons) FindDesktopView()
    {
        nint view = FindWindowEx(FindWindow("Progman", null), 0, "SHELLDLL_DefView", null);
        if (view == 0)
        {
            nint worker = 0;
            while ((worker = FindWindowEx(0, worker, "WorkerW", null)) != 0)
            {
                view = FindWindowEx(worker, 0, "SHELLDLL_DefView", null);
                if (view != 0) break;
            }
        }
        nint icons = view == 0 ? 0 : FindWindowEx(view, 0, "SysListView32", null);
        if (view == 0 || icons == 0)
            throw new InvalidOperationException("Le Bureau d’Explorer est momentanément indisponible.");
        return (view, icons);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern nint FindWindow(string windowClass, string? windowName);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern nint FindWindowEx(nint parent, nint child, string windowClass, string? windowName);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    static extern int GetWindowLong(nint window, int index);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern nint SendMessageTimeout(nint window, uint message, nint wParam, nint lParam,
        uint flags, uint milliseconds, out nuint result);
}
