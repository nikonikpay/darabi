using Mazesta.Core.Hardware; using Mazesta.Core.Providers; using Mazesta.Hardware.Details;
namespace Mazesta.Hardware.Cpu;

/// <summary>
/// The sensor provider with an effective clock for each core of a processor whose driver gives none (every Intel one), from Windows' counters
/// (<see cref="EffectiveClockReader"/>). A core's is the mean of its threads, which on a Ryzen 9 3950X agreed with AMD's own effective clock within 2 % under load.
/// Everything else passes through untouched.
/// </summary>
public sealed class WindowsCpuClocks : ISensorProvider, IFanControlSource, IProcessorReport
{
    private readonly ISensorProvider inner; private EffectiveClockReader? _reader; private bool _starting; private IReadOnlyList<HardwareNode> _inner = [];
    private readonly Dictionary<HardwareId, List<(SensorDefinition Sensor, int Group, ulong Mask)>> _cores = [];
    public WindowsCpuClocks(ISensorProvider inner) { this.inner = inner; inner.StatusChanged += s => { if (!_starting) StatusChanged?.Invoke(s); }; }
    public IReadOnlyList<FanChannel> Fans() => inner is IFanControlSource f ? f.Fans() : [];
    public bool SetManual(string id, double percent) => inner is IFanControlSource f && f.SetManual(id, percent);
    public bool SetAuto(string id) => inner is IFanControlSource f && f.SetAuto(id);
    public string ProcessorReport() => inner is IProcessorReport r ? r.ProcessorReport() : "";
    public string Name => inner.Name;
    public ProviderStatus Status => inner.Status;
    // Held back during the start, as in NvidiaPcieSensors: listeners read Hardware on it.
    public event Action<ProviderStatus>? StatusChanged;
    public IReadOnlyList<HardwareNode> Hardware { get; private set; } = [];

    public void Start()
    {
        _starting = true;
        try { inner.Start(); Attach(); }
        finally { _starting = false; }
        StatusChanged?.Invoke(inner.Status);
    }

    private void Attach()
    {
        _inner = inner.Hardware;
        var cpus = _inner.Where(n => n.Kind == HardwareKind.Cpu && n.ParentId is null).ToList();
        if (cpus.Count > 0 && !cpus.Any(n => n.Sensors.Any(s => s.Role is SensorRole.CpuEffectiveClock or SensorRole.CpuEffectiveClockAverage)) && CpuDetailsReader.Cores() is { Count: > 0 } cores && (_reader = EffectiveClockReader.Open()) is not null)
            foreach (var (node, i) in cpus.Select((n, i) => (n, i)))
                _cores[node.Id] = Sensors(node, [.. cores.Skip(i * cores.Count / cpus.Count).Take(cores.Count / cpus.Count)]);   // Windows lists the cores socket by socket
        Hardware = [.. _inner.Select(With)];
    }

    /// <summary>A sensor for each core, named as the driver names a hybrid processor's cores: "P-Core #1" and "E-Core #1", or "Core #1" where there is one kind.</summary>
    internal static List<(SensorDefinition Sensor, int Group, ulong Mask)> Sensors(HardwareNode node, IReadOnlyList<(int Group, ulong Mask, byte Class)> cores)
    {
        int ordinal = node.Sensors.Count == 0 ? 0 : node.Sensors.Max(s => s.Ordinal) + 1, p = 0, e = 0; byte top = cores.Max(c => c.Class); bool hybrid = cores.Any(c => c.Class != top);
        return [.. cores.Select((c, i) => (new SensorDefinition(SensorId.Create(node.Id, $"effective/{i}"), node.Id, (!hybrid ? $"Core #{i + 1}" : c.Class == top ? $"P-Core #{++p}" : $"E-Core #{++e}") + " (Effective)",
            SensorKind.Clock, Unit.MegaHertz, SensorRole.CpuMeasuredEffectiveClock, ordinal + i), c.Group, c.Mask))];
    }

    private HardwareNode With(HardwareNode node) => _cores.TryGetValue(node.Id, out var mine) ? node with { Sensors = [.. node.Sensors, .. mine.Select(c => c.Sensor)] } : node;

    public PollResult Poll(PollRequest request)
    {
        var result = inner.Poll(request);
        if (!ReferenceEquals(inner.Hardware, _inner)) { _inner = inner.Hardware; Hardware = [.. _inner.Select(With)]; }
        if (_reader is null || !_cores.Keys.Any(request.NodesToUpdate.Contains)) return result;
        var clocks = _reader.Read();
        return result with { Readings = [.. result.Readings, .. _cores.Values.SelectMany(c => c).Select(c => { var v = OfCore(clocks, c.Group, c.Mask); return new SensorReading(c.Sensor.Id, v, request.Now, ReadingValidator.Validate(SensorKind.Clock, v), "Windows"); })] };
    }

    /// <summary>The mean of the core's threads; null when any of them has no reading.</summary>
    internal static double? OfCore(IReadOnlyDictionary<(int Group, int Number), double> clocks, int group, ulong mask)
    {
        double sum = 0; int n = 0;
        for (int i = 0; i < 64; i++) if ((mask >> i & 1) != 0) { if (!clocks.TryGetValue((group, i), out var mhz)) return null; sum += mhz; n++; }
        return n == 0 ? null : sum / n;
    }

    public void Dispose() { _reader?.Dispose(); inner.Dispose(); }
}
