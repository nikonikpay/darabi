using System.Diagnostics.Eventing.Reader; using System.Text.RegularExpressions; using Mazesta.Diagnostics.Whea;
namespace Mazesta.Diagnostics.Storage;

/// <summary>Errors Windows has logged about the machine's parts: <see cref="Source"/> is "WHEA" for the processor, memory and PCIe, otherwise the storage driver that logged them.</summary>
public sealed record SystemErrors(string Source, int EventId, string? Device, int Count);

/// <summary>
/// What Windows logged since the last look, for the tray: hardware errors (WHEA) and the storage events that point at a drive, its cable or its controller. Left out are the
/// ones an unplugged USB stick leaves behind: paging and delayed-write failures, and whatever a disk logged when the same disk was also logged as removed (157).
/// The same source, event and device is told at most once a day.
/// </summary>
public sealed partial class SystemErrorWatch(IStorageEventSource storage, IHardwareErrorSource hardware)
{
    public static readonly TimeSpan RepeatAfter = TimeSpan.FromDays(1);
    private const int Removed = 157;
    // 7 bad block, 11 controller error, 52 the drive predicts its failure, 129 reset, 153 retried, 154 hardware error, 55 file system damage
    private static readonly HashSet<int> Telling = [7, 11, 52, 55, 129, 153, 154];
    private readonly Dictionary<(string, int, string?), DateTimeOffset> _told = [];
    [GeneratedRegex(@"(?:Harddisk|Disk )(\d+)")] private static partial Regex DiskNumber();
    private static string? Disk(StorageEvent e) => e.Device is { } d && DiskNumber().Match(d) is { Success: true } m ? m.Groups[1].Value : null;

    public IReadOnlyList<SystemErrors> Since(DateTimeOffset start, DateTimeOffset now)
    {
        var found = new List<SystemErrors>();
        try
        {
            var events = storage.Since(start); var gone = events.Where(e => e.EventId == Removed).Select(Disk).OfType<string>().ToHashSet();
            found.AddRange(events.Where(e => Telling.Contains(e.EventId) && !(Disk(e) is { } n && gone.Contains(n)))
                .GroupBy(e => (e.Provider, e.EventId, e.Device)).Select(g => new SystemErrors(g.Key.Provider, g.Key.EventId, g.Key.Device, g.Count())));
        }
        catch (Exception e) when (e is EventLogException or UnauthorizedAccessException) { }
        try { found.AddRange(hardware.Since(start).GroupBy(e => e.EventId).Select(g => new SystemErrors("WHEA", g.Key, null, g.Count()))); }
        catch (Exception e) when (e is EventLogException or UnauthorizedAccessException) { }
        var news = found.Where(f => !_told.TryGetValue((f.Source, f.EventId, f.Device), out var last) || now - last >= RepeatAfter).ToList();
        foreach (var f in news) _told[(f.Source, f.EventId, f.Device)] = now;
        return news;
    }
}
