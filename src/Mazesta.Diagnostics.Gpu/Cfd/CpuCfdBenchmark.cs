using System.Diagnostics; using System.Globalization; using Mazesta.Core.Hardware; using Mazesta.Diagnostics.Benchmarks; using Mazesta.Diagnostics.Cpu.Cfd; using Mazesta.Diagnostics.Gpu.Benchmarks; using Mazesta.Diagnostics.Memory;
namespace Mazesta.Diagnostics.Gpu.Cfd;

/// <summary>
/// The processor as a simulation program uses it: the wind past the Mazesta logo (<see cref="LbmSolver"/>), solved on a sweep of model
/// sizes from one a desktop's cache holds to several gigabytes, so that what the cache gives and what the memory's bandwidth gives are seen
/// apart. Each size has the same share of the run and is measured in million cells updated a second: the median of its blocks of steps, timed
/// without the picture, which is drawn while the solver's threads wait. The run is ranked by one size every machine with 8 GB can run; a size that does not fit in
/// the free RAM is named as not run. Nothing is counted unless the solver proves itself: a small flow solved on all threads must come out the
/// same bits as on one thread in plain floats, before and after, and every size must keep its mass and stay finite and bounded.
/// It lives with the GPU tests only because the logo and the window do.
/// </summary>
public sealed class CpuCfdBenchmark(IMemoryProbe memory) : IBenchmark
{
    public static readonly TestDefinition Spec = new(new TestId("bench.cpu.cfd"), "Bench_Cfd", 180, [CfdKind.Threads]);
    public TestDefinition Definition => Spec;
    public HardwareKind Component => HardwareKind.Cpu;
    /// <summary>The share of the run that only shows the flow develop (on the 90 MB model), before the measured sizes.</summary>
    private const double ShowShare = 0.15;
    private const string ShownGrid = "90";

    public async Task<BenchmarkResult> RunAsync(TestExecutionRequest request, CancellationToken ct)
    {
        var started = request.Clock.UtcNow;
        if (request.DurationSeconds <= 0) return BenchmarkResult.Unsupported(Definition.Id, started, "Duration must be positive.");
        try { return await CpuRenderBenchmark.OwnThread(() => Run(request, started, ct)).ConfigureAwait(false); }
        catch (OperationCanceledException) { return BenchmarkResult.Cancelled(Definition.Id, started, request.Clock.UtcNow); }
        catch (Exception e) { return BenchmarkResult.Error(Definition.Id, started, request.Clock.UtcNow, e); }
    }

    private BenchmarkResult Run(TestExecutionRequest request, DateTimeOffset started, CancellationToken ct)
    {
        var processors = CfdKind.Processors(request, Definition);
        ulong reference = CfdCases.Reference();
        BenchmarkResult Wrong(string what) => BenchmarkResult.Failed(Definition.Id, started, request.Clock.UtcNow, what);
        bool Computes() => CfdCases.Check(processors, LbmSolver.BestWidth) == reference;
        const string Mismatch = "The check flow solved on all threads is not the one solved on one thread in plain floats: the processor (or its memory) computed wrongly.";
        if (!Computes()) return Wrong(Mismatch);

        using var window = new CfdWindow(ct);
        double length = request.DurationSeconds, share = length * (1 - ShowShare) / CfdCases.Grids.Count;
        var shown = CfdCases.Grids.First(g => g.Id == ShownGrid);
        if (CfdCases.Fits(shown, memory.Read()))
        {
            using var scene = (WindScene)window.Open(CfdKind.Wind(shown), processors, $"{shown.Id} MB"); var wall = Stopwatch.StartNew();
            CfdCases.Measure(scene.Solver, TimeSpan.FromSeconds(length * ShowShare), 1, _ => { window.Show(scene, "showing the flow (not measured)"); request.Report(wall.Elapsed.TotalSeconds / length); }, window.Token);
            if (scene.Wrong() is { } why) return Wrong($"While showing the flow: {why}.");
        }

        var speeds = new List<BenchmarkMetric>(); var times = new List<BenchmarkMetric>(); var notes = new List<string>(); string coverage = ""; int threads = 0, pinned = 0;
        var from = request.Clock.UtcNow;
        for (int i = 0; i < CfdCases.Grids.Count; i++)
        {
            var grid = CfdCases.Grids[i]; double before = length * ShowShare + i * share; request.Report(before / length);
            var free = memory.Read();
            if (!CfdCases.Fits(grid, free)) { notes.Add($"{grid.Id} MB not run: it needs {grid.Bytes >> 20} MB and {CfdCases.Reserve >> 20} MB beside it, {free.AvailableBytes >> 20} MB were free"); continue; }
            try
            {
                using var scene = (WindScene)window.Open(CfdKind.Wind(grid), processors, $"{grid.Id} MB"); var s = scene.Solver; var wall = Stopwatch.StartNew();
                var (steps, seconds, rate) = CfdCases.Measure(s, TimeSpan.FromSeconds(share), 3, mlups =>
                {
                    window.Show(scene, string.Create(CultureInfo.InvariantCulture, $"{mlups:0} MLUPS"));
                    request.Report((before + Math.Min(share, wall.Elapsed.TotalSeconds)) / length);
                }, window.Token);
                var state = s.Measure();
                if (CfdCases.Wrong(state, s.StepsDone) is { } why) return Wrong($"The {grid.Id} MB flow after {s.StepsDone} steps: {why}.");
                bool ranked = grid.Id == CfdCases.RankedGrid;
                speeds.Insert(ranked ? 0 : speeds.Count, new(ranked ? "Bench_Cfd_Mlups" : "Bench_Cfd_S" + grid.Id, rate, "MLUPS"));
                times.Add(new("Bench_Cfd_T" + grid.Id, grid.Nx / CfdCases.Inflow * grid.Cells / (rate * 1e6), "s"));
                threads = s.Threads; pinned = s.Pinned; coverage = s.Coverage.Describe(Cpu.CpuTopology.Cores);
                notes.Add(string.Create(CultureInfo.InvariantCulture, $"{grid.Id} MB: {grid.Nx}x{grid.Ny}x{grid.Nz}, {steps} measured steps in {seconds:F2} s (median block {rate:F1} MLUPS, average {grid.Cells * (double)steps / seconds / 1e6:F1}), mass error {state.MassError:G2}, top speed {state.MaxSpeed:F3}"));
            }
            catch (OutOfMemoryException e) { notes.Add($"{grid.Id} MB not run: {e.Message}"); }
        }
        var to = request.Clock.UtcNow;
        if (!Computes()) return Wrong(Mismatch);
        if (speeds.Count == 0) return BenchmarkResult.Unsupported(Definition.Id, started, "No size fits in the free RAM. " + string.Join("; ", notes));

        List<BenchmarkMetric> metrics = [.. speeds, .. times, new("Bench_Threads", threads, "")];
        CpuBenchmark.AddConditions(metrics, request, true, from, to, threads < Environment.ProcessorCount);
        string width = LbmSolver.BestWidth switch { LbmWidth.Avx512 => "AVX-512", LbmWidth.Avx2 => "AVX2 + FMA", _ => "scalar (no AVX2)" };
        string detail = $"lattice Boltzmann wind tunnel (D3Q19, one relaxation time, single precision, two copies of the field), {width}, {threads} threads, one pinned to each {(threads == Cpu.CpuTopology.Cores.Count ? "physical core" : "logical processor")} ({pinned} pinned), {coverage}. "
            + string.Join("; ", notes) + string.Create(CultureInfo.InvariantCulture, $". Check flow on all threads equal to the one-thread scalar reference before and after ({reference:X16}). ")
            + string.Create(CultureInfo.InvariantCulture, $"A size's time for the wind to cross the tunnel once is its length / {CfdCases.Inflow} steps at the measured rate. A speed is the median of blocks of about 0.1 s of solver steps (the average is beside it above); the view is drawn between blocks and is not timed.");
        return new(Definition.Id, BenchmarkStatus.Completed, started, request.Clock.UtcNow, metrics, detail);
    }
}
