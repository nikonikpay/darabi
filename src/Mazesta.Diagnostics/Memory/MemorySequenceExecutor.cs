using System.Diagnostics; using Mazesta.Core.Hardware; using Mazesta.Diagnostics.Evidence;
namespace Mazesta.Diagnostics.Memory;

/// <summary>
/// RAM sequence test: runs presets of <see cref="MemorySequence"/> steps over all the free RAM it may take. A preset's time is shared by
/// <see cref="SequenceScheduler"/>: every chain of it at least once however big the machine, then whole rounds as written while they fit. A
/// typed ("custom") sequence is never shortened: it runs as written, round after round, until the time is up. "All" runs the five presets as
/// five groups. The presets differ in what they press on: Quick touches every step once, Extreme sweeps many times between checks (TestMem5's
/// Extreme1), Heat writes as fast as the RAM takes (DDR5 heats up and its margin shrinks), Spike swings between flat out and idle (the memory
/// controller and its supply), Margin mixes pattern changes, inversions and short breaks. A wrong word is a counted error, kept as it was read;
/// the run goes on. A pass needs every chain run, one whole round as written, enough of the RAM and every block locked; a clean run short of
/// that is Inconclusive and says it was a short check. The memory reserve, the block size and the lock are the pattern test's.
/// </summary>
/// <param name="threads">How many threads sweep the RAM; 0 for one per logical processor. Fewer where another load needs the processor at the same time.</param>
public sealed class MemorySequenceExecutor(IMemoryProbe probe, int threads = 0) : ITestExecutor
{
    public const string PresetOption = "preset", SequenceOption = "sequence";
    private static readonly string[] Groups = ["bandwidth", "quick", "extreme", "heat", "spike", "margin"];
    private static readonly string[] PresetIds = [MemorySequence.All, .. Groups, MemorySequence.Custom];
    public static readonly TestDefinition Definition = new(new TestId("memory.sequence"), "Test_Memory_Sequence", 900,
    [
        new TestOption(PresetOption, "Test_Option_MemPreset", TestOptionKind.Choice, MemorySequence.All,
            () => [.. PresetIds.Select(p => new OptionChoice(p, $"Test_MemPreset_{p}", true,
                p == MemorySequence.Custom ? null : p == MemorySequence.All ? string.Join(" + ", Groups) : MemorySequence.Presets[p]))]),
        new TestOption(SequenceOption, "Test_Option_MemSequence", TestOptionKind.Text, MemorySequence.Presets["quick"], When: PresetOption + "=" + MemorySequence.Custom),
        new TestOption(MemoryPatternExecutor.SizeOption, "Test_Option_MemoryMb", TestOptionKind.Integer, "0"),
        MemoryPatternExecutor.TrimChoice,
    ]);
    TestDefinition ITestExecutor.Definition => Definition;

    /// <summary>Starts a timer and returns its elapsed time; a test puts its own here to stop a run at a chosen point.</summary>
    internal Func<Func<TimeSpan>> Timer { get; init; } = () => { var watch = Stopwatch.StartNew(); return () => watch.Elapsed; };

    private const int BlockBytes = MemoryPatternExecutor.BlockBytes;

    /// <summary>The groups the options ask for: one preset, all five, or the typed sequence.</summary>
    public static IReadOnlyList<SequenceGroup> GroupsOf(TestOptions o) => o.Get(PresetOption) switch
    {
        MemorySequence.All => [.. Groups.Select(g => new SequenceGroup(g, MemorySequence.Parse(MemorySequence.Presets[g])))],
        var p when MemorySequence.Presets.TryGetValue(p, out var text) => [new(p, MemorySequence.Parse(text))],
        _ => [new(MemorySequence.Custom, MemorySequence.Parse(o.Get(SequenceOption)))],
    };

    public Task<TestRunResult> RunAsync(TestExecutionRequest request, CancellationToken ct)
    {
        var started = request.Clock.UtcNow; var options = request.Options ?? TestOptions.None(Definition);
        if (request.DurationSeconds <= 0) return Task.FromResult(TestRunResult.Unsupported(Definition.Id, started, "Duration must be positive."));
        IReadOnlyList<SequenceGroup> groups;
        try { groups = GroupsOf(options); }
        catch (FormatException e) { return Task.FromResult(TestRunResult.Unsupported(Definition.Id, started, $"The sequence cannot be read: {e.Message}")); }
        var status = MemoryPatternExecutor.Status(probe, options); int asked = options.GetInt(MemoryPatternExecutor.SizeOption);
        long budget = MemoryPatternExecutor.Budget(status, asked, deep: true);
        if (budget < BlockBytes) return Task.FromResult(TestRunResult.Unsupported(Definition.Id, started, $"Only {budget >> 20} MiB of free RAM is available above the OS reserve; at least {BlockBytes >> 20} MiB is needed."));
        bool trimmed = options.Get(MemoryPatternExecutor.TrimOption) == "on";
        return Task.Run(() => new Run(request, options.Get(PresetOption), groups, budget, status.TotalBytes, asked, trimmed, started, ct, Timer, threads > 0 ? threads : Environment.ProcessorCount).Go(), CancellationToken.None);
    }

    private sealed class Run(TestExecutionRequest request, string preset, IReadOnlyList<SequenceGroup> groups, long budget, long total, int asked, bool trimmed, DateTimeOffset started, CancellationToken ct, Func<Func<TimeSpan>> timer, int threads) : ISequenceRunner
    {
        private readonly List<NativeBlock> _blocks = []; private RamLock? _held;
        private long Tested => (long)_blocks.Count * BlockBytes;
        private readonly HashSet<int> _compared = [];   // each block that was really compared, once: a short run may hold far more than it gets to check
        private long Compared => (long)_compared.Count * BlockBytes;
        private readonly MemorySequence.Expected _expected = new();
        private Func<TimeSpan> _timed = () => TimeSpan.Zero;
        private readonly ParallelOptions _parallel = new() { CancellationToken = ct, MaxDegreeOfParallelism = threads };
        private readonly IReadOnlyList<MemorySequence.Step> _all = [.. groups.SelectMany(g => g.Steps)];
        private SequenceCost _cost = null!;
        private long _errors, _bits, _sweeps, _checks, _rounds, _swept; private ulong _fills;
        private int _first, _count; private bool _dirty, _uniform = true; private MemoryFault? _fault; private TimeSpan? _firstRound;
        private SequenceScheduler.Outcome? _plan;
        private readonly HashSet<MemorySequence.Step> _done = new(ReferenceEqualityComparer.Instance);   // every step (by place in the sequence) that ran to its end

        public TimeSpan Elapsed => _timed();

        public TestRunResult Go()
        {
            try
            {
                var filling = timer();
                for (long allocated = 0; allocated + BlockBytes <= budget; allocated += BlockBytes)
                {
                    ct.ThrowIfCancellationRequested();
                    var block = new NativeBlock(BlockBytes); _blocks.Add(block);
                    MemorySequence.Fill(Words(_blocks.Count - 1), MemorySequence.Pattern.Random, 0, _blocks.Count - 1);   // commits the pages before anything is timed
                    request.Progress?.Invoke(new TestProgress(0, "Test_Status_Allocating"));
                }
                _held = new RamLock(_blocks);
                _expected.Filled(MemorySequence.Pattern.Random, 0);
                _count = _blocks.Count;
                // The first guess of what a pass over a block takes: the single-threaded fill just made, spread over the threads. The run corrects it.
                _cost = new(filling().TotalSeconds / _blocks.Count / Math.Clamp(threads / 2, 1, 8));
                request.Note("Log_MemSeq_Start", string.Join("; ", Flatten(_all)), preset, Tested >> 20);
                var duration = TimeSpan.FromSeconds(request.DurationSeconds);
                _timed = timer();
                request.Progress?.Invoke(new TestProgress(0, "Test_Status_Running"));   // now, not after the first step: the power test starts its other halves on it
                if (preset == MemorySequence.Custom) { while (_timed() < duration && RunRound(duration)) { } }
                else _plan = SequenceScheduler.Run(groups, _blocks.Count, duration, _cost, this);
                if (_dirty) Check("end of run");   // the last steps are checked too
            }
            catch (OperationCanceledException) { return Result(_errors > 0 ? TestOutcome.Failed : TestOutcome.Cancelled); }
            finally { foreach (var b in _blocks) b.Dispose(); _held?.Dispose(); }
            request.Progress?.Invoke(new TestProgress(1, "Test_Status_Running"));
            bool complete = _rounds >= 1 && _checks > 0 && Leaves(_all).All(_done.Contains) && _plan?.ShortComplete != false;
            return Result(MemoryRules.Judge(_errors, complete, Tested, total, asked, _held.Locked, _blocks.Count))
                with { Checks = _held.Locked > 0 ? _checks : 0, TestedBytes = _held.Locked > 0 ? Compared : 0,
                    // What could not be held is coverage; what was held and never compared ran out of time.
                    Short = MemoryRules.Shortfall(_held.Locked > 0 ? _checks : 0, complete && Compared == Tested, Tested, total, asked, _held.Locked, _blocks.Count)
                        | (Compared < Tested && !MemoryRules.Enough(Compared, total, asked) ? Mazesta.Core.Testing.ShortReason.Coverage : 0) };
        }

        public bool RunUnit(IReadOnlyList<SequenceLeaf> leaves, int first, int count, TimeSpan deadline)
        {
            if (_dirty) Check("end of a chain");
            (_first, _count) = (first, count); _uniform = count == _blocks.Count;
            foreach (var leaf in leaves) if (!Step(leaf, deadline)) return false;
            if (_dirty) Check("end of a chain");
            return true;
        }

        public bool RunRound(TimeSpan deadline)
        {
            if (_dirty) Check("end of a chain");
            (_first, _count) = (0, _blocks.Count);
            // Blocks that chains over a window left with different data are written alike before a sequence that does not begin with a fill.
            if (!_uniform && SequenceScheduler.Leaves(_all, false)[0].Origin.Op != MemorySequence.Op.Fill && !Step(new(new(MemorySequence.Op.Fill, Fill: MemorySequence.Pattern.Random), 1), deadline)) return false;
            _uniform = true;
            if (!RunSteps(_all, deadline)) return false;
            _rounds++; _firstRound ??= _timed();
            request.Note("Log_MemSeq_Round", null, _rounds, _checks, _errors);
            return true;
        }

        private bool RunSteps(IReadOnlyList<MemorySequence.Step> list, TimeSpan deadline)
        {
            foreach (var s in list)
            {
                if (s.Op == MemorySequence.Op.Loop) { for (int r = 0; r < s.Count; r++) if (!RunSteps(s.Body!, deadline)) return false; }
                else if (!Step(new(s, s.Count), deadline)) return false;
            }
            return true;
        }

        private Span<ulong> Words(int i) => System.Runtime.InteropServices.MemoryMarshal.Cast<byte, ulong>(_blocks[i].Span);
        private static IEnumerable<MemorySequence.Step> Leaves(IReadOnlyList<MemorySequence.Step> list) => list.SelectMany(s => s.Body is { } b ? Leaves(b) : [s]);

        private bool Step(SequenceLeaf leaf, TimeSpan deadline)
        {
            var s = leaf.Origin;
            if (_timed() >= deadline) return false;
            ct.ThrowIfCancellationRequested();
            switch (s.Op)
            {
                case MemorySequence.Op.Check: Check(s.ToString()); break;
                case MemorySequence.Op.Idle: ct.WaitHandle.WaitOne(s.Count); ct.ThrowIfCancellationRequested(); break;
                default: if (!Sweep(s, leaf.Passes, deadline)) return false; break;
            }
            _done.Add(s);
            request.Progress?.Invoke(new TestProgress(Math.Clamp(_timed() / TimeSpan.FromSeconds(request.DurationSeconds), 0, 1), "Test_Status_Running"));
            return true;
        }

        private void Over(Action<int> body) => Parallel.For(0, _count, _parallel, k => body((_first + k) % _blocks.Count));

        private void Keep(int block, (long Offset, ulong Expected, ulong Actual) w, string step)
            => Interlocked.CompareExchange(ref _fault, new(block, w.Offset, w.Expected, w.Actual, $"{step}, round {_rounds + 1}", request.Clock.UtcNow), null);

        /// <summary>The step's passes; false when the time ran out before the last of them.</summary>
        private bool Sweep(MemorySequence.Step s, int passes, TimeSpan deadline)
        {
            if (s.Op == MemorySequence.Op.Fill && _dirty) Check($"before '{s}'");   // a fill overwrites the data: what is there is checked first, or a fault in it is lost
            var (a, b) = MemorySequence.ArithConstants(s); ulong seed = s.Op == MemorySequence.Op.Fill ? ++_fills : 0;
            for (int pass = 0; pass < passes; pass++)
            {
                if (_timed() >= deadline) { _dirty |= pass > 0; return false; }   // the expectation follows each finished pass, so a step may stop between any two
                var from = _timed();
                // A read is checked as it is read, and a fill after the first compares each word before writing it: a word that was wrong once is not lost.
                bool verify = s.Op == MemorySequence.Op.Read || s.Op == MemorySequence.Op.Fill && pass > 0;
                long words = 0, bits = 0;
                Parallel.For(0, _count, _parallel, () => new ulong[1024], (k, _, scratch) =>
                {
                    int i = (_first + k) % _blocks.Count; var w = Words(i);
                    (long Words, long Bits) bad = default; (long, ulong, ulong)? wrong = null;
                    switch (s.Op)
                    {
                        case MemorySequence.Op.Fill: if (pass == 0) MemorySequence.Fill(w, s.Fill, seed, i); else bad = MemorySequence.CheckAndFill(w, _expected, i, out wrong); break;
                        case MemorySequence.Op.Arith: MemorySequence.Arith(w, a, b); break;
                        case MemorySequence.Op.Invert: MemorySequence.Invert(w); break;
                        case MemorySequence.Op.Flip: MemorySequence.Invert(w); MemorySequence.Invert(w); break;
                        case MemorySequence.Op.Mirror: MemorySequence.Mirror(w, s.Chunk, scratch); break;
                        case MemorySequence.Op.Read: bad = MemorySequence.Check(w, _expected, i, out wrong); break;
                    }
                    if (wrong is { } f) { Keep(i, f, s.ToString()); Interlocked.Add(ref words, bad.Words); Interlocked.Add(ref bits, bad.Bits); }
                    return scratch;
                }, _ => { });
                if (verify) for (int k = 0; k < _count; k++) _compared.Add((_first + k) % _blocks.Count);
                _sweeps++; _swept += _count;
                _cost?.Learn(s.Op, _count, (_timed() - from).TotalSeconds);
                if (verify && words > 0) Count(s.ToString(), words, bits);
                switch (s.Op)
                {
                    case MemorySequence.Op.Fill: if (pass == 0) _expected.Filled(s.Fill, seed); break;
                    case MemorySequence.Op.Arith: _expected.Arith(a, b); break;
                    case MemorySequence.Op.Invert: _expected.Inverted(); break;
                    case MemorySequence.Op.Mirror: _expected.Mirrored(s.Chunk); break;
                }
            }
            _dirty = true; return true;
        }

        private void Count(string after, long words, long bits)
        {
            _errors += words; _bits += bits;
            request.NoteError("Log_MemSeq_Errors", "words ≠ expected(fill, affine map, mirrors)", after, words, bits);
        }

        private void Check(string after)
        {
            long words = 0, bits = 0; var from = _timed();
            Over(i =>
            {
                var (w, b) = MemorySequence.Check(Words(i), _expected, i, out var wrong);
                if (wrong is not { } f) return;
                Keep(i, f, "check after " + after); Interlocked.Add(ref words, w); Interlocked.Add(ref bits, b);
            });
            _cost?.Learn(MemorySequence.Op.Check, _count, (_timed() - from).TotalSeconds);
            for (int k = 0; k < _count; k++) _compared.Add((_first + k) % _blocks.Count);
            _checks++; _dirty = false;
            if (words > 0) Count(after, words, bits);
        }

        private TestRunResult Result(TestOutcome outcome)
        {
            double gbps = _swept * (double)BlockBytes / 1e9 / Math.Max(0.001, _timed().TotalSeconds);
            bool all = Leaves(_all).All(_done.Contains);
            string shares = _plan is null ? "" : "; groups: " + string.Join(", ", groups.Select((g, i) => $"{g.Name} {_plan.Covered[i]}/{_plan.Units[i]} chains over {_plan.Blocks[i].Count}/{_blocks.Count} blocks"))
                + (_plan.Window < _blocks.Count ? $" (too little time for the whole RAM in every chain: each took {(long)_plan.Window * BlockBytes >> 20} MiB in turn)" : "");
            string detail = $"RAM sequence test, preset '{preset}'; tested={Compared >> 20} MiB; held={Tested >> 20} MiB; rounds={_rounds}"
                + (_firstRound is { } r ? $" (first whole round done at {r.TotalSeconds:0} s)" : " (no whole round as written)")
                + (all ? "" : $"; incomplete: {Leaves(_all).Count(_done.Contains)} of {Leaves(_all).Count()} steps ran to their end{(_checks == 0 ? ", nothing was checked" : "")}")
                + shares
                + (_rounds == 0 && _errors == 0 && _checks > 0 ? "; short check only: no error seen in the chosen time, the main profile was not completed; 60 to 120 minutes are recommended for a deeper check" : "")
                + $"; {_sweeps} sweeps, {_checks} checks, ~{gbps:F1} GB/s of sweeps; {_errors} wrong word(s), {_bits} wrong bit(s); "
                + "covers only the RAM Windows let the test have, addressed by buffer offset, not physical address or slot"
                + (_fault is null ? "" : $"; {_fault}");
            detail = SensorEvidence.Join(detail, Compared < Tested && total > 0 ? $"{Compared * 100 / total}% of the {total >> 20} MiB installed RAM tested" : MemoryRules.Coverage(Compared, total, asked), _held is null ? null : MemoryPatternExecutor.Locks(_held.Locked, _blocks.Count), MemoryRules.TrimNote(trimmed),
                SensorEvidence.Read(request.Engine, HardwareKind.Memory, SensorRole.DimmTemp, started, request.Clock.UtcNow)?.Format("RAM temperature", "°C", includeMax: true));
            return new(Definition.Id, outcome, started, request.Clock.UtcNow, _errors, detail);
        }
    }

    private static IEnumerable<string> Flatten(IReadOnlyList<MemorySequence.Step> steps)
        => steps.Select(s => s.Op == MemorySequence.Op.Loop ? $"{s} {{ {string.Join("; ", Flatten(s.Body!))} }}" : s.ToString());
}
