namespace Mazesta.Core.Health;

/// <summary>A drive's read/write errors from the storage tests, kept with their date: <see cref="Last"/> is the newest, <see cref="Count"/> how many since the last time they were set aside.</summary>
public sealed record IoFault(DateTimeOffset Last, int Count, DateTimeOffset? SetAside);

/// <summary>Like <see cref="CableLedger"/> for the errors a test itself met: they fade after <see cref="CableLedger.Quiet"/> without a new one, and "I changed the cable or the drive's place" sets the old ones aside.</summary>
public static class IoLedger
{
    public static IoFault Record(IoFault? e, DateTimeOffset now) => e is null || (e.SetAside is { } s && e.Last <= s) ? new(now, 1, e?.SetAside) : e with { Last = now, Count = e.Count + 1 };

    /// <summary>The warning to show, or null when the errors were set aside or stopped <see cref="CableLedger.Quiet"/> ago.</summary>
    public static IoFault? View(IoFault e, DateTimeOffset now) => (e.SetAside is not { } s || e.Last > s) && now - e.Last < CableLedger.Quiet ? e : null;

    public static IoFault Aside(IoFault e, DateTimeOffset now) => e with { SetAside = now };
}
