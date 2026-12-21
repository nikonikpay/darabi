using System.Diagnostics;
namespace Mazesta.Diagnostics.Memory;

/// <summary>
/// Bit fade (MemTest86's test 10): all ones are written to the free RAM, left untouched for half the run, and checked; then all zeros the same
/// way. A cell that leaks its charge faster than the memory's refresh loses its bit while nothing reads or writes it - a fault the busy pattern
/// test never gives time to appear. While it waits nothing may move the data: Windows would otherwise page idle memory out and the test would
/// check the page file, so every block is locked in RAM (VirtualLock, after raising the process's working-set minimum); when Windows refuses
/// the lock, the test says so and ends Inconclusive - a pass would claim what it did not test.
/// </summary>
public sealed class MemoryBitFadeExecutor(IMemoryProbe probe) : ITestExecutor
{
    public static readonly TestDefinition Definition = new(new TestId("memory.bitfade"), "Test_Memory_BitFade", 300,
        [new TestOption(MemoryPatternExecutor.SizeOption, "Test_Option_MemoryMb", TestOptionKind.Integer, "0"), MemoryPatternExecutor.TrimChoice]);
    TestDefinition ITestExecutor.Definition => Definition;
    private const int BlockBytes = MemoryPatternExecutor.BlockBytes;
    /// <summary>A hold shorter than this says little about a leaking cell (MemTest86 holds each pattern for minutes): such a run ends Inconclusive.</summary>
    public const int MinHoldSeconds = 60;

    public Task<TestRunResult> RunAsync(TestExecutionRequest request, CancellationToken ct)
    {
        var started = request.Clock.UtcNow;
        if (request.DurationSeconds <= 0) return Task.FromResult(TestRunResult.Unsupported(Definition.Id, started, "Duration must be positive."));
        var options = request.Options ?? TestOptions.None(Definition);
        var status = MemoryPatternExecutor.Status(probe, options); int asked = options.GetInt(MemoryPatternExecutor.SizeOption); bool trimmed = options.Get(MemoryPatternExecutor.TrimOption) == "on";
        long budget = MemoryPatternExecutor.Budget(status, asked, deep: true);
        if (budget < BlockBytes) return Task.FromResult(TestRunResult.Unsupported(Definition.Id, started, $"Only {budget >> 20} MiB of free RAM is available above the OS reserve; at least {BlockBytes >> 20} MiB is needed."));
        return Task.Run(() => Run(request, budget, status.TotalBytes, asked, trimmed, started, ct), CancellationToken.None);
    }

    private static TestRunResult Run(TestExecutionRequest request, long budget, long installed, int asked, bool trimmed, DateTimeOffset started, CancellationToken ct)
    {
        var blocks = new List<NativeBlock>(); long errors = 0; MemoryFault? first = null; int locked = 0; var sw = Stopwatch.StartNew(); RamLock? ramLock = null;
        var total = TimeSpan.FromSeconds(request.DurationSeconds); var held = new List<double>();
        string Detail() => Evidence.SensorEvidence.Join(Describe(blocks.Count, locked, first, held), MemoryRules.Coverage((long)blocks.Count * BlockBytes, installed, asked), MemoryRules.TrimNote(trimmed),
            Evidence.SensorEvidence.Read(request.Engine, Mazesta.Core.Hardware.HardwareKind.Memory, Mazesta.Core.Hardware.SensorRole.DimmTemp, started, request.Clock.UtcNow)?.Format("RAM temperature", "°C", includeMax: true));
        try
        {
            for (long allocated = 0; allocated + BlockBytes <= budget; allocated += BlockBytes) { ct.ThrowIfCancellationRequested(); var b = new NativeBlock(BlockBytes); b.Span.Clear(); blocks.Add(b); }
            long bytes = (long)blocks.Count * BlockBytes;
            ramLock = new RamLock(blocks); locked = ramLock.Locked;   // the working-set limits are raised for the lock and put back afterwards, however the run ends
            request.Note("Log_Mem_BitFade_Locked", "SetProcessWorkingSetSizeEx(min = locked + in use); VirtualLock(every block)", bytes >> 20, locked, blocks.Count);

            foreach (var (value, name, index) in new[] { ((byte)0xFF, "all ones", 0), ((byte)0x00, "all zeros", 1) })
            {
                var options = new ParallelOptions { CancellationToken = ct, MaxDegreeOfParallelism = Environment.ProcessorCount };
                Parallel.For(0, blocks.Count, options, i => blocks[i].Span.Fill(value));
                // The hold starts when this pattern is written, not when the run started: what is left of the run is shared by the patterns still
                // to come (less a few seconds for the check), so slow preparation shortens both holds alike instead of erasing the first.
                var hold = Stopwatch.StartNew();
                var length = (total - sw.Elapsed) / (2 - index) - TimeSpan.FromSeconds(3);
                request.Note("Log_Mem_BitFade_Hold", "fill(all blocks, pattern); sleep; count(bytes ≠ pattern)", name, Math.Max(0, (int)length.TotalSeconds));
                while (hold.Elapsed < length) { ct.ThrowIfCancellationRequested(); Thread.Sleep(250); request.Progress?.Invoke(new TestProgress(Math.Clamp(sw.Elapsed / total, 0, 1), "Test_Status_Running")); }
                held.Add(hold.Elapsed.TotalSeconds);
                Parallel.For(0, blocks.Count, options, i =>
                {
                    long bad = Faded(blocks[i].Span, value, (at, expected, actual) => Interlocked.CompareExchange(ref first, new(i, at, expected, actual, "hold " + name, request.Clock.UtcNow), null));
                    if (bad > 0) Interlocked.Add(ref errors, bad);
                });
                request.Note("Log_Mem_BitFade_Checked", null, name, Interlocked.Read(ref errors));
            }
        }
        catch (OperationCanceledException) { return new(Definition.Id, errors > 0 ? TestOutcome.Failed : TestOutcome.Cancelled, started, request.Clock.UtcNow, errors, Detail()); }
        finally
        {
            foreach (var b in blocks) b.Dispose();
            ramLock?.Dispose();
        }
        request.Progress?.Invoke(new TestProgress(1, "Test_Status_Running"));
        // A fault seen is a fault whatever the hold; a clean result counts only when every block was locked and each pattern was held long enough.
        var outcome = MemoryRules.Judge(errors, held.Count >= 2 && held.Min() >= MinHoldSeconds, (long)blocks.Count * BlockBytes, installed, asked, locked, blocks.Count);
        // A comparison right after writing says nothing about a fading cell: with no hold, or nothing locked in RAM, nothing was checked.
        long checks = locked > 0 ? held.Count(h => h >= 1) : 0; long bytesHeld = (long)blocks.Count * BlockBytes;
        return new(Definition.Id, outcome, started, request.Clock.UtcNow, errors, Detail())
        { Checks = checks, TestedBytes = checks > 0 ? bytesHeld : 0, Short = MemoryRules.Shortfall(checks, held.Count >= 2 && held.Min() >= MinHoldSeconds, bytesHeld, installed, asked, locked, blocks.Count) };
    }

    /// <summary>The bytes of a block that no longer hold the pattern; each wrong word is told (its offset, what it should be, what it is).</summary>
    internal static long Faded(ReadOnlySpan<byte> block, byte value, Action<long, ulong, ulong> found)
    {
        var words = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, ulong>(block);
        ulong expected = value * 0x0101010101010101UL; long bad = 0;
        for (int at = words.IndexOfAnyExcept(expected), from = 0; at >= 0; at = words[from..].IndexOfAnyExcept(expected))
        {
            int w = from + at; ulong actual = words[w];
            // The word as the search found it may read right now: the fault happened all the same.
            found(w * 8L, expected, actual);
            bad += Math.Max(1, BytesDiffering(actual ^ expected));
            from = w + 1;
        }
        return bad;
    }

    private static int BytesDiffering(ulong x) { x |= x >> 4; x |= x >> 2; x |= x >> 1; return System.Numerics.BitOperations.PopCount(x & 0x0101010101010101UL); }

    private static string Describe(int blocks, int locked, MemoryFault? first, IReadOnlyList<double> held)
        => $"Bit fade; held {(long)blocks * BlockBytes >> 20} MiB as all ones, then all zeros, untouched for {string.Join(" and ", held.Select(h => $"{h:0} s"))}"
         + (held.Count > 0 && held.Min() < MinHoldSeconds ? $" - shorter than the {MinHoldSeconds} s a leaking cell needs to show; run it longer for a result" : "")
         + $"; {locked} of {blocks} blocks locked in RAM"
         + (locked < blocks ? " - Windows would not lock the rest, so they may have been paged out while waiting and their result says nothing about the RAM" : "")
         + "; addressed by buffer offset, not physical address or slot" + (first is null ? "" : $"; {first}");
}
