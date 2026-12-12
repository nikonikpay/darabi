namespace Mazesta.Core.Rgb;

/// <summary>A part whose lights controller Windows lists but that no lighting driver the app ships can drive yet: shown as found, never sent a command.</summary>
public sealed record RgbFoundOnly(string Kind, string Name, string Controller);

/// <summary>
/// Lights controllers the app knows by their USB ids and cannot drive. They are found from what Windows lists, not from the lighting server, so the page can say "found, not
/// supported yet" instead of leaving the part out as if it were missing. Add a pair here only for a controller no shipped driver handles; remove it when one does.
/// </summary>
public static class RgbUnlisted
{
    /// <summary>ASUS "NEO" boards (B850, X870 and their refreshes) carry an Aura controller that speaks a protocol of its own: 64-byte control reports on usage page FF0A, nothing like the 0xEC reports of the older ones.</summary>
    private static readonly (string Vid, string Pid, string Kind, string Controller)[] Known = [("0B05", "1CD2", "Motherboard", "ASUS Aura NEO, USB 0B05:1CD2")];

    /// <param name="usbIds">Windows' device ids of the USB devices present (<c>USB\VID_0B05&amp;PID_1CD2\...</c>).</param>
    /// <param name="boardName">The board's model as Windows reports it, or null.</param>
    /// <param name="listedLocations">Where the devices the lighting server listed sit: a controller the server does list is not "found only".</param>
    public static IReadOnlyList<RgbFoundOnly> Find(IEnumerable<string> usbIds, string? boardName, IEnumerable<string> listedLocations)
    {
        var ids = usbIds.ToList(); var places = listedLocations.ToList(); var found = new List<RgbFoundOnly>();
        foreach (var (vid, pid, kind, controller) in Known)
        {
            string key = $"VID_{vid}&PID_{pid}";
            if (!ids.Any(i => i.Contains(key, StringComparison.OrdinalIgnoreCase))) continue;
            if (places.Any(p => p.Contains(key, StringComparison.OrdinalIgnoreCase) || p.Contains($"{vid}:{pid}", StringComparison.OrdinalIgnoreCase))) continue;
            found.Add(new(kind, string.IsNullOrWhiteSpace(boardName) ? kind : boardName.Trim(), controller));
        }
        return found;
    }
}
