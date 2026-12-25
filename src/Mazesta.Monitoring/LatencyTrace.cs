using System.Diagnostics; using System.Runtime.InteropServices; using System.Text; using Mazesta.Core.Health; using static Mazesta.Monitoring.Etw;
namespace Mazesta.Monitoring;

/// <summary>What was measured, and what the driver's own file says it is.</summary>
public sealed record LatencyDriver(DriverHold Hold, string? Path, string? Company, string? Description, string? Version, string? Area);
public sealed record LatencyResult(IReadOnlyList<LatencyDriver> Drivers, double Seconds, long Events, int Lost);

/// <summary>
/// Which driver keeps a processor from everything else: the kernel tells, through Windows' own event tracing, when each interrupt routine (ISR) and its deferred part (DPC)
/// began and ended and at what address it is; the address names the driver file. Many drivers are called through one of Windows' own (Wdf01000.sys, ndis.sys): for those the
/// processor's position, sampled each millisecond, tells whose code really ran. Nothing is installed and no driver is touched. Needs administrator rights, which the app has.
/// </summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
public static class LatencyTrace
{
    private const string SessionName = "Mazesta-Latency"; private const int Dpc = 0x20, Interrupt = 0x40, Profile = 0x01000000; private const uint RawTimestamp = 0x1000;
    private static readonly Guid PerfInfo = new("ce1dbfb4-137e-4da6-87b0-3f59aa102cbc");

    /// <summary>Listens for the time given; <paramref name="tell"/> gets the picture so far about once a second. Cancelling ends it early with what was seen.</summary>
    public static async Task<LatencyResult> RunAsync(TimeSpan length, Action<LatencyResult>? tell, CancellationToken stop)
    {
        var modules = Modules(); if (modules.Count == 0) throw new InvalidOperationException("Windows did not list the loaded drivers.");
        var holds = new DriverHolds(); object gate = new(); var samples = new Dictionary<byte, Queue<(long At, string File)>>(); long events = 0; double toMs = 1000.0 / Stopwatch.Frequency; int lost = 0;
        var props = Marshal.AllocHGlobal(PropertiesSize + NameBytes);
        IntPtr Properties() => FillProperties(props, clock: 1, Dpc | Interrupt | (Privilege("SeSystemProfilePrivilege") ? Profile : 0));
        void OnEvent(IntPtr r)
        {
            byte op = Marshal.ReadByte(r, 45);
            if (op == 46)   // a sample: where this processor was. Kept only until the hold it fell in ends.
            {
                if (Marshal.ReadInt16(r, 86) < 8 || Marshal.PtrToStructure<Guid>(r + 24) != PerfInfo || Find(modules, (ulong)Marshal.ReadInt64(Marshal.ReadIntPtr(r, 96))) is not { } at || DriverArea.IsHost(at.File)) return;
                byte on = Marshal.ReadByte(r, 80); if (!samples.TryGetValue(on, out var q)) samples[on] = q = new(); q.Enqueue((Marshal.ReadInt64(r, 16), at.File)); while (q.Count > 64) q.Dequeue();
                return;
            }
            // opcodes: 66 threaded DPC, 67 interrupt, 68 DPC, 69 timer DPC. The data: the start (performance counter), then the routine's address.
            if (op is not (>= 66 and <= 69) || Marshal.ReadInt16(r, 86) < 16 || Marshal.PtrToStructure<Guid>(r + 24) != PerfInfo) return;
            var data = Marshal.ReadIntPtr(r, 96); string file = Find(modules, (ulong)Marshal.ReadInt64(data, 8))?.File ?? "?"; long began = Marshal.ReadInt64(data); double ms = (Marshal.ReadInt64(r, 16) - began) * toMs;
            if (samples.TryGetValue(Marshal.ReadByte(r, 80), out var mine) && mine.Count > 0)
            {
                while (mine.Count > 0 && mine.Peek().At < began) mine.Dequeue();
                if (mine.Count > 0 && DriverArea.IsHost(file)) file = mine.GroupBy(s => s.File).MaxBy(g => g.Count())!.Key;
            }
            lock (gate) { events++; holds.Add(file, ms); }
        }
        EventRecordCallback callback = OnEvent; ulong session = 0, trace = InvalidHandle; Thread? reader = null; var clock = Stopwatch.StartNew(); var known = new Dictionary<string, LatencyDriver>(StringComparer.OrdinalIgnoreCase);
        LatencyResult Now()
        {
            IReadOnlyList<DriverHold> list; long n; lock (gate) { list = holds.Read(); n = events; }
            return new([.. list.Take(12).Select(h => (known.TryGetValue(h.File, out var d) ? d : known[h.File] = About(h, modules.FirstOrDefault(m => m.File.Equals(h.File, StringComparison.OrdinalIgnoreCase)).Path)) with { Hold = h })], clock.Elapsed.TotalSeconds, n, lost);
        }
        try
        {
            uint status = StartTraceW(out session, SessionName, Properties());
            if (status == ErrorAlreadyExists) { ControlTraceW(0, SessionName, Properties(), ControlStop); status = StartTraceW(out session, SessionName, Properties()); }   // left by a crash
            if (status != 0) { session = 0; throw new System.ComponentModel.Win32Exception((int)status); }
            var log = new EventTraceLogfile { LoggerName = SessionName, ProcessTraceMode = ProcessTraceModeRealTime | ProcessTraceModeEventRecord | RawTimestamp, EventRecordCallback = Marshal.GetFunctionPointerForDelegate(callback) };
            trace = OpenTraceW(ref log); if (trace == InvalidHandle) throw new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError());
            ulong t = trace; reader = new Thread(() => _ = ProcessTrace([t], 1, 0, 0)) { IsBackground = true, Name = "Mazesta latency" }; reader.Start(); clock.Restart();
            try { while (clock.Elapsed < length) { await Task.Delay(1000, stop).ConfigureAwait(false); tell?.Invoke(Now()); } } catch (OperationCanceledException) { }
            clock.Stop();
        }
        finally
        {
            if (session != 0) { if (ControlTraceW(session, null, Properties(), ControlStop) == 0) lost = EventsLost(props); }
            reader?.Join(TimeSpan.FromSeconds(5));   // the last buffers are still delivered after the stop
            if (trace != InvalidHandle) _ = CloseTrace(trace);
            GC.KeepAlive(callback); Marshal.FreeHGlobal(props);
        }
        return Now();
    }

    private readonly record struct Module(ulong Base, string File, string Path);
    private static Module? Find(List<Module> modules, ulong address)
    {
        int lo = 0, hi = modules.Count - 1, at = -1;
        while (lo <= hi) { int mid = (lo + hi) / 2; if (modules[mid].Base <= address) { at = mid; lo = mid + 1; } else hi = mid - 1; }
        return at < 0 ? null : modules[at];
    }

    /// <summary>The loaded drivers by address. Newer Windows gives the addresses only to a process with the debug privilege switched on.</summary>
    private static List<Module> Modules()
    {
        try { Process.EnterDebugMode(); } catch (System.ComponentModel.Win32Exception) { }
        try
        {
            var bases = new ulong[4096]; if (!EnumDeviceDrivers(bases, bases.Length * 8, out int bytes)) return [];
            var list = new List<Module>(); var name = new StringBuilder(1024);
            foreach (ulong b in bases.Take(Math.Min(bytes / 8, bases.Length)).Where(b => b != 0)) { name.Clear(); if (GetDeviceDriverFileNameW(b, name, 1024) > 0) { string p = Real(name.ToString()); list.Add(new(b, System.IO.Path.GetFileName(p), p)); } }
            return [.. list.OrderBy(m => m.Base)];
        }
        finally { try { Process.LeaveDebugMode(); } catch (System.ComponentModel.Win32Exception) { } }
    }
    private static string Real(string kernel)
    {
        string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        return kernel.StartsWith(@"\SystemRoot\", StringComparison.OrdinalIgnoreCase) ? windows + kernel[11..] : kernel.StartsWith(@"\??\", StringComparison.Ordinal) ? kernel[4..] : kernel.StartsWith(@"\Windows\", StringComparison.OrdinalIgnoreCase) ? windows + kernel[8..] : kernel;
    }

    private static LatencyDriver About(DriverHold h, string? path)
    {
        string? company = null, what = null, version = null, cls = null;
        try
        {
            if (path is not null && File.Exists(path))
            {
                var v = FileVersionInfo.GetVersionInfo(path); (company, what, version) = (Said(v.CompanyName), Said(v.FileDescription), Said(v.FileVersion));
                // ...\FileRepository\<name>.inf_amd64_<hash>\file.sys: the driver's own INF, beside it, states its device class
                for (var d = Directory.GetParent(path); d is not null && cls is null; d = d.Parent)
                    if (d.Name.IndexOf(".inf_", StringComparison.OrdinalIgnoreCase) is > 0 and int at && Path.Combine(d.FullName, d.Name[..(at + 4)]) is var inf && File.Exists(inf))
                        cls = ClassOf(inf);
                // one kept in System32\drivers: its service names the INF that installed it
                if (cls is null && Microsoft.Win32.Registry.GetValue($@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\{System.IO.Path.GetFileNameWithoutExtension(path)}", "Owners", null) is string[] { Length: > 0 } owners)
                    cls = owners.Select(o => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "INF", o)).Where(File.Exists).Select(ClassOf).FirstOrDefault(x => x is not null);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
        return new(h, path, company, what, version, DriverArea.Of(h.File, cls));
        static string? ClassOf(string inf) => File.ReadLines(inf).Select(l => l.Split(';')[0].Split('=')).FirstOrDefault(p => p.Length == 2 && p[0].Trim().Equals("Class", StringComparison.OrdinalIgnoreCase))?[1].Trim(' ', '\t', '"');
        static string? Said(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    }

    /// <summary>Switches a privilege the administrator already holds on; sampling the processors is refused without it.</summary>
    private static bool Privilege(string name)
    {
        if (!OpenProcessToken(-1, 0x28, out nint token)) return false;
        try { return LookupPrivilegeValueW(null, name, out long luid) && new TokenPrivilege { Count = 1, Luid = luid, Attributes = 2 } is var p && AdjustTokenPrivileges(token, false, ref p, 0, 0, 0) && Marshal.GetLastPInvokeError() == 0; }
        finally { CloseHandle(token); }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)] private struct TokenPrivilege { public int Count; public long Luid; public int Attributes; }
    [DllImport("advapi32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool OpenProcessToken(nint process, uint access, out nint token);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool LookupPrivilegeValueW(string? system, string name, out long luid);
    [DllImport("advapi32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool AdjustTokenPrivileges(nint token, [MarshalAs(UnmanagedType.Bool)] bool disableAll, ref TokenPrivilege to, int size, nint before, nint needed);
    [DllImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool CloseHandle(nint handle);
    [DllImport("psapi.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool EnumDeviceDrivers([Out] ulong[] bases, int bytes, out int needed);
    [DllImport("psapi.dll", CharSet = CharSet.Unicode)] private static extern int GetDeviceDriverFileNameW(ulong imageBase, StringBuilder name, int size);
}
