using System.Globalization; using Mazesta.Core.Providers;
namespace Mazesta.Core.Health;

public enum DriveAge { New, Doubtful, Used, Unknown }

/// <summary>One counter of the used-drive check. <see cref="Key"/> names its label (<c>DriveAge_&lt;Key&gt;</c>); <see cref="Value"/> and <see cref="Limit"/> are Latin text.</summary>
public sealed record AgeSignal(string Key, string Value, string Limit, DriveAge Verdict);

public sealed record DriveAgeReport(DriveAge Verdict, IReadOnlyList<AgeSignal> Signals, DriveLevel Health);

/// <summary>
/// Whether a drive is new or second-hand, from what its own counters say: power-on hours, power cycles, data written and read, the life used and the
/// unsafe shutdowns. A new drive has only its factory test behind it, so each counter is held to what a factory test leaves (the first limit); over
/// the second it is use (the owner set both to one value, so a counter is New or Used; Doubtful stays for a limit pair that differs). One counter over its limit makes the drive Used; with none over but the hours missing it is
/// Unknown, never New. SMART counters can be reset with the makers' tools, so "New" means "reads like new", and the page says so.
/// </summary>
public static class DriveAgeCheck
{
    private const double MB = 1e6, GB = 1e9, TB = 1e12;

    public static DriveAgeReport Of(DriveHealth d)
    {
        var s = new List<AgeSignal>(); var nv = d.Nvme;
        double? hours = nv is null ? d.PowerOnHours : nv.PowerOnHours, cycles = nv is null ? Attr(d, 12) : nv.PowerCycles;
        Add(s, "Hours", hours, 1, 1, h => $"{N(h)} h");
        Add(s, "Cycles", cycles, 5, 5, N);
        if (nv is not null)
        {
            Add(s, "Written", nv.BytesWritten, 500 * MB, 500 * MB, Size);
            Add(s, "Read", nv.BytesRead, GB, GB, Size);
            Add(s, "Unsafe", nv.UnsafeShutdowns, 5, 5, N);
        }
        if ((nv is null ? (d.Media == "HDD" ? null : d.WearPercent) : nv.PercentageUsed) is { } used) Add(s, "Life", used, 0, 0, v => $"{N(v)} %");
        var verdict = s.Any(x => x.Verdict == DriveAge.Used) ? DriveAge.Used : hours is null ? DriveAge.Unknown : s.Any(x => x.Verdict == DriveAge.Doubtful) ? DriveAge.Doubtful : DriveAge.New;
        return new(verdict, s, DriveReport.Of(d).Level);
    }

    private static double? Attr(DriveHealth d, int id) => d.Smart?.FirstOrDefault(a => a.Id == id) is { } a ? a.Raw & 0xFFFFFFFF : null;

    private static void Add(List<AgeSignal> list, string key, double? value, double newMax, double usedOver, Func<double, string> show)
    {
        if (value is not { } v) return;
        var verdict = v <= newMax ? DriveAge.New : v > usedOver ? DriveAge.Used : DriveAge.Doubtful;
        list.Add(new(key, show(v), newMax == usedOver ? show(newMax) : $"{show(newMax)} / {show(usedOver)}", verdict));
    }

    private static string N(double v) => v.ToString("N0", CultureInfo.InvariantCulture);
    private static string Size(double b) => b < GB ? $"{(b / MB).ToString("0.#", CultureInfo.InvariantCulture)} MB" : b >= TB ? $"{(b / TB).ToString("0.##", CultureInfo.InvariantCulture)} TB" : $"{(b / GB).ToString("0.#", CultureInfo.InvariantCulture)} GB";
}
