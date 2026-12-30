using System;
using System.Runtime.InteropServices;
using System.Text;

namespace Atelier;

static class WindowAppIdentity
{
    static readonly Guid PropertyStoreId = new("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99");
    static readonly PropertyKey AppId = new() { Format = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), Id = 5 };
    const int StringPointer = 31;

    internal static string? Read(nint window, int processId, bool hosted = false)
    {
        var id = ReadWindow(window) ?? ReadProcess(processId);
        if (id is not null || !hosted) return id;
        EnumChildWindows(window, (child, _) =>
        {
            GetWindowThreadProcessId(child, out int owner);
            if (owner == processId) return true;
            id = ReadProcess(owner);
            return id is null;
        }, 0);
        return id;
    }

    static string? ReadWindow(nint window)
    {
        var iid = PropertyStoreId;
        if (SHGetPropertyStoreForWindow(window, in iid, out var store) < 0 || store is null) return null;
        try
        {
            var key = AppId;
            int result = store.GetValue(in key, out var value);
            try
            {
                return result >= 0 && value.Kind == StringPointer && value.Pointer != 0
                    ? Marshal.PtrToStringUni(value.Pointer) : null;
            }
            finally { PropVariantClear(ref value); }
        }
        finally { Marshal.ReleaseComObject(store); }
    }

    static string? ReadProcess(int processId)
    {
        nint process = OpenProcess(0x1000, false, processId);
        if (process == 0) return null;
        try
        {
            int length = 256;
            var text = new StringBuilder(length);
            return GetApplicationUserModelId(process, ref length, text) == 0 ? text.ToString() : null;
        }
        finally { CloseHandle(process); }
    }

    internal static string? ExecutablePath(int processId)
    {
        nint process = OpenProcess(0x1000, false, processId);
        if (process == 0) return null;
        try
        {
            var path = new StringBuilder(1024);
            int size = path.Capacity;
            if (QueryFullProcessImageName(process, 0, path, ref size)) return path.ToString();
            if (Marshal.GetLastWin32Error() != 122) return null;
            path.EnsureCapacity(32768);
            size = path.Capacity;
            return QueryFullProcessImageName(process, 0, path, ref size) ? path.ToString() : null;
        }
        finally { CloseHandle(process); }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PropertyKey
    {
        public Guid Format;
        public uint Id;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Variant
    {
        public ushort Kind, Reserved1, Reserved2, Reserved3;
        public nint Pointer, Tail;
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint index, out PropertyKey key);
        [PreserveSig] int GetValue(in PropertyKey key, out Variant value);
    }

    delegate bool ChildCallback(nint child, nint value);
    [DllImport("shell32.dll")] static extern int SHGetPropertyStoreForWindow(nint window, in Guid iid, out IPropertyStore? store);
    [DllImport("ole32.dll")] static extern int PropVariantClear(ref Variant value);
    [DllImport("kernel32.dll")] static extern nint OpenProcess(uint access, bool inherit, int id);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(nint handle);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int GetApplicationUserModelId(nint process, ref int length, StringBuilder id);
    [DllImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool QueryFullProcessImageName(nint process, uint flags, StringBuilder path, ref int size);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(nint window, ChildCallback callback, nint value);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint window, out int id);
}
