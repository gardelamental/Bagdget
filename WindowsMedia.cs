using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;

namespace Atelier;

record PlayingTrack(string Title, string Artist, string Source, bool Playing, bool CanToggle,
    bool CanPrevious, bool CanNext, double Progress, BitmapSource? Artwork, int? DurationSeconds = null);

enum MediaCommand { Previous = 17, Toggle = 20, Next = 16 }

// Windows.Media.Control WinRT ABI. The Windows SDK projection is not needed at runtime.
sealed class WindowsMedia : IDisposable
{
    const string ManagerClass = "Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager";
    static readonly Guid ManagerFactory = new("2050c4ee-11a0-57de-aed7-c97c70338245");
    static readonly Guid AsyncInfo = new("00000036-0000-0000-c000-000000000046");
    static readonly Guid ComStream = new("0000000c-0000-0000-c000-000000000046");

    NativeObject? manager;
    (string Source, string Title, string Artist, string Album)? artworkKey;
    BitmapSource? artwork;
    DateTimeOffset artworkAttempt;
    bool disposed;

    public async Task<PlayingTrack?> ReadAsync()
    {
        if (disposed) return null;
        if (manager is null)
        {
            using var factory = ActivateManager();
            var acquired = await ReadObjectAsync(factory, 6);
            if (disposed) { acquired?.Dispose(); return null; }
            manager = acquired;
        }
        using var session = manager?.GetObject(6);
        if (session is null) { artworkKey = null; artwork = null; return null; }
        using var info = session.GetObject(9);
        using var controls = info?.GetObject(6);
        using var timeline = session.GetObject(8);
        var source = session.GetString(6);
        using var track = await ReadObjectAsync(session, 7);
        if (track is null || disposed) return null;
        var title = track.GetString(6);
        var artist = track.GetString(9);
        var key = (source, title, artist, track.GetString(10));
        var now = DateTimeOffset.UtcNow;
        if (artworkKey != key || (artwork is null && now - artworkAttempt >= TimeSpan.FromSeconds(4)))
        {
            artwork = await ReadArtworkAsync(track);
            artworkKey = key;
            artworkAttempt = now;
        }

        bool playing = info?.GetInt(7) == 4;
        double progress = 0;
        int? durationSeconds = null;
        if (timeline is not null)
        {
            long start = timeline.GetLong(6), end = timeline.GetLong(7), position = timeline.GetLong(10);
            if (playing && timeline.GetLong(11) is > 0 and var updated)
                position += Math.Max(0, DateTime.UtcNow.ToFileTimeUtc() - updated);
            if (end > start)
            {
                double length = (double)end - start;
                progress = Math.Clamp(((double)position - start) / length, 0, 1);
                double seconds = length / TimeSpan.TicksPerSecond;
                if (seconds is >= 1 and <= int.MaxValue) durationSeconds = (int)seconds;
            }
        }
        return new PlayingTrack(title, artist, DisplaySource(source), playing, controls?.GetBool(16) == true ||
            (playing ? controls?.GetBool(7) : controls?.GetBool(6)) == true,
            controls?.GetBool(13) == true, controls?.GetBool(12) == true, progress, artwork, durationSeconds);
    }

    public async Task<bool> SendAsync(MediaCommand command)
    {
        using var session = manager?.GetObject(6);
        if (session is null) return false;
        int slot = (int)command;
        if (command == MediaCommand.Toggle)
        {
            using var info = session.GetObject(9);
            using var controls = info?.GetObject(6);
            if (controls?.GetBool(16) != true) slot = info?.GetInt(7) == 4 ? 11 : 10;
        }
        using var operation = session.GetObject(slot);
        if (operation is null) return false;
        await WaitAsync(operation);
        return operation.GetBool(8);
    }

    static string DisplaySource(string id)
    {
        if (id.Contains("spotify", StringComparison.OrdinalIgnoreCase)) return "Spotify";
        if (id.Contains("deezer", StringComparison.OrdinalIgnoreCase)) return "Deezer";
        if (id.Contains("youtube", StringComparison.OrdinalIgnoreCase)) return "YouTube Music";
        if (id.Contains("applemusic", StringComparison.OrdinalIgnoreCase) || id.Contains("music.apple", StringComparison.OrdinalIgnoreCase))
            return "Apple Music";
        return "Lecture Windows";
    }

    static NativeObject ActivateManager()
    {
        Marshal.ThrowExceptionForHR(WindowsCreateString(ManagerClass, ManagerClass.Length, out nint name));
        try
        {
            Guid iid = ManagerFactory;
            Marshal.ThrowExceptionForHR(RoGetActivationFactory(name, ref iid, out nint instance));
            return new NativeObject(instance);
        }
        finally { WindowsDeleteString(name); }
    }

    static async Task<NativeObject?> ReadObjectAsync(NativeObject item, int slot)
    {
        using var operation = item.GetObject(slot);
        if (operation is null) return null;
        await WaitAsync(operation);
        return operation.GetObject(8);
    }

    static async Task WaitAsync(NativeObject operation)
    {
        using var status = operation.Query(AsyncInfo);
        for (int attempt = 0; attempt < 125; attempt++)
        {
            switch (status.GetInt(7))
            {
                case 1: return;
                case 2: throw new OperationCanceledException();
                case 3: Marshal.ThrowExceptionForHR(status.GetInt(8)); throw new InvalidOperationException();
            }
            await Task.Delay(20);
        }
        throw new TimeoutException("La session média Windows n’a pas répondu.");
    }

    static async Task<BitmapSource?> ReadArtworkAsync(NativeObject media)
    {
        try
        {
            using var reference = media.GetObject(15);
            if (reference is null) return null;
            using var randomAccess = await ReadObjectAsync(reference, 6);
            if (randomAccess is null) return null;
            Guid iid = ComStream;
            Marshal.ThrowExceptionForHR(CreateStreamOverRandomAccessStream(randomAccess.Handle, ref iid, out nint pointer));
            using var com = new NativeObject(pointer);
            var stream = (IStream)Marshal.GetObjectForIUnknown(com.Handle);
            try
            {
                using var buffer = new MemoryStream();
                var bytes = new byte[16384];
                nint count = Marshal.AllocHGlobal(sizeof(int));
                try
                {
                    int read;
                    do
                    {
                        stream.Read(bytes, bytes.Length, count);
                        read = Marshal.ReadInt32(count);
                        if (read < 0 || read > bytes.Length || buffer.Length + read > 8388608) return null;
                        buffer.Write(bytes, 0, read);
                    } while (read != 0);
                }
                finally { Marshal.FreeHGlobal(count); }
                return CoverArtwork.Decode(buffer);
            }
            finally { Marshal.ReleaseComObject(stream); }
        }
        catch (Exception error) when (error is COMException or IOException or NotSupportedException or TimeoutException or OperationCanceledException or ArgumentException or FormatException or InvalidOperationException)
        { return null; }
    }

    public void Dispose()
    {
        disposed = true;
        manager?.Dispose();
        manager = null;
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int PointerGetter(nint instance, out nint value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int IntGetter(nint instance, out int value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int LongGetter(nint instance, out long value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int BoolGetter(nint instance, out byte value);

    sealed class NativeObject(nint handle) : IDisposable
    {
        public nint Handle { get; private set; } = handle;

        T Method<T>(int slot) where T : Delegate =>
            Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(Handle), slot * IntPtr.Size));

        nint GetPointer(int slot)
        {
            Marshal.ThrowExceptionForHR(Method<PointerGetter>(slot)(Handle, out nint value));
            return value;
        }

        public NativeObject? GetObject(int slot)
        {
            var value = GetPointer(slot);
            return value == 0 ? null : new NativeObject(value);
        }

        public NativeObject Query(Guid iid)
        {
            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(Handle, in iid, out nint result));
            return new NativeObject(result);
        }

        public string GetString(int slot)
        {
            nint value = GetPointer(slot);
            if (value == 0) return "";
            try { return Marshal.PtrToStringUni(WindowsGetStringRawBuffer(value, out int length), length) ?? ""; }
            finally { WindowsDeleteString(value); }
        }

        public int GetInt(int slot)
        {
            Marshal.ThrowExceptionForHR(Method<IntGetter>(slot)(Handle, out int value));
            return value;
        }

        public long GetLong(int slot)
        {
            Marshal.ThrowExceptionForHR(Method<LongGetter>(slot)(Handle, out long value));
            return value;
        }

        public bool GetBool(int slot)
        {
            Marshal.ThrowExceptionForHR(Method<BoolGetter>(slot)(Handle, out byte value));
            return value != 0;
        }

        public void Dispose()
        {
            if (Handle == 0) return;
            Marshal.Release(Handle);
            Handle = 0;
        }
    }

    [DllImport("combase.dll", CharSet = CharSet.Unicode, ExactSpelling = true)] static extern int WindowsCreateString(string text, int length, out nint value);
    [DllImport("combase.dll")] static extern nint WindowsGetStringRawBuffer(nint value, out int length);
    [DllImport("combase.dll")] static extern int WindowsDeleteString(nint value);
    [DllImport("combase.dll")] static extern int RoGetActivationFactory(nint name, ref Guid iid, out nint factory);
    [DllImport("shcore.dll")] static extern int CreateStreamOverRandomAccessStream(nint stream, ref Guid iid, out nint result);
}
