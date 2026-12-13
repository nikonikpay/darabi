// The explosion as one file to compare processors by. A fixed work, the same on every machine: the whole round of 240 steps from the same
// start, on a grid coarser than the one the app's scene was built on (same solver, same physics, same 60 pressure iterations a step).
// The number is MCUPS: cell updates solved over the time spent solving them; the picture is drawn between blocks and is not timed.
//   BlastBench.exe                 all threads
//   BlastBench.exe cores           one thread per physical core
//   BlastBench.exe all 1.25        another grid fineness (1 is the default, 1.25 the full-size grid)
using System.Diagnostics; using System.Globalization; using Mazesta.Diagnostics.Cpu; using Mazesta.Diagnostics.Cpu.Cfd; using Mazesta.Diagnostics.Gpu.Cfd;
using Microsoft.Win32;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
bool perCore = args.Length > 0 && args[0] == "cores";
float scale = args.Length > 1 ? float.Parse(args[1]) : 1f;
var processors = perCore ? PinnedCrew.OnePerCore() : PinnedCrew.AllProcessors();
var kind = CfdKind.BlastAt(scale); var (nx, ny, nz) = BlastScene.Size(scale);
string name = Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString", null) as string ?? "unknown processor";
var report = new List<string>();
void Say(string s) { Console.WriteLine(s); report.Add(s); }
int code = 1;
try
{
    Say($"Mazesta explosion benchmark — {DateTime.Now:yyyy-MM-dd HH:mm}");
    Say($"{name.Trim()}, {CpuTopology.Cores.Count} cores, {processors.Count} threads used, {GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 1073741824.0:0} GB RAM, {Environment.MachineName}");
    Say($"grid {nx}x{ny}x{nz} = {(double)nx * ny * nz / 1e6:0.00} M cells, {kind.Round} steps");
    Say("Close other programs while it runs. Closing the picture window cancels it.");
    ulong reference = kind.Reference();
    if (kind.Check(processors) != reference) throw new InvalidOperationException("self-check failed: all threads and one thread gave different results");
    using var window = new CfdWindow(kind, default);
    using var scene = window.Open(kind, processors);
    double one = scene.Step(1).TotalSeconds, first = scene.Work, seconds = 0;   // step 1 is not counted: cold caches
    while (scene.StepsDone < kind.Round)
    {
        window.Token.ThrowIfCancellationRequested();
        int block = (int)Math.Clamp(0.15 / Math.Max(one, 1e-7), 1, kind.Round - scene.StepsDone);
        double before = scene.Work, took = scene.Step(block).TotalSeconds; one = took / block; seconds += took;
        window.Show(scene, $"{(scene.Work - before) / took:0.0} MCUPS, {(double)scene.StepsDone / kind.Round:P0}", new((scene.Work - before) / took, (scene.Work - first) / seconds, (double)scene.StepsDone / kind.Round, $"step {scene.StepsDone} of {kind.Round}"));
        Console.Write($"\r  step {scene.StepsDone} of {kind.Round}   ");
    }
    Console.WriteLine();
    if (scene.Wrong() is { } why) throw new InvalidOperationException("the simulation went wrong: " + why);
    if (kind.Check(processors) != reference) throw new InvalidOperationException("self-check after the run failed");
    Say($"solve time {seconds:0.0} s (without the picture), self-check passed");
    Say(scene.Describe()[(scene.Describe().LastIndexOf("; ") + 2)..]);
    Say("");
    Say($"  RESULT: {(scene.Work - first) / seconds:0.00} MCUPS   (higher is faster)");
    code = 0;
}
catch (OperationCanceledException) { Say("Cancelled: no result."); }
catch (Exception e) { Say("No result: " + e.Message); }
string file = Path.Combine(Path.GetDirectoryName(Environment.ProcessPath)!, $"explosion-{Environment.MachineName}-{(perCore ? "cores" : "all")}-{DateTime.Now:yyyyMMdd-HHmmss}.txt");
try { File.WriteAllLines(file, report); Console.WriteLine($"Saved: {file}"); } catch (Exception e) { Console.WriteLine("Not saved: " + e.Message); }
if (!Console.IsInputRedirected && !args.Contains("--no-wait")) { Console.WriteLine("Press Enter to close."); Console.ReadLine(); }
return code;
