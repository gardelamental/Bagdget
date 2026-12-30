using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Atelier;

record AudioOutput(string Id, string Name);
record SoundState(AudioOutput[] Outputs, string? Active, float Volume, bool Muted);

static class WindowsSound
{
    static readonly Guid Enumerator = new("bcde0395-e52f-467c-8e3d-c4579291692e");
    static readonly Guid EnumeratorId = new("a95664d2-9614-4f35-a746-de8db63617e6");
    static readonly Guid VolumeId = new("5cdf2c82-841e-4546-9722-0cf74078229a");
    static readonly Guid Policy = new("870af99c-171d-4f9e-af0d-e63df40c2bc9");
    static readonly Guid PolicyId = new("f8679f50-850a-41cf-9c72-430f290290c8");

    public static SoundState Read()
    {
        using var devices = Open(Enumerator, EnumeratorId);
        HResult(devices.At<EnumOutputs>(3)(devices.Handle, 0, 1, out nint collection));
        using var outputs = new Com(collection);
        HResult(outputs.At<GetUInt>(3)(collection, out uint count));
        var result = new List<AudioOutput>();
        for (uint index = 0; index < count; index++)
        {
            HResult(outputs.At<GetIndexed>(4)(collection, index, out nint pointer));
            using var item = new Com(pointer);
            result.Add(new AudioOutput(DeviceId(item), DeviceName(item)));
        }
        if (devices.At<GetDefault>(4)(devices.Handle, 0, 1, out nint active) < 0)
            return new SoundState(result.ToArray(), null, 0, false);
        using var device = new Com(active);
        using var endpoint = Endpoint(device);
        HResult(endpoint.At<GetFloat>(9)(endpoint.Handle, out float value));
        HResult(endpoint.At<GetBool>(15)(endpoint.Handle, out int mute));
        return new SoundState(result.ToArray(), DeviceId(device), value, mute != 0);
    }

    public static void SetVolume(float volume)
    {
        using var endpoint = DefaultEndpoint();
        HResult(endpoint.At<PutFloat>(7)(endpoint.Handle, Math.Clamp(volume, 0, 1), 0));
    }

    public static void SetMute(bool muted)
    {
        using var endpoint = DefaultEndpoint();
        HResult(endpoint.At<PutBool>(14)(endpoint.Handle, muted ? 1 : 0, 0));
    }

    public static void SelectOutput(string id)
    {
        using var client = Open(Policy, PolicyId);
        HResult(client.At<SetDefault>(13)(client.Handle, id, 0));
        HResult(client.At<SetDefault>(13)(client.Handle, id, 1));
    }

    static Com DefaultEndpoint()
    {
        using var devices = Open(Enumerator, EnumeratorId);
        HResult(devices.At<GetDefault>(4)(devices.Handle, 0, 1, out nint active));
        using var device = new Com(active);
        return Endpoint(device);
    }

    static Com Endpoint(Com device)
    {
        HResult(device.At<Activate>(3)(device.Handle, in VolumeId, 23, 0, out nint endpoint));
        return new Com(endpoint);
    }

    static string DeviceId(Com device)
    {
        HResult(device.At<GetPointer>(5)(device.Handle, out nint pointer));
        try { return Marshal.PtrToStringUni(pointer) ?? ""; }
        finally { Marshal.FreeCoTaskMem(pointer); }
    }

    static string DeviceName(Com device)
    {
        if (device.At<GetIndexed>(4)(device.Handle, 0, out nint store) < 0) return "Sortie audio";
        using var properties = new Com(store);
        var key = new PropertyKey { Format = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), Id = 14 };
        if (properties.At<GetProperty>(5)(store, in key, out var value) < 0) return "Sortie audio";
        try { return value.Type == 31 ? Marshal.PtrToStringUni(value.Value) ?? "Sortie audio" : "Sortie audio"; }
        finally { PropVariantClear(ref value); }
    }

    static Com Open(Guid cls, Guid iid)
    {
        HResult(CoCreateInstance(in cls, 0, 23, in iid, out nint pointer));
        return new Com(pointer);
    }

    static void HResult(int result) => Marshal.ThrowExceptionForHR(result);
    sealed class Com(nint handle) : IDisposable
    {
        public nint Handle => handle;
        public T At<T>(int slot) where T : Delegate =>
            Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(handle), slot * IntPtr.Size));
        public void Dispose() => Marshal.Release(handle);
    }
    [StructLayout(LayoutKind.Sequential)] struct PropertyKey { public Guid Format; public uint Id; }
    [StructLayout(LayoutKind.Explicit, Size = 24)] struct Variant
    { [FieldOffset(0)] public ushort Type; [FieldOffset(8)] public nint Value; }

    delegate int EnumOutputs(nint self, int flow, uint mask, out nint result);
    delegate int GetDefault(nint self, int flow, int role, out nint result);
    delegate int GetIndexed(nint self, uint index, out nint result);
    delegate int GetUInt(nint self, out uint result);
    delegate int GetPointer(nint self, out nint result);
    delegate int Activate(nint self, in Guid iid, uint context, nint args, out nint result);
    delegate int GetFloat(nint self, out float result);
    delegate int GetBool(nint self, out int result);
    delegate int PutFloat(nint self, float value, nint context);
    delegate int PutBool(nint self, int value, nint context);
    delegate int GetProperty(nint self, in PropertyKey key, out Variant value);
    delegate int SetDefault(nint self, [MarshalAs(UnmanagedType.LPWStr)] string id, int role);
    [DllImport("ole32.dll")] static extern int CoCreateInstance(in Guid cls, nint outer, int context, in Guid iid, out nint result);
    [DllImport("ole32.dll")] static extern int PropVariantClear(ref Variant value);
}
