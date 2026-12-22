using Mazesta.Core.Providers; using System.Security.Principal; using LibreHardwareMonitor.Hardware; using LibreHardwareMonitor.Hardware.Storage; using LibreHardwareMonitor.PawnIo;
using Mazesta.Core.Hardware; using Mazesta.Core.Time; using Microsoft.Extensions.Logging;
namespace Mazesta.Hardware.Lhm;
public sealed class LibreHardwareMonitorProvider : ISensorProvider, IFanControlSource, IProcessorReport
{
    public const string ReasonPawnIoMissing = "Provider.PawnIoMissing", ReasonNotElevated = "Provider.NotElevated", ReasonOpenFailed = "Provider.OpenFailed", ReasonNoHardware = "Provider.NoHardware", ReasonCpuSensorsUnread = "Provider.CpuSensorsUnread";
    private sealed class NodeState(MappedNode mapped) { public MappedNode Mapped = mapped; public int SensorCount = mapped.Source.Sensors.Length; public DateTimeOffset? LastOk; public DateTimeOffset LastSlowLog; public string? Failure; public DateTimeOffset? FailingSince; public int ConsecutiveFailures; }
    private readonly ILhmComputer _computer; private readonly Func<bool> _pawnIo, _elevated; private readonly IClock _clock; private readonly ILogger _log;
    private readonly Action? _beforeOpen; private readonly Func<string>? _describe; private readonly Func<bool>? _restart;
    private readonly LhmHardwareMapper _mapper; private readonly List<NodeState> _nodes = [];
    private ProviderStatus _status = ProviderStatus.NotStarted; private bool _historyWarned, _retried;
    private const int SlowNodeMs = 1000;
    public string Name => "LibreHardwareMonitor";
    public ProviderStatus Status { get => _status; private set { _status = value; StatusChanged?.Invoke(value); } }
    public event Action<ProviderStatus>? StatusChanged;
    public IReadOnlyList<HardwareNode> Hardware { get; private set; } = [];

    public LibreHardwareMonitorProvider(ILhmComputer computer, Func<bool> isPawnIoInstalled, Func<bool> isElevated, Func<IHardware, string?> storageSerialResolver, IClock clock, ILogger<LibreHardwareMonitorProvider> logger, Action? beforeOpen = null, Func<string>? describeDriver = null, Func<bool>? restartDriver = null)
    { _describe = describeDriver; _restart = restartDriver; _computer = computer; _pawnIo = isPawnIoInstalled; _elevated = isElevated; _clock = clock; _log = logger; _beforeOpen = beforeOpen; _mapper = new LhmHardwareMapper(storageSerialResolver); }

    public static LibreHardwareMonitorProvider CreateDefault(IClock clock, ILoggerFactory loggerFactory)
    {
        var log = loggerFactory.CreateLogger<LibreHardwareMonitorProvider>();
        // LHM loads its PawnIO modules inside Open(), so the driver has to be in place before it.
        return new(new LhmComputerAdapter { SlowPartsLater = OpenSlowPartsLater }, PawnIoDriver.IsInstalled, IsProcessElevated,
            hw => (hw as StorageDevice)?.Storage?.SerialNumber, clock, log, () => PawnIoDriver.EnsureInstalled(IsProcessElevated(), log), PawnIoDriver.Describe, () => PawnIoDriver.StartIfStopped(log));
    }
    private static bool IsProcessElevated() { using var id = WindowsIdentity.GetCurrent(); return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator); }

    public void Start()
    {
        Status = ProviderStatus.Starting; var clock = System.Diagnostics.Stopwatch.StartNew();
        try { _beforeOpen?.Invoke(); }
        catch (Exception ex) { _log.LogWarning(ex, "Preparing the sensor driver failed; continuing without it"); }
        _log.LogInformation("Sensor start: driver ready after {Ms} ms", clock.ElapsedMilliseconds);
        try { _computer.Open(); _log.LogInformation("Sensor start: hardware opened after {Ms} ms", clock.ElapsedMilliseconds); _seenRevision = _computer.Revision; if (_computer.StorageSkipped) _log.LogWarning("Sensor start: the drives did not answer within 10 s (a USB drive still being recognised?); they join when they answer"); }
        catch (Exception ex) { _log.LogError(ex, "LHM open failed"); Status = ProviderStatus.Failed(ReasonOpenFailed, ex.Message); return; }
        try
        {
            PrimeSensors(_computer.Hardware); _log.LogInformation("Sensor start: first read done after {Ms} ms", clock.ElapsedMilliseconds);
            DisableSensorHistoryTree(_computer.Hardware);
            foreach (var m in _mapper.Map(_computer.Hardware)) _nodes.Add(new NodeState(m));
            Hardware = _nodes.Select(n => n.Mapped.Node).ToList();
        }
        catch (Exception ex) { _log.LogError(ex, "LHM enumeration failed"); Status = ProviderStatus.Failed(ReasonOpenFailed, ex.Message); return; }
        int count = _nodes.Sum(n => n.Mapped.Sensors.Count);
        // A board whose Super I/O gave no fan is tried once more after the driver is started (it can come up late); either way the log says what was found and what may be in the way.
        bool fans = ReportDetection();
        // Not when a CPU temperature already reads: the driver is then up, so a late start is not what hides the fans (an unsupported Super I/O is), and closing the sensors to open them again risked the CPU's own.
        if (!fans && !_retried && _restart is not null && !HasCpuMsrEvidence() && Probe(_elevated, "elevation"))
        {
            _retried = true; Probe(_restart, "PawnIO restart");
            try { _computer.Close(); } catch (Exception ex) { _log.LogWarning(ex, "LHM close failed"); }
            _nodes.Clear(); _log.LogWarning("Detection: no fan found; opening the sensors once more"); Start(); return;
        }
        // Start() must never throw (spec §5.1): both probes touch the OS (WindowsIdentity, the
        // PawnIO driver query) and can fail. A probe that cannot answer is answered pessimistically
        // so the customer is told sensors may be missing rather than being promised a clean run.
        if (!Probe(_elevated, "elevation")) Status = ProviderStatus.Degraded(ReasonNotElevated, "Process is not elevated; CPU and motherboard sensors are unavailable.", count);
        else if (!HasCpuMsrEvidence() && !Probe(_pawnIo, "PawnIO driver")) Status = ProviderStatus.Degraded(ReasonPawnIoMissing, "PawnIO driver is not installed; CPU MSR sensors are unavailable.", count);
        else if (!HasCpuMsrEvidence() && HasCpuTemperatureSensors())
        {
            // Said once in the log with what is known about the driver, so a report from a machine this happens on says why; a stopped service is started and the sensors opened once more.
            try { _log.LogWarning("CPU sensors read nothing: {Driver}", _describe?.Invoke() ?? "no driver details"); } catch (Exception e) when (e is InvalidOperationException or IOException) { }
            if (!_retried && _restart is not null && Probe(_restart, "PawnIO restart")) { _retried = true; try { _computer.Close(); } catch (Exception ex) { _log.LogWarning(ex, "LHM close failed"); } _nodes.Clear(); Start(); return; }
            Status = ProviderStatus.Degraded(ReasonCpuSensorsUnread, "PawnIO is installed but no CPU temperature reads (driver blocked or not started).", count);
        }
        else if (count == 0) Status = ProviderStatus.Degraded(ReasonNoHardware, "LHM returned no sensors.", 0);
        else Status = ProviderStatus.Ready(count);
        _computer.OpenLater();   // after the walk above: the hardware list is not to change under it
    }

    /// <summary>
    /// The registry check can report "not installed" while the driver is loaded and serving MSR reads (observed with PawnIO 2.x on the dev
    /// box), so a CPU temperature that actually reads is taken as proof the driver works. The sensor merely existing is not proof: LHM
    /// creates the Intel core/package temperature sensors from CPUID alone and leaves them empty without the driver - three field reports
    /// (i7-10750H, Ryzen 9 9900X, Ryzen 5 3400G) were marked Ready while every CPU temperature was empty.
    /// </summary>
    private bool HasCpuMsrEvidence() => _nodes.Any(n => n.Mapped.Node.Kind == HardwareKind.Cpu
        && n.Mapped.Sensors.Any(s => !s.Definition.Hidden && s.Definition.Kind == SensorKind.Temperature && s.Source.Value is > 0));
    private bool HasCpuTemperatureSensors() => _nodes.Any(n => n.Mapped.Node.Kind == HardwareKind.Cpu && n.Mapped.Sensors.Any(s => !s.Definition.Hidden && s.Definition.Kind == SensorKind.Temperature));

    /// <summary>
    /// LHM activates some sensors only during the first Update() - the Nuvoton Super I/O's fans,
    /// temperatures and voltages are absent from a tree walked before it, leaving only the duty-cycle
    /// "Control" sensors. One update per node before mapping makes the exposed sensor set complete.
    /// </summary>
    private void PrimeSensors(IEnumerable<IHardware> roots)
    {
        foreach (var hw in roots)
        {
            try { hw.Update(); }
            catch (Exception ex) { _log.LogWarning(ex, "Initial update of {Hardware} failed", hw.Identifier); }
            PrimeSensors(hw.SubHardware);
        }
    }

    /// <summary>Writes every hardware node found with its fan, fan-output and temperature counts, and returns whether any fan speed or fan output exists. When none does, the log also names
    /// what usually hides them: the driver, a missing elevation, Windows' memory integrity and driver blocklist, and the board.</summary>
    private bool ReportDetection()
    {
        bool any = false;
        try
        {
            void Walk(IHardware hw, int depth)
            {
                int fan = hw.Sensors.Count(s => s.SensorType == SensorType.Fan), ctl = hw.Sensors.Count(s => s.SensorType == SensorType.Control), temp = hw.Sensors.Count(s => s.SensorType == SensorType.Temperature);
                if (hw.HardwareType is HardwareType.Motherboard or HardwareType.SuperIO or HardwareType.EmbeddedController or HardwareType.Cooler) any |= fan + ctl > 0;
                if (hw.HardwareType is HardwareType.Network or HardwareType.Storage) return;
                _log.LogInformation("Detection: {Indent}{Type} {Name}: {Fan} fan speed(s), {Ctl} fan output(s), {Temp} temperature(s)", new string(' ', depth * 2), hw.HardwareType, hw.Name, fan, ctl, temp);
                foreach (var sub in hw.SubHardware) Walk(sub, depth + 1);
            }
            foreach (var hw in _computer.Hardware) Walk(hw, 0);
            if (!any)
            {
                string driver = ""; try { driver = _describe?.Invoke() ?? ""; } catch (Exception e) when (e is InvalidOperationException or IOException) { }
                _log.LogWarning("Detection: the board lists no fan. Elevated: {Elevated}; PawnIO installed: {Pawn}; {Driver}; {Windows}", Probe(_elevated, "elevation"), Probe(_pawnIo, "PawnIO driver"), driver, WindowsBlockers());
            }
        }
        catch (Exception ex) { _log.LogWarning(ex, "Detection report failed"); }
        return any;
    }

    /// <summary>Windows features that stop a kernel driver reading the chips: memory integrity (HVCI), the vulnerable-driver blocklist, Smart App Control, Secure Boot.</summary>
    private static string WindowsBlockers()
    {
        static string Dw(string path, string name) { try { using var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(path); return k?.GetValue(name) is int v ? v.ToString(System.Globalization.CultureInfo.InvariantCulture) : "n/a"; } catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException) { return "unreadable"; } }
        return $"memory integrity: {Dw(@"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled")}; driver blocklist: {Dw(@"SYSTEM\CurrentControlSet\Control\CI\Config", "VulnerableDriverBlocklistEnable")}; "
            + $"Smart App Control: {Dw(@"SYSTEM\CurrentControlSet\Control\CI\Policy", "VerifiedAndReputablePolicyState")}; Secure Boot: {Dw(@"SYSTEM\CurrentControlSet\Control\SecureBoot\State", "UEFISecureBootEnabled")}";
    }

    private bool Probe(Func<bool> probe, string what)
    {
        try { return probe(); }
        catch (Exception ex) { _log.LogWarning(ex, "{What} probe failed; assuming the pessimistic answer", what); return false; }
    }

    /// <summary>
    /// LHM keeps a per-sensor value history (<c>ISensor.Values</c>, a day-long window by default)
    /// that this app never reads - Mazesta.Monitoring.HistoryStore owns history. Zeroing the window
    /// makes the library keep none of it (and clears whatever it already holds).
    /// Applied to one node's currently-exposed sensors; never throws.
    /// </summary>
    private void DisableSensorHistory(IHardware hw)
    {
        foreach (var sensor in hw.Sensors)
        {
            if (sensor.ValuesTimeWindow == TimeSpan.Zero) continue;
            try { sensor.ValuesTimeWindow = TimeSpan.Zero; }
            catch (Exception ex)
            {
                if (_historyWarned) continue;                 // one line, not one per sensor per tick
                _historyWarned = true; _log.LogWarning(ex, "Could not disable LHM value history for {Sensor}", sensor.Identifier);
            }
        }
    }
    private void DisableSensorHistoryTree(IEnumerable<IHardware> roots)
    { foreach (var hw in roots) { DisableSensorHistory(hw); DisableSensorHistoryTree(hw.SubHardware); } }

    /// <summary>The board's fan outputs the driver can write (a Super I/O or embedded controller output with a software control), each with the speed of the fan on the same
    /// number when the chip reads one. A desktop card's fans are not listed (they have their own tuning); on a laptop they are, because a laptop's fans are often driven
    /// through its graphics chip's cooler interface, the one Fan Control and the makers' own apps use, and the board lists none.</summary>
    public IReadOnlyList<FanChannel> Fans()
    {
        var list = new List<FanChannel>();
        foreach (var n in _nodes.Where(Controllable))
            foreach (var c in n.Mapped.Sensors.Where(s => !s.Definition.Hidden && s.Source.SensorType == SensorType.Control && s.Source.Control is not null && Writable(n.Mapped.Source.Name, s.Source.Index)))
            {
                var fan = n.Mapped.Sensors.FirstOrDefault(s => s.Source.SensorType == SensorType.Fan && s.Source.Index == c.Source.Index);
                string name = fan?.Definition.Name ?? c.Definition.Name.Replace(" Control", "", StringComparison.Ordinal);
                var ctl = c.Source.Control!;
                list.Add(new FanChannel(c.Source.Identifier.ToString(), name, n.Mapped.Node.Name, c.Source.Value is { } v ? v : null, fan?.Source.Value is { } r && r > 0 ? r : null,
                    ctl.ControlMode == ControlMode.Software, (int)Math.Ceiling(ctl.MinSoftwareValue), (int)Math.Floor(ctl.MaxSoftwareValue)));
            }
        return list;
    }

    /// <summary>The driver has no duty register for outputs 4 to 8 of MSI's NCT6687D-R (X870, B850, Z890...) and drops a write to them without a word: they are not offered.</summary>
    internal static bool Writable(string chip, int index) => chip != "Nuvoton NCT6687D-R" || index is < 4 or > 8;

    /// <summary>One write to a fan output with the board's bus held. The driver gives up in silence when the bus is not free within 10 ms (its own poll or another monitoring program is
    /// reading, longer on boards with two chips or a slow one), and keeps the value as if it had been written; so the bus is waited for here, on the same thread, where its own wait then
    /// passes at once. False when the bus stayed busy: nothing was written, and the caller tries again.</summary>
    private static bool OnBus(Action write)
    {
        if (!Mutex.TryOpenExisting(IsaBus, out var bus)) { write(); return true; }   // no board chip was opened (a laptop's fans are driven through its graphics chip)
        using (bus)
        {
            bool held; try { held = bus.WaitOne(1000); } catch (AbandonedMutexException) { held = true; }
            if (!held) return false;
            try { write(); return true; } finally { bus.ReleaseMutex(); }
        }
    }
    private const string IsaBus = @"Global\Access_ISABUS.HTP.Method";

    private bool Controllable(NodeState n) => n.Mapped.Node.Kind == HardwareKind.Motherboard || n.Mapped.Node.Kind == HardwareKind.Gpu && PowerSource.HasBattery.Value;
    private IControl? ControlOf(string id) => _nodes.Where(Controllable).SelectMany(n => n.Mapped.Sensors)
        .FirstOrDefault(s => !s.Definition.Hidden && s.Source.SensorType == SensorType.Control && s.Source.Identifier.ToString() == id)?.Source.Control;

    public bool SetManual(string id, double percent)
    {
        if (ControlOf(id) is not { } c) return false;
        try { return OnBus(() => c.SetSoftware((float)Math.Clamp(percent, c.MinSoftwareValue, c.MaxSoftwareValue))); }
        catch (Exception ex) { _log.LogWarning(ex, "Setting fan output {Id} failed", id); return false; }
    }

    public bool SetAuto(string id)
    {
        if (ControlOf(id) is not { } c) return false;
        try { return OnBus(c.SetDefault); }
        catch (Exception ex) { _log.LogWarning(ex, "Giving fan output {Id} back failed", id); return false; }
    }

    /// <summary>Set before <see cref="CreateDefault"/> by a start that shows the overlay alone (see <see cref="LhmComputerAdapter.SlowPartsLater"/>).</summary>
    public static bool OpenSlowPartsLater { get; set; }
    private int _seenRevision;
    private readonly object _reading = new();   // the dump and a poll use the same processor registers and SMU mailbox
    /// <summary>Hardware whose opening came after the start (the drives past its wait; the memory and drives of an overlay-only start), added once it has
    /// arrived (the engine reads <see cref="Hardware"/> afresh every tick).</summary>
    private void JoinLate()
    {
        int revision = _computer.Revision;
        var known = _nodes.Select(n => n.Mapped.Source).ToHashSet();
        try
        {
            var added = _computer.Hardware.Where(h => !known.Contains(h)).ToList(); int before = _nodes.Count; PrimeSensors(added); DisableSensorHistoryTree(added); foreach (var m in _mapper.Map(added)) _nodes.Add(new NodeState(m)); Hardware = _nodes.Select(n => n.Mapped.Node).ToList();
            _seenRevision = revision; _log.LogInformation("Sensor start: {Count} late device(s) joined", _nodes.Count - before);
        }
        catch (Exception ex) { _log.LogWarning(ex, "Late hardware could not be added; tried again at the next read"); }
    }

    /// <summary>The driver switches some sensors on only once they first give a value, after the part was listed: they are added here, and <see cref="Hardware"/> is
    /// a new list so that whoever shows it reads it again.</summary>
    private void AddLateSensors()
    {
        bool added = false;
        foreach (var n in _nodes)
        {
            try
            {
                int count = n.Mapped.Source.Sensors.Length;
                if (count == n.SensorCount) continue;
                n.SensorCount = count;
                if (LhmHardwareMapper.Remap(n.Mapped) is not { } next) continue;
                _log.LogInformation("Node {Node}: {Count} sensor(s) switched on after the start", n.Mapped.Node.Id, next.Sensors.Count - n.Mapped.Sensors.Count);
                n.Mapped = next; added = true;
            }
            catch (Exception ex) { _log.LogWarning(ex, "Late sensors of {Node} could not be added", n.Mapped.Node.Id); }
        }
        if (added) Hardware = _nodes.Select(n => n.Mapped.Node).ToList();
    }

    /// <summary>The driver's own dump of the processor (model-specific registers, and on AMD the SMU table's version and whether its layout is known):
    /// what tells why a model shows no PPT, TDC or EDC. For the diagnostics zip.</summary>
    public string ProcessorReport()
    {
        var text = new System.Text.StringBuilder();
        foreach (var n in _nodes.Where(n => n.Mapped.Node.Kind == HardwareKind.Cpu))
            try { lock (_reading) text.AppendLine(n.Mapped.Source.GetReport()); }
            catch (Exception ex) { _log.LogWarning(ex, "Processor report failed"); text.AppendLine(ex.Message); }
        return text.ToString();
    }

    public PollResult Poll(PollRequest request)
    {
        if (_computer.Revision != _seenRevision) JoinLate();
        if (_nodes.Count == 0) return PollResult.Empty;
        foreach (var n in _nodes)
        {
            if (!request.NodesToUpdate.Contains(n.Mapped.Node.Id)) continue;
            var took = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                lock (_reading) { n.Mapped.Source.Update(); AmdPmTable.For(n.Mapped.Source)?.Update(); }
                // Stamped when it was read, not when the poll began: one slow node must not make the ones read just now look old.
                n.LastOk = _clock.UtcNow; n.Failure = null; n.FailingSince = null; n.ConsecutiveFailures = 0;
                if (took.ElapsedMilliseconds > SlowNodeMs && n.LastSlowLog + TimeSpan.FromMinutes(1) < n.LastOk) { n.LastSlowLog = n.LastOk.Value; _log.LogWarning("Sensor node {Node} took {Ms} ms to update", n.Mapped.Node.Id, took.ElapsedMilliseconds); }
            }
            catch (Exception ex)
            {
                n.Failure = ex.Message; n.FailingSince ??= request.Now; n.ConsecutiveFailures++;
                if (n.ConsecutiveFailures == 3) _log.LogWarning(ex, "Node {Node} failed 3 consecutive updates", n.Mapped.Node.Id);
            }
            // A sensor LHM activates after Start would keep the default one-day window. Re-applying
            // here is a cheap already-zero check per sensor and catches every sensor LHM ever exposes.
            DisableSensorHistory(n.Mapped.Source);
        }
        AddLateSensors();
        var readings = new List<SensorReading>(_nodes.Sum(n => n.Mapped.Sensors.Count));
        var status = new Dictionary<HardwareId, NodeStatus>(_nodes.Count);
        foreach (var n in _nodes)
        {
            bool failed = n.Failure is not null;
            status[n.Mapped.Node.Id] = failed ? NodeStatus.Failed(n.Failure!, n.FailingSince!.Value, n.LastOk) : n.LastOk is null ? NodeStatus.NeverUpdated : NodeStatus.Healthy(n.LastOk.Value);
            foreach (var s in n.Mapped.Sensors)
            {
                double? value = s.Source.Value * s.Scale;
                var quality = failed || n.LastOk is null ? DataQuality.Stale : ReadingValidator.Validate(s.Definition.Kind, value, s.Definition.Role);
                // An unwired input floats to 110-127 °C, and a hidden one has no role to be judged by.
                if (quality == DataQuality.Ok && s.Definition is { Hidden: true, Kind: SensorKind.Temperature } && value > ReadingValidator.MaxBoardCelsius) quality = DataQuality.Invalid;
                readings.Add(new SensorReading(s.Definition.Id, value, n.LastOk ?? request.Now, quality, Name));
            }
        }
        return new PollResult(readings, status);
    }
    public void Dispose()
    {
        try { _computer.Close(); } catch (Exception ex) { _log.LogWarning(ex, "LHM close failed"); }
        try { _computer.Dispose(); } catch (Exception ex) { _log.LogWarning(ex, "LHM dispose failed"); }
    }
}
