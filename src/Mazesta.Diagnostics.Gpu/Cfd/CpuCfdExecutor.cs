using System.Diagnostics; using Mazesta.Core.Hardware; using Mazesta.Core.Inventory; using Mazesta.Diagnostics.Benchmarks; using Mazesta.Diagnostics.Cpu.Cfd; using Mazesta.Diagnostics.Evidence; using Mazesta.Diagnostics.Gpu.Benchmarks; using Mazesta.Diagnostics.Memory;
namespace Mazesta.Diagnostics.Gpu.Cfd;

/// <summary>
/// A simulation (the explosion or the water) as a test of the processor and its memory:
/// the long, heavy load simulation programs give them. The same problem is solved again and again from the same start, and every bit of
/// its state after the same number of steps must be the same as the first time; each time it must also be physically sane, and the small
/// check case must match its one-thread reference. A difference is an error; a run too short to solve it twice is inconclusive, not a pass.
/// Closing the window cancels it.
/// </summary>
public sealed class CpuCfdExecutor : ITestExecutor
{
    public static readonly TestDefinition BlastSpec = new(new TestId("cpu.blast"), "Test_Cpu_Blast", 300, [CfdKind.Size, CfdKind.Threads]), WaterSpec = new(new TestId("cpu.water"), "Test_Cpu_Water", 300, [CfdKind.Size, CfdKind.Threads]);

    private readonly IMemoryProbe _memory; private readonly CfdKind _kind; private readonly MemoryFactsSource? _facts;
    private CpuCfdExecutor(IMemoryProbe memory, TestDefinition definition, CfdKind kind, MemoryFactsSource? facts) { _memory = memory; Definition = definition; _kind = kind; _facts = facts; }
    public static CpuCfdExecutor Blast(IMemoryProbe memory, MemoryFactsSource? facts = null) => new(memory, BlastSpec, CfdKind.Blast, facts);
    public static CpuCfdExecutor Water(IMemoryProbe memory, MemoryFactsSource? facts = null) => new(memory, WaterSpec, CfdKind.Water, facts);
    public TestDefinition Definition { get; }

    public Task<TestRunResult> RunAsync(TestExecutionRequest request, CancellationToken ct)
    {
        var started = request.Clock.UtcNow;
        if (request.DurationSeconds <= 0) return Task.FromResult(TestRunResult.Unsupported(Definition.Id, started, "Duration must be positive."));
        var free = _memory.Read(); var kind = _kind.Sized(request, Definition);
        if (free.AvailableBytes - kind.Bytes < CfdCases.Reserve) return Task.FromResult(TestRunResult.Unsupported(Definition.Id, started, $"The simulation does not fit: {free.AvailableBytes >> 20} MB of RAM are free."));
        return CpuRenderBenchmark.OwnThread(() => Run(request, kind, started, ct));
    }

    private TestRunResult Run(TestExecutionRequest request, CfdKind kind, DateTimeOffset started, CancellationToken ct)
    {
        // How long one solution runs: half the test, up to three minutes, so that the explosion's cloud rises a good way and the water
        // fills far up the logo.
        double length = request.DurationSeconds, cycle = Math.Clamp(length / 2, 4, 180);
        var processors = CfdKind.Processors(request, Definition);
        request.Note("Log_Cfd_Start", "check: FNV-1a(every bit of the state after N steps) equal in every repeat;  small case on all threads == on one thread", processors.Count);
        ulong reference = kind.Reference(), first = 0; long target = 0, wrong = 0, compared = 0; string solved = "", firstError = ""; bool cancelled = false;
        var wall = Stopwatch.StartNew();
        void Error(string what) { wrong++; if (firstError.Length == 0) firstError = what; request.NoteError("Log_Wrong_Result", what); }
        try
        {
            using var window = new CfdWindow(kind, ct, request.Engine, _facts);
            double last = 0, solving = 0, worked = 0;
            // At least two solutions; further ones only while one still fits in the time left.
            while (target == 0 || compared == 0 || wall.Elapsed.TotalSeconds + last / 2 < length)
            {
                double from = wall.Elapsed.TotalSeconds;
                using (var scene = window.Open(kind, processors))
                {
                    double one = scene.Step(1).TotalSeconds;
                    while (target == 0 ? wall.Elapsed.TotalSeconds - from < cycle || scene.StepsDone < 3 : scene.StepsDone < target)
                    {
                        window.Token.ThrowIfCancellationRequested();
                        long block = (long)Math.Clamp(0.15 / Math.Max(one, 1e-7), 1, 100_000);
                        if (target > 0) block = Math.Min(block, target - scene.StepsDone);
                        double before = scene.Work; var took = scene.Step((int)block); one = took.TotalSeconds / block;
                        double speed = (scene.Work - before) / took.TotalSeconds; solving += took.TotalSeconds; worked += scene.Work - before;
                        window.Show(scene, $"{compared} repeats compared, {wrong} errors", new(speed, worked / solving, wall.Elapsed.TotalSeconds / length, $"stress test · {compared} repeats compared · {wrong} errors")); request.Report(wall.Elapsed.TotalSeconds / length);
                    }
                    if (target == 0) target = scene.StepsDone;
                    ulong hash = scene.Hash();
                    if (solved.Length == 0) { first = hash; solved = scene.Describe(); }
                    else { compared++; if (hash != first) Error($"repeat {compared}: the state after {target} steps differs from the first solution ({hash:X16}, was {first:X16})"); }
                    if (scene.Wrong() is { } why) Error($"after {target} steps: {why}");
                }
                if (kind.Check(processors) != reference) Error("the small check case on all threads differs from the one-thread reference");
                request.Note("Log_Cfd_Progress", null, compared, target, wrong);
                last = wall.Elapsed.TotalSeconds - from;
            }
        }
        catch (OperationCanceledException) { cancelled = true; }
        var finished = request.Clock.UtcNow;
        string detail = SensorEvidence.Join($"{(solved.Length > 0 ? solved : kind.Id)}; solved repeatedly from the same start and compared bit for bit after {target} steps",
            $"repeats compared={compared}", $"errors={wrong}", firstError.Length > 0 ? firstError : null,
            SensorEvidence.Read(request.Engine, HardwareKind.Cpu, SensorRole.CpuPackagePower, started, finished)?.Format("CPU package power", " W", includeMax: true),
            SensorEvidence.Read(request.Engine, HardwareKind.Cpu, SensorRole.CpuCoreClock, started, finished)?.Format("CPU core clock", " MHz", includeMax: true),
            SensorEvidence.CpuTemperature(request.Engine, started, finished)?.Format("CPU temperature", "°C", includeMax: true));
        if (cancelled) return new(Definition.Id, TestOutcome.Cancelled, started, finished, wrong, detail);
        if (wrong > 0) return new(Definition.Id, TestOutcome.Failed, started, finished, wrong, detail);
        if (compared == 0) return new(Definition.Id, TestOutcome.Inconclusive, started, finished, 0, detail + "; the run was too short to solve it twice") { Short = Mazesta.Core.Testing.ShortReason.NothingChecked };
        return new(Definition.Id, TestOutcome.Passed, started, finished, 0, detail);
    }
}
