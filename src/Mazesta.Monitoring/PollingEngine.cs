using System.Diagnostics; using Mazesta.Core.Hardware; using Mazesta.Core.Time; using Mazesta.Core.Providers;
namespace Mazesta.Monitoring;
public enum EngineState { Stopped, Running, Paused, Failed }
public sealed class PollingEngine : IDisposable
{
    public const string KeyPollOverrun = "Engine.PollOverrun", KeyEngineFailed = "Engine.Failed", KeySubscriberFailed = "Engine.SubscriberFailed";
    private readonly IClock _clock; private readonly MonitoringOptions _options; private readonly IEventLog _events;
    private readonly Dictionary<HardwareId, DateTimeOffset> _nextDue = []; private readonly object _lock = new();
    private readonly ManualResetEventSlim _wake = new(false); private Thread? _thread; private volatile bool _stopRequested; private bool _providerStarted;
    private bool _disposed;
    public const int MaxFailures = 5;
    private int _failures;
    private long _sequence; private DateTimeOffset _lastOverrunLog = DateTimeOffset.MinValue; private volatile EngineState _state = EngineState.Stopped;
    public ISensorProvider Provider { get; } public HistoryStore History { get; } public SensorStatistics Statistics { get; }
    public TimeSpan FastInterval { get; private set; }
    public IReadOnlyList<HardwareNode> Hardware => Provider.Hardware;
    public EngineState State { get => _state; private set { if (_state == value) return; _state = value; StateChanged?.Invoke(value); } }
    public event Action<SensorSnapshot>? SnapshotPublished; public event Action<EngineState>? StateChanged;

    public PollingEngine(ISensorProvider provider, IClock clock, MonitoringOptions options, IEventLog events)
    { Provider = provider; _clock = clock; _options = options; _events = events; FastInterval = options.FastInterval; History = new HistoryStore(clock.UtcNow); Statistics = new SensorStatistics(clock.UtcNow); }

    /// <summary>Completes once the provider has finished starting, whether it came up or not (three minutes at most: nothing waits for ever). While it starts,
    /// it finds the memory modules over the SMBus, so whatever else uses that bus waits here.</summary>
    public Task SettledAsync()
    {
        static bool Settled(ProviderStatus s) => s.State is ProviderState.Ready or ProviderState.Degraded or ProviderState.Failed;
        if (Settled(Provider.Status)) return Task.CompletedTask;
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void On(ProviderStatus s) { if (Settled(s)) { Provider.StatusChanged -= On; done.TrySetResult(); } }
        Provider.StatusChanged += On;
        if (Settled(Provider.Status)) On(Provider.Status);
        return Task.WhenAny(done.Task, Task.Delay(TimeSpan.FromMinutes(3)));
    }

    public void Start()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(PollingEngine));
        lock (_lock)
        {
            if (_thread is { IsAlive: true }) return;
            _stopRequested = false; State = EngineState.Running;
            // Above normal: a renderer or Cinebench loading every core at normal priority starved the reads, and the overlay showed dashes for half a minute.
            _thread = new Thread(Loop) { Name = "Mazesta.Polling", IsBackground = true, Priority = ThreadPriority.AboveNormal }; _thread.Start();
        }
    }
    public void Stop()
    {
        if (_disposed) return;
        _stopRequested = true; _wake.Set();
        bool stopped = true;
        lock (_lock)
        {
            if (_thread is { } t)
            {
                if (t.Join(TimeSpan.FromSeconds(10))) _thread = null;
                // The thread is still running and may still touch _wake and the provider. Keep the
                // reference (Start() refuses while it is alive) and do NOT claim the engine stopped.
                else { stopped = false; _events.Log(EventLevel.Error, KeyEngineFailed, "Polling thread did not stop within 10 s"); }
            }
        }
        if (stopped && State != EngineState.Failed) State = EngineState.Stopped;
    }
    /// <summary>Brings every storage node's next poll forward so a changed StoragePollInterval takes
    /// effect on the next tick instead of after the old (up to 15 minute) interval has elapsed.</summary>
    public void RearmStorageNodes()
    {
        if (_disposed) return;
        lock (_lock) foreach (var n in Hardware.Where(n => n.Kind == HardwareKind.Storage)) _nextDue[n.Id] = _clock.UtcNow;
        _wake.Set();
    }
    internal void PrepareForManualTicks()
    {
        try { EnsureProviderStarted(); State = EngineState.Running; }
        catch (Exception ex) { _events.Log(EventLevel.Error, KeyEngineFailed, ex.ToString()); State = EngineState.Failed; }
    }
    public void Pause() { if (_disposed) throw new ObjectDisposedException(nameof(PollingEngine)); if (State == EngineState.Running) { State = EngineState.Paused; _wake.Set(); } }
    public void Resume() { if (_disposed) throw new ObjectDisposedException(nameof(PollingEngine)); if (State == EngineState.Paused) { State = EngineState.Running; _wake.Set(); } }
    public void SetFastInterval(TimeSpan interval, bool overlay = false)
    {
        if (!(overlay ? MonitoringOptions.IsOverlayAllowed(interval) : MonitoringOptions.IsAllowed(interval))) throw new ArgumentOutOfRangeException(nameof(interval));
        lock (_lock) { FastInterval = interval; _options.FastInterval = interval; foreach (var n in Hardware.Where(n => n.Kind != HardwareKind.Storage)) _nextDue[n.Id] = _clock.UtcNow; }
        _wake.Set();
    }
    private volatile IReadOnlySet<HardwareKind>? _boost;
    private volatile IReadOnlySet<HardwareKind>? _live;
    private TimeSpan Cadence(HardwareKind kind) => _boost?.Contains(kind) == true || _live?.Contains(kind) == true ? FastInterval : _options.CadenceFor(kind);
    /// <summary>Kinds an open window shows live (the overlay's drive read and write rates): read at the fast interval while it is open, apart from <see cref="Boost"/> so a benchmark ending does not cancel it.</summary>
    public void KeepLive(IReadOnlySet<HardwareKind>? kinds)
    {
        _live = kinds is { Count: > 0 } ? kinds : null;
        lock (_lock) foreach (var n in Hardware.Where(n => kinds?.Contains(n.Kind) == true)) _nextDue[n.Id] = _clock.UtcNow;
        _wake.Set();
    }
    /// <summary>Kinds read at the fast interval for now (a drive's temperature every second or two while a storage benchmark runs, instead of every 15 minutes); null puts them back.</summary>
    public void Boost(IReadOnlySet<HardwareKind>? kinds)
    {
        _boost = kinds is { Count: > 0 } ? kinds : null;
        lock (_lock) foreach (var n in Hardware.Where(n => kinds?.Contains(n.Kind) == true)) _nextDue[n.Id] = _clock.UtcNow;
        _wake.Set();
    }
    private volatile IReadOnlySet<HardwareKind>? _skipped;
    /// <summary>Kinds of hardware left unread until this is cleared (null): while a benchmark runs, the parts it neither measures nor shows are not
    /// polled, so reading them (a drive's SMART, the network adapters) costs the run nothing. Their last readings go stale meanwhile.</summary>
    public IReadOnlySet<HardwareKind>? Skipped => _skipped;
    public void Skip(IReadOnlySet<HardwareKind>? kinds)
    {
        _skipped = kinds is { Count: > 0 } ? kinds : null;
        if (_skipped is null) { lock (_lock) foreach (var n in Hardware.Where(n => n.Kind != HardwareKind.Storage)) _nextDue[n.Id] = _clock.UtcNow; }
    }
    private void EnsureProviderStarted() { if (_providerStarted) return; _providerStarted = true; Provider.Start(); }
    private void Loop()
    {
        try { EnsureProviderStarted(); }
        catch (Exception ex) { _events.Log(EventLevel.Error, KeyEngineFailed, ex.ToString()); State = EngineState.Failed; return; }
        while (!_stopRequested)
        {
            TimeSpan wait;
            if (State == EngineState.Running) { var sw = Stopwatch.StartNew(); TickOnce(); wait = FastInterval - sw.Elapsed; if (wait < TimeSpan.Zero) wait = TimeSpan.Zero; }
            else wait = TimeSpan.FromSeconds(30);   // Resume and Stop set _wake, so a paused engine costs nothing
            _wake.Wait(wait); _wake.Reset();
        }
    }
    internal SensorSnapshot? TickOnce()
    {
        if (State != EngineState.Running) return null;
        SensorSnapshot snapshot;
        try { EnsureProviderStarted(); }
        catch (Exception ex) { _events.Log(EventLevel.Error, KeyEngineFailed, ex.ToString()); State = EngineState.Failed; return null; }
        try
        {
            var now = _clock.UtcNow; var due = new HashSet<HardwareId>(); var skipped = _skipped;
            lock (_lock)
                foreach (var n in Hardware)
                    if (skipped?.Contains(n.Kind) != true && (!_nextDue.TryGetValue(n.Id, out var d) || d <= now)) { due.Add(n.Id); _nextDue[n.Id] = now + Cadence(n.Kind); }
            var result = Provider.Poll(new PollRequest(now, due));
            var after = _clock.UtcNow;
            if (after - now > FastInterval && after - _lastOverrunLog > TimeSpan.FromMinutes(1))
            { _lastOverrunLog = after; _events.Log(EventLevel.Warning, KeyPollOverrun, FormattableString.Invariant($"Poll took {(after - now).TotalMilliseconds:F0} ms, interval {FastInterval.TotalSeconds} s")); }
            var kinds = Hardware.ToDictionary(n => n.Id, n => n.Kind);
            var readings = new List<SensorReading>(result.Readings.Count);
            foreach (var r in result.Readings)
            {
                result.NodeStatus.TryGetValue(r.Id.Hardware, out var st);
                var cadence = kinds.TryGetValue(r.Id.Hardware, out var k) ? Cadence(k) : FastInterval;
                readings.Add(r with { Quality = StaleDetector.Apply(r, st, cadence, after) });
            }
            snapshot = new SensorSnapshot(Interlocked.Increment(ref _sequence), after, readings, result.NodeStatus);
            History.Append(snapshot); Statistics.Apply(snapshot);
        }
        catch (Exception ex)
        {
            // One bad poll (a driver resetting under NVML, a device going away mid-read) must not end live monitoring, history and the fan curves
            // until the app restarts: the engine keeps polling, and gives up only when the provider fails over and over.
            _events.Log(EventLevel.Error, KeyEngineFailed, ex.ToString());
            if (++_failures >= MaxFailures) State = EngineState.Failed;
            return null;
        }
        _failures = 0;
        try { SnapshotPublished?.Invoke(snapshot); }
        catch (Exception ex) { _events.Log(EventLevel.Error, KeySubscriberFailed, ex.ToString()); }
        return snapshot;
    }
    public void Dispose()
    {
        if (_disposed) return;
        Stop();
        _disposed = true;
        Provider.Dispose();
        // A polling thread that outlived the 10 s join still waits on _wake; disposing it under the
        // thread would throw ObjectDisposedException on a background thread and take the process
        // down. Leak the handle instead - the process is exiting anyway.
        bool threadStillAlive; lock (_lock) threadStillAlive = _thread is { IsAlive: true };
        if (!threadStillAlive) _wake.Dispose();
    }
}
