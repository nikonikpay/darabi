using System.Runtime.InteropServices; using System.Text;
namespace Mazesta.Tray.Wallpaper;

internal static class Native
{
    public const int WS_CHILD = 0x40000000, WS_VISIBLE = 0x10000000, WS_CLIPCHILDREN = 0x02000000, WS_EX_LAYERED = 0x00080000, WS_EX_NOACTIVATE = 0x08000000, WS_EX_TRANSPARENT = 0x20;
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] public struct PAINTSTRUCT { public nint Hdc; public int Erase, Left, Top, Right, Bottom, Restore, IncUpdate; [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)] public byte[] Reserved; }
    public delegate bool EnumProc(nint hwnd, nint l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern nint FindWindow(string cls, string? title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern nint FindWindowEx(nint parent, nint after, string cls, string? title);
    [DllImport("user32.dll")] public static extern nint SendMessageTimeout(nint h, uint msg, nint w, nint l, uint flags, uint ms, out nint result);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc proc, nint l);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(nint h);
    [DllImport("user32.dll")] public static extern bool IsIconic(nint h);
    [DllImport("user32.dll")] public static extern bool IsZoomed(nint h);
    [DllImport("user32.dll")] public static extern bool IsWindow(nint h);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(nint h, out RECT r);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(nint h, StringBuilder s, int n);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] public static extern nint GetWindowLong(nint h, int index);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(nint h, nint after, int x, int y, int w, int height, uint flags);
    [DllImport("user32.dll")] public static extern nint GetWindow(nint h, uint relation);
    [DllImport("user32.dll")] public static extern bool UpdateWindow(nint h);
    [DllImport("user32.dll")] public static extern bool ScreenToClient(nint h, ref POINT p);
    [DllImport("user32.dll")] public static extern bool SetLayeredWindowAttributes(nint h, uint key, byte alpha, uint flags);
    [DllImport("user32.dll")] public static extern bool InvalidateRect(nint h, nint rect, bool erase);
    [DllImport("user32.dll")] public static extern nint BeginPaint(nint h, out PAINTSTRUCT ps);
    [DllImport("user32.dll")] public static extern bool EndPaint(nint h, ref PAINTSTRUCT ps);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern uint RegisterWindowMessage(string name);
    [DllImport("user32.dll")] public static extern nint RegisterPowerSettingNotification(nint h, ref Guid setting, int flags);
    [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(nint h, int attribute, out int value, int size);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern nint OpenEvent(uint access, bool inherit, string name);
    [DllImport("kernel32.dll")] private static extern uint WaitForSingleObject(nint handle, uint ms);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(nint handle);

    public static string ClassOf(nint h) { var s = new StringBuilder(64); _ = GetClassName(h, s, s.Capacity); return s.ToString(); }

    /// <summary>Whether another process's event is set. Only the right to wait on it is asked for: it belongs to an elevated process.</summary>
    public static bool IsSet(string name)
    {
        const uint SYNCHRONIZE = 0x00100000;
        nint e = OpenEvent(SYNCHRONIZE, false, name);
        if (e == 0) return false;
        try { return WaitForSingleObject(e, 0) == 0; } finally { CloseHandle(e); }
    }
}
