using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Atelier;

// Reads one uncompressed video frame. No decoder or drawing surface is kept alive afterwards.
static class WallpaperPoster
{
    const uint FirstVideoStream = 0xFFFFFFFC;
    const uint AllStreams = 0xFFFFFFFE;
    static readonly Guid VideoProcessing = new("fb394f3d-ccf1-42ee-bbb3-f9b845d5681d");
    static readonly Guid MajorType = new("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");
    static readonly Guid Subtype = new("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
    static readonly Guid Video = new("73646976-0000-0010-8000-00aa00389b71");
    static readonly Guid Rgb32 = new("00000016-0000-0010-8000-00aa00389b71");
    static readonly Guid FrameSize = new("1652c33d-d6b2-4012-b834-72030849a37d");
    static readonly Guid DefaultStride = new("644b4e48-1e02-4516-b0eb-c01ca9d49ac6");

    public static void Save(string videoPath, string imagePath)
    {
        Marshal.ThrowExceptionForHR(MFStartup(0x00020070, 0));
        try
        {
            var bitmap = Read(videoPath);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var destination = File.Create(imagePath);
            encoder.Save(destination);
        }
        finally { MFShutdown(); }
    }

    static BitmapSource Read(string file)
    {
        Marshal.ThrowExceptionForHR(MFCreateAttributes(out nint properties, 1));
        using var attributes = new Com(properties);
        Marshal.ThrowExceptionForHR(attributes.Method<SetUInt>(21)(properties, in VideoProcessing, 1));
        Marshal.ThrowExceptionForHR(MFCreateSourceReaderFromURL(file, properties, out nint pointer));
        using var reader = new Com(pointer);

        Marshal.ThrowExceptionForHR(reader.Method<SelectStream>(4)(pointer, AllStreams, false));
        Marshal.ThrowExceptionForHR(reader.Method<SelectStream>(4)(pointer, FirstVideoStream, true));
        Marshal.ThrowExceptionForHR(MFCreateMediaType(out nint desired));
        using var format = new Com(desired);
        Marshal.ThrowExceptionForHR(format.Method<SetGuid>(24)(desired, in MajorType, in Video));
        Marshal.ThrowExceptionForHR(format.Method<SetGuid>(24)(desired, in Subtype, in Rgb32));
        Marshal.ThrowExceptionForHR(reader.Method<SetMediaType>(7)(pointer, FirstVideoStream, 0, desired));
        Marshal.ThrowExceptionForHR(reader.Method<GetMediaType>(6)(pointer, FirstVideoStream, out nint current));
        using var negotiated = new Com(current);
        Marshal.ThrowExceptionForHR(negotiated.Method<GetULong>(8)(current, in FrameSize, out ulong size));
        int width = (int)(size >> 32), height = (int)size;
        if (width <= 0 || height <= 0 || width > 1920 || height > 1920)
            throw new InvalidDataException("Dimensions de l’image fixe invalides.");
        int stride = width * 4;
        int nativeStride = negotiated.Method<GetInt>(7)(current, in DefaultStride, out int declared) == 0 ? declared : stride;
        if (nativeStride == int.MinValue || Math.Abs(nativeStride) < stride)
            throw new InvalidDataException("Le format de l’image fixe est invalide.");

        for (int attempt = 0; attempt < 120; attempt++)
        {
            Marshal.ThrowExceptionForHR(reader.Method<ReadSample>(9)(pointer, FirstVideoStream, 0, out _, out uint flags,
                out _, out nint result));
            if (result != 0)
            {
                using var sample = new Com(result);
                Marshal.ThrowExceptionForHR(sample.Method<GetBuffer>(41)(result, out nint bufferPtr));
                using var buffer = new Com(bufferPtr);
                Marshal.ThrowExceptionForHR(buffer.Method<LockBuffer>(3)(bufferPtr, out nint start, out _, out uint length));
                try
                {
                    if ((long)Math.Abs(nativeStride) * height > length)
                        throw new InvalidDataException("Image fixe incomplète.");
                    byte[] pixels = new byte[stride * height];
                    for (int row = 0; row < height; row++)
                    {
                        int inputRow = nativeStride < 0 ? height - 1 - row : row;
                        Marshal.Copy(start + inputRow * Math.Abs(nativeStride), pixels, row * stride, stride);
                    }
                    return BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, pixels, stride);
                }
                finally { buffer.Method<UnlockBuffer>(4)(bufferPtr); }
            }
            if ((flags & 3) != 0) break;
        }
        throw new InvalidDataException("Aucune image lisible dans la vidéo.");
    }

    sealed class Com(nint pointer) : IDisposable
    {
        public T Method<T>(int slot) where T : Delegate =>
            Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(pointer), slot * IntPtr.Size));
        public void Dispose() => Marshal.Release(pointer);
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int SetUInt(nint self, in Guid key, uint value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int SetGuid(nint self, in Guid key, in Guid value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetInt(nint self, in Guid key, out int value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetULong(nint self, in Guid key, out ulong value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int SelectStream(nint self, uint stream, [MarshalAs(UnmanagedType.Bool)] bool enabled);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetMediaType(nint self, uint stream, out nint type);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int SetMediaType(nint self, uint stream, nint reserved, nint type);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int ReadSample(nint self, uint stream, uint control, out uint actual,
        out uint flags, out long time, out nint sample);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetBuffer(nint self, out nint buffer);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int LockBuffer(nint self, out nint data, out uint maximum, out uint length);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int UnlockBuffer(nint self);
    [DllImport("mfplat.dll")] static extern int MFStartup(int version, int flags);
    [DllImport("mfplat.dll")] static extern int MFShutdown();
    [DllImport("mfplat.dll")] static extern int MFCreateAttributes(out nint attributes, uint initialSize);
    [DllImport("mfplat.dll")] static extern int MFCreateMediaType(out nint type);
    [DllImport("mfreadwrite.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int MFCreateSourceReaderFromURL(string file, nint attributes, out nint reader);
}
