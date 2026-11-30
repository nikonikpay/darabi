using System.Diagnostics; using Mazesta.Core.Hardware; using Mazesta.Diagnostics.Benchmarks; using Mazesta.Diagnostics.Cpu.Cfd; using Mazesta.Diagnostics.Gpu.Benchmarks; using Mazesta.Diagnostics.Memory;
namespace Mazesta.Diagnostics.Gpu.Cfd;

/// <summary>
/// A heavy simulation as a benchmark, one row each: the air through a PC case, an explosion, or water filling the logo. Each is one fixed
/// problem, the same on every machine, solved on every logical processor for the run's length with its picture beside it; the number is the
/// median speed of the solver's blocks of steps (the picture is drawn between them and not timed). How far it got in that time (the
/// explosion's time, the water's level) is kept beside it. It counts only if the solver proves itself: its small check case must come out
/// the same bits on all threads as on one, before and after, and at the end the simulation must still be physically sane.
/// </summary>
public sealed class CfdSceneBenchmark : IBenchmark
{
    private readonly CfdKind _kind; private readonly IMemoryProbe _memory;
    private CfdSceneBenchmark(CfdKind kind, TestDefinition definition, IMemoryProbe memory) { _kind = kind; Definition = definition; _memory = memory; }

    public static readonly TestDefinition AirSpec = new(new TestId("bench.cpu.air"), "Bench_Air", 180, [CfdKind.Threads]), BlastSpec = new(new TestId("bench.cpu.blast"), "Bench_Blast", 180, [CfdKind.Threads]), WaterSpec = new(new TestId("bench.cpu.water"), "Bench_Water", 180, [CfdKind.Threads]);
    public static CfdSceneBenchmark Air(IMemoryProbe memory) => new(CfdKind.Air, AirSpec, memory);
    public static CfdSceneBenchmark Blast(IMemoryProbe memory) => new(CfdKind.Blast, BlastSpec, memory);
    public static CfdSceneBenchmark Water(IMemoryProbe memory) => new(CfdKind.Water, WaterSpec, memory);

    public TestDefinition Definition { get; }
    public HardwareKind Component => HardwareKind.Cpu;

    public async Task<BenchmarkResult> RunAsync(TestExecutionRequest request, CancellationToken ct)
    {
        var started = request.Clock.UtcNow;
        if (request.DurationSeconds <= 0) return BenchmarkResult.Unsupported(Definition.Id, started, "Duration must be positive.");
        var free = _memory.Read();
        if (free.AvailableBytes - _kind.Bytes < CfdCases.Reserve) return BenchmarkResult.Unsupported(Definition.Id, started, $"It needs {_kind.Bytes >> 20} MB and {CfdCases.Reserve >> 20} MB beside it; {free.AvailableBytes >> 20} MB of RAM were free.");
        try { return await CpuRenderBenchmark.OwnThread(() => Run(request, started, ct)).ConfigureAwait(false); }
        catch (OperationCanceledException) { return BenchmarkResult.Cancelled(Definition.Id, started, request.Clock.UtcNow); }
        catch (Exception e) { return BenchmarkResult.Error(Definition.Id, started, request.Clock.UtcNow, e); }
    }

    private BenchmarkResult Run(TestExecutionRequest request, DateTimeOffset started, CancellationToken ct)
    {
        const string Mismatch = "The check case solved on all threads is not the one solved on one thread: the processor (or its memory) computed wrongly.";
        BenchmarkResult Wrong(string what) => BenchmarkResult.Failed(Definition.Id, started, request.Clock.UtcNow, what);
        ulong reference = _kind.Reference(); var processors = CfdKind.Processors(request, Definition);
        if (_kind.Check(processors) != reference) return Wrong(Mismatch);
        using var window = new CfdWindow(ct);
        using var scene = window.Open(_kind, processors);
        var length = TimeSpan.FromSeconds(request.DurationSeconds);
        var speeds = new List<double>(); long counted = 0; double seconds = 0, work = 0;
        double one = scene.Step(1).TotalSeconds;   // uncounted: the first step finds the caches cold
        var from = request.Clock.UtcNow; var wall = Stopwatch.StartNew();
        while (wall.Elapsed < length || speeds.Count < 3)
        {
            window.Token.ThrowIfCancellationRequested();
            int block = (int)Math.Clamp(0.15 / Math.Max(one, 1e-7), 1, 100_000);
            bool measured = scene.StepsDone <= _kind.Window || speeds.Count < 3;
            double before = scene.Work, took = scene.Step(block).TotalSeconds, rate = (scene.Work - before) / took;
            one = took / block;
            if (measured) { counted += block; seconds += took; work += scene.Work - before; speeds.Add(rate); }
            window.Show(scene, CfdKind.Inv($"{rate:0.###} {_kind.SpeedUnit}"));
            request.Report(wall.Elapsed / length);
        }
        var to = request.Clock.UtcNow;
        if (scene.Wrong() is { } why) return Wrong($"After {scene.StepsDone} steps: {why}.");
        if (_kind.Check(processors) != reference) return Wrong(Mismatch);

        double speed = CfdCases.Middle(speeds);
        List<BenchmarkMetric> metrics = [new(_kind.SpeedKey, speed, _kind.SpeedUnit), new("Bench_Cfd_Steps", scene.StepsDone, ""), .. scene.Reached(), new("Bench_Threads", scene.Crew.Count, "")];
        CpuBenchmark.AddConditions(metrics, request, true, from, to, scene.Crew.Count < Environment.ProcessorCount);
        string detail = scene.Describe() + CfdKind.Inv($"; {counted} measured steps in {seconds:F2} s of solving (median block {speed:F3} {_kind.SpeedUnit}, average {work / seconds:F3}); check case equal on all threads and on one before and after ({reference:X16}); the picture is drawn between blocks and is not timed.")
            + (_kind.Window < long.MaxValue ? $" The speed is measured over the blocks within the first {_kind.Window} steps, the same stretch on every machine." : "");
        return new(Definition.Id, BenchmarkStatus.Completed, started, request.Clock.UtcNow, metrics, detail);
    }
}
