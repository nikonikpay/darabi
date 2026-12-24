using System.Diagnostics; using Mazesta.Core.Hardware; using Mazesta.Core.Inventory; using Mazesta.Diagnostics.Benchmarks; using Mazesta.Diagnostics.Cpu.Cfd; using Mazesta.Diagnostics.Gpu.Benchmarks; using Mazesta.Diagnostics.Memory;
namespace Mazesta.Diagnostics.Gpu.Cfd;

/// <summary>
/// A heavy simulation as a benchmark, one row each: an explosion, or water filling the logo. Each is a fixed amount of work, the same on
/// every machine - whole rounds of steps from the same start - solved on every logical processor with its picture beside it, for as long as
/// that takes; the number is all the work over all the time spent solving it (the picture is drawn between blocks of steps and not timed).
/// It counts only if the solver proves itself: its small check case must come out the same bits on all threads as on one, before and
/// after, and at the end the simulation must still be physically sane.
/// </summary>
public sealed class CfdSceneBenchmark : IBenchmark
{
    private readonly CfdKind _base; private readonly IMemoryProbe _memory; private readonly MemoryFactsSource? _facts;
    private CfdSceneBenchmark(CfdKind kind, TestDefinition definition, IMemoryProbe memory, MemoryFactsSource? facts) { _base = kind; Definition = definition; _memory = memory; _facts = facts; }

    /// <summary>The length one round is listed as, about what it takes a 16-core desktop processor. It is not a time limit; three and
    /// five times it ask for that many rounds.</summary>
    public const int BlastSeconds = 330, WaterSeconds = 360;
    /// <summary>A run still short of its work after this many times its listed length is given up, with no number.</summary>
    private const int GiveUp = 12;
    public static readonly TestDefinition BlastSpec = new(new TestId("bench.cpu.blast"), "Bench_Blast", BlastSeconds, [CfdKind.Size, CfdKind.Threads]), WaterSpec = new(new TestId("bench.cpu.water"), "Bench_Water", WaterSeconds, [CfdKind.Size, CfdKind.Threads]);
    public static CfdSceneBenchmark Blast(IMemoryProbe memory, MemoryFactsSource? facts = null) => new(CfdKind.Blast, BlastSpec, memory, facts);
    public static CfdSceneBenchmark Water(IMemoryProbe memory, MemoryFactsSource? facts = null) => new(CfdKind.Water, WaterSpec, memory, facts);

    public TestDefinition Definition { get; }
    public HardwareKind Component => HardwareKind.Cpu;

    public async Task<BenchmarkResult> RunAsync(TestExecutionRequest request, CancellationToken ct)
    {
        var started = request.Clock.UtcNow;
        if (request.DurationSeconds <= 0) return BenchmarkResult.Unsupported(Definition.Id, started, "Duration must be positive.");
        var free = _memory.Read(); var kind = _base.Sized(request, Definition);
        if (free.AvailableBytes - kind.Bytes < CfdCases.Reserve) return BenchmarkResult.Unsupported(Definition.Id, started, $"It needs {kind.Bytes >> 20} MB and {CfdCases.Reserve >> 20} MB beside it; {free.AvailableBytes >> 20} MB of RAM were free.");
        try { return await CpuRenderBenchmark.OwnThread(() => Run(request, kind, started, ct)).ConfigureAwait(false); }
        catch (OperationCanceledException) { return BenchmarkResult.Cancelled(Definition.Id, started, request.Clock.UtcNow); }
        catch (Exception e) { return BenchmarkResult.Error(Definition.Id, started, request.Clock.UtcNow, e); }
    }

    private BenchmarkResult Run(TestExecutionRequest request, CfdKind _kind, DateTimeOffset started, CancellationToken ct)
    {
        const string Mismatch = "The check case solved on all threads is not the one solved on one thread: the processor (or its memory) computed wrongly.";
        BenchmarkResult Wrong(string what) => BenchmarkResult.Failed(Definition.Id, started, request.Clock.UtcNow, what);
        ulong reference = _kind.Reference(); var processors = CfdKind.Processors(request, Definition);
        if (_kind.Check(processors) != reference) return Wrong(Mismatch);
        using var window = new CfdWindow(_kind, ct, request.Engine, _facts);
        using var scene = window.Open(_kind, processors);
        int rounds = Math.Max(1, request.DurationSeconds / Definition.DefaultDurationSeconds); long target = (long)rounds * _kind.Round;
        var cap = TimeSpan.FromSeconds((double)GiveUp * rounds * Definition.DefaultDurationSeconds);
        var speeds = new List<double>(); double seconds = 0;
        double one = scene.Step(1).TotalSeconds;   // uncounted: the first step finds the caches cold
        double first = scene.Work;
        var from = request.Clock.UtcNow; var wall = Stopwatch.StartNew();
        while (scene.StepsDone < target)
        {
            window.Token.ThrowIfCancellationRequested();
            if (wall.Elapsed > cap) return new(Definition.Id, BenchmarkStatus.Cancelled, started, request.Clock.UtcNow, [], CfdKind.Inv($"Given up after {cap.TotalMinutes:F0} minutes at step {scene.StepsDone} of {target}: no result."));
            int block = (int)Math.Clamp(0.15 / Math.Max(one, 1e-7), 1, target - scene.StepsDone);
            double before = scene.Work, took = scene.Step(block).TotalSeconds, rate = (scene.Work - before) / took;
            one = took / block; seconds += took; speeds.Add(rate);
            window.Show(scene, CfdKind.Inv($"{rate:0.###} {_kind.SpeedUnit}, {(double)scene.StepsDone / target:P0} of the work"), new(rate, (scene.Work - first) / seconds, (double)scene.StepsDone / target, CfdKind.Inv($"step {scene.StepsDone} of {target} · round {Math.Min(rounds, (scene.StepsDone - 1) / _kind.Round + 1)} of {rounds}")));
            request.Report((double)scene.StepsDone / target);
        }
        var to = request.Clock.UtcNow;
        if (scene.Wrong() is { } why) return Wrong($"After {scene.StepsDone} steps: {why}.");
        if (_kind.Check(processors) != reference) return Wrong(Mismatch);

        double speed = (scene.Work - first) / seconds;
        List<BenchmarkMetric> metrics = [new(_kind.SpeedKey, speed, _kind.SpeedUnit), new("Bench_Cfd_Seconds", seconds, "s"), new("Bench_Cfd_Steps", scene.StepsDone, ""), .. scene.Reached(), new("Bench_Threads", scene.Crew.Count, "")];
        CpuBenchmark.AddConditions(metrics, request, true, from, to, scene.Crew.Count < Environment.ProcessorCount);
        string detail = scene.Describe() + CfdKind.Inv($"; a fixed work, the same on every machine: {rounds} round(s) of {_kind.Round} steps from the same start; the speed is all of it over all the time spent solving, from step 2 on ({seconds:F2} s; median block {CfdCases.Middle(speeds):F3} {_kind.SpeedUnit}); check case equal on all threads and on one before and after ({reference:X16}); the picture is drawn between blocks and is not timed.");
        return new(Definition.Id, BenchmarkStatus.Completed, started, request.Clock.UtcNow, metrics, detail);
    }
}
