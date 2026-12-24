// The explosion's solver on a fixed number of steps with different thread sets, so MCUPS per thread and the memory limit show. On a hybrid Intel
// processor the sets are picked by efficiency class (P and E cores). Run idle, non-elevated, windowless:
//   CfdMeasure.exe [steps=16] [kind=blast|water] [set names with ;  e.g. "all;cores", or "" for every set] [as-built|ftz|both]
//   CfdMeasure.exe accuracy still|slosh|water|blast|blast-light   (against known answers; not timed, see Accuracy.cs)
// ftz = denormal numbers flushed to zero in the solver's threads; both = each set as built, then with it.
using System.Globalization; using Mazesta.Diagnostics.Cpu; using Mazesta.Diagnostics.Cpu.Cfd; using Mazesta.Diagnostics.Gpu.Cfd;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
if (args.Length > 0 && args[0] == "accuracy") { foreach (string what in args.Skip(1)) Accuracy.Run(what, x => Console.WriteLine($"{what}: {x}")); return; }
int steps = args.Length > 0 ? int.Parse(args[0]) : 16; var kind = args.Length > 1 && args[1] == "water" ? CfdKind.Water : CfdKind.Blast;
var only = args.Length > 2 && args[2].Length > 0 ? args[2].Split(';') : [];
bool[] modes = args.Length > 3 && args[3] == "both" ? [false, true] : [args.Length > 3 && args[3] == "ftz"];
var cores = CpuTopology.Cores; var report = new List<string>(); string file = Path.Combine(AppContext.BaseDirectory, $"cfd-measure-{Environment.MachineName}-{kind.Id}-{steps}-{(args.Length > 3 ? args[3] : "as-built")}.txt");
void Say(string s) { Console.WriteLine(s); report.Add(s); File.WriteAllLines(file, report); }
static List<(ushort, ulong)> First(IEnumerable<CpuCore> c) => c.Select(x => (x.Group, x.FirstThreadMask)).ToList();
static List<(ushort, ulong)> Both(IEnumerable<CpuCore> c) => c.SelectMany(x => Enumerable.Range(0, 64).Where(i => (x.Mask & 1UL << i) != 0).Select(i => (x.Group, 1UL << i))).ToList();
var one = First(cores); var all = PinnedCrew.AllProcessors();
int top = cores.Max(c => c.EfficiencyClass); var p = cores.Where(c => c.EfficiencyClass == top).ToList(); var e = cores.Where(c => c.EfficiencyClass < top).ToList();
var sets = new List<(string Key, string Name, IReadOnlyList<(ushort, ulong)> Procs)> { ("1", "1 thread" + (e.Count > 0 ? " on a P core" : ""), First(p.Take(1))) };
if (e.Count > 0) sets.Add(("1e", "1 thread on an E core", First(e.Take(1))));
sets.Add(("4", "4 cores", First(p.Take(4))));
if (p.Count >= 8) { sets.Add(("8", "8 cores", First(p.Take(8)))); if (cores.Count > 8) sets.Add(("8smt", "8 cores, both threads", Both(p.Take(8)))); }
if (e.Count > 0) sets.Add(("e", $"{e.Count} E cores", First(e)));
sets.Add(("cores", $"{one.Count} cores (one per core)", one)); sets.Add(("all", $"{all.Count} threads (all)", all));
Say(Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString", null) as string ?? "processor name not read");
Say($"{kind.Id}: {steps} steps from the start; {cores.Count} cores (P {p.Count}, E {e.Count}), {all.Count} logical | {DateTime.Now:yyyy-MM-dd HH:mm}");
Say("cores (class:mask): " + string.Join(" ", cores.Select(c => $"{c.EfficiencyClass}:{c.Mask:X}")));
foreach (var (key, name, procs) in sets)
{
    if (only.Length > 0 && !only.Contains(key)) continue;
    foreach (bool flush in modes)
    {
        PinnedCrew.FlushDenormals = flush;
        using var scene = kind.Create(procs); scene.Step(2);
        double before = scene.Work, took = scene.Step(steps).TotalSeconds;
        double rate = (scene.Work - before) / took; Say($"{name,-45} {procs.Count,3} thr  {(flush ? "ftz     " : "as built")} {rate,8:F2} {kind.SpeedUnit}  {rate / procs.Count,6:F3} per thread  {took:F1} s");
    }
}
