using System.Diagnostics; using System.Runtime.InteropServices;
namespace Mazesta.Monitoring;

/// <summary>
/// What can be told about a game without going into it: the size of its window (the surface it presents, after any upscaling) and which
/// upscaling and frame-generation libraries it has loaded, read from the process's module list. The size the game renders at, before the
/// upscaler, lives only inside the game and is never guessed here. A loaded library is not proof it is the one in use (a game may load
/// DLSS, FSR and XeSS together), so one name is chosen by likelihood and the frame-generation one is shown only while frames are really being generated.
/// </summary>
public static class GameFacts
{
    /// <summary>The upscaler and frame-generation names a module list holds: the one most likely in use; null for none.</summary>
    public static (string? Upscaler, string? FrameGen) Technologies(IEnumerable<string> moduleNames)
    {
        var up = new SortedSet<int>(); var fg = new SortedSet<int>();
        foreach (string raw in moduleNames)
        {
            string m = raw.ToLowerInvariant();
            if (m is "nvngx_dlss.dll" or "nvngx_dlssd.dll") up.Add(0);
            if (m is "nvngx_dlssg.dll" or "sl.dlss_g.dll") fg.Add(0);
            if (m.StartsWith("amd_fidelityfx_upscaler", StringComparison.Ordinal) || m.StartsWith("ffx_fsr2_api", StringComparison.Ordinal) || m.StartsWith("ffx_fsr3upscaler", StringComparison.Ordinal)
                || m.StartsWith("ffx_fsr3_", StringComparison.Ordinal) || m == "amd_fidelityfx_dx12.dll" || m == "amd_fidelityfx_vk.dll") up.Add(1);
            if (m.StartsWith("amd_fidelityfx_framegeneration", StringComparison.Ordinal) || m.StartsWith("ffx_frameinterpolation", StringComparison.Ordinal)
                || m.StartsWith("ffx_fsr3_", StringComparison.Ordinal) || m == "amd_fidelityfx_dx12.dll") fg.Add(1);
            if (m is "libxess.dll" or "libxess_dx11.dll") up.Add(2);
            if (m is "libxess_fg.dll") fg.Add(2);
        }
        return (First(up, ["DLSS", "FSR", "XeSS"]), First(fg, ["DLSS FG", "FSR FG", "XeSS FG"]));
        // Only one upscaler (and one frame generator) works at a time. DLSS's library is loaded when its feature is created, while FSR's and
        // XeSS's come in with the game's start whether chosen or not, so DLSS wins, then XeSS, then FSR. ponytail: a game switched from DLSS to FSR
        // without restarting still names DLSS; the module list cannot tell which feature is live.
        static string? First(SortedSet<int> set, string[] names) => set.Count == 0 ? null : names[set.Contains(0) ? 0 : set.Contains(2) ? 2 : 1];
    }

    private static readonly Dictionary<int, (DateTime At, string? Up, string? Fg)> Cache = [];
    private static readonly HashSet<int> Reading = [];
    private static readonly object Gate = new();

    /// <summary>The technologies of a running process, from the last look (libraries load at start, so it is renewed at most every 60 s). Reading a
    /// big game's module list takes long, so it runs in the background and this returns at once: null, null until the first look is done or
    /// when the process cannot be read.</summary>
    public static (string? Upscaler, string? FrameGen) Of(int pid)
    {
        lock (Gate)
        {
            bool known = Cache.TryGetValue(pid, out var c);
            if ((!known || DateTime.UtcNow - c.At >= TimeSpan.FromSeconds(60)) && Reading.Add(pid))
            {
                if (Cache.Count > 32) Cache.Clear();
                _ = Task.Run(() => Look(pid));
            }
            return known ? (c.Up, c.Fg) : (null, null);
        }
    }

    private static void Look(int pid)
    {
        (string?, string?) found = (null, null);
        try { using var p = Process.GetProcessById(pid); found = Technologies(p.Modules.Cast<ProcessModule>().Select(m => m.ModuleName)); }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { }
        lock (Gate) { Cache[pid] = (DateTime.UtcNow, found.Item1, found.Item2); Reading.Remove(pid); }
    }

    /// <summary>"1920×1080": the client area of the window in front, in physical pixels; null for a minimized or empty window.</summary>
    public static string? OutputResolution(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return null;
        var before = SetThreadDpiAwarenessContext(new IntPtr(-4));   // per-monitor aware: otherwise a scaled desktop reports the scaled size
        try { return GetClientRect(hwnd, out var r) && r.Right - r.Left > 0 && r.Bottom - r.Top > 0 ? $"{r.Right - r.Left}×{r.Bottom - r.Top}" : null; }
        finally { if (before != IntPtr.Zero) SetThreadDpiAwarenessContext(before); }
    }

    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetClientRect(IntPtr hwnd, out Rect rect);
    [DllImport("user32.dll")] private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
}
