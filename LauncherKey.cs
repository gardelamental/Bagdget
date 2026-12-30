using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace Atelier;

sealed class LauncherKey : IDisposable
{
    const int KeyboardHook = 13;
    const uint LeftWin = 0x5B, RightWin = 0x5C;
    const uint Shift = 0x10, Control = 0x11, Alt = 0x12;
    const uint KeyReleased = 0x80, ExtendedKey = 1, KeyUp = 2;
    const ushort MenuMask = 0xE8;
    const int KeyboardInputType = 1;
    const nuint OwnInput = 0x42474431;

    readonly Dispatcher dispatcher;
    readonly Action openLauncher;
    readonly HookCallback callback;
    nint hook;
    int windowsKeys;
    bool alone;

    public LauncherKey(Dispatcher dispatcher, Action openLauncher)
    {
        this.dispatcher = dispatcher;
        this.openLauncher = openLauncher;
        callback = OnKey;
        hook = SetWindowsHookEx(KeyboardHook, callback, GetModuleHandle(null), 0);
        if (hook == 0) throw new Win32Exception(Marshal.GetLastWin32Error());
    }

    nint OnKey(int code, nint message, nint data)
    {
        if (code != 0) return CallNextHookEx(hook, code, message, data);
        var key = Marshal.PtrToStructure<KeyEvent>(data);
        if (key.ExtraInfo == OwnInput)
            return CallNextHookEx(hook, code, message, data);

        bool keyUp = (key.Flags & KeyReleased) != 0;
        bool modifiers = (key.VirtualKey is LeftWin or RightWin) && (IsDown(Shift) || IsDown(Control) || IsDown(Alt));
        if (IsStandaloneRelease(key.VirtualKey, keyUp, modifiers) && MaskStartMenu(key.VirtualKey))
        {
            dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
            {
                if (hook != 0) openLauncher();
            });
            return 1;
        }
        return CallNextHookEx(hook, code, message, data);
    }

    bool IsStandaloneRelease(uint key, bool keyUp, bool modifiers)
    {
        int side = key == LeftWin ? 1 : key == RightWin ? 2 : 0;
        if (side == 0)
        {
            if (!keyUp && windowsKeys != 0) alone = false;
            return false;
        }
        if (!keyUp)
        {
            if ((windowsKeys & side) == 0)
            {
                alone = windowsKeys == 0 && !modifiers;
                windowsKeys |= side;
            }
            return false;
        }

        bool open = alone && windowsKeys == side && !modifiers;
        windowsKeys &= ~side;
        if (windowsKeys == 0) alone = false;
        return open;
    }

    static bool MaskStartMenu(uint virtualKey)
    {
        // Keep the real Win-down state for shortcuts. For a lone release, insert a neutral
        // key pair before releasing Win, so the shell doesn't open its Start menu.
        Input[] inputs =
        [
            Keyboard(MenuMask, 0), Keyboard(MenuMask, KeyUp),
            Keyboard((ushort)virtualKey, ExtendedKey | KeyUp)
        ];
        uint inserted = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Input>());
        if (inserted == 1) SendInput(1, [inputs[1]], Marshal.SizeOf<Input>());
        return inserted == inputs.Length;
    }

    static Input Keyboard(ushort key, uint flags) => new()
    {
        Type = KeyboardInputType,
        Data = new InputData { Key = new KeyboardInput { VirtualKey = key, Flags = flags, ExtraInfo = OwnInput } }
    };

    static bool IsDown(uint key) => (GetAsyncKeyState((int)key) & 0x8000) != 0;

    public void Dispose()
    {
        if (hook == 0) return;
        UnhookWindowsHookEx(hook);
        hook = 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct KeyEvent
    {
        public uint VirtualKey, ScanCode, Flags, Time;
        public nuint ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Input
    {
        public int Type;
        public InputData Data;
    }

    [StructLayout(LayoutKind.Explicit)]
    struct InputData
    {
        [FieldOffset(0)] public KeyboardInput Key;
        [FieldOffset(0)] public MouseInput Mouse;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct KeyboardInput
    {
        public ushort VirtualKey, ScanCode;
        public uint Flags, Time;
        public nuint ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MouseInput
    {
        public int X, Y;
        public uint MouseData, Flags, Time;
        public nuint ExtraInfo;
    }

    delegate nint HookCallback(int code, nint message, nint data);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern nint GetModuleHandle(string? name);
    [DllImport("user32.dll", EntryPoint = "SetWindowsHookExW", SetLastError = true)]
    static extern nint SetWindowsHookEx(int type, HookCallback handler, nint module, uint thread);
    [DllImport("user32.dll")] static extern nint CallNextHookEx(nint hook, int code, nint message, nint data);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] static extern uint SendInput(uint count, Input[] input, int size);
}
