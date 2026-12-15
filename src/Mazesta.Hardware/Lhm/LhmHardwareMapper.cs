using LibreHardwareMonitor.Hardware; using Mazesta.Core.Hardware;
namespace Mazesta.Hardware.Lhm;
/// <summary>LHM reports Data sensors in raw bytes since pre-766; <paramref name="Scale"/> turns them into the GB (system) or MB (GPU) the app has always shown.</summary>
internal sealed record MappedSensor(SensorDefinition Definition, ISensor Source, double Scale = 1);
internal sealed record MappedNode(HardwareNode Node, IHardware Source, IReadOnlyList<MappedSensor> Sensors);
internal sealed class LhmHardwareMapper(Func<IHardware, string?> storageSerialResolver)
{
    public IReadOnlyList<MappedNode> Map(IEnumerable<IHardware> roots)
    {
        var result = new List<MappedNode>(); var taken = new HashSet<HardwareId>();
        foreach (var root in roots) Visit(root, null, result, taken);
        return result;
    }
    private void Visit(IHardware hw, HardwareId? parentId, List<MappedNode> into, HashSet<HardwareId> taken)
    {
        if (hw.HardwareType == HardwareType.Network && NetworkAdapterFilter.IsVirtualBinding(hw.Name)) return;
        var kind = KindOf(hw.HardwareType);
        string path = hw.Identifier.ToString();
        string? serial = kind == HardwareKind.Storage ? Normalize(storageSerialResolver(hw)) : null;
        // Two drives can report one serial (twin USB enclosures, a bridge that passes a fixed one); the second then keys by its provider path,
        // since a node id prefixes every sensor id and a clash made the sensor list fail to build at all.
        if (serial is not null && taken.Contains(HardwareId.ForStorage(serial))) serial = null;
        var id = serial is not null ? HardwareId.ForStorage(serial) : HardwareId.FromProviderPath(kind, path);
        // The provider can name two parts alike: on a Gigabyte X299 AORUS Gaming 7 each memory module came twice under /memory/dimm/N (once with
        // its thermal sensor, once without), and the one clash stopped every sensor of the machine. The later one takes a numbered id.
        for (int n = 2; !taken.Add(id); n++) id = HardwareId.FromProviderPath(kind, $"{path}/{n}");
        var sensors = SensorsOf(hw, id);
        var node = new HardwareNode(id, kind, VendorOf(hw.HardwareType, path), hw.Name, parentId, serial is not null || kind != HardwareKind.Storage, sensors.Select(m => m.Definition).ToList());
        into.Add(new MappedNode(node, hw, sensors));
        foreach (var sub in hw.SubHardware) Visit(sub, id, into, taken);
    }
    /// <summary>Every sensor the part exposes now, the ones the driver hides by default too.</summary>
    private static List<MappedSensor> SensorsOf(IHardware hw, HardwareId id)
    {
        var sensors = new List<MappedSensor>();
        string path = hw.Identifier.ToString();
        int ordinal = 0; var seen = new HashSet<SensorId>();
        foreach (var s in hw.Sensors.Concat(AmdPmTable.For(hw)?.Sensors ?? []).OrderBy(s => s.SensorType).ThenBy(s => s.Index))
        {
            bool gpuData = s.SensorType == SensorType.Data && hw.HardwareType is HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel;
            var sensorKind = gpuData ? SensorKind.SmallData : SensorKindOf(s.SensorType);
            double scale = gpuData ? 1.0 / (1 << 20) : s.SensorType == SensorType.Data ? 1.0 / (1 << 30) : 1;
            string sensorPath = s.Identifier.ToString()[path.Length..];   // "/temperature/1"
            string name = SensorNameCatalog.Resolve(hw, s);
            var sensorId = SensorId.Create(id, sensorPath);
            if (!seen.Add(sensorId)) continue;   // a driver can report the same identifier twice; ids key every dictionary downstream, so the first one wins
            var role = s.IsDefaultHidden ? SensorRole.None : SensorRoleMap.Resolve(hw.HardwareType, s.SensorType, name, path);
            var def = new SensorDefinition(sensorId, id, name, sensorKind, Units.ForKind(sensorKind), role, ordinal++) { Hidden = s.IsDefaultHidden };
            sensors.Add(new MappedSensor(def, s, scale));
        }
        return sensors;
    }
    /// <summary>A part's sensors read again, for the ones the driver only switches on once they first give a value (an AMD processor's PPT, TDC and EDC,
    /// a chip's voltage inputs). Null when there is nothing new; a sensor the driver has since dropped stays listed.</summary>
    public static MappedNode? Remap(MappedNode old)
    {
        var fresh = SensorsOf(old.Source, old.Node.Id);
        var known = old.Sensors.Select(m => m.Definition.Id).ToHashSet();
        if (fresh.All(m => known.Contains(m.Definition.Id))) return null;
        var listed = fresh.Select(m => m.Definition.Id).ToHashSet();
        var sensors = fresh.Concat(old.Sensors.Where(m => !listed.Contains(m.Definition.Id))).Select((m, i) => m with { Definition = m.Definition with { Ordinal = i } }).ToList();
        return old with { Node = old.Node with { Sensors = sensors.Select(m => m.Definition).ToList() }, Sensors = sensors };
    }
    private static string? Normalize(string? serial) => string.IsNullOrWhiteSpace(serial) ? null : serial.Trim();
    public static HardwareKind KindOf(HardwareType t) => t switch
    {
        HardwareType.Cpu => HardwareKind.Cpu,
        HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel => HardwareKind.Gpu,
        HardwareType.Memory => HardwareKind.Memory,
        HardwareType.Motherboard or HardwareType.SuperIO or HardwareType.EmbeddedController => HardwareKind.Motherboard,
        HardwareType.Storage => HardwareKind.Storage, HardwareType.Network => HardwareKind.Network,
        HardwareType.Psu => HardwareKind.Psu, HardwareType.Cooler => HardwareKind.Cooler, _ => HardwareKind.Other
    };
    public static HardwareVendor VendorOf(HardwareType t, string identifier) => t switch
    {
        HardwareType.GpuNvidia => HardwareVendor.Nvidia, HardwareType.GpuAmd => HardwareVendor.Amd, HardwareType.GpuIntel => HardwareVendor.Intel,
        HardwareType.Cpu when identifier.StartsWith("/intelcpu", StringComparison.Ordinal) => HardwareVendor.Intel,
        HardwareType.Cpu when identifier.StartsWith("/amdcpu", StringComparison.Ordinal) => HardwareVendor.Amd,
        _ => HardwareVendor.Unknown
    };
    public static SensorKind SensorKindOf(SensorType t) => Enum.TryParse<SensorKind>(t.ToString(), out var k) ? k : t == SensorType.TimeSpan ? SensorKind.Timespan : SensorKind.Unknown;
}
