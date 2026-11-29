using System.Diagnostics; using System.Globalization; using Mazesta.Core.Hardware; using Mazesta.Diagnostics.Benchmarks; using Mazesta.Diagnostics.Cpu.Cfd; using Mazesta.Diagnostics.Evidence; using Mazesta.Diagnostics.Gpu.Benchmarks; using Mazesta.Diagnostics.Memory;
namespace Mazesta.Diagnostics.Gpu.Cfd;

/// <summary>
/// The wind tunnel (<see cref="CpuCfdBenchmark"/>'s work) as a test of the processor and its memory: a long load of the kind a simulation
/// gives them. The same flow is solved again and again from the same start, and every bit of the field after the same number of steps must be
/// the same as the first time; each time the flow must also keep its mass and stay bounded, and a small flow must match its one-thread
/// reference. A difference is an error; a run too short to solve the flow twice is inconclusive, not a pass. Closing the window cancels it.
/// </summary>
public sealed class CpuCfdExecutor(IMemoryProbe memory) : ITestExecutor
{
    public const string SizeOption = "size";
    public static readonly TestDefinition Spec = new(new TestId("cpu.cfd"), "Test_Cpu_Cfd", 300,
    [
        new TestOption(SizeOption, "Test_Option_CfdSize", TestOptionKind.Choice, "auto", () =>
            [new("auto", "Test_Cfd_Auto", true), .. CfdCases.Grids.Select(g => new OptionChoice(g.Id, g.Id + " MB"))]),
    ]);
    public TestDefinition Definition => Spec;

    public Task<TestRunResult> RunAsync(TestExecutionRequest request, CancellationToken ct)
    {
        var started = request.Clock.UtcNow;
        if (request.DurationSeconds <= 0) return Task.FromResult(TestRunResult.Unsupported(Definition.Id, started, "Duration must be positive."));
        string choice = (request.Options ?? TestOptions.None(Definition)).Get(SizeOption); var free = memory.Read();
        // Automatic: the ranked size, or the largest smaller one the free RAM holds.
        long ranked = CfdCases.Grids.First(g => g.Id == CfdCases.RankedGrid).Cells;
        var grid = choice == "auto" ? CfdCases.Grids.LastOrDefault(g => g.Cells <= ranked && CfdCases.Fits(g, free)) : CfdCases.Grids.FirstOrDefault(g => g.Id == choice);
        if (grid is null || !CfdCases.Fits(grid, free)) return Task.FromResult(TestRunResult.Unsupported(Definition.Id, started, $"The chosen model does not fit: {free.AvailableBytes >> 20} MB of RAM are free."));
        return CpuRenderBenchmark.OwnThread(() => Run(request, grid, started, ct));
    }

    private TestRunResult Run(TestExecutionRequest request, CfdGrid grid, DateTimeOffset started, CancellationToken ct)
    {
        var processors = LbmSolver.AllProcessors(); double length = request.DurationSeconds, cycle = Math.Clamp(length / 4, 4, 60);
        request.Note("Log_Cfd_Start", "f_i(x+c_i, t+1) = f_i − ω(f_i − f_i^eq)  (D3Q19);  check: FNV-1a(every bit of the field after N steps) equal in every repeat;  Σρ constant", grid.Id, grid.Nx, grid.Ny, grid.Nz, processors.Count);
        ulong reference = CfdCases.Reference(), first = 0; long target = 0, wrong = 0, compared = 0; int pinned = 0; string coverage = "", firstError = ""; bool cancelled = false;
        var wall = Stopwatch.StartNew();
        void Error(string what) { wrong++; if (firstError.Length == 0) firstError = what; request.NoteError("Log_Wrong_Result", what); }
        try
        {
            using var window = new CfdWindow(ct);
            double last = 0;
            // At least two solutions of the flow; further ones only while one still fits in the time left.
            while (target == 0 || compared == 0 || wall.Elapsed.TotalSeconds + last / 2 < length)
            {
                double from = wall.Elapsed.TotalSeconds;
                using (var s = window.Open(grid))
                {
                    void Frame() { window.Show(s, $"{compared} repeats compared, {wrong} errors"); request.Report(wall.Elapsed.TotalSeconds / length); }
                    if (target == 0) { CfdCases.Measure(s, TimeSpan.FromSeconds(cycle), 3, _ => Frame(), window.Token); target = s.StepsDone; }
                    else
                    {
                        double one = 0.01;
                        while (s.StepsDone < target)
                        {
                            window.Token.ThrowIfCancellationRequested();
                            int block = (int)Math.Min(target - s.StepsDone, Math.Clamp((long)(0.1 / Math.Max(one, 1e-7)), 1, 100_000));
                            one = s.Step(block).TotalSeconds / block; Frame();
                        }
                    }
                    ulong hash = s.Hash();
                    if (first == 0) first = hash;
                    else { compared++; if (hash != first) Error($"repeat {compared}: the field after {target} steps differs from the first solution ({hash:X16}, was {first:X16})"); }
                    if (CfdCases.Wrong(s.Measure(), s.StepsDone) is { } why) Error($"after {target} steps: {why}");
                    pinned = s.Pinned; coverage = s.Coverage.Describe(Cpu.CpuTopology.Cores);
                }
                if (CfdCases.Check(processors, LbmSolver.BestWidth) != reference) Error("the check flow on all threads differs from the one-thread scalar reference");
                request.Note("Log_Cfd_Progress", null, compared, target, wrong);
                last = wall.Elapsed.TotalSeconds - from;
            }
        }
        catch (OperationCanceledException) { cancelled = true; }
        var finished = request.Clock.UtcNow;
        string detail = SensorEvidence.Join($"lattice Boltzmann wind tunnel, {grid.Nx}x{grid.Ny}x{grid.Nz} ({grid.Bytes >> 20} MB), {LbmSolver.BestWidth}, {processors.Count} threads ({pinned} pinned), {coverage}; the flow solved repeatedly from the same start and compared bit for bit after {target} steps",
            $"repeats compared={compared}", $"errors={wrong}", firstError.Length > 0 ? firstError : null,
            SensorEvidence.Read(request.Engine, HardwareKind.Cpu, SensorRole.CpuPackagePower, started, finished)?.Format("CPU package power", " W", includeMax: true),
            SensorEvidence.Read(request.Engine, HardwareKind.Cpu, SensorRole.CpuCoreClock, started, finished)?.Format("CPU core clock", " MHz", includeMax: true),
            SensorEvidence.CpuTemperature(request.Engine, started, finished)?.Format("CPU temperature", "°C", includeMax: true));
        if (cancelled) return new(Definition.Id, TestOutcome.Cancelled, started, finished, wrong, detail);
        if (wrong > 0) return new(Definition.Id, TestOutcome.Failed, started, finished, wrong, detail);
        if (compared == 0) return new(Definition.Id, TestOutcome.Inconclusive, started, finished, 0, detail + "; the run was too short to solve the flow twice");
        return new(Definition.Id, TestOutcome.Passed, started, finished, 0, detail);
    }
}
