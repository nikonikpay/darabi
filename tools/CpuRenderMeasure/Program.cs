// The CPU render benchmark's own renderer and scene on a fixed work (same picture, seeds and sample count every run), so that processors and
// switches can be compared. Run with the machine idle:  CpuRenderMeasure.exe [runs=3] [passes=20]
// "passes" is for all threads; one thread draws a twentieth as many. The report is also written beside the exe.
using System.Diagnostics; using System.Globalization; using System.Runtime.InteropServices; using System.Runtime.Intrinsics.X86;
using Mazesta.Diagnostics.Gpu.Benchmarks; using Mazesta.Diagnostics.Gpu.Render; using Mazesta.Diagnostics.Gpu.Scene;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
const int W = CpuRenderBenchmark.Width, H = CpuRenderBenchmark.Height, TilesAPass = (W / ProgressiveRender.Tile) * (H / ProgressiveRender.Tile);
bool child = args.Contains("--child");
var numbers = args.Where(a => !a.StartsWith('-')).Select(int.Parse).ToArray();
int runs = numbers.Length > 0 ? numbers[0] : 3, passes = numbers.Length > 1 ? numbers[1] : 20, all = Environment.ProcessorCount;
var report = new List<string>();
void Say(string line) { Console.WriteLine(line); report.Add(line); }

var classes = Cores.EfficiencyClasses();
int top = classes.Count == 0 ? 0 : classes.Values.Max();
var p = classes.Where(c => c.Value == top).Select(c => c.Key).ToArray();
var e = classes.Where(c => c.Value < top).Select(c => c.Key).ToArray();
var scene = new RenderScene(GardenScene.Embedded);
// the same scene through Embree (Intel's ray tracing library, what Corona and Cycles use), when its libraries are there: the reference the own trees are compared with
RenderScene? embreeScene = Embree.TryLoad(out var embreeError) ? new RenderScene(GardenScene.Embedded, embree: true) : null;
var engines = new List<(string Name, RenderScene Scene)> { ("own", scene) }; if (embreeScene is not null) engines.Add(("embree", embreeScene));
var process = Process.GetCurrentProcess(); nint everywhere = process.ProcessorAffinity;
static nint Mask(IEnumerable<int> cpus) => (nint)cpus.Aggregate(0L, (m, i) => m | 1L << i);

Say($"{Cores.Name()} | {all} logical (P {p.Length}, E {e.Length}) | AVX2 {Avx2.IsSupported} AVX-512 {Avx512F.IsSupported} | check {ProgressiveRender.Check(scene, all):X16}");

var configs = new List<(string Name, int Threads, nint Affinity, bool Preview)> { ($"all threads", all, everywhere, false), ("1 thread", 1, everywhere, false) };
if (!child)
{
    configs.Insert(1, ("all threads + preview", all, everywhere, true));
    if (e.Length > 0 && all <= 64) configs.AddRange([("P only", p.Length, Mask(p), false), ("E only", e.Length, Mask(e), false), ("1 thread on a P core", 1, Mask(p.Take(1)), false), ("1 thread on an E core", 1, Mask(e.Take(1)), false)]);
}
var results = engines.SelectMany(g => configs.Select(c => $"{g.Name}: {c.Name}")).ToDictionary(k => k, _ => new List<(double Seconds, long Samples, long Rays, long Skipped, string Load)>());
if (embreeScene is null) Say($"Embree not available: {embreeError}");

for (int run = 0; run < runs; run++)
    foreach (var c in configs)   // one of each in turn, so heat and background work fall on all alike
        foreach (var (engine, sc) in engines)
        {
            process.ProcessorAffinity = c.Affinity;
            new ProgressiveRender(sc, W, H).Run(c.Threads, TimeSpan.FromSeconds(3), CancellationToken.None);   // warm-up: the JIT's last tier and the clocks
            var render = new ProgressiveRender(sc, W, H) { Limit = (long)TilesAPass * (c.Threads == 1 ? Math.Max(1, passes / 20) : passes) };
            long skippedBefore = Interlocked.Read(ref sc.LampSkipped);
            using var counters = new Counters(all);
            if (c.Preview) { if (!CpuRenderBenchmark.OwnThread(() => CpuRenderBenchmark.Watch(render, c.Threads, TimeSpan.FromHours(1), _ => { }, CancellationToken.None)).Result) throw new OperationCanceledException("The window was closed."); }
            else render.Run(c.Threads, TimeSpan.FromHours(1), CancellationToken.None);
            string load = counters.Read(("P", p), ("E", e));
            results[$"{engine}: {c.Name}"].Add((render.Elapsed.TotalSeconds, render.Samples, render.Rays, Interlocked.Read(ref sc.LampSkipped) - skippedBefore, load));
            process.ProcessorAffinity = everywhere;
            Console.Error.WriteLine($"  run {run + 1}: {engine}: {c.Name} {render.Elapsed.TotalSeconds:F2} s");
        }

static string Spread(IEnumerable<double> values, string format)
{
    var v = values.Order().ToArray(); double median = (v[(v.Length - 1) / 2] + v[v.Length / 2]) / 2;
    return $"{median.ToString(format)} [{v[0].ToString(format)}–{v[^1].ToString(format)}]";
}
Say($"{runs} runs each; median [min–max]. Mrays/s \"as counted\" is this build's counter; \"with skipped\" adds the lamp points no ray was sent for.");
foreach (var c in configs) foreach (var (engine, _) in engines)
{
    var r = results[$"{engine}: {c.Name}"];
    Say($"{engine}: {c.Name} ({c.Threads} thr, {r[0].Samples} samples): time {Spread(r.Select(x => x.Seconds), "F2")} s | {Spread(r.Select(x => x.Samples / x.Seconds / 1e6), "F4")} MS/s | " +
        $"as counted {Spread(r.Select(x => x.Rays / x.Seconds / 1e6), "F3")} Mrays/s | with skipped {Spread(r.Select(x => (x.Rays + x.Skipped) / x.Seconds / 1e6), "F3")} | rays {r[0].Rays}, skipped {r[0].Skipped}, {(double)r[0].Rays / r[0].Samples:F5} rays/sample");
    foreach (var x in r) if (x.Load.Length > 0) Say("    " + x.Load);
}

if (!child && Avx512F.IsSupported)
{
    var start = new ProcessStartInfo(Environment.ProcessPath!, $"--child {runs} {passes}") { RedirectStandardOutput = true };
    start.Environment["DOTNET_EnableAVX512"] = "0"; start.Environment["DOTNET_EnableAVX512F"] = "0";   // .NET 10's name, and the older one
    using var off = Process.Start(start)!;
    string text = off.StandardOutput.ReadToEnd(); off.WaitForExit();
    Say("--- the same with AVX-512 switched off in the JIT ---"); Say(text.TrimEnd());
}
if (!child) File.WriteAllLines(Path.Combine(AppContext.BaseDirectory, $"cpu-render-{Environment.MachineName}.txt"), report);

static class Cores
{
    public static string Name() => Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString", null) as string ?? "processor name not read";

    /// <summary>Each logical processor's efficiency class (group 0): the highest is the P cores. Empty when Windows does not say.</summary>
    public static Dictionary<int, int> EfficiencyClasses()
    {
        var classes = new Dictionary<int, int>();
        GetSystemCpuSetInformation(null, 0, out int length, 0, 0);
        var data = new byte[length];
        if (length == 0 || !GetSystemCpuSetInformation(data, length, out length, 0, 0)) return classes;
        for (int at = 0; at < length; at += BitConverter.ToInt32(data, at))
            if (BitConverter.ToUInt16(data, at + 12) == 0) classes[data[at + 14]] = data[at + 18];
        return classes;
    }
    [DllImport("kernel32.dll")] private static extern bool GetSystemCpuSetInformation(byte[]? information, int length, out int needed, nint process, int flags);
}

/// <summary>Windows' own counters of each logical processor over the time between this object's making and <see cref="Read"/>: load, and the
/// clock it really ran at (nominal frequency × "% Processor Performance"). What cannot be read is left out.</summary>
sealed class Counters : IDisposable
{
    private static readonly string[] Names = ["% Processor Time", "% Processor Performance", "Processor Frequency"];
    private readonly nint _query; private readonly nint[,] _handles;
    public Counters(int processors)
    {
        _handles = new nint[processors, Names.Length];
        if (PdhOpenQuery(null, 0, out _query) != 0) return;
        for (int i = 0; i < processors; i++)
            for (int k = 0; k < Names.Length; k++)
                if (PdhAddEnglishCounter(_query, $@"\Processor Information(0,{i})\{Names[k]}", 0, out _handles[i, k]) != 0) _handles[i, k] = 0;
        _ = PdhCollectQueryData(_query);
    }
    public string Read(params (string Name, int[] Cpus)[] groups)
    {
        if (PdhCollectQueryData(_query) != 0) return "";
        var parts = new List<string>();
        if (groups.All(g => g.Cpus.Length == 0) || groups[1].Cpus.Length == 0) groups = [("all", [.. Enumerable.Range(0, _handles.GetLength(0))])];
        foreach (var (name, cpus) in groups)
        {
            var rows = cpus.Select(i => (Load: Value(i, 0), Performance: Value(i, 1), Nominal: Value(i, 2))).Where(r => r.Load is not null && r.Performance is not null && r.Nominal is > 0).ToList();
            if (rows.Count > 0) parts.Add($"{name}: load {rows.Average(r => r.Load!.Value):F0}%, effective {rows.Average(r => r.Nominal!.Value * r.Performance!.Value / 100):F0} MHz");
        }
        return string.Join(" | ", parts);
    }
    private double? Value(int cpu, int counter) => _handles[cpu, counter] != 0 && PdhGetFormattedCounterValue(_handles[cpu, counter], 0x200 | 0x8000 /* double, may pass 100 */, 0, out var v) == 0 ? v.Double : null;
    public void Dispose() { if (_query != 0) _ = PdhCloseQuery(_query); }

    [StructLayout(LayoutKind.Explicit, Size = 16)] private struct FormattedValue { [FieldOffset(0)] public uint Status; [FieldOffset(8)] public double Double; }
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] private static extern int PdhOpenQuery(string? source, nint user, out nint query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] private static extern int PdhAddEnglishCounter(nint query, string path, nint user, out nint counter);
    [DllImport("pdh.dll")] private static extern int PdhCollectQueryData(nint query);
    [DllImport("pdh.dll")] private static extern int PdhGetFormattedCounterValue(nint counter, int format, nint type, out FormattedValue value);
    [DllImport("pdh.dll")] private static extern int PdhCloseQuery(nint query);
}
