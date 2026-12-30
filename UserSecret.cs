using System;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Atelier;

// Windows DPAPI binds the refresh token to the current Windows user.
static class UserSecret
{
    internal static byte[] Protect(byte[] bytes) => Convert(bytes, true);
    internal static byte[] Unprotect(byte[] bytes) => Convert(bytes, false);

    static byte[] Convert(byte[] bytes, bool protect)
    {
        if (bytes.Length == 0) throw new CryptographicException("Jeton vide.");
        var input = new Blob { Count = bytes.Length, Pointer = Marshal.AllocHGlobal(bytes.Length) };
        Blob output = default;
        try
        {
            Marshal.Copy(bytes, 0, input.Pointer, bytes.Length);
            const int noUi = 1;
            bool ok = protect ? CryptProtectData(ref input, null, 0, 0, 0, noUi, out output)
                : CryptUnprotectData(ref input, 0, 0, 0, 0, noUi, out output);
            if (!ok) throw new CryptographicException(Marshal.GetLastWin32Error());
            var result = new byte[output.Count];
            Marshal.Copy(output.Pointer, result, 0, result.Length);
            return result;
        }
        finally
        {
            Marshal.Copy(new byte[input.Count], 0, input.Pointer, input.Count);
            Marshal.FreeHGlobal(input.Pointer);
            if (output.Pointer != 0)
            {
                if (!protect) Marshal.Copy(new byte[output.Count], 0, output.Pointer, output.Count);
                LocalFree(output.Pointer);
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Blob { public int Count; public nint Pointer; }

    [DllImport("crypt32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool CryptProtectData(ref Blob input, string? description, nint entropy, nint reserved,
        nint prompt, int flags, out Blob output);

    [DllImport("crypt32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool CryptUnprotectData(ref Blob input, nint description, nint entropy, nint reserved, nint prompt,
        int flags, out Blob output);

    [DllImport("kernel32.dll")]
    static extern nint LocalFree(nint pointer);
}
