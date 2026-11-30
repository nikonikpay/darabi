using System.Diagnostics; using Mazesta.Core.Hardware; using Mazesta.Diagnostics.Benchmarks; using Mazesta.Diagnostics.Cpu.Cfd; using Mazesta.Diagnostics.Evidence; using Mazesta.Diagnostics.Gpu.Benchmarks; using Mazesta.Diagnostics.Memory;
namespace Mazesta.Diagnostics.Gpu.Cfd;

/// <summary>
/// A simulation (the wind past the logo, the air through a PC case, the explosion or the water) as a test of the processor and its memory:
/// the long, heavy load simulation programs give them. The same problem is solved again and again from the same start, and every bit of
/// its state after the same number of steps must be the same as the first time; each time it must also be physically sane, and the small
/// check case must match its one-thread reference. A difference is an error; a run too short to solve it twice is inconclusive, not a pass.
/// Closing the window cancels it.
/// </summary>
public sealed class CpuCfdExecutor : ITestExecutor
{
    public const string SizeOption = "size";
    public static readonly TestDefinition Wind = new(new TestId("cpu.cfd"), "Test_Cpu_Cfd", 300,
    [
        new TestOption(SizeOption, "Test_Option_CfdSize", TestOptionKind.Choice, "auto", () =>
            [new("auto", "Test_Cfd_Auto", true), .. CfdCases.Grids.Select(g => new OptionChoice(g.Id, g.Id + " MB"))]),
        CfdKind.Threads,
    ]);
    public static readonly TestDefinition AirSpec = new(new TestId("cpu.air"), "Test_Cpu_Air", 300, [CfdKind.Threads]), BlastSpec = new(new TestId("cpu.blast"), "Test_Cpu_Blast", 300, [CfdKind.Threads]), WaterSpec = new(new TestId("cpu.water"), "Test_Cpu_Water", 300, [CfdKind.Threads]);

    private readonly IMemoryProbe _memory; private readonly CfdKind? _kind;   // null: the wind tunnel, its size an option
    private CpuCfdExecutor(IMemoryProbe memory, TestDefinition definition, CfdKind? kind) { _memory = memory; Definition = definition; _kind = kind; }
    public CpuCfdExecutor(IMemoryProbe memory) : this(memory, Wind, null) { }
    public static CpuCfdExecutor Air(IMemoryProbe memory) => new(memory, AirSpec, CfdKind.Air);
    public static CpuCfdExecutor Blast(IMemoryProbe memory) => new(memory, BlastSpec, CfdKind.Blast);
    public static CpuCfdExecutor Water(IMemoryProbe memory) => new(memory, WaterSpec, CfdKind.Water);
    public TestDefinition Definition { get; }

    public Task<TestRunResult> RunAsync(TestExecutionRequest request, CancellationToken ct)
    {
        var started = request.Clock.UtcNow;
        if (request.DurationSeconds <= 0) return Task.FromResult(TestRunResult.Unsupported(Definition.Id, started, "Duration must be positive."));
        var free = _memory.Read(); var kind = _kind;
        if (kind is null)
        {
            string choice = (request.Options ?? TestOptions.None(Definition)).Get(SizeOption);
            // Automatic: the ranked size, or the largest smaller one the free RAM holds.
            long ranked = CfdCases.Grids.First(g => g.Id == CfdCases.RankedGrid).Cells;
            var grid = choice == "auto" ? CfdCases.Grids.LastOrDefault(g => g.Cells <= ranked && CfdCases.Fits(g, free)) : CfdCases.Grids.FirstOrDefault(g => g.Id == choice);
            if (grid is not null) kind = CfdKind.Wind(grid);
        }
        if (kind is null || free.AvailableBytes - kind.Bytes < CfdCases.Reserve) return Task.FromResult(TestRunResult.Unsupported(Definition.Id, started, $"The simulation does not fit: {free.AvailableBytes >> 20} MB of RAM are free."));
        return CpuRenderBenchmark.OwnThread(() => Run(request, kind, started, ct));
    }

    private TestRunResult Run(TestExecutionRequest request, CfdKind kind, DateTimeOffset started, CancellationToken ct)
    {
        // How long one solution runs: a quarter of the test up to a minute; the explosion and the water half of it, up to three minutes,
        // so that the explosion goes through all its charges and the water fills far up the logo.
        bool slow = kind.Id is "blast" or "water";
        double length = request.DurationSeconds, cycle = Math.Clamp(length / (slow ? 2 : 4), 4, slow ? 180 : 60);
        var processors = CfdKind.Processors(request, Definition);
        request.Note("Log_Cfd_Start", "check: FNV-1a(every bit of the state after N steps) equal in every repeat;  small case on all threads == on one thread", processors.Count);
        ulong reference = kind.Reference(), first = 0; long target = 0, wrong = 0, compared = 0; string solved = "", firstError = ""; bool cancelled = false;
        var wall = Stopwatch.StartNew();
        void Error(string what) { wrong++; if (firstError.Length == 0) firstError = what; request.NoteError("Log_Wrong_Result", what); }
        try
        {
            using var window = new CfdWindow(ct);
            double last = 0;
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
                        one = scene.Step((int)block).TotalSeconds / block;
                        window.Show(scene, $"{compared} repeats compared, {wrong} errors"); request.Report(wall.Elapsed.TotalSeconds / length);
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
        if (compared == 0) return new(Definition.Id, TestOutcome.Inconclusive, started, finished, 0, detail + "; the run was too short to solve it twice");
        return new(Definition.Id, TestOutcome.Passed, started, finished, 0, detail);
    }
}
