using Mazesta.Core.Hardware; using Mazesta.Core.Health.Checkup; using Mazesta.Core.Inventory; using Mazesta.Desktop.Composition; using Mazesta.Diagnostics; using Mazesta.Diagnostics.Evidence;
using Mazesta.Diagnostics.Benchmarks; using Mazesta.Diagnostics.Gpu; using Mazesta.Hardware.Details; using Mazesta.Hardware.Nvidia; using Mazesta.Monitoring;
using Microsoft.Extensions.Logging;
namespace Mazesta.Desktop.Services;

/// <summary>The checkup of one benchmark run: what its own measurements say (<see cref="Findings"/>) and how it compares with this machine's
/// earlier runs (<see cref="Peer"/>, set a moment later by whoever holds the run log).</summary>
/// <summary>The checkup of one test of the last test session: how the test itself ended, and what the monitor's record of it says about the
/// part it loaded (nothing for a test that loads no part the checkup has rules for).</summary>
public sealed record TestCheck(string Id, string NameKey, DateTimeOffset At, TestOutcome Outcome, IReadOnlyList<Finding> Findings)
{
    public long Errors { get; init; }
    public long Checks { get; init; }
    public Mazesta.Core.Testing.ShortReason Short { get; init; }
    public long TestedBytes { get; init; }
    public double Seconds { get; init; }
    public double? FullSeconds { get; init; }
}

public sealed record CheckupRun(string Id, string NameKey, DateTimeOffset At, IReadOnlyList<Finding> Findings, Finding? Peer)
{
    public IEnumerable<Finding> All => Peer is null ? Findings : [Peer, .. Findings];
}

/// <summary>
/// The app's "is this machine working as it should" judge. It watches every benchmark: while a GPU one runs it samples what the NVIDIA driver says
/// holds the clock; when a CPU or GPU run ends it reads the monitor's record of that run and applies the checkup rules. The setup (memory, power
/// plan, drive links, drive health) is judged on request. Nothing is guessed: a rule that lacks its measurement says nothing.
/// </summary>
public sealed class CheckupService
{
    private static readonly TimeSpan PeerWait = TimeSpan.FromSeconds(20);
    private readonly PollingEngine _engine; private readonly InventoryCache _inventory; private readonly HardwareDetailsCache _details; private readonly Mazesta.Core.Providers.IDriveHealthProvider _drives; private readonly ILogger _log;
    private readonly object _lock = new();
    private readonly Dictionary<string, CheckupRun> _runs = [];
    private readonly Dictionary<BenchmarkResult, TaskCompletionSource> _settled = new(ReferenceEqualityComparer.Instance);
    private NvidiaRunProbe? _probe; private bool? _onBattery;
    private Mazesta.Core.Health.ThermalTrip? _trip; private IReadOnlyList<TestId>? _tripTests; private TestWatch? _sessionWatch; private IReadOnlyList<QueuedTest> _sessionQueue = []; private readonly List<TestRunResult> _sessionDone = []; private IReadOnlyList<TestCheck> _tests = [];

    /// <summary>A run was judged, or its standing among other systems arrived. Raised on a worker thread.</summary>
    public event Action? Changed;
    /// <summary>A test session has ended and been judged: every test's result and each judged part (processor, graphics card).</summary>
    public event Action<SessionJudgment>? SessionJudged;
    public sealed record SessionJudgment(IReadOnlyList<TestRunResult> Results, IReadOnlyList<PartJudgment> Parts, IReadOnlyList<QueuedTest> Queue, Mazesta.Core.Health.ThermalTrip? Trip = null, IReadOnlyList<TestId>? TripTests = null);

    private readonly ViewModels.TuningRecovery? _recovery; private readonly Mazesta.Core.Tuning.IGpuTuningProvider? _tuning;

    public CheckupService(BenchmarkRunner runner, PollingEngine engine, InventoryCache inventory, HardwareDetailsCache details, Mazesta.Core.Providers.IDriveHealthProvider drives, ILogger<CheckupService> log, TestEngine? tests = null,
        ViewModels.TuningRecovery? recovery = null, Mazesta.Core.Tuning.IGpuTuningProvider? tuning = null)
    {
        _engine = engine; _inventory = inventory; _details = details; _drives = drives; _log = log; _recovery = recovery; _tuning = tuning;
        runner.Started += OnStarted; runner.Finished += OnFinished;
        if (tests is not null) { tests.SessionStarted += OnTestsStarted; tests.TestCompleted += OnTestDone; tests.StateChanged += OnTestsState; tests.ThermalStopped += (trip, ids) => { lock (_lock) { _trip = trip; _tripTests = ids; } }; }
    }

    // ——— Every test session is judged as it ends: the diagnosis is made from the Tests page's own tests, whoever started them ———
    private void OnTestsStarted(IReadOnlyList<QueuedTest> queue)
    {
        string? gpu = queue.FirstOrDefault(q => q.Definition.Id.Value.StartsWith("gpu.", StringComparison.Ordinal) || q.Definition.Id.Value == PowerTest) is { } g ? GpuName(g.Options ?? new Dictionary<string, string>()) : null;
        var watch = WatchTests(gpu);
        lock (_lock) { _sessionWatch?.Dispose(); _sessionWatch = watch; _sessionQueue = queue; _sessionDone.Clear(); _sessionFindings = []; _trip = null; _tripTests = null; }
    }
    private void OnTestDone(TestId id, TestRunResult result) { lock (_lock) { _sessionDone.RemoveAll(r => r.Id == id); _sessionDone.Add(result); } }   // (a repeated test: its last run)
    private void OnTestsState(TestEngineState state)
    {
        if (state == TestEngineState.Running) return;
        TestWatch? watch; List<TestRunResult> done; IReadOnlyList<QueuedTest> queue; Mazesta.Core.Health.ThermalTrip? trip; IReadOnlyList<TestId>? tripTests;
        lock (_lock) { watch = _sessionWatch; _sessionWatch = null; done = [.. _sessionDone]; queue = _sessionQueue; trip = _trip; tripTests = _tripTests; }
        if (watch is null) return;
        IReadOnlyList<PartJudgment> parts = [];
        try
        {
            parts = watch.Judge(done);
            var checks = done.Select(r => new TestCheck(r.Id.Value, queue.FirstOrDefault(q => q.Definition.Id == r.Id)?.Definition.NameKey ?? r.Id.Value, r.FinishedAt ?? r.StartedAt, r.Outcome,
                [.. parts.SelectMany(p => p.ByTest?.GetValueOrDefault(r.Id.Value) ?? [])])
                {
                    Errors = r.ErrorCount, Checks = r.Checks, Short = r.Short, TestedBytes = r.TestedBytes, Seconds = ((r.FinishedAt ?? r.StartedAt) - r.StartedAt).TotalSeconds,
                    FullSeconds = queue.FirstOrDefault(q => q.Definition.Id == r.Id)?.Definition.DefaultDurationSeconds,
                }).ToList();
            lock (_lock) { _tests = checks; _sessionFindings = [.. parts.SelectMany(p => p.Findings)]; }
            _log.LogInformation("Checkup of the test session: {Tests}", string.Join("; ", checks.Select(c => $"{c.Id} {c.Outcome} [{string.Join(", ", c.Findings.Select(f => $"{f.Code}/{f.Level}"))}]")));
        }
        catch (Exception e) { _log.LogWarning(e, "Checkup of the test session failed"); }
        finally { watch.Dispose(); }
        Changed?.Invoke();
        if (done.Count > 0) SessionJudged?.Invoke(new(done, parts, queue, trip, tripTests));
    }

    /// <summary>The tests of the last test session of this run of the app, each with how it ended and what its measurements say, in the order they ran.</summary>
    public IReadOnlyList<TestCheck> TestRuns() { lock (_lock) return _tests; }

    /// <summary>What the last test session's measurements say about each part (a part that ran hot, above all), for its report.</summary>
    public IReadOnlyList<Finding> SessionFindings() { lock (_lock) return _sessionFindings; }
    private IReadOnlyList<Finding> _sessionFindings = [];

    public static bool IsCpu(string id) => id is "bench.cpu.single" or "bench.cpu.multi";

    private void OnStarted(IBenchmark benchmark, IReadOnlyDictionary<string, string> options)
    {
        try
        {
            lock (_lock) { _probe?.Dispose(); _probe = null; }
            _onBattery = PowerSettings.Read().OnMains is { } mains ? !mains : null;
            if (benchmark.Component == HardwareKind.Gpu) { var probe = NvidiaRunProbe.Start(GpuName(options)); lock (_lock) _probe = probe; }
        }
        catch (Exception e) { _log.LogWarning(e, "Checkup: watching the run failed"); }
    }

    private void OnFinished(RecordedBenchmark run)
    {
        NvidiaRunProbe? probe; lock (_lock) { probe = _probe; _probe = null; }
        var probed = probe?.Stop(); probe?.Dispose();
        if (run.Result.Status != BenchmarkStatus.Completed) return;
        lock (_lock) _settled[run.Result] = new(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            IReadOnlyList<Finding> findings = [];
            string id = run.Definition.Id.Value;
            if (IsCpu(id))
            {
                var cpu = _inventory.IsLoaded ? _inventory.GetAsync().Result.Cpu : null;
                string? name = cpu?.Name ?? _engine.Hardware.FirstOrDefault(n => n.Kind == HardwareKind.Cpu && n.ParentId is null)?.Name;
                findings = CpuCheck.Evaluate(CheckupTraces.Cpu(_engine, run.Result.StartedAt, run.Result.FinishedAt, id == "bench.cpu.multi", cpu?.MaxClockMhz, _onBattery, CpuSpecs.Find(name)));
            }
            else if (run.Definition.Id.Value.StartsWith("bench.gpu.", StringComparison.Ordinal))
            {
                string? name = GpuName(run.Options ?? new Dictionary<string, string>());
                var slot = SlotOf(name);
                var link = slot is null ? null : new GpuLink(probed?.Gen ?? slot.Port.CurrentGen, probed?.Width ?? slot.Port.CurrentWidth, slot.CardMaxGen, slot.CardMaxWidth, slot.Port.MaxGen, slot.Port.MaxWidth, probed?.Gen is not null);
                findings = GpuCheck.Evaluate(CheckupTraces.Gpu(_engine, run.Result.StartedAt, run.Result.FinishedAt, GpuDevices.SensorNode(_engine, name ?? ""), name, probed?.Counts, link));
            }
            lock (_lock) _runs[id] = new(id, run.Definition.NameKey, run.Result.FinishedAt, findings, _runs.GetValueOrDefault(id) is { } had && had.At == run.Result.FinishedAt ? had.Peer : null);
            _log.LogInformation("Checkup of {Id}: {Findings}", id, string.Join(", ", findings.Select(f => $"{f.Code}/{f.Level}")));
        }
        catch (Exception e) { _log.LogWarning(e, "Checkup of a benchmark run failed"); }
        Changed?.Invoke();
    }

    /// <summary>The run's standing among other systems with the same part, or null when there is none to give; either way the run is settled.</summary>
    public void SetPeer(RecordedBenchmark run, Finding? peer)
    {
        TaskCompletionSource? done;
        lock (_lock)
        {
            string id = run.Definition.Id.Value;
            if (peer is not null)
                _runs[id] = _runs.TryGetValue(id, out var r) && r.At == run.Result.FinishedAt ? r with { Peer = peer } : new(id, run.Definition.NameKey, run.Result.FinishedAt, [], peer);
            _settled.Remove(run.Result, out done);
        }
        done?.TrySetResult();
        if (peer is not null) Changed?.Invoke();
    }

    /// <summary>A run's findings for its report, once its standing among other systems has arrived (or after a short wait for it).</summary>
    public async Task<IReadOnlyList<Finding>> ForRunAsync(RecordedBenchmark run)
    {
        Task? wait; lock (_lock) wait = _settled.GetValueOrDefault(run.Result)?.Task;
        if (wait is not null) await Task.WhenAny(wait, Task.Delay(PeerWait)).ConfigureAwait(false);
        lock (_lock) return _runs.TryGetValue(run.Definition.Id.Value, out var r) && r.At == run.Result.FinishedAt ? [.. r.All] : [];
    }

    /// <summary>The tests that keep every core busy: only over them is the processor's load and clock judged (one core at a time is another matter).</summary>
    private static readonly string[] FullCpuTests = ["cpu.stress", "cpu.matrix", "cpu.linpack", "cpu.vector", "cpu.integer", "cpu.fft", "cpu.hash", "cpu.render"];
    /// <summary>The tests that hold the graphics card at a steady full load (the variable and pulsed ones leave it on purpose).</summary>
    private static readonly string[] FullGpuTests = ["gpu.steady", "gpu.thermal", "gpu.scene.d3d", "gpu.scene.rt"];
    /// <summary>The combined power test heats the processor and the card more than any other, and is judged for that alone: its clocks are what the shared power leaves.</summary>
    private const string PowerTest = "power.combined";
    private static bool IsHeat(Finding f) => f.Level != FindingLevel.Good && f.Code is FindingCode.CpuAtTjMax or FindingCode.CpuNearTjMax or FindingCode.CpuHeldAtCeiling or FindingCode.CpuHotSteady
        or FindingCode.GpuHwThermal or FindingCode.GpuThermalSlowdown or FindingCode.GpuRunsHot or FindingCode.GpuHotspotGap or FindingCode.GpuVramHot or FindingCode.GpuVramWarm;
    /// <summary>The median load under which a part is said not to have been fully used, as <see cref="CpuCheck"/> draws it.</summary>
    public const double FullLoadPercent = 85;
    private static readonly TimeSpan ShortestJudged = TimeSpan.FromSeconds(15);

    /// <summary>Starts watching a test run: on an NVIDIA card, what the driver says holds the clock. <see cref="TestWatch.Judge"/> ends it.</summary>
    public TestWatch WatchTests(string? gpuName)
    {
        NvidiaRunProbe? probe = null; bool? battery = null;
        try { battery = PowerSettings.Read().OnMains is { } mains ? !mains : null; if (gpuName is not null) probe = NvidiaRunProbe.Start(gpuName); }
        catch (Exception e) { _log.LogWarning(e, "Checkup: watching the tests failed"); }
        return new(this, probe, battery, gpuName);
    }

    /// <summary>What a part did while its tests ran, from the monitor's record: its hottest reading, its median load over the tests that load it
    /// fully (null when none of them ran or it has no such sensor), and the checkup's findings over those tests.</summary>
    /// <summary>One temperature the session reached on a part: a resource key naming the sensor and the hottest reading of it over the tests.</summary>
    public sealed record TempFigure(string Key, double C);

    public sealed record PartJudgment(HardwareKind Part, string? Name, double? TempMaxC, double? LoadPercent, IReadOnlyList<Finding> Findings, IReadOnlyDictionary<string, IReadOnlyList<Finding>>? ByTest = null, IReadOnlyList<TempFigure>? Temps = null)
    {
        public bool? FullyLoaded => LoadPercent is { } l ? l >= FullLoadPercent : null;
    }

    public sealed class TestWatch(CheckupService owner, NvidiaRunProbe? probe, bool? onBattery, string? gpuName) : IDisposable
    {
        private NvidiaRunProbe? _probe = probe;
        public void Dispose() { _probe?.Dispose(); _probe = null; }

        /// <summary>Judges the processor and the graphics card over the tests that ran (a test that did not run adds nothing).</summary>
        public IReadOnlyList<PartJudgment> Judge(IReadOnlyList<TestRunResult> results)
        {
            var probe = _probe; var probed = probe?.Stop(); Dispose();
            var ran = results.Where(r => r.Outcome is TestOutcome.Passed or TestOutcome.Failed or TestOutcome.Inconclusive && r.FinishedAt - r.StartedAt >= ShortestJudged).ToList();
            var parts = new List<PartJudgment>();
            try
            {
                if (ran.Where(r => r.Id.Value.StartsWith("cpu.", StringComparison.Ordinal) || r.Id.Value == PowerTest).ToList() is { Count: > 0 } cpuRuns) parts.Add(owner.JudgeCpu(cpuRuns, onBattery));
                if (ran.Where(r => r.Id.Value.StartsWith("gpu.", StringComparison.Ordinal) || r.Id.Value == PowerTest).ToList() is { Count: > 0 } gpuRuns && gpuName is not null) parts.Add(owner.JudgeGpu(gpuRuns, gpuName, probed, probe));
            }
            catch (Exception e) { owner._log.LogWarning(e, "Checkup of a test run failed"); }
            return owner.WithTemps(parts, results, gpuName);
        }
    }

    /// <summary>The highest reading of each temperature of a part over every test that ran on it - a test cut short by the temperature guard too, so the heat that stopped it is shown.</summary>
    private IReadOnlyList<PartJudgment> WithTemps(IReadOnlyList<PartJudgment> parts, IReadOnlyList<TestRunResult> results, string? gpuName)
    {
        var list = parts.ToList();
        IReadOnlyList<TempFigure> Figures(string prefix, HardwareKind kind, Func<HardwareNode, bool>? node, params (string Key, SensorRole[] Roles)[] sensors)
        {
            var runs = results.Where(r => (r.Id.Value.StartsWith(prefix, StringComparison.Ordinal) || r.Id.Value == PowerTest) && r.Outcome is not (TestOutcome.Unsupported or TestOutcome.NotRun) && r.FinishedAt is not null).ToList();
            // The graphics card's heat is the temperature test's (the other loads, a ray-traced scene above all, run hotter than a card ever does at the desk).
            if (runs.Where(r => r.Id.Value == "gpu.thermal").ToList() is { Count: > 0 } only) runs = only;
            var figures = new List<TempFigure>();
            foreach (var (key, roles) in sensors)
            {
                var max = runs.Select(r => SensorEvidence.ReadFirstOf(_engine, kind, r.StartedAt, r.FinishedAt!.Value, node, roles)?.Max).Where(m => m is not null).ToList();
                if (max.Count > 0) figures.Add(new(key, max.Max()!.Value));
            }
            return figures;
        }
        void Put(HardwareKind kind, string? name, IReadOnlyList<TempFigure> figures, IReadOnlyList<Finding>? found = null)
        {
            if (figures.Count == 0) return;
            int i = list.FindIndex(p => p.Part == kind);
            if (i >= 0) list[i] = list[i] with { Temps = figures, Findings = [.. list[i].Findings, .. found ?? []] };
            else list.Add(new(kind, name, null, null, found ?? [], null, figures));
        }
        try
        {
            var cpu = _inventory.IsLoaded ? _inventory.GetAsync().Result.Cpu : null;
            Put(HardwareKind.Cpu, (cpu?.Name ?? _engine.Hardware.FirstOrDefault(n => n.Kind == HardwareKind.Cpu && n.ParentId is null)?.Name)?.Trim(), Figures("cpu.", HardwareKind.Cpu, null,
                ("Done_Temp_CpuPackage", [SensorRole.CpuPackageTemp, SensorRole.CpuTctlTdie, SensorRole.CpuCoreTemp]), ("Done_Temp_CpuCore", [SensorRole.CpuCoreTemp, SensorRole.CpuCcdTemp])));
            Put(HardwareKind.Gpu, gpuName, Figures("gpu.", HardwareKind.Gpu, GpuDevices.SensorNode(_engine, gpuName ?? ""),
                ("Done_Temp_GpuCore", [SensorRole.GpuCoreTemp]), ("Done_Temp_GpuHotSpot", [SensorRole.GpuHotSpotTemp]), ("Done_Temp_GpuVram", [SensorRole.GpuVramTemp])));
            // A drive's heat is read over every test, not the drive tests alone: the machine that resets in a game does it with the card and the cores busy and the drive idle beside them.
            var drives = new List<Finding>(); var hottest = new List<double>();
            foreach (var node in _engine.Hardware.Where(n => n.Kind == HardwareKind.Storage))
            {
                var peaks = results.Where(r => r.Outcome is not (TestOutcome.Unsupported or TestOutcome.NotRun) && r.FinishedAt is not null)
                    .Select(r => SensorEvidence.Read(_engine, HardwareKind.Storage, SensorRole.StorageTemp, r.StartedAt, r.FinishedAt!.Value, n => n.Id == node.Id, null)?.Max).OfType<double>().ToList();
                if (peaks.Count == 0) continue;
                hottest.Add(peaks.Max());
                if (DriveCheck.Heat(node.Name.Trim(), peaks.Max()) is { } hot) drives.Add(hot);
            }
            // The memory's too: the card's and the processor's heat reaches the modules in every test.
            var ram = results.Where(r => r.Outcome is not (TestOutcome.Unsupported or TestOutcome.NotRun) && r.FinishedAt is not null)
                .Select(r => SensorEvidence.Read(_engine, HardwareKind.Memory, SensorRole.DimmTemp, r.StartedAt, r.FinishedAt!.Value)?.Max).Max();
            Put(HardwareKind.Memory, null, ram is { } top ? [new("Done_Temp_Ram", top)] : [], MemoryCheck.Heat(ram) is { } warm ? [warm] : []);
            Put(HardwareKind.Storage, null, hottest.Count > 0 ? [new("Done_Temp_Drive", hottest.Max())] : [], drives);
        }
        catch (Exception e) { _log.LogWarning(e, "Reading the session's temperatures failed"); }
        return list;
    }

    private PartJudgment JudgeCpu(IReadOnlyList<TestRunResult> runs, bool? onBattery)
    {
        var cpu = _inventory.IsLoaded ? _inventory.GetAsync().Result.Cpu : null;
        string? name = cpu?.Name ?? _engine.Hardware.FirstOrDefault(n => n.Kind == HardwareKind.Cpu && n.ParentId is null)?.Name;
        double? temp = null; var loads = new List<double>(); var findings = new List<Finding>(); var byTest = new Dictionary<string, IReadOnlyList<Finding>>();
        foreach (var r in runs)
        {
            bool full = FullCpuTests.Contains(r.Id.Value) && r.Detail?.Contains(Mazesta.Diagnostics.Cpu.CpuStressExecutor.PartLoadMark, StringComparison.Ordinal) != true;   // (a run asked to swing or hold back its load is not judged as a full one)
            var trace = CheckupTraces.Cpu(_engine, r.StartedAt, r.FinishedAt!.Value, full || r.Id.Value == PowerTest, cpu?.MaxClockMhz, onBattery, CpuSpecs.Find(name));
            if (trace.Temp is { Count: > 0 } t) temp = Math.Max(temp ?? double.MinValue, t.Max());
            if (r.Id.Value == PowerTest) { var heat = CpuCheck.Evaluate(trace).Where(IsHeat).ToList(); findings.AddRange(heat); byTest[r.Id.Value] = heat; }
            if (!full) continue;
            if (trace.Load?.Between(CpuCheck.WarmupSeconds, double.MaxValue) is { Count: >= CpuCheck.MinSamples } load) loads.Add(load.Median());
            var found = CpuCheck.Evaluate(trace); findings.AddRange(found); byTest[r.Id.Value] = found;
        }
        return new(HardwareKind.Cpu, name?.Trim(), temp, loads.Count > 0 ? loads.Min() : null, Worst(findings), byTest);
    }

    private PartJudgment JudgeGpu(IReadOnlyList<TestRunResult> runs, string? name, (GpuThrottleCounts Counts, int? Gen, int? Width)? probed, NvidiaRunProbe? probe)
    {
        var slot = SlotOf(name);
        var link = slot is null ? null : new GpuLink(probed?.Gen ?? slot.Port.CurrentGen, probed?.Width ?? slot.Port.CurrentWidth, slot.CardMaxGen, slot.CardMaxWidth, slot.Port.MaxGen, slot.Port.MaxWidth, probed?.Gen is not null);
        double? temp = null; var loads = new List<double>(); var findings = new List<Finding>(); var byTest = new Dictionary<string, IReadOnlyList<Finding>>();
        foreach (var r in runs)
        {
            // The driver's word over this test alone; with next to none of it, the temperatures judge.
            var throttle = probe?.Counts(r.StartedAt, r.FinishedAt!.Value) is { Samples: >= 5 } own ? own : null;
            var trace = CheckupTraces.Gpu(_engine, r.StartedAt, r.FinishedAt!.Value, GpuDevices.SensorNode(_engine, name ?? ""), name, throttle, link);
            if (trace.CoreTemp is { Count: > 0 } t) temp = Math.Max(temp ?? double.MinValue, t.Max());
            if (r.Id.Value == PowerTest) { var heat = GpuCheck.Evaluate(trace).Where(IsHeat).ToList(); findings.AddRange(heat); byTest[r.Id.Value] = heat; }
            if (!FullGpuTests.Contains(r.Id.Value)) continue;
            if (trace.Load?.Between(CpuCheck.WarmupSeconds, double.MaxValue) is { Count: >= CpuCheck.MinSamples } load) loads.Add(load.Median());
            var found = GpuCheck.Evaluate(trace); findings.AddRange(found); byTest[r.Id.Value] = found;
        }
        return new(HardwareKind.Gpu, name, temp, loads.Count > 0 ? loads.Min() : null, Worst(findings), byTest);
    }

    /// <summary>Each finding once, as its worst run had it, the gravest first.</summary>
    private static IReadOnlyList<Finding> Worst(IEnumerable<Finding> all) => [.. all.GroupBy(f => f.Code).Select(g => g.MaxBy(f => f.Level)!).OrderByDescending(f => f.Level)];

    /// <summary>The latest judged run of each benchmark in this session, newest first.</summary>
    public IReadOnlyList<CheckupRun> Runs() { lock (_lock) return [.. _runs.Values.OrderByDescending(r => r.At)]; }

    /// <summary>The machine's setup as it is now: memory, the power plan, drive links. Waits for the hardware details (the SPD chips are read once
    /// the sensor driver is up).</summary>
    public async Task<IReadOnlyList<Finding>> SetupAsync()
    {
        var inv = await _inventory.GetAsync().ConfigureAwait(false);
        var details = await _details.GetAsync().ConfigureAwait(false);
        var found = new List<Finding>();
        var power = PowerSettings.Read();
        found.AddRange(PlatformCheck.Power(power));
        try { found.AddRange(PlatformCheck.Screen(DisplayAdapters.Read(), inv.Computer?.IsPortable ?? power.HasBattery ?? true)); }
        catch (Exception e) { _log.LogWarning(e, "Checkup: reading the display adapters failed"); }
        found.AddRange(MemoryCheck.Evaluate(inv.MemoryModules, details.Spd, inv.Computer?.IsPortable ?? power.HasBattery ?? false));
        found.AddRange(PlatformCheck.Drives(details.Drives.Where(d => d.Slot is not null).Select(d => PlatformCheck.Of(d.Name, d.Slot!))));
        foreach (var (name, errors) in CheckupTraces.PcieErrors(_engine)) found.AddRange(GpuCheck.PcieErrors(errors, name));
        try { found.AddRange(DriveCheck.Evaluate(await Task.Run(_drives.Read).ConfigureAwait(false))); }
        catch (Exception e) { _log.LogWarning(e, "Checkup: reading the drives' health failed"); }
        if (await Task.Run(Mazesta.Hardware.Wmi.BitLockerReader.Read).ConfigureAwait(false) is { } volumes) found.AddRange(DriveCheck.BitLocker(volumes));
        try { found.AddRange(GpuCheck.Tuning(_recovery?.Settings is { } s ? (_recovery.Card, s) : null, (_tuning?.Devices ?? []).Select(d => (d.Name, d.ReadCurrent())).ToList())); }
        catch (Exception e) { _log.LogWarning(e, "Checkup: reading the graphics card's tuning failed"); }
        return found;
    }

    private PciSlotLink? SlotOf(string? gpuName)
    {
        if (!_details.GetAsync().IsCompletedSuccessfully || !_inventory.IsLoaded) return null;
        var gpus = _details.GetAsync().Result.Gpus; var inv = _inventory.GetAsync().Result.Gpus;
        string want = BenchmarkPeers.PartName(gpuName);
        var pnp = inv.Count == 1 ? inv[0].PnpDeviceId : inv.FirstOrDefault(g => string.Equals(BenchmarkPeers.PartName(g.Name), want, StringComparison.OrdinalIgnoreCase))?.PnpDeviceId;
        return pnp is null ? null : gpus.FirstOrDefault(g => g.PnpDeviceId == pnp)?.Slot;
    }

    /// <summary>What a run measured on the side, for explaining a gap to other systems: the part's power, its hottest reading and its clock under load.</summary>
    public static RunConditions ConditionsOf(IEnumerable<BenchmarkMetric> metrics)
    {
        var m = metrics.ToList();
        double? V(params string[] keys) { foreach (var k in keys) if (m.FirstOrDefault(x => x.Key == k) is { } x) return x.Value; return null; }
        return new(V("Bench_Cpu_Power", "Bench_Gpu_Power"), V("Bench_Cpu_TempMax", "Bench_Gpu_TempMax"), V("Bench_Cpu_PClock", "Bench_Cpu_Clock", "Bench_Cpu_ClockPeak", "Bench_Gpu_Clock"));
    }

    /// <summary>The GPU a run chose (the option holds "name|LUID"), or the one it runs on by default.</summary>
    public static string? GpuName(IReadOnlyDictionary<string, string> options)
    {
        string key = options.GetValueOrDefault(GpuDevices.OptionKey) is { Length: > 0 } chosen ? chosen : GpuDevices.Choices().FirstOrDefault()?.Value ?? "";
        int bar = key.LastIndexOf('|');
        return (bar > 0 ? key[..bar] : key) is { Length: > 0 } name ? name : null;
    }
}
