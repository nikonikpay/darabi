using Mazesta.Core.Testing; using Xunit; using Mazesta.Diagnostics.Memory; using Mazesta.Diagnostics.Tests.Fakes;
namespace Mazesta.Diagnostics.Tests;

public class MemoryTests
{
    private static readonly DateTimeOffset T0 = new(2026, 9, 19, 0, 0, 0, TimeSpan.Zero);
    private sealed class FixedProbe(long total, long available) : IMemoryProbe { public MemoryStatus Read() => new(total, available); }
    private const long GiB = 1L << 30;

    [Theory] [MemberData(nameof(AllPatterns))]
    public void Every_pattern_reads_back_clean_and_counts_exactly_the_bytes_that_differ(int pass)
    {
        var block = new byte[1 << 20];
        MemoryPatterns.Fill(block, pass, 3);
        Assert.Equal(0, MemoryPatterns.CountMismatches(block, pass, 3));
        block[3] ^= 0xFF; block[100_000] ^= 0x01; block[^1] ^= 0x80;   // three bytes, one bit or eight each
        Assert.Equal(3, MemoryPatterns.CountMismatches(block, pass, 3));
    }
    public static IEnumerable<object[]> AllPatterns() => Enumerable.Range(0, MemoryPatterns.Count).Select(i => new object[] { i });

    [Fact] public void Address_and_random_patterns_differ_between_blocks_so_a_block_that_returns_another_blocks_data_is_caught()
    {
        var a = new byte[4096]; MemoryPatterns.Fill(a, MemoryPatterns.AddressPass, 1);
        Assert.True(MemoryPatterns.CountMismatches(a, MemoryPatterns.AddressPass, 2) > 0);       // only the low address bytes differ between neighbouring blocks - still caught
        Assert.Equal(4096, MemoryPatterns.CountMismatches(a, MemoryPatterns.InverseAddressPass, 1));   // the inverse differs in every byte
        MemoryPatterns.Fill(a, MemoryPatterns.RandomPass, 1);
        Assert.True(MemoryPatterns.CountMismatches(a, MemoryPatterns.RandomPass, 2) > 4000);
    }

    [Fact] public void Budget_leaves_the_larger_of_1_5_gib_and_a_24th_of_ram_for_the_os()
    {
        Assert.Equal(60 * GiB - (64 * GiB) / 24, MemoryPatternExecutor.Budget(new(64 * GiB, 60 * GiB), 0));   // a 24th of 64 GiB beats 1.5 GiB
        Assert.Equal(3 * GiB / 2, MemoryPatternExecutor.Budget(new(16 * GiB, 3 * GiB), 0));                     // 1.5 GiB beats a 24th of 16 GiB
        Assert.Equal(2 * GiB, MemoryPatternExecutor.Budget(new(16 * GiB, 3 * GiB), 0, deep: true));         // a RAM test leaves 1 GiB or a 20th
        Assert.Equal(0, MemoryPatternExecutor.Budget(new(16 * GiB, 1 * GiB), 0));                               // nothing above the reserve
    }
    [Fact] public void A_requested_size_can_only_lower_the_budget()
    {
        Assert.Equal(512L << 20, MemoryPatternExecutor.Budget(new(64 * GiB, 60 * GiB), 512));
        Assert.Equal(3 * GiB / 2, MemoryPatternExecutor.Budget(new(16 * GiB, 3 * GiB), 900_000));
    }

    private static TestExecutionRequest Request(int seconds, int sizeMb) =>
        new(seconds, new FakeClock(T0), null, null, new TestOptions(MemoryPatternExecutor.Definition, new Dictionary<string, string> { [MemoryPatternExecutor.SizeOption] = sizeMb.ToString() }));

    [Fact] public async Task A_real_short_run_over_128_mib_verifies_every_pass_and_passes()
    {
        var exec = new MemoryPatternExecutor(new FixedProbe(64 * GiB, 60 * GiB));
        var result = await exec.RunAsync(Request(4, 128), CancellationToken.None);   // long enough for all 23 patterns, or it is Inconclusive
        Assert.True(result.Outcome == TestOutcome.Passed, result.Detail); Assert.Equal(0, result.ErrorCount);
        Assert.Contains("tested=128 MiB", result.Detail);
    }
    [Fact] public async Task Bit_fade_holds_both_patterns_and_a_hold_too_short_to_show_fading_is_not_a_pass()
    {
        var options = new TestOptions(MemoryBitFadeExecutor.Definition, new Dictionary<string, string> { [MemoryPatternExecutor.SizeOption] = "128" });
        var result = await new MemoryBitFadeExecutor(new FixedProbe(64 * GiB, 60 * GiB)).RunAsync(new(2, new FakeClock(T0), null, null, options), CancellationToken.None);
        Assert.Equal(0, result.ErrorCount); Assert.Contains("held 128 MiB", result.Detail);
        // Two seconds hold nothing long enough (nor would a block Windows would not lock): Inconclusive, never a pass.
        Assert.Equal(TestOutcome.Inconclusive, result.Outcome); Assert.Contains($"shorter than the {MemoryBitFadeExecutor.MinHoldSeconds} s", result.Detail);
    }
    [Fact] public async Task Too_little_free_ram_is_Unsupported_not_a_pass()
    {
        var result = await new MemoryPatternExecutor(new FixedProbe(8 * GiB, 1 * GiB)).RunAsync(Request(1, 0), CancellationToken.None);
        Assert.Equal(TestOutcome.Unsupported, result.Outcome);
    }
    [Fact] public async Task Cancelling_reports_Cancelled()
    {
        using var cts = new CancellationTokenSource(); cts.Cancel();
        var result = await new MemoryPatternExecutor(new FixedProbe(64 * GiB, 60 * GiB)).RunAsync(Request(30, 128), cts.Token);
        Assert.Equal(TestOutcome.Cancelled, result.Outcome);
    }

    [Fact] public void A_wrong_word_is_named_with_its_bits_and_a_clean_second_read_is_said()
    {
        foreach (int pass in new[] { 0, 18, MemoryPatterns.AddressPass, MemoryPatterns.RandomPass })
        {
            var block = new byte[1 << 12]; MemoryPatterns.Fill(block, pass, 3);
            Assert.Null(MemoryPatterns.FirstMismatch(block, pass, 3));
            block[8 * 5 + 2] ^= 0x20;   // bit 21 of word 5
            var w = MemoryPatterns.FirstMismatch(block, pass, 3)!.Value;
            Assert.Equal(40, w.Offset); Assert.Equal(1UL << 21, w.Expected ^ w.Actual);
            Assert.Contains("+0x28 is still wrong", MemoryPatterns.DescribeWord(w)); Assert.Contains("1 bit(s) differ (21)", MemoryPatterns.DescribeWord(w));
        }
        Assert.Contains("the same block was right", MemoryPatterns.DescribeWord(null));
    }

    // A size set by hand used to pass whatever was really held (8 GiB asked, 64 MiB held: Passed); it must now be held in full.
    [Fact] public void An_automatic_run_needs_half_the_installed_ram_and_a_set_size_must_really_be_held()
    {
        Assert.True(MemoryRules.Enough(8 * GiB, 16 * GiB, 0)); Assert.False(MemoryRules.Enough(7 * GiB, 16 * GiB, 0));
        Assert.True(MemoryRules.Enough(1 * GiB, 16 * GiB, 1024)); Assert.False(MemoryRules.Enough(64L << 20, 32 * GiB, 8192));
        Assert.True(MemoryRules.Enough(128L << 20, 16 * GiB, 100));                                   // 100 MB is two whole blocks
        Assert.False(MemoryRules.Enough(8 * GiB, 0, 0)); Assert.False(MemoryRules.Enough(8 * GiB, 0, 1024));   // unknown RAM: nothing is claimed
        Assert.Equal("50% of the 16384 MiB installed RAM tested", MemoryRules.Coverage(8 * GiB, 16 * GiB, 0));
        Assert.Contains("under the half a full result needs", MemoryRules.Coverage(3 * GiB, 8 * GiB, 0));
        Assert.Contains("the asked coverage was not reached", MemoryRules.Coverage(64L << 20, 32 * GiB, 8192));
    }

    [Fact] public void A_clean_run_is_a_pass_only_when_complete_large_enough_and_locked_whole()
    {
        Assert.Equal(TestOutcome.Passed, MemoryRules.Judge(0, true, 8 * GiB, 16 * GiB, 0, 128, 128));
        Assert.Equal(TestOutcome.Inconclusive, MemoryRules.Judge(0, true, 8 * GiB, 16 * GiB, 0, 127, 128));
        Assert.Equal(TestOutcome.Inconclusive, MemoryRules.Judge(0, false, 8 * GiB, 16 * GiB, 0, 128, 128));
        Assert.Equal(TestOutcome.Failed, MemoryRules.Judge(1, false, 64L << 20, 16 * GiB, 0, 0, 1));
    }

    // The audit's own case: 32 GiB installed, 1703 MiB free, so 64 MiB is all a test may hold. Each of these was Passed.
    [Theory]
    [InlineData("memory.pattern", 8192)] [InlineData("memory.sequence", 8192)] [InlineData("memory.bitfade", 8192)] [InlineData("memory.bitfade", 0)]
    public async Task With_64_mib_of_a_32_gib_machine_no_ram_test_passes(string id, int sizeMb)
    {
        var probe = new FixedProbe(32 * GiB, 1703L << 20);
        ITestExecutor exec = id == "memory.pattern" ? new MemoryPatternExecutor(probe) : id == "memory.sequence" ? new MemorySequenceExecutor(probe) : new MemoryBitFadeExecutor(probe);
        var options = new TestOptions(exec.Definition, new Dictionary<string, string> { [MemoryPatternExecutor.SizeOption] = sizeMb.ToString() });
        var result = await exec.RunAsync(new(id == "memory.pattern" ? 4 : 2, new FakeClock(T0), null, null, options), CancellationToken.None);
        Assert.Equal(TestOutcome.Inconclusive, result.Outcome); Assert.Contains("tested=64 MiB|held 64 MiB".Split('|')[id == "memory.bitfade" ? 1 : 0], result.Detail);
        Assert.Contains("0% of the 32768 MiB", result.Detail);
    }

    [Fact] public async Task A_run_that_checked_nothing_is_not_shown_as_passed()
    {
        var probe = new FixedProbe(32 * GiB, 1703L << 20);
        // Only idle and a check, before anything was written by the sequence: no sweep, no comparison.
        var custom = new TestOptions(MemorySequenceExecutor.Definition, new Dictionary<string, string> { [MemoryPatternExecutor.SizeOption] = "64", [MemorySequenceExecutor.PresetOption] = "custom", [MemorySequenceExecutor.SequenceOption] = "idle 1500; check" });
        var idle = await new MemorySequenceExecutor(probe).RunAsync(new(1, new FakeClock(T0), null, null, custom), CancellationToken.None);
        Assert.Equal(0, idle.Checks); Assert.Equal(ShownResult.NotChecked, Shown(idle));
        // Bit fade with no time left to hold either pattern.
        var fade = new TestOptions(MemoryBitFadeExecutor.Definition, new Dictionary<string, string> { [MemoryPatternExecutor.SizeOption] = "64" });
        var held = await new MemoryBitFadeExecutor(probe).RunAsync(new(2, new FakeClock(T0), null, null, fade), CancellationToken.None);
        Assert.Equal(ShownResult.NotChecked, Shown(held));
    }

    [Fact] public async Task A_short_run_that_really_checked_is_shown_as_passed_with_why_it_is_short()
    {
        var result = await new MemoryPatternExecutor(new FixedProbe(32 * GiB, 1703L << 20)).RunAsync(Request(1, 8192), CancellationToken.None);
        Assert.Equal(TestOutcome.Inconclusive, result.Outcome); Assert.True(result.Checks > 0); Assert.Equal(64L << 20, result.TestedBytes);
        Assert.True(result.Short.HasFlag(ShortReason.Coverage)); Assert.Equal(ShownResult.Passed, Shown(result));
    }

    [Fact] public void Repeated_runs_add_their_checks_and_reasons()
    {
        TestRunResult Run(long checks, ShortReason why) => new(MemoryPatternExecutor.Definition.Id, TestOutcome.Inconclusive, T0, T0, 0, null) { Checks = checks, Short = why };
        var both = Run(3, ShortReason.Time).Combine(Run(2, ShortReason.Coverage));
        Assert.Equal(5, both.Checks); Assert.Equal(ShortReason.Time | ShortReason.Coverage, both.Short);
        Assert.Equal(ShownResult.Passed, Shown(Run(0, ShortReason.NothingChecked).Combine(Run(2, ShortReason.Time))));
        Assert.Equal(ShownResult.NotChecked, Shown(Run(0, ShortReason.NothingChecked).Combine(Run(0, ShortReason.NothingChecked))));
        Assert.Equal(ShownResult.Raw, Shown(Run(3, ShortReason.Time).Combine(Run(2, ShortReason.None))));   // one with no known reason
        // A stage that passed did check: the next one checking nothing does not make the whole "not checked".
        var passed = new TestRunResult(MemoryPatternExecutor.Definition.Id, TestOutcome.Passed, T0, T0, 0, null);
        Assert.Equal(ShownResult.Passed, Shown(passed.Combine(Run(0, ShortReason.NothingChecked))));
        // No block locked: the executors count no checks.
        Assert.Equal(ShortReason.NothingChecked, MemoryRules.Shortfall(0, true, 8 * GiB, 16 * GiB, 0, 0, 128));
    }

    private static ShownResult Shown(TestRunResult r) => ShownRule.Of(r.Outcome == TestOutcome.Inconclusive, r.ErrorCount, r.Checks, r.Short);

    [Fact] public void A_word_wrong_in_one_read_only_is_kept_as_it_was_read()
    {
        var block = new byte[1 << 12]; MemoryPatterns.Fill(block, 18, 0);
        block[40] = 4;
        Assert.Equal(1, MemoryPatterns.CountMismatches(block, 18, 0, out var first));
        block[40] = 0;   // the next read is right
        Assert.Equal((40L, 0UL, 4UL), first!.Value);
        var text = new MemoryFault(0, first.Value.Offset, first.Value.Expected, first.Value.Actual, "hold", T0).ToString();
        Assert.Contains("xor 0x0000000000000004", text); Assert.Contains("1 bit(s) (2)", text);
    }

    [Fact] public void The_algorithms_name_the_wrong_word_they_saw()
    {
        var block = new byte[1 << 16]; (long, ulong, ulong)? seen = null;
        MemoryPatterns.MovingInversions(block, 0, w => w[777] ^= 1UL << 9, (o, e, a) => seen ??= (o, e, a));
        Assert.Equal((777 * 8L, ulong.MaxValue, ulong.MaxValue ^ (1UL << 9)), seen!.Value);
    }

    // ——— the algorithms: clean memory reads clean, a disturbed word is counted ———
    [Fact] public void Moving_inversions_find_a_bit_that_flips_between_the_walks()
    {
        var block = new byte[1 << 16];
        Assert.Equal(0, MemoryPatterns.MovingInversions(block, 0));
        Assert.Equal(1, MemoryPatterns.MovingInversions(block, 0, w => w[777] ^= 1UL << 9));   // one byte of one word no longer holds the complement
        Assert.True(block.All(b => b == 0));                                                     // the walk down wrote the pattern back
    }

    [Fact] public void Block_move_finds_a_copy_that_arrived_wrong()
    {
        var block = new byte[1 << 16];
        Assert.Equal(0, MemoryPatterns.BlockMove(block, 3, 1));
        Assert.Equal(2, MemoryPatterns.BlockMove(block, 3, 1, w => { w[w.Length / 2 + 5] ^= 0xFF0F; })); // two bytes of the copied half
    }

    [Fact] public void Stride_finds_a_word_changed_between_writing_and_reading()
    {
        var block = new byte[1 << 16];
        Assert.Equal(0, MemoryPatterns.Stride(block, 7, 2));
        Assert.Equal(8, MemoryPatterns.Stride(block, 7, 2, w => w[1000] = ~w[1000]));             // every byte of one word
    }

    [Fact] public void A_pattern_run_is_complete_only_when_every_pattern_was_verified_and_every_algorithm_ran()
    {
        Assert.True(MemoryPatternExecutor.Complete(MemoryPatterns.Count - 1, [1, 1, 1]));
        Assert.False(MemoryPatternExecutor.Complete(MemoryPatterns.Count - 2, [1, 1, 1]));   // the audit's 8 of 23 patterns was a pass
        Assert.False(MemoryPatternExecutor.Complete(100, [0, 4, 4]));                         // moving inversions never ran
    }
}
