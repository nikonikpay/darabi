using System.Reflection; using System.Runtime.CompilerServices; using LibreHardwareMonitor.Hardware;
namespace Mazesta.Hardware.Lhm;

/// <summary>
/// The Zen 2 (Matisse) power-management table: PPT, TDC, the EDC limit, the SVI2 currents and powers, fabric clocks and DRAM bandwidth, which
/// LibreHardwareMonitor reads but does not name (0x240803, the two-CCD parts) or names only in part (0x240903).
/// Places in the table: ryzen_smu's userspace/monitor_cpu.c (pm_table_0x240903), and ZenStates-Core's PowerTable.cs, which gives 0x240803 the
/// same places for SoC voltage and the fabric clocks. Checked on a Ryzen 9 3950X (0x240803): its limits read 142 W / 95 A / 140 A / 95 °C / TDP 105,
/// and current x voltage gives the power for both rails. That table differs from ryzen_smu's in one place: the core current and power sit one
/// slot later (42 and 43). EDC's own value is not given: the table holds the limit there, and tools that show one compute an estimate.
/// </summary>
internal sealed class AmdPmTable
{
    private static readonly ConditionalWeakTable<IHardware, AmdPmTable?> Cache = [];
    private readonly Func<float[]> _read;
    private readonly (PmSensor Sensor, Func<float[], float?> Value)[] _sensors;

    /// <summary>The table of this processor, or null when it is not a Zen 2 table whose places are known.</summary>
    public static AmdPmTable? For(IHardware hw) => hw.HardwareType != HardwareType.Cpu ? null : Cache.GetValue(hw, Open);

    private static AmdPmTable? Open(IHardware hw)
    {
        // LHM keeps its SMU reader private; reading through it shares its driver handle and its bus lock.
        var smu = hw.GetType().GetField("_smu", BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(hw);
        if (smu?.GetType().GetProperty("PmTableVersion")?.GetValue(smu) is not uint version || version is not (0x240803 or 0x240903)) return null;
        return smu.GetType().GetMethod("GetPmTable")?.CreateDelegate<Func<float[]>>(smu) is { } read ? new AmdPmTable(hw, version, read) : null;
    }

    internal AmdPmTable(IHardware hw, uint version, Func<float[]> read)
    {
        _read = read;
        // 0x240903 (one CCD) is placed as ryzen_smu has it; it has not been checked on a machine here.
        int coreCurrent = version == 0x240803 ? 42 : 41;
        var all = new List<(PmSensor, Func<float[], float?>)>();
        void Add(SensorType type, string name, Func<float[], float?> value) => all.Add((new PmSensor(hw, type, all.Count, name), value));
        static Func<float[], float?> At(int i, float scale = 1) => t => i < t.Length ? t[i] * scale : null;
        static Func<float[], float?> Share(int value, int limit) => t => value < t.Length && limit < t.Length && t[limit] > 0 ? t[value] / t[limit] * 100 : null;

        Add(SensorType.Power, "CPU PPT", At(1));
        Add(SensorType.Power, "CPU PPT Limit", At(0));
        Add(SensorType.Current, "CPU TDC", At(3));
        Add(SensorType.Current, "CPU TDC Limit", At(2));
        Add(SensorType.Current, "CPU EDC Limit", At(8));
        Add(SensorType.Load, "PPT Limit Used", Share(1, 0));
        Add(SensorType.Load, "TDC Limit Used", Share(3, 2));
        Add(SensorType.Load, "Thermal Limit Used", Share(5, 4));
        Add(SensorType.Current, "Core (SVI2 TFN)", At(coreCurrent));
        Add(SensorType.Current, "SoC (SVI2 TFN)", At(46));
        Add(SensorType.Power, "Core (SVI2 TFN)", At(coreCurrent + 1));
        Add(SensorType.Power, "SoC (SVI2 TFN)", At(47));
        Add(SensorType.Power, "Core + SoC (SVI2 TFN)", t => coreCurrent + 1 < t.Length && 47 < t.Length ? t[coreCurrent + 1] + t[47] : null);
        Add(SensorType.Clock, "Infinity Fabric (FCLK)", At(48));
        Add(SensorType.Clock, "Memory Controller (UCLK)", At(50));
        Add(SensorType.Clock, "Memory (MCLK)", At(51));
        Add(SensorType.Clock, "Core Frequency Limit", At(130, 1000));   // the table holds GHz
        Add(SensorType.Factor, "Average Active Core Count", At(129));
        Add(SensorType.Throughput, "DRAM Read", At(64, 1 << 30));       // GiB/s in the table; throughput is bytes per second here
        Add(SensorType.Throughput, "DRAM Write", At(65, 1 << 30));
        _sensors = [.. all];
    }

    public IEnumerable<ISensor> Sensors => _sensors.Select(s => (ISensor)s.Sensor);

    /// <summary>One read of the table into the sensors. A table that could not be read leaves them empty, never zero.</summary>
    public void Update()
    {
        var table = _read();
        // The first entry is the PPT limit: nothing there means the read did not happen.
        bool read = table.Length > 0 && table[0] > 0;
        foreach (var (sensor, value) in _sensors) sensor.Value = read ? value(table) : null;
    }

    private sealed class PmSensor(IHardware hardware, SensorType type, int index, string name) : ISensor
    {
        public SensorType SensorType => type;
        public string Name { get; set; } = name;
        public int Index => index;
        public Identifier Identifier { get; } = new(hardware.Identifier, "pm", index.ToString(System.Globalization.CultureInfo.InvariantCulture));
        public IHardware Hardware => hardware;
        public float? Value { get; set; }
        public float? Min => null; public float? Max => null;
        public bool IsDefaultHidden => false;
        public IControl? Control => null;
        public IReadOnlyList<IParameter> Parameters => [];
        public IEnumerable<SensorValue> Values => [];
        public TimeSpan ValuesTimeWindow { get; set; }
        public void ResetMin() { }
        public void ResetMax() { }
        public void ClearValues() { }
        public void Accept(IVisitor visitor) => visitor.VisitSensor(this);
        public void Traverse(IVisitor visitor) { }
    }
}
