using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace Atelier;

record CatalogApp(AppShortcut Shortcut, BitmapSource? Icon);

static class AppCatalog
{
    static Task<CatalogApp[]>? loading;

    internal static async Task<CatalogApp[]> GetApps()
    {
        var task = loading ??= LoadApps();
        try { return await task; }
        catch
        {
            if (loading == task) loading = null;
            throw;
        }
    }

    internal static CatalogApp? Find(string? shellId, string? executable)
    {
        if (loading is not { IsCompletedSuccessfully: true } task) return null;
        var comparer = AppShortcut.Identity;
        var exact = shellId is null ? null : task.Result.FirstOrDefault(app => comparer.Equals(app.Shortcut.ShellId, shellId));
        if (exact is not null || executable is null) return exact;

        // Several registered apps can share one executable. Only use the path when it identifies a single entry.
        var candidates = task.Result.Where(app => SameExecutable(app.Shortcut.Executable, executable)).Take(2).ToArray();
        return candidates.Length == 1 ? candidates[0] : null;
    }

    internal static bool SameExecutable(string? target, string path)
    {
        if (target is null) return false;
        if (AppShortcut.Identity.Equals(target, path)) return true;

        // Squirrel launches the window from app-<version> using the executable registered one level above.
        if (!AppShortcut.Identity.Equals(Path.GetFileName(target), Path.GetFileName(path))) return false;
        var directory = Path.GetDirectoryName(path);
        if (directory is null || !Path.GetFileName(directory).StartsWith("app-", StringComparison.OrdinalIgnoreCase)) return false;
        return AppShortcut.Identity.Equals(Path.GetDirectoryName(target), Path.GetDirectoryName(directory));
    }

    static Task<CatalogApp[]> LoadApps()
    {
        var result = new TaskCompletionSource<CatalogApp[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!)!;
                var list = new List<CatalogApp>();
                foreach (dynamic item in shell.NameSpace("shell:AppsFolder").Items())
                {
                    string id = item.Path;
                    string? path = ReadTarget((object)item);
                    var shortcut = new AppShortcut((string)item.Name, id, path);
                    if (shortcut.IsValid) list.Add(new CatalogApp(shortcut, Icon(id)));
                }
                result.SetResult(list.OrderBy(a => a.Shortcut.Name, StringComparer.CurrentCultureIgnoreCase).ToArray());
            }
            catch (Exception error) { result.SetException(error); }
        }) { IsBackground = true, Name = "Bagdget — catalogue Windows" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return result.Task;

        static string? ReadTarget(dynamic item)
        {
            try
            {
                string? value = item.ExtendedProperty("System.Link.TargetParsingPath") as string;
                return AppShortcut.IsExecutable(value) ? value : null;
            }
            catch (COMException) { return null; }
        }
    }

    internal static string ShellPath(string id) => "shell:AppsFolder\\" + id;

    internal static bool CanResolve(string id)
    {
        if (SHParseDisplayName(ShellPath(id), 0, out nint pidl, 0, out _) != 0) return false;
        Marshal.FreeCoTaskMem(pidl);
        return true;
    }

    internal static BitmapSource? Icon(string? id)
    {
        if (id is null || SHParseDisplayName(ShellPath(id), 0, out nint pidl, 0, out _) != 0) return null;
        try
        {
            var info = new FileInfo();
            SHGetFileInfo(pidl, 0, ref info, Marshal.SizeOf<FileInfo>(), 0x108);
            if (info.icon == 0) return null;
            try
            {
                var image = Imaging.CreateBitmapSourceFromHIcon(info.icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                image.Freeze();
                return image;
            }
            finally { DestroyIcon(info.icon); }
        }
        finally { Marshal.FreeCoTaskMem(pidl); }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct FileInfo
    {
        public nint icon; public int index; public uint attributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string type;
    }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHParseDisplayName(string name, nint ctx, out nint pidl, uint mask, out uint attributes);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern nint SHGetFileInfo(nint pidl, uint attr, ref FileInfo info, int size, uint flags);
    [DllImport("user32.dll")] static extern bool DestroyIcon(nint icon);
}
