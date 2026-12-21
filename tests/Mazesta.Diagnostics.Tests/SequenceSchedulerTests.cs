using Xunit; using Mazesta.Diagnostics.Memory; using static Mazesta.Diagnostics.Memory.MemorySequence;
namespace Mazesta.Diagnostics.Tests;

public class SequenceSchedulerTests
{
    private static readonly string[] Five = ["bandwidth", "quick", "extreme", "heat", "spike", "margin"];
    private static IReadOnlyList<SequenceGroup> All => [.. Five.Select(g => new SequenceGroup(g, Parse(Presets[g])))];

    /// <summary>A machine that exists only as arithmetic: each pass over a block takes a fixed time, on a clock the test moves.</summary>
    private sealed class Machine(double secondsPerBlock, int blocks, SequenceCost cost) : ISequenceRunner
    {
        public TimeSpan Elapsed { get; private set; }
        public double Speed = 1; public int Rounds, Sweeps; public double SlowAfter = double.MaxValue;
        public readonly List<Op> Ran = [];
        public bool RunUnit(IReadOnlyList<SequenceLeaf> leaves, int first, int count, TimeSpan deadline) => leaves.All(l => Do(l, count, deadline));
        public bool RunRound(TimeSpan deadline)
        {
            if (!SequenceScheduler.Leaves([.. All.SelectMany(g => g.Steps)], true).All(l => Do(l, blocks, deadline))) return false;
            Rounds++; return true;
        }
        private bool Do(SequenceLeaf l, int count, TimeSpan deadline)
        {
            if (l.Origin.Op == Op.Idle) { Ran.Add(Op.Idle); Elapsed += TimeSpan.FromMilliseconds(l.Origin.Count); return Elapsed < deadline + TimeSpan.FromSeconds(3); }
            for (int p = 0; p < (l.Origin.Op == Op.Check ? 1 : l.Passes); p++)
            {
                if (Elapsed >= deadline) return false;
                double s = secondsPerBlock * count * (Elapsed.TotalSeconds > SlowAfter ? Speed : 1);
                Elapsed += TimeSpan.FromSeconds(s); cost.Learn(l.Origin.Op, count, s); Sweeps++;
            }
            Ran.Add(l.Origin.Op); return true;
        }
    }

    // 64 MiB at about 10 GB/s.
    private const double PerBlock = 0.0067;

    [Theory]
    [InlineData(10)] [InlineData(60)] [InlineData(90)] [InlineData(120)]
    public void Every_group_gets_a_share_on_every_size_of_ram_within_the_chosen_time(int minutes)
    {
        foreach (int gib in new[] { 16, 32, 64, 128, 256 })
        {
            int blocks = gib * 16 * 3 / 4; var cost = new SequenceCost(PerBlock); var m = new Machine(PerBlock, blocks, cost);
            var time = TimeSpan.FromMinutes(minutes);
            var o = SequenceScheduler.Run(All, blocks, time, cost, m);
            Assert.True(o.ShortComplete, $"{gib} GiB, {minutes} min: {string.Join(",", o.Covered)} of {string.Join(",", o.Units)}");
            Assert.All(o.Blocks, b => Assert.NotEmpty(b));
            Assert.True(m.Elapsed <= time, $"{gib} GiB, {minutes} min: ran {m.Elapsed}");
            Assert.True(m.Elapsed >= time * 0.6, $"{gib} GiB, {minutes} min: stopped at {m.Elapsed}");
            Assert.Equal(m.Rounds, o.Rounds);
            foreach (var op in new[] { Op.Fill, Op.Arith, Op.Invert, Op.Flip, Op.Mirror, Op.Read, Op.Idle, Op.Check }) Assert.Contains(op, m.Ran);
        }
    }

    [Fact] public void A_machine_too_big_for_the_time_takes_blocks_in_turn_and_claims_no_round()
    {
        var cost = new SequenceCost(0.05); var m = new Machine(0.05, 3072, cost);
        var o = SequenceScheduler.Run(All, 3072, TimeSpan.FromMinutes(10), cost, m);
        Assert.InRange(o.Window, 1, 3071); Assert.Equal(0, o.Rounds); Assert.True(o.ShortComplete);
    }

    [Fact] public void A_machine_that_slows_down_part_way_still_ends_in_its_time()
    {
        var cost = new SequenceCost(PerBlock); var m = new Machine(PerBlock, 192, cost) { Speed = 4, SlowAfter = 100 };
        SequenceScheduler.Run(All, 192, TimeSpan.FromMinutes(10), cost, m);
        Assert.True(m.Elapsed <= TimeSpan.FromMinutes(10.1), m.Elapsed.ToString());
    }

    [Theory] [InlineData("heat")] [InlineData("spike")]
    public void Heat_and_spike_cut_short_claim_no_round_of_the_main_profile(string preset)
    {
        var cost = new SequenceCost(1); var m = new Machine(1, 100, cost);
        Assert.Equal(0, SequenceScheduler.Run([new(preset, Parse(Presets[preset]))], 100, TimeSpan.FromMinutes(1), cost, m).Rounds);
    }

    [Fact] public void Chains_end_in_a_check_and_the_short_form_keeps_the_parity_and_the_idles()
    {
        foreach (var g in Five) Assert.All(SequenceScheduler.Units(0, Parse(Presets[g])), u => Assert.Contains(SequenceScheduler.Leaves(u.Steps, true), l => l.Origin.Op == Op.Check));
        var short_ = SequenceScheduler.Leaves(Parse("fill random; invert 31; mirror 128 32; idle 2500; check"), false);
        Assert.Equal([1, 1, 2, 2500, 1], short_.Select(l => l.Passes));
    }

    [Fact] public void A_further_fill_pass_reports_the_word_it_is_about_to_write_over()
    {
        var w = new ulong[1024]; var e = new Expected(); Fill(w, Pattern.Random, 3, 0); e.Filled(Pattern.Random, 3);
        w[100] ^= 1UL << 7;
        var (words, bits) = CheckAndFill(w, e, 0, out var first);
        Assert.Equal((1L, 1L, 800L), (words, bits, first!.Value.Offset));
        Assert.Equal((0L, 0L), Check(w, e, 0));
    }
}
