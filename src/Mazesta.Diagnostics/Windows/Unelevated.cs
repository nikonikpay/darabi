using System.ComponentModel; using System.Diagnostics; using System.Runtime.InteropServices;
namespace Mazesta.Diagnostics.Windows;

/// <summary>Starts a program with the desktop's own (ordinary) rights from this elevated process: with the token of Explorer's shell.</summary>
public static class Unelevated
{
    /// <returns>The process, or null when it has already ended.</returns>
    public static Process? Start(string exe, string argument)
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
            try { return Process.GetProcessById(info.ProcessId); } catch (ArgumentException) { return null; } finally { CloseHandle(info.Process); CloseHandle(info.Thread); }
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
