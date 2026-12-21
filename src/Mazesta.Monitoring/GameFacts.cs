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
        var names = moduleNames.Select(Kinds).ToList();
        return (Name(Pick(names.Select(k => k.Up)), ["DLSS", "FSR", "XeSS"]), Name(Pick(names.Select(k => k.Fg)), ["DLSS FG", "FSR FG", "XeSS FG"]));
    }

    /// <summary>The family a module name belongs to as an upscaler and as a frame generator (0 DLSS, 1 FSR, 2 XeSS; -1 for none).</summary>
    private static (int Up, int Fg) Kinds(string raw)
    {
        string m = raw.ToLowerInvariant(); int up = -1, fg = -1;
        if (m is "nvngx_dlss.dll" or "nvngx_dlssd.dll") up = 0;
        if (m is "nvngx_dlssg.dll" or "sl.dlss_g.dll") fg = 0;
        if (m.StartsWith("amd_fidelityfx_upscaler", StringComparison.Ordinal) || m.StartsWith("ffx_fsr2_api", StringComparison.Ordinal) || m.StartsWith("ffx_fsr3upscaler", StringComparison.Ordinal)
            || m.StartsWith("ffx_fsr3_", StringComparison.Ordinal) || m == "amd_fidelityfx_dx12.dll" || m == "amd_fidelityfx_vk.dll") up = 1;
        if (m.StartsWith("amd_fidelityfx_framegeneration", StringComparison.Ordinal) || m.StartsWith("ffx_frameinterpolation", StringComparison.Ordinal)
            || m.StartsWith("ffx_fsr3_", StringComparison.Ordinal) || m == "amd_fidelityfx_dx12.dll") fg = 1;
        if (m is "libxess.dll" or "libxess_dx11.dll") up = 2;
        if (m is "libxess_fg.dll") fg = 2;
        return (up, fg);
    }

    private static string? Name(int family, string[] names) => family < 0 ? null : names[family];

    // Only one upscaler (and one frame generator) works at a time. With no order to go by, DLSS's library (loaded when its feature is created)
    // wins over XeSS, and XeSS over FSR, whose libraries a game often loads at its start whether chosen or not.
    private static int Pick(IEnumerable<int> families) { var set = families.Where(f => f >= 0).ToHashSet(); return set.Count == 0 ? -1 : set.Contains(0) ? 0 : set.Contains(2) ? 2 : 1; }

    /// <summary>True for a module name that tells of an upscaler or frame generator.</summary>
    public static bool Relevant(string name) => Kinds(name) != (-1, -1);

    // What a game has loaded, in the order it was seen; Initial is what was there at the first look (the game's start), the rest came later.
    private sealed record Seen(DateTime At, List<string> Order, HashSet<string> Initial, bool Guarded);
    private static readonly Dictionary<int, Seen> Cache = [];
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
            // A guarded game is looked at every 5 s: a switch of upscaler in its settings loads the new library, which is the only sign of it.
            if ((!known || DateTime.UtcNow - c!.At >= TimeSpan.FromSeconds(c.Guarded ? 5 : 60)) && Reading.Add(pid))
            {
                if (Cache.Count > 32) Cache.Clear();
                _ = Task.Run(() => Look(pid));
            }
            return known ? Choose(c!.Order, c.Initial) : (null, null);
        }
    }

    /// <summary>A game keeps a library loaded after the setting that used it is switched away, so of the libraries that came later than the game's
    /// start the newest is the one in use; with none later and one family loaded, that one; with several loaded the upscaler is not named (no guess). ponytail: switching back to a library already loaded
    /// brings no new one, so the name stays that of the last one that came.</summary>
    public static (string? Upscaler, string? FrameGen) Choose(IReadOnlyList<string> order, ISet<string> initial)
    {
        var later = order.Where(n => !initial.Contains(n)).Select(Kinds).ToList();
        int up = later.Select(k => k.Up).LastOrDefault(f => f >= 0, -1), fg = later.Select(k => k.Fg).LastOrDefault(f => f >= 0, -1);
        if (up < 0) { var ups = order.Select(n => Kinds(n).Up).Where(f => f >= 0).Distinct().ToList(); up = ups.Count == 1 ? ups[0] : -1; } // several loaded and none newer: which one is used is not known, so none is named
        if (fg < 0) fg = Pick(order.Select(n => Kinds(n).Fg));
        return (Name(up, ["DLSS", "FSR", "XeSS"]), Name(fg, ["DLSS FG", "FSR FG", "XeSS FG"]));
    }

    private static void Look(int pid)
    {
        string[] found = [];
        try { using var p = Process.GetProcessById(pid); found = [.. p.Modules.Cast<ProcessModule>().Select(m => m.ModuleName).Where(Relevant)]; }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { }
        bool guarded = found.Length == 0;
        if (guarded) found = ViaRestartManager(pid);
        lock (Gate)
        {
            Cache.TryGetValue(pid, out var before);
            List<string> order = before is null ? [.. found] : [.. before.Order.Where(found.Contains), .. found.Where(n => !before.Order.Contains(n))];
            Cache[pid] = new(DateTime.UtcNow, order, before?.Initial ?? [.. found], guarded);
            Reading.Remove(pid);
        }
    }

    // A game guarded by an anti-cheat refuses its module list (empty, no error). Windows' Restart Manager still tells which process has a given
    // file loaded, so the upscaler libraries are looked for beside the game and each is asked about: this finds what is loaded, not what is there.
    private static readonly Dictionary<string, string[]> Candidates = [];

    private static string[] ViaRestartManager(int pid)
    {
        string? dir = null;
        IntPtr h = OpenProcess(0x1000, false, pid);   // PROCESS_QUERY_LIMITED_INFORMATION: allowed even for a guarded game
        if (h == IntPtr.Zero) return [];
        try { var sb = new System.Text.StringBuilder(1024); uint n = 1024; if (QueryFullProcessImageNameW(h, 0, sb, ref n)) dir = Path.GetDirectoryName(sb.ToString()); }
        finally { CloseHandle(h); }
        if (dir is null) return [];
        string[]? files;
        lock (Gate) Candidates.TryGetValue(dir, out files);
        if (files is null)
        {
            // The game's own folder first, then up to three levels above it: an engine keeps its plugins beside the folder the exe is in
            // (Root\Binaries\Win64\game.exe, Root\Engine\Plugins\...). Each level is searched for at most 10 s, once, in the background.
            var list = new List<string>();
            for (string? at = dir, level = null; at is not null && list.Count == 0 && (level is null || level.Length < 3); )
            {
                list.AddRange(Scan(at));
                level = (level ?? "") + "x";
                string? up = Path.GetDirectoryName(at);
                at = up is not null && Path.GetPathRoot(up) != up ? up : null;   // never the whole drive
            }
            files = [.. list];
            lock (Gate) Candidates[dir] = files;
        }
        return [.. files.Where(f => LoadedBy(f, pid)).Select(f => Path.GetFileName(f))];
    }

    private static List<string> Scan(string root)
    {
        var list = new List<string>(); var clock = Stopwatch.StartNew();
        try
        {
            var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, MaxRecursionDepth = 8 };
            foreach (string f in Directory.EnumerateFiles(root, "*.dll", options)) { if (Relevant(Path.GetFileName(f))) list.Add(f); if (clock.Elapsed.TotalSeconds > 10) break; }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return list;
    }

    private static bool LoadedBy(string file, int pid)
    {
        if (RmStartSession(out uint session, 0, new System.Text.StringBuilder(33)) != 0) return false;
        try
        {
            if (RmRegisterResources(session, 1, [file], 0, IntPtr.Zero, 0, null) != 0) return false;
            uint needed = 0, count = 0;
            uint r = RmGetList(session, out needed, ref count, null, out _);
            if (r != 234 || needed == 0) return false;   // 234: more data, the normal answer to a first call that asks only for the size
            var infos = new RmProcessInfo[needed]; count = needed;
            return RmGetList(session, out needed, ref count, infos, out _) == 0 && infos.Take((int)count).Any(i => i.ProcessId == pid);
        }
        finally { RmEndSession(session); }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct RmProcessInfo
    {
        public uint ProcessId; public uint StartLow, StartHigh;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string AppName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string ServiceName;
        public int AppType; public uint AppStatus, TsSession; public int Restartable;
    }
    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)] private static extern uint RmStartSession(out uint session, int flags, System.Text.StringBuilder key);
    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)] private static extern uint RmRegisterResources(uint session, uint files, string[] fileNames, uint apps, IntPtr applications, uint services, string[]? serviceNames);
    [DllImport("rstrtmgr.dll")] private static extern uint RmGetList(uint session, out uint needed, ref uint count, [In, Out] RmProcessInfo[]? infos, out uint reasons);
    [DllImport("rstrtmgr.dll")] private static extern uint RmEndSession(uint session);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, int pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool QueryFullProcessImageNameW(IntPtr process, int flags, System.Text.StringBuilder name, ref uint size);
    [DllImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool CloseHandle(IntPtr handle);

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
