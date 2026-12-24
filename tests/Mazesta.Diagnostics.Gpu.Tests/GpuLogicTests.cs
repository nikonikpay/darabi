using Mazesta.Core.Testing; using Xunit; using Mazesta.Diagnostics.Gpu;
namespace Mazesta.Diagnostics.Gpu.Tests;

public class GpuLogicTests
{
    [Fact] public void Steady_keeps_the_gpu_busy_for_the_whole_frame()
        => Assert.Equal((TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(100)), GpuStressExecutor.Plan(GpuStressProfile.Steady, 12.3, 0, 0));

    [Fact] public void Variable_walks_through_load_levels_every_five_seconds_including_idle()
    {
        Func<double, double> busyMs = t => GpuStressExecutor.Plan(GpuStressProfile.Variable, t, 0, 0).Busy.TotalMilliseconds;
        Assert.Equal(100, busyMs(0)); Assert.Equal(30, busyMs(5.1)); Assert.Equal(0, busyMs(10.5)); Assert.Equal(60, busyMs(15)); Assert.Equal(100, busyMs(40));   // 8 levels x 5 s, then it repeats
    }
    [Fact] public void Pulse_is_one_busy_pulse_then_one_idle_gap_exactly_as_configured()
        => Assert.Equal((TimeSpan.FromMilliseconds(200), TimeSpan.FromMilliseconds(700)), GpuStressExecutor.Plan(GpuStressProfile.Pulse, 3, 200, 500));

    [Fact] public void Batch_grows_while_a_submission_is_short_so_the_readback_stops_idling_a_fast_gpu()
    {
        var s = new BatchSizer(16); var target = TimeSpan.FromMilliseconds(250);
        s.Record(TimeSpan.FromMilliseconds(8), target); Assert.Equal(32, s.Count);
        s.Record(TimeSpan.FromMilliseconds(200), target); Assert.Equal(32, s.Count);   // near the target: kept
        s.Record(TimeSpan.FromMilliseconds(900), target); Assert.Equal(16, s.Count);   // far past it (a slow card, a throttled one): shrinks
    }
    [Fact] public void Batch_stays_within_its_bounds()
    {
        var s = new BatchSizer(2, min: 1, max: 4);
        for (int i = 0; i < 5; i++) s.Record(TimeSpan.Zero, TimeSpan.FromMilliseconds(100)); Assert.Equal(4, s.Count);
        for (int i = 0; i < 5; i++) s.Record(TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(100)); Assert.Equal(1, s.Count);
    }
    [Fact] public void Shaped_stress_profiles_keep_a_submission_within_half_their_busy_window()
    {
        Assert.Equal(TimeSpan.FromMilliseconds(250), GpuStressExecutor.BatchTarget(GpuStressProfile.Steady, TimeSpan.FromMilliseconds(100)));
        Assert.Equal(TimeSpan.FromMilliseconds(15), GpuStressExecutor.BatchTarget(GpuStressProfile.Variable, TimeSpan.FromMilliseconds(30)));
        Assert.Equal(TimeSpan.FromMilliseconds(125), GpuStressExecutor.BatchTarget(GpuStressProfile.Pulse, TimeSpan.FromMilliseconds(250)));
    }

    [Fact] public void Vram_budget_follows_the_live_free_vram_reading_and_keeps_a_margin_for_the_display()
    {
        long gib = 1L << 30;
        Assert.Equal((long)(20480d * 1024 * 1024 * 0.98) - (128L << 20), GpuVramExecutor.Budget(20 * 1024, 24 * gib));   // 20 GB free: 98 % minus 128 MiB
        Assert.Equal(0, GpuVramExecutor.Budget(100, 24 * gib));                                                            // nearly full: nothing safe to test
        Assert.Equal((long)(8 * gib * 0.8), GpuVramExecutor.Budget(null, 8 * gib));                                        // no sensor: 80 % of the dedicated memory
        Assert.Equal(1024L << 20, GpuVramExecutor.Budget(20 * 1024, 24 * gib, requestedMb: 1024));                          // a request can only lower it
        Assert.Equal((long)(4 * gib * 0.98), GpuVramExecutor.Budget(20 * 1024, 24 * gib, residentBytes: 4 * gib));          // Windows' resident budget caps it
    }
    [Fact] public void A_clean_vram_run_is_a_pass_only_with_every_pattern_verified_over_enough_of_the_memory()
    {
        long gib = 1L << 30, mib = 1L << 20;
        Assert.Equal(ShortReason.None, GpuVramExecutor.Shortfall(8, 12 * gib, 24 * gib, 0));
        Assert.Equal(ShortReason.Time, GpuVramExecutor.Shortfall(7, 12 * gib, 24 * gib, 0));
        Assert.Equal(ShortReason.Coverage, GpuVramExecutor.Shortfall(8, 11 * gib, 24 * gib, 0));               // another program holds the rest
        Assert.Equal(ShortReason.None, GpuVramExecutor.Shortfall(8, 960 * mib, 24 * gib, 1000));               // a size asked for by hand, in whole 64 MiB buffers
        Assert.Equal(ShortReason.Time | ShortReason.Coverage, GpuVramExecutor.Shortfall(1, 512 * mib, 24 * gib, 1024));
    }
    [Fact] public void The_cpu_reference_of_the_vram_pattern_rotates_four_patterns()
    {
        Assert.Equal(0xAAAAAAAAu, VramPattern.Expected(7, 2)); Assert.Equal(0x55555555u, VramPattern.Expected(7, 3));
        Assert.Equal(~VramPattern.Expected(9, 0), VramPattern.Expected(9, 1));
    }

    [Fact] public void The_walking_bit_is_a_single_bit_that_visits_all_32_lines_and_its_inverse_a_single_zero()
    {
        var bits = Enumerable.Range(0, 32).Select(i => VramPattern.Expected((uint)i, 4)).ToList();
        Assert.All(bits, v => Assert.Equal(1, System.Numerics.BitOperations.PopCount(v)));
        Assert.Equal(uint.MaxValue, bits.Aggregate(0u, (a, v) => a | v));
        Assert.Equal(31, System.Numerics.BitOperations.PopCount(VramPattern.Expected(5, 5)));
        Assert.NotEqual(VramPattern.Expected(5, 4), VramPattern.Expected(5, 12));   // the next round moves the bit
    }

    [Fact] public void The_stride_write_reaches_every_cell_exactly_once()
    {
        const uint cells = 1 << 16; var seen = new bool[cells];
        for (uint t = 0; t < cells; t++) { uint c = VramPattern.StrideCell(t, cells - 1); Assert.False(seen[c]); seen[c] = true; }
        Assert.Equal(VramPattern.Kinds, VramPattern.Names.Length);
        Assert.NotEqual(VramPattern.Expected(3, 7), VramPattern.Expected(3, 15));   // the scramble changes from round to round
    }
}

public class VideoFormatTests
{
    [Fact] public void A_clip_name_reads_as_its_form() => Assert.Equal(new Benchmarks.VideoFormat("av1", 2160, 10, 420), Benchmarks.VideoFormat.Parse("av1-2160p-10b-420"));
    [Fact] public void Other_names_are_not_forms() { Assert.Null(Benchmarks.VideoFormat.Parse("av1-2160p-10b-444")); Assert.Null(Benchmarks.VideoFormat.Parse("readme")); }
    [Fact] public void Every_embedded_clip_is_a_form()
    {
        Assert.Equal(18, Benchmarks.VideoFormat.Clips.Count);
        Assert.Contains(Benchmarks.VideoFormat.Clips, c => c.Format == new Benchmarks.VideoFormat("vp9", 2160, 10, 420));
        Assert.Equal("Bench_Gpu_Video_DecHevc", new Benchmarks.VideoFormat("hevc", 2160, 8, 420).MetricKey(encode: false));
    }
}

public class VramCountTests
{
    // A card wrong in every cell: one 32-bit counter for all of it wrapped round (possibly to 0 or below, read as a pass); per-buffer counts add up in 64 bits.
    [Fact] public void Per_buffer_error_counts_add_up_past_32_bits() => Assert.Equal((1L << 32) + 1, GpuVramExecutor.Total([int.MaxValue, int.MaxValue, 3]));
}
