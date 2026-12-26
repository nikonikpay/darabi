using Mazesta.Core.Hardware;
namespace Mazesta.Core.Overlay;

/// <summary>The overlay's blocks. Each is a part of the machine and wears that part's colour; Gaming is the frame rate. Blocks are drawn in the
/// order the technician put their items in.</summary>
public enum OverlayPart { Gaming, Gpu, Cpu, Memory, Storage, Network }

/// <summary>How an item made of several sensors becomes one number: the first sensor found, the highest (hottest core, hottest drive), or the
/// sum (traffic over every adapter or drive).</summary>
public enum OverlayAggregate { First, Max, Sum, Average }

/// <summary>One thing the overlay can show. <paramref name="Roles"/> are alternatives, tried in order for <see cref="OverlayAggregate.First"/>;
/// an item with no roles is measured by the app (the frame-rate monitor, or the echoes of the ping monitor), not by a sensor. <paramref name="FixedMax"/> is the chart's fixed top (100 for a
/// percentage or a temperature); null scales the chart to what it shows.</summary>
public sealed record OverlayItem(string Id, OverlayPart Part, string LabelKey, SensorRole[] Roles, OverlayAggregate Aggregate = OverlayAggregate.First, double? FixedMax = null)
{
    /// <summary>Measured by the app itself, not read from a sensor: the frame rate, or the link's ping, loss and jitter.</summary>
    public bool IsMeasured => Roles.Length == 0 && SensorId is null;
    /// <summary>One sensor of the machine by its id (any of the processor's or the graphics card's sensors the monitoring page lists), not a role;
    /// its label is the sensor's own name.</summary>
    public string? SensorId { get; init; }
    /// <summary>A fixed fact of the machine that is not a sensor (the speed the RAM runs at): the app reads it once and the item shows it.</summary>
    public bool IsStatic { get; init; }
    public bool IsFrameItem => IsMeasured && Part == OverlayPart.Gaming;
    /// <summary>A frame item whose value is words, not a number (the output resolution, the upscaler, the frame-generation technology).</summary>
    public bool IsTextItem => IsFrameItem && Id is "res" or "upscaler" or "fgtech";
    public bool IsPingItem => IsMeasured && Part == OverlayPart.Network;
    /// <summary>The one device an item is pinned to (a drive's own read rate), by hardware id; null reads the whole part.</summary>
    public string? Device { get; init; }
    /// <summary>The catalog item a pinned item was made from ("storage.read" for "storage.read@storage/…").</summary>
    public string BaseId => Device is null ? Id : Id[..Id.IndexOf('@', StringComparison.Ordinal)];
    /// <summary>For a share of a whole (graphics memory in use, as a percentage): the role of the whole. The item then reads its own role and
    /// this one on the same device and shows the first over the second; a device that lacks either has no such item.</summary>
    public SensorRole? Of { get; init; }
    /// <summary>Only the sensors whose name starts with this ("P-Core", "E-Core": an Intel hybrid CPU names its cores' clocks so); null takes all.
    /// A machine without such sensors (a CPU with one kind of core) simply has no such item.</summary>
    public string? NamePrefix { get; init; }
    /// <summary>One figure for all the cores: a hybrid CPU has no such item, because the mean of two kinds of core is the clock of neither (its P-cores and E-cores have one each).</summary>
    public bool OneKindOfCore { get; init; }
    /// <summary>Only the cores of this CCD (counted from 1; the cores that share a level-3 cache): a Ryzen's CCDs each have a clock of their own. A machine with one
    /// CCD, or any Intel one, has no such item.</summary>
    public int? Ccd { get; init; }
}

/// <summary>The item the overlay settings refer to by id, with its chart on or off. <paramref name="Style"/> is how a designed look draws that chart:
/// "line" (the default), "bars", or "ring" for a share of a whole. <paramref name="Wide"/> gives the reading a line of its own, so its chart has room.</summary>
public sealed record OverlayChoice(string Id, bool Chart, string? Style = null, bool Wide = false)
{
    /// <summary>The list after <paramref name="id"/> was dropped on <paramref name="target"/>: within one part the reading takes the other's place, across parts its
    /// whole part does. The list comes back part by part (the overlay draws it so), or a part's first reading leaving its place would take the part along.</summary>
    public static List<OverlayChoice> Move(IReadOnlyList<OverlayChoice> list, string id, string target)
    {
        static (OverlayPart?, string?) Part(string id) { var i = OverlayCatalog.Find(id); return (i?.Part, i?.Device); }
        var parts = list.GroupBy(c => Part(c.Id)).ToList(); var all = parts.SelectMany(p => p).ToList();
        int from = all.FindIndex(c => c.Id == id), to = all.FindIndex(c => c.Id == target);
        if (from < 0 || to < 0 || from == to) return [.. list];
        if (Part(id) == Part(target)) { var c = all[from]; all.RemoveAt(from); all.Insert(to, c); return all; }
        int a = parts.FindIndex(p => p.Key == Part(id)), b = parts.FindIndex(p => p.Key == Part(target)); var block = parts[a];
        parts.RemoveAt(a); parts.Insert(b, block); return [.. parts.SelectMany(p => p)];
    }

    public static readonly IReadOnlyList<string> Styles = ["line", "bars", "ring"];
}

/// <summary>
/// Every item the overlay can show, and the three ready-made sets (game, render, troubleshooting). The catalog names roles, never sensors: which
/// sensors an item reads on a machine is decided by <see cref="Resolve"/>, and an item the machine has no sensor for is simply not available
/// there (it is never shown as zero).
/// </summary>
public static class OverlayCatalog
{
    private const double Percent = 100;
    public const int MaxCcds = 8;
    /// <summary>The CCD of the core a sensor is named after (set by the app, which knows the processor's cache layout), or null.</summary>
    public static Func<string, int?> CcdOfCore { get; set; } = _ => null;
    public static readonly IReadOnlyList<OverlayItem> All =
    [
        new("fps", OverlayPart.Gaming, "Overlay_Fps", []), new("low1", OverlayPart.Gaming, "Overlay_Low1", []), new("low01", OverlayPart.Gaming, "Overlay_Low01", []), new("appfps", OverlayPart.Gaming, "Overlay_AppFps", []), new("fgx", OverlayPart.Gaming, "Overlay_FgX", []), new("fgtech", OverlayPart.Gaming, "Overlay_FgTech", []), new("res", OverlayPart.Gaming, "Overlay_Res", []), new("upscaler", OverlayPart.Gaming, "Overlay_Upscaler", []), new("frametime", OverlayPart.Gaming, "Overlay_FrameTime", []), new("appft", OverlayPart.Gaming, "Overlay_AppFrameTime", []), new("inputlag", OverlayPart.Gaming, "Overlay_InputLag", []),
        new("fps.avg", OverlayPart.Gaming, "Overlay_FpsAvg", []), new("fps.min", OverlayPart.Gaming, "Overlay_FpsMin", []), new("fps.max", OverlayPart.Gaming, "Overlay_FpsMax", []),

        new("gpu.temp", OverlayPart.Gpu, "Overlay_Temp", [SensorRole.GpuCoreTemp], FixedMax: Percent),
        new("gpu.hotspot", OverlayPart.Gpu, "Overlay_HotSpot", [SensorRole.GpuHotSpotTemp], FixedMax: Percent),
        new("gpu.vramtemp", OverlayPart.Gpu, "Overlay_VramTemp", [SensorRole.GpuVramTemp], FixedMax: Percent),
        new("gpu.load", OverlayPart.Gpu, "Overlay_Load", [SensorRole.GpuLoad3D, SensorRole.GpuLoadD3D3D], FixedMax: Percent),
        new("gpu.clock", OverlayPart.Gpu, "Overlay_Clock", [SensorRole.GpuCoreClock]),
        new("gpu.memclock", OverlayPart.Gpu, "Overlay_VramClock", [SensorRole.GpuMemoryClock]),
        new("gpu.power", OverlayPart.Gpu, "Overlay_Power", [SensorRole.GpuPower]),
        new("gpu.voltage", OverlayPart.Gpu, "Overlay_Voltage", [SensorRole.GpuVoltage]),
        new("gpu.fan", OverlayPart.Gpu, "Overlay_Fan", [SensorRole.GpuFanPercent], FixedMax: Percent),
        new("gpu.fanrpm", OverlayPart.Gpu, "Overlay_FanRpm", [SensorRole.GpuFanRpm]),
        new("gpu.vram", OverlayPart.Gpu, "Overlay_Vram", [SensorRole.GpuVramUsed]),
        new("gpu.vramload", OverlayPart.Gpu, "Overlay_VramLoad", [SensorRole.GpuVramUsed], FixedMax: Percent) { Of = SensorRole.GpuVramTotal },

        new("cpu.temp", OverlayPart.Cpu, "Overlay_Temp", [SensorRole.CpuPackageTemp, SensorRole.CpuTctlTdie], FixedMax: Percent),
        new("cpu.hotcore", OverlayPart.Cpu, "Overlay_HotCore", [SensorRole.CpuCoreTemp, SensorRole.CpuCcdTemp], OverlayAggregate.Max, Percent),
        new("cpu.load", OverlayPart.Cpu, "Overlay_Load", [SensorRole.CpuTotalLoad], FixedMax: Percent),
        new("cpu.maxthread", OverlayPart.Cpu, "Overlay_MaxThread", [SensorRole.CpuThreadLoad], OverlayAggregate.Max, Percent),
        new("cpu.clock", OverlayPart.Cpu, "Overlay_Clock", [SensorRole.CpuCoreClockAverage, SensorRole.CpuCoreClock], OverlayAggregate.Average) { OneKindOfCore = true },
        new("cpu.pclock", OverlayPart.Cpu, "Overlay_PClock", [SensorRole.CpuCoreClock], OverlayAggregate.Average) { NamePrefix = "P-Core" },
        new("cpu.eclock", OverlayPart.Cpu, "Overlay_EClock", [SensorRole.CpuCoreClock], OverlayAggregate.Average) { NamePrefix = "E-Core" },
        new("cpu.effclock", OverlayPart.Cpu, "Overlay_EffClock", [SensorRole.CpuEffectiveClockAverage, SensorRole.CpuEffectiveClock, SensorRole.CpuMeasuredEffectiveClock], OverlayAggregate.Average) { OneKindOfCore = true },
        new("cpu.peffclock", OverlayPart.Cpu, "Overlay_PEffClock", [SensorRole.CpuEffectiveClock, SensorRole.CpuMeasuredEffectiveClock], OverlayAggregate.Average) { NamePrefix = "P-Core" },
        new("cpu.eeffclock", OverlayPart.Cpu, "Overlay_EEffClock", [SensorRole.CpuEffectiveClock, SensorRole.CpuMeasuredEffectiveClock], OverlayAggregate.Average) { NamePrefix = "E-Core" },
        .. Enumerable.Range(1, MaxCcds).Select(n => new OverlayItem($"cpu.ccd{n}", OverlayPart.Cpu, $"Overlay_CcdClock{n}", [SensorRole.CpuCoreClock], OverlayAggregate.Average) { Ccd = n }),
        .. Enumerable.Range(1, MaxCcds).Select(n => new OverlayItem($"cpu.ccdtemp{n}", OverlayPart.Cpu, $"Overlay_CcdTemp{n}", [SensorRole.CpuCcdTemp], FixedMax: Percent) { NamePrefix = $"CCD{n} " }),
        new("cpu.maxclock", OverlayPart.Cpu, "Overlay_MaxClock", [SensorRole.CpuCoreClock], OverlayAggregate.Max),
        new("cpu.power", OverlayPart.Cpu, "Overlay_Power", [SensorRole.CpuPackagePower]),
        // A Ryzen's highest core VID first: the SVI2 telemetry LHM reads on mobile Ryzens is stuck or far too high (1.55 V on a 5900HS), the VID follows the load.
        new("cpu.voltage", OverlayPart.Cpu, "Overlay_Voltage", [SensorRole.CpuCoreVid, SensorRole.CpuVcore], OverlayAggregate.Max),
        new("cpu.fan", OverlayPart.Cpu, "Overlay_FanRpm", [SensorRole.CpuFan]),
        new("cpu.tctl", OverlayPart.Cpu, "Overlay_Tctl", [SensorRole.CpuTctlTdie], FixedMax: Percent),

        new("ram.used", OverlayPart.Memory, "Overlay_Used", [SensorRole.RamUsed]),
        new("ram.load", OverlayPart.Memory, "Overlay_Load", [SensorRole.RamLoad], FixedMax: Percent),
        new("ram.temp", OverlayPart.Memory, "Overlay_Temp", [SensorRole.DimmTemp], OverlayAggregate.Max, Percent),
        new("ram.speed", OverlayPart.Memory, "Overlay_RamSpeed", []) { IsStatic = true },

        new("storage.temp", OverlayPart.Storage, "Overlay_HotDrive", [SensorRole.StorageTemp], OverlayAggregate.Max, Percent),
        new("storage.read", OverlayPart.Storage, "Overlay_Read", [SensorRole.StorageReadRate], OverlayAggregate.Sum),
        new("storage.write", OverlayPart.Storage, "Overlay_Write", [SensorRole.StorageWriteRate], OverlayAggregate.Sum),
        new("storage.activity", OverlayPart.Storage, "Overlay_Activity", [SensorRole.StorageTotalActivity], OverlayAggregate.Max, Percent),

        new("net.down", OverlayPart.Network, "Overlay_Down", [SensorRole.NetDownload], OverlayAggregate.Sum),
        new("net.up", OverlayPart.Network, "Overlay_Up", [SensorRole.NetUpload], OverlayAggregate.Sum),
        new("net.ping", OverlayPart.Network, "Overlay_Ping", []), new("net.loss", OverlayPart.Network, "Overlay_Loss", [], FixedMax: Percent), new("net.jitter", OverlayPart.Network, "Overlay_Jitter", []),
    ];

    /// <summary>The items that can also be pinned to one drive, so each drive can show its own traffic, temperature and activity.</summary>
    public static readonly IReadOnlyList<string> PerDrive = ["storage.read", "storage.write", "storage.temp", "storage.activity"];

    public static string Pinned(string baseId, string device) => $"{baseId}@{device}";

    /// <summary>The id of one sensor as an item: "s:Cpu:/amdcpu/0/temperature/2".</summary>
    public static string OfSensor(OverlayPart part, string sensorId) => $"s:{part}:{sensorId}";

    /// <summary>Every sensor of the processor and the graphics card as an item of its own, so anything the monitoring page shows can be put on the overlay.</summary>
    public static IReadOnlyList<OverlayItem> ForSensors(IReadOnlyList<HardwareNode> hardware)
        => [.. hardware.Where(n => n.Kind is HardwareKind.Cpu or HardwareKind.Gpu).SelectMany(n => n.Sensors).Where(s => !s.Hidden)
            .Select(s => Find(OfSensor(hardware.First(n => n.Id == s.Hardware).Kind == HardwareKind.Cpu ? OverlayPart.Cpu : OverlayPart.Gpu, s.Id.Value))!)];

    /// <summary>A catalog item by id; "base@device" is that item pinned to one device (read on that device only).</summary>
    public static OverlayItem? Find(string id)
    {
        if (id.StartsWith("s:", StringComparison.Ordinal))
        {
            var p = id.Split(':', 3);
            return p.Length == 3 && p[2].Length > 0 && Enum.TryParse<OverlayPart>(p[1], out var part) && part is OverlayPart.Cpu or OverlayPart.Gpu ? new(id, part, "", []) { SensorId = p[2] } : null;
        }
        int at = id.IndexOf('@', StringComparison.Ordinal);
        if (at < 0) return All.FirstOrDefault(i => i.Id == id);
        var item = All.FirstOrDefault(i => i.Id == id[..at]);
        return item is null || !PerDrive.Contains(item.Id) || at == id.Length - 1 ? null : item with { Id = id, Aggregate = OverlayAggregate.First, Device = id[(at + 1)..] };
    }

    /// <summary>Every per-drive item this machine has: for each drive, <see cref="PerDrive"/> pinned to it.</summary>
    public static IReadOnlyList<OverlayItem> ForDrives(IReadOnlyList<HardwareNode> hardware)
        => [.. hardware.Where(n => n.ParentId is null && n.Kind == HardwareKind.Storage).SelectMany(n => PerDrive.Select(b => Find(Pinned(b, n.Id.Value))!))];

    public static readonly IReadOnlyDictionary<string, IReadOnlyList<OverlayChoice>> Presets = new Dictionary<string, IReadOnlyList<OverlayChoice>>
    {
        // Playing: the frame rate first and charted with its session average, lowest and highest, then what limits it, then the link an online
        // game depends on: ping, packet loss, jitter and the traffic now.
        ["game"] = Choices("fps low1 low01 appfps fgx fgtech res upscaler fps.avg fps.min fps.max frametime:c appft inputlag gpu.load:r gpu.temp gpu.clock gpu.power gpu.voltage gpu.hotspot:c gpu.vramtemp:c gpu.vram gpu.fanrpm cpu.load:r cpu.temp cpu.clock cpu.pclock cpu.eclock cpu.effclock cpu.peffclock cpu.eeffclock cpu.power cpu.voltage cpu.hotcore:c cpu.ccdtemp1 cpu.ccdtemp2 cpu.ccdtemp3 cpu.ccdtemp4 cpu.ccdtemp5 cpu.ccdtemp6 cpu.ccdtemp7 cpu.ccdtemp8 cpu.maxthread:b ram.load:r ram.used ram.temp ram.speed storage.temp storage.read:b storage.write:b net.ping:c net.jitter net.loss net.down net.up"),
        // Rendering: how busy and how hot the processors stay over a long job, memory, and the drive being written.
        ["render"] = Choices("cpu.load:c cpu.temp:c cpu.clock cpu.pclock cpu.eclock cpu.effclock cpu.peffclock cpu.eeffclock cpu.power gpu.load:c gpu.temp gpu.power gpu.vram gpu.vramload gpu.vramtemp ram.used:c ram.load storage.read storage.write storage.activity"),
        // Troubleshooting: everything the processor, graphics card, memory and drives report - every temperature (each CCD's too), clock,
        // voltage, power and fan that tells a throttling or failing part. Items a machine has no sensor for are simply not drawn.
        ["troubleshoot"] = Choices("cpu.load cpu.temp:c cpu.hotcore:c cpu.tctl:c cpu.ccdtemp1:c cpu.ccdtemp2:c cpu.ccdtemp3:c cpu.ccdtemp4:c cpu.ccdtemp5:c cpu.ccdtemp6:c cpu.ccdtemp7:c cpu.ccdtemp8:c cpu.clock cpu.maxclock cpu.pclock cpu.eclock cpu.effclock cpu.peffclock cpu.eeffclock cpu.ccd1 cpu.ccd2 cpu.ccd3 cpu.ccd4 cpu.ccd5 cpu.ccd6 cpu.ccd7 cpu.ccd8 cpu.power cpu.voltage cpu.maxthread cpu.fan " +
            "gpu.load gpu.temp:c gpu.hotspot:c gpu.vramtemp:c gpu.vram gpu.vramload gpu.clock gpu.memclock gpu.power gpu.voltage gpu.fan gpu.fanrpm " +
            "ram.load ram.temp:c ram.speed ram.used storage.temp:c storage.read storage.write storage.activity"),
    };
    /// <summary>The processor's clocks in the order they stand: a machine has the pairs of a hybrid CPU or the single figures, never both.</summary>
    public static readonly IReadOnlyList<string> CpuClocks = ["cpu.clock", "cpu.pclock", "cpu.eclock", "cpu.effclock", "cpu.peffclock", "cpu.eeffclock"];
    public const string DefaultPreset = "game";
    /// <summary>The ready-made sets in the order the shortcut walks them.</summary>
    public static readonly IReadOnlyList<string> PresetOrder = ["game", "render", "troubleshoot"];

    /// <summary>The set after <paramref name="current"/> in the walk: the three ready-made sets, then each of the user's own (by name), then their hand-picked set when
    /// one is kept; after the last, the first again. A current set not in the walk (it was deleted) goes to the first.</summary>
    public static string NextPreset(string current, IEnumerable<string> userNames, bool hasCustom)
    {
        var walk = PresetOrder.Concat(userNames.Order(StringComparer.CurrentCultureIgnoreCase).Select(n => "user:" + n)).ToList();
        if (hasCustom) walk.Add("custom");
        int at = walk.IndexOf(current);
        return walk[(at + 1) % walk.Count];
    }

    private static OverlayChoice[] Choices(string spec) => [.. spec.Split(' ').Select(s => s.EndsWith(":c", StringComparison.Ordinal) ? new OverlayChoice(s[..^2], true) : s.EndsWith(":r", StringComparison.Ordinal) ? new OverlayChoice(s[..^2], true, "ring") : s.EndsWith(":b", StringComparison.Ordinal) ? new OverlayChoice(s[..^2], true, "bars") : new OverlayChoice(s, false))];

    /// <summary>The sensors an item reads on this machine; empty when it has none (or it is a frame item). For First, the first role found on
    /// the first device of the part that has any of them (for the GPU, the one with a core temperature first: the discrete card); for Max and
    /// Sum, that role on every device of the part. <paramref name="include"/> leaves devices out (virtual network switches count traffic twice).</summary>
    public static IReadOnlyList<SensorDefinition> Resolve(OverlayItem item, IReadOnlyList<HardwareNode> hardware, Func<HardwareNode, bool>? include = null)
    {
        if (item.IsMeasured) return [];
        if (item.SensorId is { } id) return [.. hardware.SelectMany(n => n.Sensors).Where(s => s.Id.Value == id).Take(1)];
        bool Named(SensorDefinition s) => (item.NamePrefix is null || s.Name.StartsWith(item.NamePrefix, StringComparison.Ordinal)) && (item.Ccd is null || CcdOfCore(s.Name) == item.Ccd);
        var kind = item.Part switch { OverlayPart.Gpu => HardwareKind.Gpu, OverlayPart.Cpu => HardwareKind.Cpu, OverlayPart.Memory => HardwareKind.Memory, OverlayPart.Storage => HardwareKind.Storage, _ => HardwareKind.Network };
        var nodes = hardware.Where(n => n.ParentId is null && n.Kind == kind && (item.Device is null ? include?.Invoke(n) ?? true : n.Id.Value == item.Device))
            .OrderByDescending(n => kind == HardwareKind.Gpu && n.Sensors.Any(s => s.Role == SensorRole.GpuHotSpotTemp)) // the discrete card: a Ryzen's Radeon iGPU has a core temperature but no hot spot, and must not win the temperature item
            .ThenByDescending(n => kind == HardwareKind.Gpu && n.Sensors.Any(s => s.Role == SensorRole.GpuCoreTemp)).ToList();
        if (item.Of is { } whole)
        {
            foreach (var n in nodes)
                if (n.Sensors.FirstOrDefault(s => s.Role == item.Roles[0]) is { } part && n.Sensors.FirstOrDefault(s => s.Role == whole) is { } all) return [part, all];
            return [];
        }
        if (item.Aggregate == OverlayAggregate.First)
        {
            foreach (var n in nodes)
                foreach (var role in item.Roles)
                    if (n.Sensors.FirstOrDefault(s => s.Role == role && Named(s)) is { } s) return [s];
            return [];
        }
        // Max and Sum: the first role any device has, on every device (a mix of roles would add unlike numbers).
        foreach (var role in item.Roles)
        {
            var all = nodes.SelectMany(n => n.Sensors.Where(s => s.Role == role && Named(s))).ToList();
            if (item.OneKindOfCore && all.Any(s => s.Name.StartsWith("P-Core", StringComparison.Ordinal)) && all.Any(s => s.Name.StartsWith("E-Core", StringComparison.Ordinal))) return [];
            if (all.Count > 0) return all;
        }
        return [];
    }

    /// <summary>One number from the item's readings; null when none of its sensors has a reading now. A sum adds only what did report.</summary>
    public static double? Combine(OverlayAggregate aggregate, IEnumerable<double?> readings)
    {
        var values = readings.OfType<double>().ToList();
        if (values.Count == 0) return null;
        return aggregate switch { OverlayAggregate.Max => values.Max(), OverlayAggregate.Sum => values.Sum(), OverlayAggregate.Average => values.Average(), _ => values[0] };
    }
}
