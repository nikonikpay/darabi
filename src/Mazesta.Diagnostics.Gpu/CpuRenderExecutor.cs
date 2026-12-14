using System.Globalization; using System.Runtime.Intrinsics.X86; using Mazesta.Core.Hardware; using Mazesta.Diagnostics.Benchmarks; using Mazesta.Diagnostics.Evidence; using Mazesta.Diagnostics.Gpu.Benchmarks; using Mazesta.Diagnostics.Gpu.Render; using Mazesta.Diagnostics.Gpu.Scene;
namespace Mazesta.Diagnostics.Gpu;

/// <summary>
/// The processor's render (<see cref="CpuRenderBenchmark"/>'s work: the garden path-traced, progressively, in a window) as a test of the
/// processor: a long, branchy, memory-wide load of the kind a renderer gives it, on every logical processor or on one thread. What makes
/// it a test is that nothing is taken on trust: every tile of every pass is drawn twice - as a rule by two different threads - and the two
/// must be the same bits (<see cref="ProgressiveRender"/>). A tile that differs is an error; a run too short to compare one is inconclusive, not a pass.
/// It lives with the GPU tests only because the garden does. Closing the window cancels the run.
/// </summary>
public sealed class CpuRenderExecutor(bool allThreads, Mazesta.Core.Inventory.MemoryFactsSource? facts = null) : ITestExecutor
{
    public static readonly TestDefinition Multi = new(new TestId("cpu.render"), "Test_Cpu_Render", 300, [CpuRenderBenchmark.Engine()]);
    public static readonly TestDefinition Single = new(new TestId("cpu.render.single"), "Test_Cpu_Render_Single", 300, [CpuRenderBenchmark.Engine()]);
    public TestDefinition Definition => allThreads ? Multi : Single;

    public Task<TestRunResult> RunAsync(TestExecutionRequest request, CancellationToken ct)
    {
        var started = request.Clock.UtcNow;
        if (request.DurationSeconds <= 0) return Task.FromResult(TestRunResult.Unsupported(Definition.Id, started, "Duration must be positive."));
        return CpuRenderBenchmark.OwnThread(() => Run(request, started, ct));
    }

    /// <summary>One renderer's part of a run: what it drew, how many tiles were compared and how many differed.</summary>
    private sealed record EngineRun(string Engine, TestOutcome Outcome, long Wrong, long Compared, double Mrays, string Text);

    /// <summary>The test runs one renderer (the option) or, by default, all of them one after another: the own engine, the own engine with AVX-512 off (only on a
    /// processor that has it) and Embree, the time shared equally. It passes only when every renderer that ran passed.</summary>
    private TestRunResult Run(TestExecutionRequest request, DateTimeOffset started, CancellationToken ct)
    {
        int threads = allThreads ? Environment.ProcessorCount : 1;
        string choice = (request.Options ?? TestOptions.None(Definition)).Get(CpuRenderBenchmark.EngineOption);
        List<string> engines = choice == BenchmarkRecords.RenderEngineAll ? [.. BenchmarkRecords.RenderEngines.Where(e => Avx512F.IsSupported || e != "own-off")] : [choice];
        double seconds = request.DurationSeconds / (double)engines.Count; var runs = new List<EngineRun>(); bool cancelled = false;
        for (int i = 0; i < engines.Count && !cancelled; i++)
        {
            int at = i; var run = RunEngine(request, engines[i], threads, seconds, p => request.Report((at + p) / engines.Count), ct);
            if (run is null) cancelled = true; else runs.Add(run);
        }
        var finished = request.Clock.UtcNow;
        foreach (var r in runs.Where(r => r.Wrong > 0)) request.NoteError("Log_Wrong_Result", $"{r.Engine}: {r.Wrong} of {r.Compared} tiles differed between their two drawings");
        string detail = SensorEvidence.Join([string.Create(CultureInfo.InvariantCulture, $"path tracing, {CpuRenderBenchmark.Width}x{CpuRenderBenchmark.Height} progressive, on {threads} thread(s), {seconds:F0} s per renderer"),
            .. runs.Select(r => $"{r.Engine}: {r.Text}"),
            SensorEvidence.Read(request.Engine, HardwareKind.Cpu, SensorRole.CpuPackagePower, started, finished)?.Format("CPU package power", " W", includeMax: true),
            SensorEvidence.Read(request.Engine, HardwareKind.Cpu, SensorRole.CpuCoreClock, started, finished)?.Format("CPU core clock", " MHz", includeMax: true),
            SensorEvidence.CpuTemperature(request.Engine, started, finished)?.Format("CPU temperature", "°C", includeMax: true)]);
        long wrong = runs.Sum(r => r.Wrong);
        if (cancelled) return new(Definition.Id, TestOutcome.Cancelled, started, finished, wrong, detail);
        var ran = runs.Where(r => r.Outcome != TestOutcome.Unsupported).ToList();
        if (ran.Count == 0) return TestRunResult.Unsupported(Definition.Id, started, detail);
        var outcome = ran.Any(r => r.Outcome == TestOutcome.Failed) ? TestOutcome.Failed : ran.Any(r => r.Outcome == TestOutcome.Inconclusive) ? TestOutcome.Inconclusive : TestOutcome.Passed;
        long compared = runs.Sum(r => r.Compared);
        return new(Definition.Id, outcome, started, finished, wrong, detail)
        { Checks = compared, Short = outcome != TestOutcome.Inconclusive ? 0 : compared > 0 ? Mazesta.Core.Testing.ShortReason.Time : Mazesta.Core.Testing.ShortReason.NothingChecked };
    }

    /// <summary>One renderer for <paramref name="seconds"/>; null when it was cancelled. The own engine and Embree draw every tile twice and compare; the
    /// AVX-512 off run is a process of its own (the JIT reads the switch at start) and is held to its before-and-after check picture.</summary>
    private EngineRun? RunEngine(TestExecutionRequest request, string engine, int threads, double seconds, Action<double> progress, CancellationToken ct)
    {
        const int width = CpuRenderBenchmark.Width, height = CpuRenderBenchmark.Height;
        if (engine == "own-off" && Avx512F.IsSupported)
        {
            var (answer, error, stopped) = CpuRenderBenchmark.RunChild(request, threads, seconds, ct, progress);
            if (stopped) return null;
            if (answer is null) { request.NoteError("Log_Wrong_Result", error!); return new(engine, TestOutcome.Failed, 0, 0, 0, error!); }
            double m = answer.Rays / Math.Max(0.001, answer.Seconds) / 1e6;
            return new(engine, TestOutcome.Passed, 0, 0, m, string.Create(CultureInfo.InvariantCulture, $"AVX-512 off in a process of its own, check picture {answer.Check:X16} equal before and after, {m:F2} Mrays/s"));
        }
        if (engine == "embree" && !Embree.TryLoad(out string why)) return new(engine, TestOutcome.Unsupported, 0, 0, 0, "not run: Embree is not available on this machine: " + why);
        request.Note("Log_CpuRender_Start", "L = Le + ∫ f·Li·cosθ dω, path traced (sun and lamps asked directly, GGX gloss, up to 8 surfaces a path);  check: every tile of every pass drawn twice, FNV-1a(bits of its samples) equal", threads, width, height);
        var scene = new RenderScene(GardenScene.Embedded, embree: engine == "embree");
        var render = new ProgressiveRender(scene, width, height, twice: true); var pacer = new LogPacer();
        bool done = CpuRenderBenchmark.Watch(render, threads, TimeSpan.FromSeconds(seconds), progress, ct,
            () => { if (pacer.Due()) request.Note("Log_CpuRender_Progress", null, render.Passes.ToString("F1", CultureInfo.InvariantCulture), render.Checked, render.Wrong); },
            new(scene, CpuRenderBenchmark.EngineName(engine), request.Engine, facts));
        if (!done) return null;
        long wrong = render.Wrong, compared = render.Checked; double mrays = render.Rays / Math.Max(0.001, render.Elapsed.TotalSeconds) / 1e6;
        string text = string.Create(CultureInfo.InvariantCulture, $"{mrays:F2} Mrays/s, tiles compared={compared}, differing={wrong}");
        if (compared == 0) return new(engine, TestOutcome.Inconclusive, 0, 0, mrays, text + " (too short for one tile to be drawn twice)");
        return new(engine, wrong > 0 ? TestOutcome.Failed : TestOutcome.Passed, wrong, compared, mrays, text);
    }
}
