using Mazesta.Diagnostics.Benchmarks; using Xunit;
namespace Mazesta.Diagnostics.Tests;

/// <summary>The estimated entries of the render benchmark's AVX-off and Embree lists: only from measured factors, tagged, and gone when a real run exists.</summary>
public class RenderEstimatesTests
{
    private const string Multi = "bench.cpu.render.multi";
    private static PeerEntry Own(string part, double v) => new(part, v, v, 3, 5, DateTimeOffset.UnixEpoch);
    private static PeerTable OwnTable(params PeerEntry[] e) => new("bench.cpu.render.multi@3", Multi, 3, "", "Mrays/s", true, DateTimeOffset.UnixEpoch, e);

    [Theory]
    [InlineData("AMD Ryzen 9 9950X", RenderEstimates.Avx512.Yes), InlineData("AMD Ryzen 7 7800X3D", RenderEstimates.Avx512.Yes), InlineData("AMD Ryzen 5 8600G", RenderEstimates.Avx512.Yes),
     InlineData("AMD Ryzen Threadripper 7980X", RenderEstimates.Avx512.Yes), InlineData("AMD EPYC 9654", RenderEstimates.Avx512.Yes),
     InlineData("AMD Ryzen 9 3950X", RenderEstimates.Avx512.No), InlineData("AMD Ryzen 7 5800X3D", RenderEstimates.Avx512.No), InlineData("AMD Ryzen Threadripper 3970X", RenderEstimates.Avx512.No),
     InlineData("Intel Core i9-13900K", RenderEstimates.Avx512.No), InlineData("12th Gen Intel(R) Core(TM) i5-12600K", RenderEstimates.Avx512.No), InlineData("Intel Core i7-14700KF", RenderEstimates.Avx512.No),
     InlineData("Intel Core Ultra 7 270K Plus", RenderEstimates.Avx512.No),
     // not told, not guessed: a Zen 2 laptop part named like a 7000, an 11th-generation Intel (it has AVX-512), a Xeon, an Apple chip
     InlineData("AMD Ryzen 5 7520U", RenderEstimates.Avx512.Unknown), InlineData("Intel Core i7-11700K", RenderEstimates.Avx512.Unknown), InlineData("Intel Xeon W-3375", RenderEstimates.Avx512.Unknown), InlineData("Apple M2", RenderEstimates.Avx512.Unknown)]
    public void A_processor_is_told_only_where_its_family_is_known(string part, RenderEstimates.Avx512 expected) => Assert.Equal(expected, RenderEstimates.Classify(part));

    [Fact]
    public void The_factors_are_the_measured_ones_and_nothing_is_made_up_for_an_unknown_family()
    {
        Assert.Equal(10.0, RenderEstimates.OwnOff(Multi, 10.0, RenderEstimates.Avx512.No));                       // no AVX-512: the own engine is already the "off" number
        Assert.Equal(14.883 / 1.396, RenderEstimates.OwnOff(Multi, 14.883, RenderEstimates.Avx512.Yes)!.Value, 6); // the 9950X's measured fall
        Assert.Equal(10.659 * 2.5, RenderEstimates.Embree(Multi, 10.659, RenderEstimates.Avx512.No)!.Value, 6);
        Assert.Null(RenderEstimates.OwnOff(Multi, 10, RenderEstimates.Avx512.Unknown)); Assert.Null(RenderEstimates.Embree(Multi, 10, RenderEstimates.Avx512.Unknown));
    }

    [Fact]
    public void A_list_of_another_engine_borrows_the_own_list_and_only_for_the_render_benchmark()
    {
        Assert.True(RenderEstimates.Source("bench.cpu.render.multi@3|engine=embree", out string own, out string engine)); Assert.Equal("bench.cpu.render.multi@3", own); Assert.Equal("embree", engine);
        Assert.False(RenderEstimates.Source("bench.cpu.render.multi@3", out _, out _)); Assert.False(RenderEstimates.Source("bench.cpu.7zip@1|engine=embree", out _, out _));
        Assert.False(RenderEstimates.Source("bench.cpu.render.multi@3|engine=own", out _, out _));
    }

    [Fact]
    public void An_estimate_is_tagged_and_made_only_for_a_processor_with_no_real_entry()
    {
        var own = OwnTable(Own("Intel Core i9-13900K", 7.79), Own("AMD Ryzen 9 9950X", 14.88), Own("Apple M2", 3.0), Own("AMD Ryzen 9 3950X", 6.43));
        var real = new PeerTable("bench.cpu.render.multi@3|engine=embree", Multi, 3, "engine=embree", "Mrays/s", true, DateTimeOffset.UnixEpoch, [Own("AMD Ryzen 9 3950X", 14.91)]);
        var merged = RenderEstimates.Merge(real.Key, real, own)!;
        Assert.Equal(["AMD Ryzen 9 3950X", "AMD Ryzen 9 9950X", "Intel Core i9-13900K"], merged.Entries.Select(e => e.Part).OrderBy(x => x));   // Apple M2: not told, so no estimate
        var real3950 = merged.Entries.Single(e => e.Part == "AMD Ryzen 9 3950X"); Assert.False(real3950.Estimated); Assert.Equal(14.91, real3950.Median);   // the real run stands
        Assert.All(merged.Entries.Where(e => e.Part != "AMD Ryzen 9 3950X"), e => { Assert.True(e.Estimated); Assert.Equal(0, e.Systems); Assert.Equal(0, e.Runs); });
        Assert.Equal(merged.Entries.OrderByDescending(e => e.Median).Select(e => e.Part), merged.Entries.Select(e => e.Part));   // best first
    }

    [Fact]
    public void With_no_real_list_the_estimates_make_the_list_and_an_own_list_alone_makes_nothing()
    {
        var own = OwnTable(Own("AMD Ryzen 9 9950X", 14.883));
        var made = RenderEstimates.Merge("bench.cpu.render.multi@3|engine=own-off", null, own)!;
        Assert.Equal("engine=own-off", made.Settings); Assert.Equal(14.883 / 1.396, made.Entries[0].Median, 6); Assert.True(made.Entries[0].Estimated);
        Assert.Null(RenderEstimates.Merge("bench.cpu.render.multi@3|engine=own-off", null, OwnTable(Own("Intel Core i9-13900K", 7.79))));   // no AVX-512: no such engine, no entry
        Assert.Null(RenderEstimates.Merge("bench.cpu.render.multi@3|engine=own-off", null, null));
        Assert.Null(RenderEstimates.Merge("bench.cpu.render.multi@3|engine=own-off", null, OwnTable(Own("Apple M2", 3))));
    }

    [Fact]
    public void A_local_real_run_of_a_part_takes_the_place_of_its_estimate_in_the_ranking()
    {
        var est = new PeerEntry("AMD Ryzen 9 3950X", 6.0, 6.0, 0, 0, DateTimeOffset.UnixEpoch) { Estimated = true };
        var table = new PeerTable("k", Multi, 3, "engine=embree", "Mrays/s", true, DateTimeOffset.UnixEpoch, [est]);
        var ranking = BenchmarkPeers.Rank(table, [Own("AMD Ryzen 9 3950X", 14.9)], 14.9, "AMD Ryzen 9 3950X", true);
        var row = Assert.Single(ranking.Rows); Assert.False(row.Entry.Estimated); Assert.Equal(14.9, row.Entry.Median);
    }
}
