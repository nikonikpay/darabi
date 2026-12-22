using System.ComponentModel; using System.Diagnostics; using System.Drawing; using System.Drawing.Imaging; using System.IO; using System.Runtime.InteropServices; using System.Threading;
using Mazesta.Core.Tray; using Mazesta.Core.Wallpaper; using Mazesta.Persistence;
using Microsoft.Extensions.Logging; using Microsoft.Win32;
namespace Mazesta.App;

/// <summary>
/// The app's side of the live wallpaper: starts the tray's exe as the wallpaper process <i>without</i> the app's administrator rights (it plays
/// the user's own files), tells it to re-read its settings, and keeps its start-with-Windows entry in step with the switch.
/// </summary>
internal static class WallpaperControl
{
    public static string Exe => Path.Combine(AppContext.BaseDirectory, OverlaySignals.TrayProcess + ".exe");

    public static bool Running()
    {
        if (!Mutex.TryOpenExisting(WallpaperSignals.Running, out var m)) return false;
        m.Dispose(); return true;
    }

    /// <summary>Makes what runs match the settings. Returns why it could not, or null.</summary>
    public static string? Apply(AppPaths paths, WallpaperSettings settings, ILogger log)
    {
        try
        {
            RegisterAtLogon(paths, settings.Enabled);
            if (Running())
            {
                if (EventWaitHandle.TryOpenExisting(WallpaperSignals.Reload, out var reload)) using (reload) reload.Set();
                return null;
            }
            if (!settings.Enabled) return null;
            if (!File.Exists(Exe)) return "no-exe";
            Unelevated.Start(Exe, WallpaperSignals.Argument);
            return null;
        }
        catch (Exception e) when (e is Win32Exception or IOException or UnauthorizedAccessException or System.Security.SecurityException or InvalidOperationException)
        {
            log.LogWarning(e, "The wallpaper process could not be started or told");
            return e.Message;
        }
    }

    public static void Next() { if (EventWaitHandle.TryOpenExisting(WallpaperSignals.Next, out var next)) using (next) next.Set(); }

    // The user's own Run key (no rights needed to start it). A copy on a removable or flash drive is not registered: its path would not be there.
    private static void RegisterAtLogon(AppPaths paths, bool on)
    {
        using var run = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
        if (on && !paths.Flash && File.Exists(Exe) && new DriveInfo(Path.GetPathRoot(Exe)!).DriveType == DriveType.Fixed) run.SetValue(WallpaperSignals.RunValue, $"\"{Exe}\" {WallpaperSignals.Argument}");
        else if (!on) run.DeleteValue(WallpaperSignals.RunValue, false);
    }

    /// <summary>A small picture of a file as Explorer shows it (videos too), as a data URI; null when Windows has none for it.</summary>
    public static string? Thumbnail(string file)
    {
        nint bitmap = 0;
        try
        {
            if (!File.Exists(file)) return null;
            var iid = new Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b");
            SHCreateItemFromParsingName(file, 0, ref iid, out var factory);
            if (factory.GetImage(new NativeSize { Width = 320, Height = 180 }, 0, out bitmap) != 0) return null;
            using var image = Image.FromHbitmap(bitmap);
            using var ms = new MemoryStream();
            image.Save(ms, ImageFormat.Jpeg);
            return "data:image/jpeg;base64," + Convert.ToBase64String(ms.ToArray());
        }
        catch (Exception e) when (e is COMException or IOException or ArgumentException or ExternalException or InvalidCastException) { return null; }
        finally { if (bitmap != 0) DeleteObject(bitmap); }
    }

    [StructLayout(LayoutKind.Sequential)] private struct NativeSize { public int Width, Height; }
    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory { [PreserveSig] int GetImage(NativeSize size, int flags, out nint bitmap); }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)] private static extern void SHCreateItemFromParsingName(string path, nint bind, ref Guid iid, out IShellItemImageFactory item);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint o);
}

/// <summary>Starts a program with the desktop's own (ordinary) rights from this elevated process: with the token of Explorer's shell.</summary>
internal static class Unelevated
{
    public static void Start(string exe, string argument)
    {
        nint shell = GetShellWindow();
        if (shell == 0) throw new InvalidOperationException("No desktop shell is running");
        _ = GetWindowThreadProcessId(shell, out int pid);
        using var explorer = Process.GetProcessById(pid);
        if (!OpenProcessToken(explorer.Handle, 0x0002 /* TOKEN_DUPLICATE */, out nint token)) throw new Win32Exception();
        nint primary = 0;
        try
        {
            if (!DuplicateTokenEx(token, 0x018B /* assign primary, duplicate, query, adjust default and session */, 0, 2, 1, out primary)) throw new Win32Exception();
            var si = new StartupInfo { Size = Marshal.SizeOf<StartupInfo>() };
            var line = new System.Text.StringBuilder($"\"{exe}\" {argument}");
            if (!CreateProcessWithTokenW(primary, 0, exe, line, 0, 0, Path.GetDirectoryName(exe), ref si, out var info)) throw new Win32Exception();
            CloseHandle(info.Process); CloseHandle(info.Thread);
        }
        finally { CloseHandle(token); if (primary != 0) CloseHandle(primary); }
    }

    [StructLayout(LayoutKind.Sequential)] private struct StartupInfo { public int Size; public nint Reserved, Desktop, Title; public int X, Y, XSize, YSize, XCount, YCount, Fill, Flags; public short Show, Reserved2; public nint Reserved3, Input, Output, Error; }
    [StructLayout(LayoutKind.Sequential)] private struct ProcessInfo { public nint Process, Thread; public int ProcessId, ThreadId; }
    [DllImport("user32.dll")] private static extern nint GetShellWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint h, out int pid);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool OpenProcessToken(nint process, uint access, out nint token);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool DuplicateTokenEx(nint token, uint access, nint attributes, int level, int type, out nint copy);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] private static extern bool CreateProcessWithTokenW(nint token, uint logon, string app, System.Text.StringBuilder line, uint flags, nint environment, string? directory, ref StartupInfo si, out ProcessInfo pi);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(nint h);
}
