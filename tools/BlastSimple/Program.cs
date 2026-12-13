// A plain explosion, separate from the app's, to tell apart what a processor's figure comes from: a small grid that stays in the cache (the cores), a large one
// that lives in memory (the memory too), and the memory's own bandwidth. Fixed work. Two rounds, the second in reverse order. Run idle:  BlastSimple.exe [small=80] [large=224]
using System.Diagnostics; using System.Globalization; using Mazesta.Diagnostics.Cpu; using Mazesta.Diagnostics.Cpu.Cfd;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
PinnedCrew.FlushDenormals = true;
int small = args.Length > 0 ? int.Parse(args[0]) : 80, large = args.Length > 1 ? int.Parse(args[1]) : 224;
var cores = CpuTopology.Cores; int top = cores.Max(c => c.EfficiencyClass); var p = cores.Where(c => c.EfficiencyClass == top).ToList();
static List<(ushort, ulong)> First(IEnumerable<CpuCore> c) => c.Select(x => (x.Group, x.FirstThreadMask)).ToList();
var all = PinnedCrew.AllProcessors();
var sets = new List<(string Name, IReadOnlyList<(ushort, ulong)> Procs)> { ("1 thread", First(p.Take(1))), ("8 cores", First(p.Take(8))), ("one per core", First(cores)) };
if (all.Count != cores.Count) sets.Add(("all threads", all));
string cpu = Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString", null) as string ?? "processor name not read";
var report = new List<string>(); string file = Path.Combine(AppContext.BaseDirectory, $"blast-simple-{Environment.MachineName}-{DateTime.Now:MMdd-HHmm}.txt");
void Say(string s) { Console.WriteLine(s); report.Add(s); File.WriteAllLines(file, report); }
Say($"{cpu.Trim()} | {cores.Count} cores (top class {p.Count}), {all.Count} logical | {DateTime.Now:yyyy-MM-dd HH:mm}");
Say($"memory: {Triad(all):F1} GB/s (triad, all threads)");

var cases = new[] { (Name: $"small {small}^3", N: small, Steps: 600), (Name: $"large {large}^3", N: large, Steps: 40) };
var rates = new Dictionary<(string, string), List<double>>(); var checks = new Dictionary<string, ulong>();
var order = cases.SelectMany(c => sets.Select(s => (Case: c, Set: s))).ToList();
for (int round = 1; round <= 2; round++)
{
    foreach (var (c, s) in order)
    {
        using var scene = new Explosion(c.N, s.Procs);
        var clock = Stopwatch.StartNew();
        for (int step = 0; step < c.Steps; step++) scene.Step(step, c.Steps);
        double seconds = clock.Elapsed.TotalSeconds, rate = (double)c.N * c.N * c.N * c.Steps / seconds / 1e6;
        ulong check = scene.Check(); bool same = checks.TryAdd(c.Name, check) || checks[c.Name] == check;
        double sum = scene.AdvectionTicks + scene.PressureTicks + scene.OtherTicks;
        Say($"round {round} | {c.Name,-12} {s.Name,-13} {s.Procs.Count,3} thr {rate,8:F2} MCUPS  {seconds,6:F1} s  advection {scene.AdvectionTicks / sum:P0}, pressure {scene.PressureTicks / sum:P0}  check {check:X16}{(same ? "" : "  DIFFERS")}");
        if (!rates.TryGetValue((c.Name, s.Name), out var list)) rates[(c.Name, s.Name)] = list = [];
        list.Add(rate);
        if (round == 1 && s.Name == sets[^1].Name) scene.Picture(Path.Combine(AppContext.BaseDirectory, $"blast-simple-{c.N}.bmp"));
    }
    order.Reverse();
}
Say("--- mean of the two rounds, MCUPS ---");
foreach (var c in cases) foreach (var s in sets) Say($"{c.Name,-12} {s.Name,-13} {rates[(c.Name, s.Name)].Average(),8:F2}");

static unsafe double Triad(IReadOnlyList<(ushort, ulong)> processors)
{
    const int N = 1 << 25; using var crew = new PinnedCrew(processors);
    var a = (float*)System.Runtime.InteropServices.NativeMemory.AlignedAlloc((nuint)(N * 4L), 64);
    var b = (float*)System.Runtime.InteropServices.NativeMemory.AlignedAlloc((nuint)(N * 4L), 64); var c = (float*)System.Runtime.InteropServices.NativeMemory.AlignedAlloc((nuint)(N * 4L), 64);
    nint pa = (nint)a, pb = (nint)b, pc = (nint)c;
    crew.Run(t => { var (from, to) = crew.Share(t, N); for (int i = from; i < to; i++) { ((float*)pa)[i] = 0; ((float*)pb)[i] = 1; ((float*)pc)[i] = 2; } });
    double best = double.MaxValue;
    for (int run = 0; run < 8; run++)
    {
        var clock = Stopwatch.StartNew();
        crew.Run(t =>
        {
            var (from, to) = crew.Share(t, N); var k = new System.Numerics.Vector<float>(3); int i = from, w = System.Numerics.Vector<float>.Count;
            for (; i + w <= to; i += w) System.Numerics.Vector.Store(System.Numerics.Vector.Load((float*)pb + i) + k * System.Numerics.Vector.Load((float*)pc + i), (float*)pa + i);
            for (; i < to; i++) ((float*)pa)[i] = ((float*)pb)[i] + 3 * ((float*)pc)[i];
        });
        best = Math.Min(best, clock.Elapsed.TotalSeconds);
    }
    System.Runtime.InteropServices.NativeMemory.AlignedFree(a); System.Runtime.InteropServices.NativeMemory.AlignedFree(b); System.Runtime.InteropServices.NativeMemory.AlignedFree(c);
    return 3.0 * N * 4 / best / 1e9;
}
