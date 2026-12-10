using System.Text.RegularExpressions;
namespace Mazesta.Diagnostics.Benchmarks;

/// <summary>
/// Estimated entries of the render benchmark's "own engine, AVX-512 off" and "Embree" lists, for processors nobody has run those on. They come from the
/// processor's own real score in the own-engine list and two factors measured on real machines (<c>docs/cpu-render-runs</c>); there is no factor by
/// brand. An estimate is built in memory every time a list is read, never stored among the real runs, tagged <see cref="PeerEntry.Estimated"/>, and
/// is gone as soon as the list has a real entry of that processor.
/// </summary>
/// <remarks>
/// Measured, all threads / one thread: with AVX-512 switched off the own engine on a Ryzen 9 9950X falls to 1 / 1.396 and 1 / 1.40 of its score (the only
/// processor with AVX-512 measured: Zen 4 is taken as the same, which is not verified); Embree is 2.50 (2.32 3950X, 2.36 270K Plus, 2.50 13900K, 2.53 9950X,
/// 2.59 12600K) and 2.37 (2.23, 2.31, 2.43, 2.51) times the own engine without AVX-512, within 6 % either side.
/// </remarks>
public static class RenderEstimates
{
    /// <summary>How far the factors above scatter over the processors measured, per cent either side.</summary>
    public const double SpreadPercent = 6;
    public enum Avx512 { Unknown, No, Yes }

    // Zen 4 and Zen 5 desktop and server parts (7000, 8000 and 9000 series Ryzen and Threadripper, EPYC 9004/9005): their .NET code uses AVX-512.
    private static readonly Regex Has = new(@"(?:Ryzen\s+(?:Threadripper\s+)?(?:PRO\s+)?(?:[3579]\s+)?(?:PRO\s+)?[789]\d{3}(?:X3D|X|G|GE|F)?\b|EPYC\s+9\d{3})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    // Known to have none: Core i3/i5/i7/i9 of the 12th to 14th generation, Core Ultra, and Zen 1 to Zen 3 Ryzen and Threadripper (1000 to 5000 series).
    private static readonly Regex Lacks = new(@"(?:Core\W*(?:\(TM\)\W*)?i[3579]-1[234]\d{3}[A-Z]*\b|Core\W*(?:\(TM\)\W*)?Ultra\s+[3579]\s+\d{3}|Ryzen\s+(?:Threadripper\s+)?(?:PRO\s+)?(?:[3579]\s+)?(?:PRO\s+)?[1235]\d{3}(?:X3D|XT|X|G|GE)?\b|Threadripper\s+(?:PRO\s+)?[1235]\d{3}[A-Z]*\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Whether a processor's name says it runs AVX-512 code in .NET: only the families listed above are told; anything else is not guessed.</summary>
    public static Avx512 Classify(string part) => Has.IsMatch(part) ? Avx512.Yes : Lacks.IsMatch(part) ? Avx512.No : Avx512.Unknown;

    private static bool Multi(string benchmark) => benchmark == "bench.cpu.render.multi";

    /// <summary>The own engine without AVX-512, from the own engine as the processor has it: the same score where it has none, 1.40 times less where it has.</summary>
    public static double? OwnOff(string benchmark, double own, Avx512 c) => c switch { Avx512.No => own, Avx512.Yes => own / (Multi(benchmark) ? 1.396 : 1.40), _ => null };

    /// <summary>Embree's score, from the own engine's: its factor over the own engine without AVX-512, on the score without it.</summary>
    public static double? Embree(string benchmark, double own, Avx512 c) => OwnOff(benchmark, own, c) is { } off ? off * (Multi(benchmark) ? 2.50 : 2.37) : null;

    /// <summary>The "AVX-512 off" engine exists only on a processor that has AVX-512: elsewhere it is the same code as the own engine, so it gets no list entry at all.</summary>
    private static double? Off(string benchmark, double own, Avx512 c) => c == Avx512.Yes ? OwnOff(benchmark, own, c) : null;

    /// <summary>For a list key of the render benchmark with another engine ("bench.cpu.render.multi@3|engine=embree"): the own engine's list it is estimated from
    /// and the engine; false for any other key.</summary>
    public static bool Source(string tableKey, out string ownKey, out string engine)
    {
        ownKey = engine = "";
        int bar = tableKey.IndexOf('|'); if (bar < 0) return false;
        string head = tableKey[..bar], settings = tableKey[(bar + 1)..];
        if (!BenchmarkRecords.IsRender(head.Split('@')[0])) return false;
        var rest = new List<string>();
        foreach (string s in settings.Split('|')) { if (s.StartsWith(BenchmarkRecords.RenderEngineOption + "=", StringComparison.Ordinal)) engine = s[(BenchmarkRecords.RenderEngineOption.Length + 1)..]; else rest.Add(s); }
        if (engine is not ("own-off" or "embree")) return false;
        ownKey = head + (rest.Count > 0 ? "|" + string.Join("|", rest) : ""); return true;
    }

    /// <summary>The list with an estimated entry added for every processor of the own engine's list that it has no entry of, a real run or an estimate already
    /// in it. The list as it was when there is nothing to add.</summary>
    public static PeerTable? Merge(string tableKey, PeerTable? real, PeerTable? own)
    {
        if (own is null || !Source(tableKey, out _, out string engine)) return real;
        var have = real?.Entries.Select(e => e.Key).ToHashSet(StringComparer.OrdinalIgnoreCase) ?? [];
        var added = new List<PeerEntry>();
        foreach (var e in own.Entries)
        {
            if (e.Overclocked || e.Estimated || have.Contains(e.Key)) continue;
            var c = Classify(e.Part);
            double? Make(double v) => engine == "embree" ? Embree(own.Benchmark, v, c) : Off(own.Benchmark, v, c);
            if (Make(e.Median) is not { } median || Make(e.Best) is not { } best) continue;
            added.Add(new PeerEntry(e.Part, median, best, 0, 0, e.Last) { Estimated = true });
        }
        if (added.Count == 0) return real;
        var all = (real?.Entries ?? []).Concat(added).OrderByDescending(x => own.HigherIsBetter ? x.Median : -x.Median).ToList();
        string settings = tableKey[(tableKey.IndexOf('|') + 1)..];
        return real is null ? new PeerTable(tableKey, own.Benchmark, own.Version, settings, own.Unit, own.HigherIsBetter, own.Built, all) : real with { Entries = all };
    }
}
