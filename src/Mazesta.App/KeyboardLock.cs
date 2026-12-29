using System.Runtime.InteropServices; using Mazesta.Core.Input;
namespace Mazesta.App;

/// <summary>
/// Holds the keyboard for the key test: while it is on and the app's window is in front, a key goes to the test and no further, so the Windows key opens no Start menu and
/// Alt+Tab, Print Screen, the volume keys or another program's shortcut do nothing. A low-level keyboard hook, put in only for the test and on the UI thread (it needs that
/// thread's message loop, and does next to nothing per key). Out of its reach: Ctrl+Alt+Del, and the Fn keys a laptop's own firmware or service acts on.
/// </summary>
internal sealed class KeyboardLock(Func<bool> inFront, Action<string, bool> key) : IDisposable
{
    private const int LowLevelKeyboard = 13;
    private IntPtr _hook; private HookProc? _proc;   // the delegate is kept as long as the hook is in: Windows calls into it
    // The keys Windows holds as down (they were down before the lock, or went down while another window was in front). Their repeats and release
    // still go to Windows, or it would keep them down for ever; the test's own keys never get there.
    private readonly HashSet<uint> _windows = [];

    public bool On => _hook != IntPtr.Zero;

    public bool Start()
    {
        if (On) return true;
        _windows.Clear(); _proc = Hook;
        for (uint vk = 8; vk < 255; vk++) if ((GetAsyncKeyState((int)vk) & 0x8000) != 0) _windows.Add(vk);   // from 8: below it are the mouse buttons
        _hook = SetWindowsHookEx(LowLevelKeyboard, _proc, GetModuleHandle(null), 0);
        return On;
    }

    public void Stop() { if (!On) return; UnhookWindowsHookEx(_hook); _hook = IntPtr.Zero; }

    public void Dispose() => Stop();

    private IntPtr Hook(int code, IntPtr message, IntPtr data)
    {
        if (code >= 0)
        {
            var k = Marshal.PtrToStructure<KeyData>(data);
            bool down = (k.Flags & 0x80) == 0, extended = (k.Flags & 1) != 0;
            bool front = inFront(), windows = _windows.Contains(k.Vk);
            if (front && KeyCodes.Of(k.Vk, k.Scan, extended) is { } name) key(name, down);
            if (front && !windows) return 1;
            if (down) _windows.Add(k.Vk); else _windows.Remove(k.Vk);
        }
        return CallNextHookEx(_hook, code, message, data);
    }

    private delegate IntPtr HookProc(int code, IntPtr message, IntPtr data);
    [StructLayout(LayoutKind.Sequential)] private struct KeyData { public uint Vk, Scan, Flags, Time; public IntPtr Extra; }
    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr module, uint thread);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string? name);
}
