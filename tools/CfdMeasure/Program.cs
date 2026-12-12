// The explosion's solver on a fixed number of steps with different thread sets, so MCUPS per thread and the memory limit show.
// Run idle, non-elevated, windowless:  CfdMeasure.exe [steps=16] [kind=blast|water]
using System.Diagnostics; using System.Globalization; using Mazesta.Diagnostics.Cpu; using Mazesta.Diagnostics.Cpu.Cfd; using Mazesta.Diagnostics.Gpu.Cfd;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
int steps = args.Length > 0 ? int.Parse(args[0]) : 16; var kind = args.Length > 1 && args[1] == "water" ? CfdKind.Water : CfdKind.Blast;
var cores = CpuTopology.Cores; var report = new List<string>();
void Say(string s) { Console.WriteLine(s); report.Add(s); }
var one = cores.Select(c => (c.Group, c.FirstThreadMask)).ToList(); var all = PinnedCrew.AllProcessors();
var sets = new List<(string, IReadOnlyList<(ushort, ulong)>)> { ("1 thread", one.Take(1).ToList()), ("4 cores", one.Take(4).ToList()), ("8 cores", one.Take(8).ToList()),
    ($"{one.Count} cores (one per core)", one), ($"{all.Count} threads (all)", all) };
if (cores.Count > 8) sets.Insert(3, ("8 cores, both threads (16 threads)", all.Take(16).ToList()));
Say($"{kind.Id}: {steps} steps from the start; {cores.Count} cores, {all.Count} logical");
foreach (var (name, procs) in sets)
{
    using var scene = kind.Create(procs); scene.Step(2);
    double before = scene.Work; var sw = Stopwatch.StartNew(); double took = scene.Step(steps).TotalSeconds;
    double rate = (scene.Work - before) / took; Say($"{name,-45} {procs.Count,3} thr  {rate,8:F2} {kind.SpeedUnit}  {rate / procs.Count,6:F3} per thread  {took:F1} s");
}
File.WriteAllLines(Path.Combine(AppContext.BaseDirectory, "cfd-measure.txt"), report);
