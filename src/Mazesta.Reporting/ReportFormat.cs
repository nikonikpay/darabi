using System.Globalization; using Mazesta.Core.Hardware; using Mazesta.Core.Inventory;
namespace Mazesta.Reporting;

/// <summary>What the HTML and the plain-text report both print: times, durations, measured values and the machine specification rows.</summary>
internal static class ReportFormat
{
    public static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    public static string Stamp(DateTimeOffset t) => t.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", Inv);
    public static string Duration(double seconds) => seconds >= 60 ? $"{(int)(seconds / 60)}m {seconds % 60:F0}s" : $"{seconds:F0}s";
    public static string Value(double v, SensorSummary s) => Units.FormatMeasured(v, s.Unit, 1);

    private static bool Filler(string? s) => Mazesta.Core.Inventory.Placeholder.Is(s);

    /// <summary>The maker and model the machine is sold under ("LENOVO 82JU"); null when Windows gave neither or only a placeholder a board maker leaves in.</summary>
    public static string? DeviceName(HardwareInventory m)
    {
        if (m.Computer is not { } c) return null;
        string text = $"{(Filler(c.Manufacturer) ? "" : c.Manufacturer)} {(Filler(c.Model) ? "" : c.Model)}".Trim();
        // Lenovo and others give a product code as the model ("82XB") and the name people know as the family ("Yoga Slim 7"): both are shown.
        if (!Filler(c.Family) && !text.Contains(c.Family!.Trim(), StringComparison.OrdinalIgnoreCase)) text = $"{text} ({c.Family.Trim()})".Trim();
        return text.Length == 0 ? null : text;
    }

    /// <summary>One row per part that was detected; a part that was not is left out, not shown as empty.</summary>
    public sealed record MachineRow(string Label, string Value, string? Health = null, string? Level = null);   // Health: the report's own words (not Latin), Level: Good, Attention or Problem

    public static IEnumerable<MachineRow> MachineRows(HardwareInventory m, ReportText w, IReadOnlyList<FindingEntry>? findings = null)
    {
        IEnumerable<(string, string?, StorageDeviceInfo?)> Rows()
        {
            if (DeviceName(m) is { } device) yield return (w.Device, device + (m.Computer?.IsPortable == true ? $" ({w.Laptop})" : ""), null);
            if (m.Cpu is { } c) yield return (w.Cpu, $"{c.Name} · {c.PhysicalCores}C/{c.LogicalProcessors}T" + (c.MaxClockMhz is { } mhz ? $" · {mhz / 1000.0:F2} GHz" : ""), null);
            foreach (var g in m.Gpus) yield return (w.Gpu, $"{g.Name}" + (g.DriverVersion is { } d ? $" · driver {d}" : ""), null);
            if (m.TotalPhysicalMemoryBytes is { } ram) yield return (w.Ram, $"{ram / 1073741824.0:F0} GB · {m.MemoryModules.Count} module(s)", null);
            foreach (var d in m.MemoryModules) yield return ("", $"{d.Slot}: {(d.CapacityBytes ?? 0) / 1073741824} GB {d.Manufacturer} {d.PartNumber} {(d.ConfiguredSpeedMts ?? d.SpeedMts)} MT/s".Trim(), null);
            if (m.Motherboard is { } mb) yield return (w.Board, $"{mb.Manufacturer} {mb.Product}", null);
            if (m.Bios is { } bios) yield return (w.Bios, $"{bios.Vendor} {bios.Version}" + (bios.ReleaseDate is { } rd ? $" ({rd:yyyy-MM-dd})" : ""), null);
            foreach (var s in m.Storage) yield return (w.Storage, $"{s.FriendlyName} · {s.MediaType} {s.BusType} · {(s.SizeBytes ?? 0) / 1_000_000_000} GB", s);
            foreach (var n in m.NetworkAdapters.Where(n => n.IsUp)) yield return (w.Network, $"{n.Name}" + (n.LinkSpeedBps is { } bps ? $" · {bps / 1_000_000} Mbps" : ""), null);
            if (m.Os is { } os) yield return (w.Os, $"{os.Caption} {os.Version} ({os.Architecture})", null);
        }
        return Rows().Where(r => !string.IsNullOrWhiteSpace(r.Item2)).Select(r => r.Item3 is { } drive ? DriveRow(r.Item1, r.Item2!, drive, w, findings) : new MachineRow(r.Item1, r.Item2!));
    }

    // Windows goes on calling a worn SSD «Healthy»: where the checkup judged the drive, its verdict and the life left are what is written.
    private static MachineRow DriveRow(string label, string value, StorageDeviceInfo drive, ReportText w, IReadOnlyList<FindingEntry>? findings)
    {
        var about = findings?.Where(f => drive.FriendlyName is { Length: > 0 } name && f.Subject?.StartsWith(name + " (", StringComparison.Ordinal) == true)
            .OrderBy(f => f.Level switch { "Problem" => 0, "Attention" => 1, "Good" => 2, _ => 3 }).FirstOrDefault(f => f.Level is "Problem" or "Attention" or "Good");
        if (about is null) return new(label, value, drive.HealthStatus is null ? null : w.HealthName(drive.HealthStatus), drive.HealthStatus switch { "Healthy" => "Good", "Warning" => "Attention", "Unhealthy" => "Problem", _ => null });
        string? life = about.Measures.FirstOrDefault(x => x.Value.TrimEnd().EndsWith('%'))?.Value;
        string words = (about.Level == "Good" ? w.HealthName("Healthy") : about.Title) + (life is null ? "" : $" · {w.DriveLife}: {life}");
        return new(label, value, words, about.Level);
    }
}
