namespace Mazesta.Core.Health;

/// <summary>What was kept about one drive's interface CRC count (SMART 199): the count only ever grows, so on its own it can never say "that was long ago".
/// <see cref="Baseline"/> is the count when the owner said the cable was replaced; <see cref="Last"/> the newest count read; <see cref="Grew"/> when it last rose.</summary>
public sealed record CableEntry(long Baseline, long Last, DateTimeOffset FirstSeen, DateTimeOffset? Grew);

/// <summary>The cable warning as shown: <see cref="New"/> errors since the baseline, <see cref="Since"/> when they last came (or, if never seen rising, when the app first saw them).</summary>
public sealed record CableView(long New, DateTimeOffset Since, bool SeenRising);

public static class CableLedger
{
    /// <summary>Errors that stop coming for this long are history and no longer warned about.</summary>
    public static readonly TimeSpan Quiet = TimeSpan.FromDays(14);

    public static CableEntry Observe(CableEntry? e, long count, DateTimeOffset now) =>
        e is null ? new(0, count, now, null)
        : count < e.Last ? new(0, count, now, e.Grew)               // the counter went back (drive swapped or reset): start over
        : count > e.Last ? e with { Last = count, Grew = now }
        : e;

    /// <summary>The warning to show, or null when there is nothing new since the baseline or the errors stopped <see cref="Quiet"/> ago.</summary>
    public static CableView? View(CableEntry e, DateTimeOffset now)
    {
        long n = e.Last - e.Baseline; var since = e.Grew ?? e.FirstSeen;
        return n > 0 && now - since < Quiet ? new(n, since, e.Grew is not null) : null;
    }

    /// <summary>"I replaced the cable": everything counted so far is set aside, so only an error that comes after this warns again.</summary>
    public static CableEntry Replaced(CableEntry e) => e with { Baseline = e.Last, Grew = null };
}
