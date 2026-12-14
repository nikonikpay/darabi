using System.Globalization; using Mazesta.Core.Hardware; using Mazesta.Core.Inventory; using Mazesta.Core.Providers;
namespace Mazesta.Hardware.Wmi;
internal static class WmiInventoryParser
{
    private static string? S(IReadOnlyDictionary<string, object?> r, string k) => r.TryGetValue(k, out var v) && v is not null ? Convert.ToString(v, CultureInfo.InvariantCulture)?.Trim() is { Length: > 0 } s ? s : null : null;
    private static long? L(IReadOnlyDictionary<string, object?> r, string k) => r.TryGetValue(k, out var v) && v is not null ? Convert.ToInt64(v, CultureInfo.InvariantCulture) : null;
    private static int? I(IReadOnlyDictionary<string, object?> r, string k) => L(r, k) is { } l && l >= int.MinValue && l <= int.MaxValue ? (int)l : null;
    private static bool? B(IReadOnlyDictionary<string, object?> r, string k) => r.TryGetValue(k, out var v) && v is bool b ? b : null;

    public static CpuInfo? Cpu(IReadOnlyList<IReadOnlyDictionary<string, object?>> rows)
    {
        if (rows.Count == 0) return null; var r = rows[0];
        var vendor = S(r, "Manufacturer") switch { "GenuineIntel" => HardwareVendor.Intel, "AuthenticAMD" => HardwareVendor.Amd, _ => HardwareVendor.Unknown };
        return new CpuInfo(S(r, "Name"), vendor, I(r, "NumberOfCores"), I(r, "NumberOfLogicalProcessors"), I(r, "MaxClockSpeed"), S(r, "SocketDesignation"));
    }
    /// <summary>AdapterRAM is a 32-bit field: a card with 4 GB or more reads as about 4 GB. The driver's own 64-bit size (from the registry,
    /// by PNP id) wins; a saturated AdapterRAM without it is unknown, never "4 GB".</summary>
    public static IReadOnlyList<GpuInfo> Gpus(IReadOnlyList<IReadOnlyDictionary<string, object?>> rows, Func<string?, long?>? driverMemory = null)
        => rows.Select(r =>
        {
            long? ram = driverMemory?.Invoke(S(r, "PNPDeviceID")) ?? (L(r, "AdapterRAM") is { } a && a < SaturatedAdapterRam ? a : null);
            return new GpuInfo(S(r, "Name"), S(r, "DriverVersion"), ram, S(r, "PNPDeviceID"));
        }).ToList();
    internal const long SaturatedAdapterRam = 0xFFF0_0000;
    public static IReadOnlyList<MemoryModuleInfo> Memory(IReadOnlyList<IReadOnlyDictionary<string, object?>> rows)
        => rows.Select(r => new MemoryModuleInfo(S(r, "DeviceLocator"), L(r, "Capacity"), S(r, "Manufacturer"), S(r, "PartNumber"), I(r, "ConfiguredClockSpeed"), I(r, "Speed"),
            S(r, "BankLabel"), I(r, "Attributes") is > 0 and < 16 and var ranks ? ranks : null, I(r, "ConfiguredVoltage") is > 0 and var mv ? mv : null, I(r, "SMBIOSMemoryType") is > 0 and var t ? t : null,
            I(r, "DataWidth") is > 0 and var dw ? dw : null, I(r, "TotalWidth") is > 0 and var tw ? tw : null)).ToList();
    public static long? TotalMemory(IReadOnlyList<IReadOnlyDictionary<string, object?>> rows) => rows.Count == 0 ? null : L(rows[0], "TotalPhysicalMemory");
    public static MotherboardInfo? Board(IReadOnlyList<IReadOnlyDictionary<string, object?>> rows)
        => rows.Count == 0 ? null : new MotherboardInfo(S(rows[0], "Manufacturer"), S(rows[0], "Product"), S(rows[0], "Version"), S(rows[0], "SerialNumber"));
    internal static readonly HashSet<int> PortableChassis = [8, 9, 10, 11, 12, 14, 18, 21, 30, 31, 32];   // portable, laptop, notebook, hand held, docking station, sub notebook, expansion chassis, tablet, convertible, detachable
    /// <summary>The maker's name for the machine. Portable by the chassis type (or the system type, 2 = mobile), so a desktop is never called a laptop and an unknown chassis is left unsaid.</summary>
    public static ComputerInfo? Computer(IReadOnlyList<IReadOnlyDictionary<string, object?>> system, IReadOnlyList<IReadOnlyDictionary<string, object?>> enclosure, IReadOnlyList<IReadOnlyDictionary<string, object?>> bios)
    {
        if (system.Count == 0) return null; var r = system[0];
        bool? portable = null;
        if (enclosure.Count > 0 && enclosure[0].TryGetValue("ChassisTypes", out var ct) && ct is System.Collections.IEnumerable types)
        { var ints = types.Cast<object>().Select(t => Convert.ToInt32(t, CultureInfo.InvariantCulture)).ToList(); if (ints.Count > 0) portable = ints.Any(PortableChassis.Contains); }
        portable ??= I(r, "PCSystemType") is { } pc and > 0 ? pc == 2 : null;
        return new ComputerInfo(S(r, "Manufacturer"), S(r, "Model"), S(r, "SystemFamily"), bios.Count > 0 ? S(bios[0], "SerialNumber") : null, portable);
    }
    public static BiosInfo? Bios(IReadOnlyList<IReadOnlyDictionary<string, object?>> rows)
    {
        if (rows.Count == 0) return null; var r = rows[0];
        DateTime? date = S(r, "ReleaseDate") is { Length: >= 8 } d && DateTime.TryParseExact(d[..8], "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt) ? dt : null;
        string? smbios = S(r, "SMBIOSMajorVersion") is { } maj && S(r, "SMBIOSMinorVersion") is { } min ? $"{maj}.{min}" : null;
        return new BiosInfo(S(r, "Manufacturer"), S(r, "SMBIOSBIOSVersion"), date, smbios);
    }
    public static IReadOnlyList<StorageDeviceInfo> Disks(IReadOnlyList<IReadOnlyDictionary<string, object?>> rows) => rows.Select(r => new StorageDeviceInfo(
        S(r, "FriendlyName"), S(r, "SerialNumber"),
        I(r, "MediaType") switch { 3 => "HDD", 4 => "SSD", 5 => "SCM", null => null, _ => "Unspecified" },
        I(r, "BusType") switch { 1 => "SCSI", 3 => "ATA", 7 => "USB", 8 => "RAID", 10 => "SAS", 11 => "SATA", 17 => "NVMe", null => null, var b => $"Bus {b}" },
        L(r, "Size"), S(r, "FirmwareVersion"),
        I(r, "HealthStatus") switch { 0 => "Healthy", 1 => "Warning", 2 => "Unhealthy", null => null, _ => "Unknown" })).ToList();
    /// <summary>Adds each drive's wear, matched by serial number, else by name.</summary>
    public static IReadOnlyList<StorageDeviceInfo> WithWear(IReadOnlyList<StorageDeviceInfo> disks, IReadOnlyList<DriveHealth> health) => disks.Select(d =>
        (health.FirstOrDefault(h => h.Serial is not null && h.Serial == d.SerialNumber) ?? health.FirstOrDefault(h => h.Name == d.FriendlyName)) is { } h ? d with { WearPercent = h.WearPercent ?? d.WearPercent, Letters = h.Letters } : d).ToList();
    public static IReadOnlyList<NetworkAdapterInfo> Adapters(IReadOnlyList<IReadOnlyDictionary<string, object?>> adapters, IReadOnlyList<IReadOnlyDictionary<string, object?>> configs)
    {
        var ips = configs.Where(c => L(c, "InterfaceIndex") is not null).ToDictionary(c => L(c, "InterfaceIndex")!.Value, c => c.TryGetValue("IPAddress", out var v) && v is string[] a ? a : []);
        return adapters.Where(a => S(a, "Name") is not { } n || !NetworkAdapterFilter.IsVirtualBinding(n))
            .Select(a => new NetworkAdapterInfo(S(a, "Name"), S(a, "MACAddress"), L(a, "InterfaceIndex") is { } ix && ips.TryGetValue(ix, out var list) ? list : [], LinkSpeed(L(a, "Speed")), B(a, "NetEnabled") == true)).ToList();
    }
    /// <summary>A disconnected adapter reports long.MaxValue ("unknown"), which is no speed at all.</summary>
    private static long? LinkSpeed(long? bps) => bps is > 0 and < long.MaxValue / 2 ? bps : null;
    public static OsInfo? Os(IReadOnlyList<IReadOnlyDictionary<string, object?>> rows)
        => rows.Count == 0 ? null : new OsInfo(S(rows[0], "Caption"), S(rows[0], "Version"), S(rows[0], "BuildNumber"), S(rows[0], "OSArchitecture"));
}
