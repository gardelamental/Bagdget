using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Xml.Linq;

namespace Atelier;

record WifiNetwork(Guid Adapter, byte[] Ssid, string Name, string Profile, uint Signal, bool Secured, bool Connected,
    bool Connectable, int Authentication, int Cipher);

static class WindowsWifi
{
    public static WifiNetwork[] Read(bool scan = false)
    {
        using var client = new Client();
        Check(WlanEnumInterfaces(client.Handle, 0, out nint interfaces));
        var result = new List<WifiNetwork>();
        try
        {
            for (int i = 0, count = Marshal.ReadInt32(interfaces); i < count; i++)
            {
                var adapter = Item<Interface>(interfaces, i).Id;
                if (scan) WlanScan(client.Handle, in adapter, 0, 0, 0);
                Check(WlanGetAvailableNetworkList(client.Handle, in adapter, 0, 0, out nint list));
                try
                {
                    for (int j = 0, available = Marshal.ReadInt32(list); j < available; j++)
                    {
                        var native = Item<Network>(list, j);
                        if (native.Ssid.Length is 0 or > 32 || native.Bss != 1) continue;
                        var bytes = native.Ssid.Bytes[..(int)native.Ssid.Length];
                        result.Add(new WifiNetwork(adapter, bytes, Encoding.UTF8.GetString(bytes), native.Profile,
                            native.Signal, native.Secure != 0, (native.Flags & 1) != 0, native.Connectable != 0,
                            native.Authentication, native.Cipher));
                    }
                }
                finally { WlanFreeMemory(list); }
            }
        }
        finally { WlanFreeMemory(interfaces); }
        return result.OrderByDescending(row => row.Connected).ThenByDescending(row => row.Profile.Length != 0)
            .ThenByDescending(row => row.Signal).DistinctBy(row => (Convert.ToHexString(row.Ssid), row.Secured)).ToArray();
    }

    public static void Connect(WifiNetwork network, string? password = null)
    {
        using var client = new Client();
        string? profile = network.Profile.Length > 0 ? network.Profile : null;
        var adapter = network.Adapter;
        if (profile is null && network.Secured)
        {
            if (network.Authentication != 7 || network.Cipher != 4 || password is null)
                throw new InvalidOperationException("Ce réseau doit être configuré dans Windows.");
            XNamespace ns = "http://www.microsoft.com/networking/WLAN/profile/v1";
            profile = network.Name;
            var xml = new XElement(ns + "WLANProfile", new XElement(ns + "name", profile),
                new XElement(ns + "SSIDConfig", new XElement(ns + "SSID", new XElement(ns + "hex", Convert.ToHexString(network.Ssid)))),
                new XElement(ns + "connectionType", "ESS"), new XElement(ns + "connectionMode", "manual"),
                new XElement(ns + "MSM", new XElement(ns + "security",
                    new XElement(ns + "authEncryption", new XElement(ns + "authentication", "WPA2PSK"),
                        new XElement(ns + "encryption", "AES"), new XElement(ns + "useOneX", "false")),
                    new XElement(ns + "sharedKey", new XElement(ns + "keyType", "passPhrase"),
                        new XElement(ns + "protected", "false"), new XElement(ns + "keyMaterial", password)))));
            Check(WlanSetProfile(client.Handle, in adapter, 2, xml.ToString(SaveOptions.DisableFormatting), null, false, 0, out _));
        }
        var parameters = new Connection { Mode = profile is null ? 3 : 0, Profile = profile, Bss = 1 };
        nint buffer = 0;
        try
        {
            if (profile is null)
            {
                var ssid = new Ssid { Length = (uint)network.Ssid.Length, Bytes = new byte[32] };
                network.Ssid.CopyTo(ssid.Bytes, 0);
                buffer = Marshal.AllocHGlobal(Marshal.SizeOf<Ssid>());
                Marshal.StructureToPtr(ssid, buffer, false);
                parameters.Ssid = buffer;
            }
            Check(WlanConnect(client.Handle, in adapter, in parameters, 0));
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    public static void Disconnect(Guid adapter)
    {
        using var client = new Client();
        Check(WlanDisconnect(client.Handle, in adapter, 0));
    }

    static T Item<T>(nint list, int index) where T : struct => Marshal.PtrToStructure<T>(list + 8 + index * Marshal.SizeOf<T>());
    static void Check(uint code) { if (code != 0) throw new Win32Exception((int)code); }
    sealed class Client : IDisposable
    {
        public nint Handle { get; }
        public Client() { Check(WlanOpenHandle(2, 0, out _, out nint result)); Handle = result; }
        public void Dispose() => WlanCloseHandle(Handle, 0);
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Interface { public Guid Id; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Name; public int State; }
    [StructLayout(LayoutKind.Sequential)] struct Ssid
    { public uint Length; [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)] public byte[] Bytes; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Network
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Profile;
        public Ssid Ssid;
        public int Bss;
        public uint BssidCount;
        public int Connectable;
        public uint Reason, PhyCount;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)] public int[] PhyTypes;
        public int MorePhy;
        public uint Signal;
        public int Secure, Authentication, Cipher;
        public uint Flags, Reserved;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct Connection
    { public int Mode; public string? Profile; public nint Ssid, Bssids; public int Bss; public uint Flags; }
    [DllImport("wlanapi.dll")] static extern uint WlanOpenHandle(uint version, nint reserved, out uint negotiated, out nint handle);
    [DllImport("wlanapi.dll")] static extern uint WlanCloseHandle(nint handle, nint reserved);
    [DllImport("wlanapi.dll")] static extern uint WlanEnumInterfaces(nint handle, nint reserved, out nint interfaces);
    [DllImport("wlanapi.dll")] static extern uint WlanGetAvailableNetworkList(nint handle, in Guid adapter, uint flags, nint reserved, out nint networks);
    [DllImport("wlanapi.dll")] static extern uint WlanScan(nint handle, in Guid adapter, nint ssid, nint data, nint reserved);
    [DllImport("wlanapi.dll")] static extern uint WlanDisconnect(nint handle, in Guid adapter, nint reserved);
    [DllImport("wlanapi.dll")] static extern uint WlanConnect(nint handle, in Guid adapter, in Connection connection, nint reserved);
    [DllImport("wlanapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern uint WlanSetProfile(nint handle, in Guid adapter, uint flags, string xml, string? security, bool overwrite, nint reserved, out uint reason);
    [DllImport("wlanapi.dll")] static extern void WlanFreeMemory(nint address);
}
