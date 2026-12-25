using Xunit; using Mazesta.Diagnostics.Storage; using Mazesta.Diagnostics.Tests.Fakes;
namespace Mazesta.Diagnostics.Tests;

[Collection("Simulations")]   // alone: its runs are timed, and beside the processor tests a phase may not get its turn
public class StorageTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 9, 19, 0, 0, 0, TimeSpan.Zero);
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "mazesta-storage-tests-" + Guid.NewGuid().ToString("N"));
    public StorageTests() => Directory.CreateDirectory(_dir);
    public void Dispose() => Directory.Delete(_dir, true);

    private static TestExecutionRequest Request(TestDefinition def, string folder, int fileMb, int seconds = 1) =>
        new(seconds, new FakeClock(T0), null, null, new TestOptions(def, new Dictionary<string, string> { [StorageExecutor.DriveOption] = folder, [StorageExecutor.FileMbOption] = fileMb.ToString() }));
    private string[] Leftovers() => Directory.GetFiles(_dir, ".mazesta-test-*", SearchOption.TopDirectoryOnly);

    [Fact] public async Task Sequential_write_and_read_back_passes_and_leaves_no_file_behind()
    {
        var result = await new StorageSequentialExecutor().RunAsync(Request(StorageSequentialExecutor.Spec, _dir, 32), CancellationToken.None);
        Assert.Equal(TestOutcome.Passed, result.Outcome); Assert.Equal(0, result.ErrorCount);
        Assert.Contains("sequential unbuffered", result.Detail);
        Assert.Empty(Leftovers());
    }
    [Fact] public async Task Random_4k_write_and_read_back_passes_and_reports_iops()
    {
        var result = await new StorageRandom4kExecutor().RunAsync(Request(StorageRandom4kExecutor.Spec, _dir, 16), CancellationToken.None);
        Assert.Equal(TestOutcome.Passed, result.Outcome); Assert.Contains("IOPS", result.Detail);
        Assert.Empty(Leftovers());
    }
    [Fact] public async Task Everyday_use_checks_its_mixed_requests_and_leaves_nothing_behind()
    {
        var result = await new StorageDailyExecutor().RunAsync(Request(StorageDailyExecutor.Spec, _dir, 16, seconds: 10), CancellationToken.None);
        Assert.True(result.Outcome == TestOutcome.Passed, result.Detail); Assert.Equal(0, result.ErrorCount); Assert.Contains("everyday drive use", result.Detail);
        Assert.DoesNotContain("; 0 MiB copied", result.Detail); Assert.DoesNotContain("; 0 small files", result.Detail); Assert.Contains("slowest wake from idle", result.Detail);
        Assert.Empty(Directory.GetFileSystemEntries(_dir));
    }
    [Fact] public async Task Sustained_write_reads_every_byte_back()
    {
        var result = await new StorageSustainedExecutor().RunAsync(Request(StorageSustainedExecutor.Spec, _dir, 512, seconds: 30), CancellationToken.None);
        Assert.Equal(TestOutcome.Passed, result.Outcome); Assert.Contains("sustained sequential write of 512 MiB", result.Detail);
        Assert.Empty(Directory.GetFileSystemEntries(_dir));
    }
    [Fact] public async Task A_sustained_write_under_one_slice_claims_no_speed_for_it()
    {
        var result = await new StorageSustainedExecutor().RunAsync(Request(StorageSustainedExecutor.Spec, _dir, 64, seconds: 30), CancellationToken.None);
        Assert.Contains("too short for the speed of one slice, overall", result.Detail); Assert.DoesNotContain("first 0 MB/s", result.Detail);
    }
    [Fact] public async Task A_sustained_write_the_time_ran_out_on_is_not_a_full_pass()
    {
        var result = await new StorageSustainedExecutor().RunAsync(Request(StorageSustainedExecutor.Spec, _dir, 8192, seconds: 1), CancellationToken.None);
        Assert.Equal((TestOutcome.Inconclusive, Mazesta.Core.Testing.ShortReason.Time, 0L), (result.Outcome, result.Short, result.ErrorCount)); Assert.True(result.Checks > 0);
    }
    [Fact] public void Sustained_write_finds_where_the_cache_ran_out()
    {
        var (first, at, after, slowest) = StorageSustainedExecutor.Analyse([3000, 3100, 2900, 3000, 900, 950, 300, 880, 900]);   // four 256 MiB slices fast, then QLC speed
        Assert.Equal(3000, first); Assert.Equal(1.0, at); Assert.Equal(900, after); Assert.Equal(300, slowest);
        Assert.Null(StorageSustainedExecutor.Analyse([2000, 1900, 300, 2000, 2100]).CacheEndGiB);   // one slow slice is a hiccup, not the end of the cache
    }
    [Fact] public void Everyday_use_copy_and_small_files_read_back_clean_and_are_deleted()
    {
        using var buffer = new Mazesta.Diagnostics.Memory.NativeBlock(1 << 20);
        Assert.Equal(0, StorageDailyExecutor.Copy(_dir, buffer, 3, CancellationToken.None));
        Assert.Equal(0, StorageDailyExecutor.Small(_dir, new Random(1), CancellationToken.None));
        Assert.Empty(Directory.GetFileSystemEntries(_dir));
    }
    [Fact] public async Task A_missing_folder_is_Unsupported_not_a_failing_drive()
    {
        var result = await new StorageSequentialExecutor().RunAsync(Request(StorageSequentialExecutor.Spec, Path.Combine(_dir, "nope"), 32), CancellationToken.None);
        Assert.Equal(TestOutcome.Unsupported, result.Outcome);
    }
    [Fact] public async Task A_file_size_outside_the_allowed_range_is_Unsupported()
        => Assert.Equal(TestOutcome.Unsupported, (await new StorageSequentialExecutor().RunAsync(Request(StorageSequentialExecutor.Spec, _dir, 4), CancellationToken.None)).Outcome);
    [Fact] public async Task Cancelling_mid_run_reports_Cancelled_and_still_cleans_up()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(150));
        var result = await new StorageSequentialExecutor().RunAsync(Request(StorageSequentialExecutor.Spec, _dir, 256, seconds: 30), cts.Token);
        Assert.Equal(TestOutcome.Cancelled, result.Outcome);
        Assert.Empty(Leftovers());
    }
    [Fact] public void Drive_choices_list_fixed_drives_with_free_space_and_the_default_target_resolves()
    {
        var choices = StorageFile.DriveChoices();
        Assert.NotEmpty(choices); Assert.All(choices, c => Assert.Contains("GB free", c.Label));
        Assert.Equal(choices[0].Value, StorageFile.ResolveTarget(""));
    }

    [Fact] public void All_drives_is_offered_first_when_there_are_two_and_expands_to_every_drive_while_one_choice_stays_one()
    {
        var plain = StorageFile.DriveChoices(); var withAll = StorageFile.DriveChoicesWithAll();
        if (plain.Count > 1) { Assert.Equal(StorageFile.AllDrives, withAll[0].Value); Assert.True(withAll[0].Localized); Assert.Equal(plain.Select(c => c.Value), StorageFile.Targets(StorageFile.AllDrives)); }
        else Assert.Equal(plain.Select(c => c.Value), withAll.Select(c => c.Value));
        Assert.Equal([_dir], StorageFile.Targets(_dir));
    }
    [Fact] [Trait("Category", "Hardware")] public async Task The_surface_scan_reads_the_system_drive_for_a_few_seconds_without_errors()
    {
        var def = StorageSurfaceExecutor.Spec; string system = Path.GetPathRoot(Environment.SystemDirectory)!; using var cts = new CancellationTokenSource(3000);
        var result = await new StorageSurfaceExecutor().RunAsync(new(5, new FakeClock(T0), null, null, new TestOptions(def, new Dictionary<string, string> { [StorageExecutor.DriveOption] = system })), cts.Token);
        Assert.Equal(0, result.ErrorCount); Assert.Equal(TestOutcome.Cancelled, result.Outcome); Assert.Contains("0 bad sector(s); stopped before the end", result.Detail);   // cancelled after 3 s: never a pass, and what was read is still said
    }

    [Fact] public void Latency_percentiles_cover_every_request_and_never_understate()
    {
        var h = new LatencyHistogram();
        for (int i = 1; i <= 10_000; i++) h.Add(i <= 9_900 ? 0.1 : 50);   // 1 % of requests stall at 50 ms, early or late in the run alike
        Assert.Equal(10_000, h.Count); Assert.Equal(50, h.MaxMs);
        Assert.InRange(h.Percentile(0.5), 0.1, 0.105);                       // a bucket's upper edge: at most 5 % above
        Assert.InRange(h.Percentile(0.99), 0.1, 0.105);
        Assert.InRange(h.Percentile(0.999), 50, 50);                         // the stalls show at P99.9, capped at the true maximum
        Assert.Contains("P99.9", h.Describe());
    }

    [Fact] public void P99_9_is_not_given_for_fewer_than_a_thousand_requests()
    {
        var h = new LatencyHistogram(); for (int i = 0; i < 999; i++) h.Add(1);
        Assert.True(double.IsNaN(h.Percentile(0.999))); Assert.DoesNotContain("P99.9", h.Describe());
        Assert.True(double.IsNaN(new LatencyHistogram().Percentile(0.5)));
    }
}
