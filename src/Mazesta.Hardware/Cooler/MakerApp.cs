using System.ComponentModel; using System.Diagnostics; using System.Runtime.InteropServices; using System.Security.Principal;
namespace Mazesta.Hardware.Cooler;

/// <summary>
/// The maker's program that holds a cooler's screen (DeepCool's, which Windows starts for the signed-in user with "-autoRun"): closed while the screen is ours,
/// and started again afterwards the way it was, as the user and not with this program's administrator rights. Its sensor service is left running.
/// </summary>
public static class MakerApp
{
    private const string Name = "DeepCool";

    /// <summary>Where the running program's file is, or null when it does not run.</summary>
    public static string? Running()
    {
        var all = Process.GetProcessesByName(Name);
        try
        {
            foreach (var p in all)
                try { if (p.MainModule?.FileName is { } file) return file; }
                catch (Exception e) when (e is Win32Exception or InvalidOperationException) { }
            return null;
        }
        finally { foreach (var p in all) p.Dispose(); }
    }

    /// <summary>Closes it (all its processes) and waits for them to be gone. False when one is still there after the wait.</summary>
    public static bool Stop(TimeSpan wait)
    {
        var clock = Stopwatch.StartNew();
        while (true)
        {
            var all = Process.GetProcessesByName(Name);
            try
            {
                if (all.Length == 0) return true;
                if (clock.Elapsed > wait) return false;
                foreach (var p in all)
                    try { p.Kill(); p.WaitForExit(1000); }
                    catch (Exception e) when (e is Win32Exception or InvalidOperationException) { }
            }
            finally { foreach (var p in all) p.Dispose(); }
            Thread.Sleep(200);
        }
    }

    /// <summary>Starts it as the signed-in user. False when Windows would not.</summary>
    public static bool Start(string file)
    {
        try
        {
            using var me = WindowsIdentity.GetCurrent();
            if (new WindowsPrincipal(me).IsInRole(WindowsBuiltInRole.Administrator)) return StartAsShellUser(file, "-autoRun");
            Process.Start(new ProcessStartInfo(file, "-autoRun") { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(file)! })?.Dispose();
            return true;
        }
        catch (Exception e) when (e is Win32Exception or IOException or System.Security.SecurityException) { return false; }
    }

    /// <summary>An administrator's program that must start an ordinary one borrows the token of the desktop (Explorer), which has the user's ordinary rights.</summary>
    private static bool StartAsShellUser(string file, string arguments)
    {
        GetWindowThreadProcessId(GetShellWindow(), out int shell);
        if (shell == 0) return false;
        nint process = OpenProcess(0x1000 /* query limited information */, false, shell), token = 0, copy = 0, environment = 0;
        try
        {
            if (process == 0 || !OpenProcessToken(process, 0x0002 /* duplicate */, out token)) return false;
            if (!DuplicateTokenEx(token, 0x018B /* query, duplicate, assign primary, adjust default and session */, 0, 2 /* impersonation */, 1 /* primary */, out copy)) return false;
            if (!CreateEnvironmentBlock(out environment, copy, false)) environment = 0;
            var startup = new StartupInfo { Size = Marshal.SizeOf<StartupInfo>() };
            var command = new System.Text.StringBuilder($"\"{file}\" {arguments}");
            if (!CreateProcessWithTokenW(copy, 0, null, command, environment == 0 ? 0u : 0x400u /* unicode environment */, environment, Path.GetDirectoryName(file), ref startup, out var made)) return false;
            CloseHandle(made.Process); CloseHandle(made.Thread);
            return true;
        }
        finally
        {
            if (environment != 0) DestroyEnvironmentBlock(environment);
            if (copy != 0) CloseHandle(copy);
            if (token != 0) CloseHandle(token);
            if (process != 0) CloseHandle(process);
        }
    }

    [StructLayout(LayoutKind.Sequential)] private struct StartupInfo { public int Size; public nint Reserved, Desktop, Title; public int X, Y, XSize, YSize, XChars, YChars, Fill, Flags; public short Show, Reserved2; public nint Reserved3, Input, Output, Error; }
    [StructLayout(LayoutKind.Sequential)] private struct ProcessInformation { public nint Process, Thread; public int ProcessId, ThreadId; }
    [DllImport("user32.dll")] private static extern nint GetShellWindow();
    [DllImport("user32.dll")] private static extern int GetWindowThreadProcessId(nint window, out int processId);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern nint OpenProcess(uint access, bool inherit, int processId);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(nint handle);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool OpenProcessToken(nint process, uint access, out nint token);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool DuplicateTokenEx(nint token, uint access, nint security, int level, int type, out nint copy);
    [DllImport("userenv.dll", SetLastError = true)] private static extern bool CreateEnvironmentBlock(out nint environment, nint token, bool inherit);
    [DllImport("userenv.dll")] private static extern bool DestroyEnvironmentBlock(nint environment);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool CreateProcessWithTokenW(nint token, uint logon, string? application, System.Text.StringBuilder command, uint flags, nint environment, string? folder, ref StartupInfo startup, out ProcessInformation made);
}
