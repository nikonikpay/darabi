namespace Mazesta.Diagnostics.Benchmarks;

/// <summary>
/// Real runs of the render benchmark's AVX-512 off and Embree engines that the shop made with the render tool on its own machines (<c>docs/cpu-render-runs</c>),
/// shown in those lists as measured (not estimated) until the site's lists carry runs of those processors. Same units as the benchmark (Mrays/s, "as counted"):
/// median and best of the runs in the file. An estimate of the same processor is replaced by these; a real entry from the site's list wins over them.
/// </summary>
public static class RenderMeasured
{
    private static readonly DateTimeOffset D1 = new(2026, 12, 9, 0, 0, 0, TimeSpan.Zero), D2 = new(2026, 12, 10, 0, 0, 0, TimeSpan.Zero);

    // (list benchmark, engine, processor as the tool printed it, median, best, runs, date)
    private static readonly (string Benchmark, string Engine, string Part, double Median, double Best, int Runs, DateTimeOffset At)[] Runs =
    [
        ("bench.cpu.render.multi", "embree", "AMD Ryzen 9 9950X 16-Core Processor", 26.941, 26.994, 3, D2),
        ("bench.cpu.render.multi", "own-off", "AMD Ryzen 9 9950X 16-Core Processor", 10.659, 10.660, 3, D2),
        ("bench.cpu.render.single", "embree", "AMD Ryzen 9 9950X 16-Core Processor", 1.250, 1.255, 3, D2),
        ("bench.cpu.render.single", "own-off", "AMD Ryzen 9 9950X 16-Core Processor", 0.514, 0.515, 3, D2),
        ("bench.cpu.render.multi", "embree", "Intel(R) Core(TM) Ultra 7 270K Plus", 21.076, 21.076, 1, D1),
        ("bench.cpu.render.single", "embree", "Intel(R) Core(TM) Ultra 7 270K Plus", 1.056, 1.056, 1, D1),
        ("bench.cpu.render.multi", "embree", "13th Gen Intel(R) Core(TM) i9-13900K", 19.472, 19.531, 3, D1),
        ("bench.cpu.render.single", "embree", "13th Gen Intel(R) Core(TM) i9-13900K", 1.024, 1.024, 3, D1),
        ("bench.cpu.render.multi", "embree", "AMD Ryzen 9 3950X 16-Core Processor", 14.910, 14.910, 3, D2),
        ("bench.cpu.render.single", "embree", "AMD Ryzen 9 3950X 16-Core Processor", 0.693, 0.693, 3, D2),
    ];

    /// <summary>The list with the shop's measured entries of this engine added (and any estimate of the same processor dropped); the list as it was where none apply.</summary>
    public static PeerTable? Merge(string tableKey, PeerTable? t, PeerTable? own)
    {
        if (own is null || !RenderEstimates.Source(tableKey, out _, out string engine)) return t;
        var keep = (t?.Entries ?? []).ToList(); bool changed = false;
        foreach (var r in Runs.Where(r => r.Engine == engine && r.Benchmark == own.Benchmark))
        {
            string part = BenchmarkPeers.PartName(r.Part);
            if (keep.Any(e => !e.Estimated && !e.Overclocked && e.Part.Equals(part, StringComparison.OrdinalIgnoreCase))) continue;   // the site has a real run of it
            keep.RemoveAll(e => e.Estimated && e.Part.Equals(part, StringComparison.OrdinalIgnoreCase));
            keep.Add(new PeerEntry(part, r.Median, r.Best, 1, r.Runs, r.At)); changed = true;
        }
        if (!changed) return t;
        var all = keep.OrderByDescending(x => own.HigherIsBetter ? x.Median : -x.Median).ToList();
        string settings = tableKey[(tableKey.IndexOf('|') + 1)..];
        return t is null ? new PeerTable(tableKey, own.Benchmark, own.Version, settings, own.Unit, own.HigherIsBetter, own.Built, all) : t with { Entries = all };
    }
}
