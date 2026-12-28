using System.Diagnostics.Eventing.Reader; using System.Globalization; using System.Xml; using System.Xml.Linq;
namespace Mazesta.Diagnostics.Whea;

public sealed record HardwareErrorEvent(DateTimeOffset Time, int EventId, string Summary, PciAddress? Pci = null);

/// <summary>Where a PCI Express error record says it happened: the address and ids of the device that reported it.</summary>
public sealed record PciAddress(int Segment, int Bus, int Device, int Function, int Vendor, int DeviceId)
{
    public override string ToString() => $"{Bus:x2}:{Device:x2}.{Function}";
}

/// <summary>Windows' own record of hardware faults that happened while a test ran - the seam that lets the
/// engine be tested without a machine that has faults.</summary>
public interface IHardwareErrorSource { IReadOnlyList<HardwareErrorEvent> Since(DateTimeOffset start); }

/// <summary>
/// Reads <c>Microsoft-Windows-WHEA-Logger</c> events from the System log. WHEA (Windows Hardware Error
/// Architecture) is where the CPU, memory controller and PCIe report corrected and uncorrected machine
/// errors - the kind a stress test provokes and a passing checksum cannot see. Windows keeps the count
/// in the WHEA-Logger event log; a nonzero value after a test is strong evidence against the machine.
/// </summary>
public sealed class WheaErrorSource : IHardwareErrorSource
{
    private const int MaxEvents = 200;

    public IReadOnlyList<HardwareErrorEvent> Since(DateTimeOffset start)
    {
        // Bounded by now as well: records written while the clock was ahead (a wrong BIOS time at a crash) are dated in the future and were
        // otherwise blamed on every later test - seen on users' machines, the same 14 records failing each test of a session.
        string query = $"*[System[Provider[@Name='Microsoft-Windows-WHEA-Logger'] and (Level=1 or Level=2 or Level=3) and TimeCreated[@SystemTime >= '{start.UtcDateTime:yyyy-MM-ddTHH:mm:ss.fffZ}' and @SystemTime <= '{DateTime.UtcNow.AddMinutes(2):yyyy-MM-ddTHH:mm:ss.fffZ}']]]";
        using var reader = new EventLogReader(new EventLogQuery("System", PathType.LogName, query));
        var events = new List<HardwareErrorEvent>();
        for (var record = reader.ReadEvent(); record is not null && events.Count < MaxEvents; record = reader.ReadEvent())
            using (record) events.Add(new(record.TimeCreated ?? default, record.Id, Summarize(record), PciOf(record)));
        return events;
    }

    /// <summary>The PCI address in a record's named fields (the PCI Express events carry them; the wording of the message is localized, the names are not); null for any other record.</summary>
    public static PciAddress? PciOf(string xml)
    {
        XDocument doc;
        try { doc = XDocument.Parse(xml); }
        catch (XmlException) { return null; }   // the text fields come from the firmware and can hold characters XML does not allow
        var data = doc.Descendants().Where(e => e.Name.LocalName == "Data" && e.Attribute("Name") is not null)
            .GroupBy(e => e.Attribute("Name")!.Value).ToDictionary(g => g.Key, g => g.First().Value.Trim());
        int? N(string name) => !data.TryGetValue(name, out var v) ? null
            : v.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? int.TryParse(v.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int h) ? h : null
            : int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out int d) ? d : null;
        return data.ContainsKey("PortType") && N("Bus") is { } bus && N("Device") is { } device && N("Function") is { } function && N("VendorID") is { } vendor && N("DeviceID") is { } id
            ? new(N("Segment") ?? 0, bus, device, function, vendor, id) : null;
    }

    /// <summary>A record whose XML cannot be had or read keeps its place without an address: it is still an error Windows logged.</summary>
    private static PciAddress? PciOf(EventRecord record)
    {
        try { return PciOf(record.ToXml()); }
        catch (EventLogException) { return null; }
    }

    private static string Summarize(EventRecord record)
    {
        try { return record.FormatDescription()?.ReplaceLineEndings(" ").Trim() is { Length: > 0 } text ? (text.Length > 160 ? text[..160] : text) : $"event {record.Id}"; }
        catch (EventLogException) { return $"event {record.Id}"; }
    }
}
