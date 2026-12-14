using System.Globalization; using Mazesta.Core.Testing;
namespace Mazesta.Diagnostics.Memory;

/// <summary>A wrong word, kept as it was read at the moment it was found: a second read that comes out right must not lose it.</summary>
/// <param name="Offset">In the block, in bytes. A virtual buffer offset: it names no physical address and no module.</param>
public sealed record MemoryFault(int Block, long Offset, ulong Expected, ulong Actual, string Step, DateTimeOffset At)
{
    public override string ToString()
    {
        ulong d = Expected ^ Actual; var bits = Enumerable.Range(0, 64).Where(i => (d >> i & 1) != 0).ToList();
        return string.Create(CultureInfo.InvariantCulture, $"first wrong word at {At.ToLocalTime():HH:mm:ss} during '{Step}': buffer block {Block} +0x{Offset:X} (offset {(long)Block * MemoryPatternExecutor.BlockBytes >> 20} MiB, not a physical address), expected 0x{Expected:X16}, read 0x{Actual:X16}, xor 0x{d:X16}, {bits.Count} bit(s) ({string.Join(",", bits.Take(8))}{(bits.Count > 8 ? ",..." : "")})");
    }
}

/// <summary>What all the RAM tests ask of a run before a clean result may be called a pass.</summary>
public static class MemoryRules
{
    /// <summary>The share of the installed RAM an automatic run must reach.</summary>
    public const double MinShare = 0.5;
    /// <summary>A size set by hand, rounded up to whole blocks; 0 for automatic.</summary>
    public static long Target(int requestedMb) => requestedMb <= 0 ? 0 : (((long)requestedMb << 20) + MemoryPatternExecutor.BlockBytes - 1) / MemoryPatternExecutor.BlockBytes * MemoryPatternExecutor.BlockBytes;

    /// <summary>A size set by hand must really have been held; automatic needs half the RAM. With the installed RAM unknown nothing is enough.</summary>
    public static bool Enough(long tested, long total, int requestedMb)
        => total > 0 && (requestedMb > 0 ? tested >= Target(requestedMb) : tested >= total * MinShare);

    public static string? Coverage(long tested, long total, int requestedMb)
    {
        if (total <= 0) return "the installed RAM size is unknown, so no coverage can be claimed";
        string text = $"{tested * 100 / total}% of the {total >> 20} MiB installed RAM tested";
        if (requestedMb > 0) return Enough(tested, total, requestedMb) ? $"{text} (the asked {Target(requestedMb) >> 20} MiB were held)"
            : $"{text} - {Target(requestedMb) >> 20} MiB were asked for and only {tested >> 20} MiB could be held, so the asked coverage was not reached";
        return Enough(tested, total, 0) ? text : $"{text} - under the half a full result needs: close other programs and run it again, or test the whole RAM from boot";
    }

    /// <summary>A fault is a fault whatever the coverage; a clean run is a pass only when complete, large enough and locked whole.</summary>
    public static TestOutcome Judge(long errors, bool complete, long tested, long total, int requestedMb, int locked, int blocks)
        => errors > 0 ? TestOutcome.Failed
         : complete && blocks > 0 && locked >= blocks && Enough(tested, total, requestedMb) ? TestOutcome.Passed : TestOutcome.Inconclusive;

    /// <summary>Which of the things <see cref="Judge"/> asks a clean run fell short of.</summary>
    public static ShortReason Shortfall(long checks, bool complete, long tested, long total, int requestedMb, int locked, int blocks)
        => checks <= 0 || blocks <= 0 ? ShortReason.NothingChecked
         : (complete ? 0 : ShortReason.Time) | (Enough(tested, total, requestedMb) ? 0 : ShortReason.Coverage) | (locked < blocks ? ShortReason.Lock : 0);

    /// <summary>The note a result carries about trimming: it changes what the system is doing, so a run says which way it was made.</summary>
    public static string TrimNote(bool trimmed) => trimmed ? "other programs' working sets were trimmed before the test (chosen)" : "other programs' memory was left alone";
}
