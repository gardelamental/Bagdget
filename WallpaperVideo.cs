using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Atelier;

// Windows Runtime media interfaces. Use the same native ABI as the music widget.
static class WallpaperVideo
{
    const string EncodingProfile = "Windows.Media.MediaProperties.MediaEncodingProfile";
    const string Transcoder = "Windows.Media.Transcoding.MediaTranscoder";
    static readonly Guid ProfileStatics = new("197f352c-2ede-4a45-a896-817a4854f8fe");
    static readonly Guid ActivationFactory = new("00000035-0000-0000-c000-000000000046");
    static readonly Guid AsyncInfo = new("00000036-0000-0000-c000-000000000046");
    static readonly Guid RandomAccessStream = new("905a0fe1-bc53-11df-8c49-001e4fc686da");
    public const int FramesPerSecond = 30;

    public static async Task Encode(string sourcePath, string destination, string posterPath, CancellationToken token)
    {
        using (File.Create(destination)) { }
        await Transcode(sourcePath, destination, token);
        token.ThrowIfCancellationRequested();
        await Task.Run(() => WallpaperPoster.Save(destination, posterPath), token);
    }

    static async Task Transcode(string sourcePath, string destination, CancellationToken token)
    {
        using var metadataStream = OpenStream(sourcePath, 0);
        using var profiles = Factory(EncodingProfile, ProfileStatics);
        using var readProfile = profiles.Invoke<PtrResult>("Inspecter la vidéo", 12, metadataStream.Handle);
        using var original = await Result(readProfile, token);
        using var originalVideo = original.Get(9) ?? throw new InvalidDataException("Le fichier ne contient aucune piste vidéo.");
        using var profile = profiles.Invoke<IntResult>("Préparer le format MP4", 9, 1); // HD1080p H.264
        profile.Set(6, IntPtr.Zero); // Aucun flux audio.
        using var video = profile.Get(9) ?? throw new InvalidOperationException("Profil vidéo Windows indisponible.");
        var (width, height) = OutputSize(originalVideo.Int(9), originalVideo.Int(11));
        video.SetInt(8, width);
        video.SetInt(10, height);
        video.SetInt(6, Math.Clamp(width * height * 3, 800_000, 6_000_000));
        using (var rate = video.Get(12)!)
        {
            rate.SetInt(6, FramesPerSecond);
            rate.SetInt(8, 1);
        }
        using (var ratio = originalVideo.Get(13))
        using (var targetRatio = video.Get(13))
        {
            if (ratio is not null && targetRatio is not null && ratio.Int(7) > 0 && ratio.Int(9) > 0)
            {
                targetRatio.SetInt(6, ratio.Int(7));
                targetRatio.SetInt(8, ratio.Int(9));
            }
        }

        using var encoder = Activate(Transcoder);
        using var source = OpenStream(sourcePath, 0);
        using var target = OpenStream(destination, 1);
        encoder.SetBool(10, true); // Force réencodage, même si le fichier est déjà en H.264.
        using var prepare = encoder.Prepare(source.Handle, target.Handle, profile.Handle);
        using var job = await Result(prepare, token);
        if (!job.Bool(6)) throw new InvalidDataException("Windows ne peut pas convertir ce format vidéo. Essaie un MP4 H.264.");
        using var operation = job.Get(8)!;
        await Wait(operation, token);
        operation.Run(10); // IAsyncActionWithProgress<double>.GetResults
    }

    internal static (int Width, int Height) OutputSize(int width, int height)
    {
        if (width <= 0 || height <= 0) throw new InvalidDataException("Dimensions vidéo invalides.");
        double scale = Math.Min(1, Math.Min((width >= height ? 1920d : 1080d) / width,
            (width >= height ? 1080d : 1920d) / height));
        return (Math.Max(2, (int)(width * scale) & ~1), Math.Max(2, (int)(height * scale) & ~1));
    }

    static Abi OpenStream(string path, uint access)
    {
        Guid iid = RandomAccessStream;
        Marshal.ThrowExceptionForHR(CreateRandomAccessStreamOnFile(path, access, ref iid, out nint stream));
        return new Abi(stream);
    }

    static Abi Activate(string name)
    {
        using var factory = Factory(name, ActivationFactory);
        return factory.Get(6) ?? throw new InvalidOperationException("Composant vidéo Windows indisponible.");
    }

    static Abi Factory(string type, Guid iid)
    {
        using var name = new HString(type);
        Marshal.ThrowExceptionForHR(RoGetActivationFactory(name.Handle, ref iid, out nint pointer));
        return new Abi(pointer);
    }

    static async Task<Abi> Result(Abi operation, CancellationToken token)
    {
        await Wait(operation, token);
        return operation.Get(8) ?? throw new InvalidDataException("Windows n’a pas renvoyé de vidéo.");
    }

    static async Task Wait(Abi operation, CancellationToken token)
    {
        using var info = operation.Query(AsyncInfo);
        while (true)
        {
            if (token.IsCancellationRequested)
            {
                info.Run(9); // Cancel
                token.ThrowIfCancellationRequested();
            }
            switch (info.Int(7))
            {
                case 1: return;
                case 2: throw new OperationCanceledException();
                case 3: Marshal.ThrowExceptionForHR(info.Int(8)); throw new InvalidOperationException("Conversion interrompue.");
            }
            await Task.Delay(150);
        }
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetPointer(nint self, out nint value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetInt(nint self, out int value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetBool(nint self, out byte value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int SetPointer(nint self, nint value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int SetInteger(nint self, int value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int SetBoolean(nint self, byte value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int RunMethod(nint self);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int PtrResult(nint self, nint parameter, out nint value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int IntResult(nint self, int parameter, out nint value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int PrepareMethod(nint self, nint from, nint to, nint profile, out nint value);

    sealed class Abi(nint handle) : IDisposable
    {
        public nint Handle => handle;
        T Method<T>(int slot) where T : Delegate =>
            Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(handle), slot * IntPtr.Size));
        public Abi Query(Guid iid)
        {
            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(handle, in iid, out nint pointer));
            return new Abi(pointer);
        }
        public Abi? Get(int slot)
        {
            Marshal.ThrowExceptionForHR(Method<GetPointer>(slot)(handle, out nint result));
            return result == 0 ? null : new Abi(result);
        }
        public int Int(int slot)
        {
            Marshal.ThrowExceptionForHR(Method<GetInt>(slot)(handle, out int result));
            return result;
        }
        public bool Bool(int slot)
        {
            Marshal.ThrowExceptionForHR(Method<GetBool>(slot)(handle, out byte result));
            return result != 0;
        }
        public void Set(int slot, nint value) => Marshal.ThrowExceptionForHR(Method<SetPointer>(slot)(handle, value));
        public void SetInt(int slot, int value) => Marshal.ThrowExceptionForHR(Method<SetInteger>(slot)(handle, value));
        public void SetBool(int slot, bool value) => Marshal.ThrowExceptionForHR(Method<SetBoolean>(slot)(handle, value ? (byte)1 : (byte)0));
        public void Run(int slot) => Marshal.ThrowExceptionForHR(Method<RunMethod>(slot)(handle));
        public Abi Invoke<T>(string message, int slot, nint parameter) where T : Delegate
        {
            nint result;
            int hr = Method<T>(slot) switch
            {
                PtrResult method => method(handle, parameter, out result),
                IntResult method => method(handle, (int)parameter, out result),
                _ => throw new ArgumentException(message)
            };
            Marshal.ThrowExceptionForHR(hr);
            return result != 0 ? new Abi(result) : throw new InvalidOperationException(message);
        }
        public Abi Prepare(nint from, nint to, nint profile)
        {
            Marshal.ThrowExceptionForHR(Method<PrepareMethod>(20)(handle, from, to, profile, out nint result));
            return new Abi(result);
        }
        public void Dispose() => Marshal.Release(handle);
    }

    sealed class HString : IDisposable
    {
        public HString(string text)
        {
            Marshal.ThrowExceptionForHR(WindowsCreateString(text, text.Length, out nint handle));
            Handle = handle;
        }
        public nint Handle { get; }
        public void Dispose() => WindowsDeleteString(Handle);
    }

    [DllImport("combase.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int WindowsCreateString(string text, int length, out nint handle);
    [DllImport("combase.dll")] static extern int WindowsDeleteString(nint handle);
    [DllImport("combase.dll")] static extern int RoGetActivationFactory(nint name, ref Guid iid, out nint factory);
    [DllImport("shcore.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int CreateRandomAccessStreamOnFile(string path, uint access, ref Guid iid, out nint result);
}
