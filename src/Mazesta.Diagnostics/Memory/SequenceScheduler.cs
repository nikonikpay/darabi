namespace Mazesta.Diagnostics.Memory;

using static MemorySequence;

/// <summary>One step as it is run: the step of the sequence it stands for and how many passes it gets this time.</summary>
public readonly record struct SequenceLeaf(Step Origin, int Passes);

/// <summary>A chain that stands on its own (fill, transforms, check) out of one preset.</summary>
public sealed record SequenceUnit(int Group, IReadOnlyList<Step> Steps);

public sealed record SequenceGroup(string Name, IReadOnlyList<Step> Steps);

/// <summary>What one pass over one block takes, per kind of step, learnt from the run itself.</summary>
public sealed class SequenceCost(double secondsPerBlock)
{
    private readonly Dictionary<Op, double> _per = [];
    private double _any = secondsPerBlock;
    public double PerBlock(Op op) => _per.GetValueOrDefault(op, _any);
    public void Learn(Op op, int blocks, double seconds)
    {
        if (blocks <= 0 || seconds <= 0) return;
        double now = seconds / blocks;
        _per[op] = _per.TryGetValue(op, out var old) ? old * 0.5 + now * 0.5 : now;
        _any = _per.Values.Average();
    }
    public double Seconds(IEnumerable<SequenceLeaf> leaves, int blocks)
        => leaves.Sum(l => l.Origin.Op == Op.Idle ? l.Origin.Count / 1000.0 : l.Passes * blocks * PerBlock(l.Origin.Op));
}

/// <summary>What runs the chains the scheduler picks; the RAM test itself, or a fake with a fake clock in a test.</summary>
public interface ISequenceRunner
{
    /// <summary>The time on the run's own clock.</summary>
    TimeSpan Elapsed { get; }
    /// <summary>Runs a chain over <paramref name="count"/> blocks from <paramref name="first"/> (wrapping); false when the time ran out part way.</summary>
    bool RunUnit(IReadOnlyList<SequenceLeaf> leaves, int first, int count, TimeSpan deadline);
    /// <summary>One whole round of every group exactly as written, over every block; false when the time ran out part way.</summary>
    bool RunRound(TimeSpan deadline);
}

/// <summary>
/// Shares a chosen time over the groups of a run. First every chain of every group once, in its shortest form (one turn of each loop, the fewest
/// passes that keep the sense of the step, the idles kept as written); when even that does not fit, over a window of blocks that moves on from
/// chain to chain. Then whole rounds exactly as written while one still fits, and what is left to the chains that have had the least of their
/// share. Only the whole rounds count as the main profile; the rest is a short check and is reported as one.
/// </summary>
public sealed class SequenceScheduler
{
    public sealed class Outcome
    {
        public required int[] Units { get; init; }          // per group
        public required int[] Covered { get; init; }        // chains of the group run at least once
        public required HashSet<int>[] Blocks { get; init; } // the blocks the group's chains held
        public int Rounds { get; set; }
        public int Window { get; set; }
        public bool ShortComplete => Units.Zip(Covered).All(x => x.First == x.Second);
    }

    /// <summary>Cuts a sequence where its checks are; what follows the last check joins the last chain, which then ends with a check.</summary>
    public static IReadOnlyList<SequenceUnit> Units(int group, IReadOnlyList<Step> steps)
    {
        var units = new List<List<Step>>(); var open = new List<Step>();
        foreach (var s in steps)
        {
            open.Add(s);
            if (s.Op == Op.Check || HasCheck(s)) { units.Add(open); open = []; }
        }
        if (open.Count > 0) { open.Add(new(Op.Check)); if (units.Count > 0) units[^1].AddRange(open); else units.Add(open); }
        return [.. units.Select(u => new SequenceUnit(group, u))];
    }
    private static bool HasCheck(Step s) => s.Op == Op.Check || (s.Body?.Any(HasCheck) ?? false);

    /// <summary>A chain as written (every turn of its loops) or in its shortest form.</summary>
    public static IReadOnlyList<SequenceLeaf> Leaves(IReadOnlyList<Step> steps, bool full)
    {
        var list = new List<SequenceLeaf>();
        void Add(IReadOnlyList<Step> from)
        {
            foreach (var s in from)
                if (s.Op == Op.Loop) for (int r = 0; r < (full ? s.Count : 1) && list.Count < 100_000; r++) Add(s.Body!);
                // Short: one pass for an odd count and two for an even one, so an invert or a mirror leaves the data the same way round.
                else list.Add(new(s, full || s.Op is Op.Idle or Op.Check ? s.Count : s.Count % 2 == 0 ? 2 : 1));
        }
        Add(steps);
        return list;
    }

    /// <summary>A chain run on its own, over other blocks than the one before, must write its data before it changes or checks it.</summary>
    public static IReadOnlyList<SequenceLeaf> SelfContained(IReadOnlyList<SequenceLeaf> leaves)
        => leaves.Count > 0 && leaves[0].Origin.Op == Op.Fill ? leaves : [new(new Step(Op.Fill, Fill: Pattern.Random), 1), .. leaves];

    public static Outcome Run(IReadOnlyList<SequenceGroup> groups, int blocks, TimeSpan budget, SequenceCost cost, ISequenceRunner runner, Action? round = null)
    {
        var units = groups.SelectMany((g, i) => Units(i, g.Steps)).ToList();
        var outcome = new Outcome
        {
            Units = [.. Enumerable.Range(0, groups.Count).Select(g => units.Count(u => u.Group == g))],
            Covered = new int[groups.Count],
            Blocks = [.. groups.Select(_ => new HashSet<int>())],
        };
        var shortForm = units.Select(u => SelfContained(Leaves(u.Steps, false))).ToList();
        var fullForm = units.Select(u => SelfContained(Leaves(u.Steps, true))).ToList();
        var whole = Leaves([.. groups.SelectMany(g => g.Steps)], true);
        // Room for the last check of every block is put aside first.
        var deadline = budget - TimeSpan.FromSeconds(Math.Min(cost.PerBlock(Op.Check) * blocks, budget.TotalSeconds / 4));
        double need = shortForm.Sum(l => cost.Seconds(l, blocks));
        int window = need <= deadline.TotalSeconds * 0.8 ? blocks : Math.Clamp((int)(blocks * deadline.TotalSeconds * 0.8 / need), 1, blocks);
        outcome.Window = window;
        int cursor = 0; var spent = new double[units.Count];

        bool RunOne(int u, IReadOnlyList<SequenceLeaf> leaves)
        {
            var from = runner.Elapsed;
            bool done = runner.RunUnit(leaves, cursor, window, deadline);
            spent[u] += (runner.Elapsed - from).TotalSeconds;
            if (!done) return false;
            for (int k = 0; k < window; k++) outcome.Blocks[units[u].Group].Add((cursor + k) % blocks);
            cursor = (cursor + window) % blocks;
            return true;
        }

        for (int u = 0; u < units.Count && runner.Elapsed < deadline; u++)
            if (RunOne(u, shortForm[u])) outcome.Covered[units[u].Group]++;

        while (runner.Elapsed < deadline)
        {
            var from = runner.Elapsed; double left = (deadline - from).TotalSeconds;
            // The first round is tried whenever it is expected to fit; later ones too, so a long run keeps the written order.
            if (outcome.ShortComplete && cost.Seconds(whole, blocks) <= left)
            {
                if (!runner.RunRound(deadline)) break;
                outcome.Rounds++; round?.Invoke();
            }
            else
            {
                int pick = -1; IReadOnlyList<SequenceLeaf>? form = null; double best = double.MaxValue;
                for (int u = 0; u < units.Count; u++)
                {
                    var leaves = cost.Seconds(fullForm[u], window) <= left ? fullForm[u] : cost.Seconds(shortForm[u], window) <= left ? shortForm[u] : null;
                    double share = spent[u] / Math.Max(1e-9, cost.Seconds(fullForm[u], window));
                    if (leaves is not null && share < best) { best = share; pick = u; form = leaves; }
                }
                if (pick < 0 || !RunOne(pick, form!)) break;
            }
            if (runner.Elapsed <= from) break;   // nothing took any time: never spin
        }
        return outcome;
    }
}
