using System.Diagnostics; using System.Globalization;
namespace Mazesta.Diagnostics.Memory;

/// <summary>
/// One cycle of load and let-go, made to be run in a process of its own: take and lock RAM, write it, load the processor and the RAM with every
/// word compared, drop to idle, keep a witness while the rest is freed and taken again (or free everything), check, stop the workers, free,
/// put the working-set limits back and end normally. The faults a machine shows "when the test ends" are in these moments, inside the test's
/// time instead of after it. Freed blocks are never touched again. It speaks in lines: phase, fault, result.
/// </summary>
public static class MemoryCycleWorker
{
    public const string Argument = "--memory-worker";
    private const int BlockBytes = MemoryPatternExecutor.BlockBytes;

    public static int Run(int seconds, long bytes, bool witness, Action<string> say, CancellationToken stop)
    {
        var blocks = new List<NativeBlock?>(); RamLock? held = null;
        long errors = 0, checks = 0; int locked; var clock = Stopwatch.StartNew(); var total = TimeSpan.FromSeconds(seconds);
        var expected = new MemorySequence.Expected(); expected.Filled(MemorySequence.Pattern.Random, 1);
        var threads = new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount };
        string phase = "start";
        void Phase(string p) { phase = p; say($"phase {p}"); }
        Span<ulong> Words(int i) => System.Runtime.InteropServices.MemoryMarshal.Cast<byte, ulong>(blocks[i]!.Span);
        void Take(int from, int count)
        {
            for (int i = from; i < from + count; i++)
            {
                var b = new NativeBlock(BlockBytes);
                if (i < blocks.Count) blocks[i] = b; else blocks.Add(b);
                MemorySequence.Fill(Words(i), expected.Fill, expected.Seed, i);
            }
        }
        void Found(int block, (long Offset, ulong Expected, ulong Actual) w, long words)
        {
            if (Interlocked.Add(ref errors, words) == words) say("fault " + new MemoryFault(block, w.Offset, w.Expected, w.Actual, phase, DateTimeOffset.Now));
        }
        void Check(bool rewrite)
        {
            Parallel.For(0, blocks.Count, threads, i =>
            {
                if (blocks[i] is null) return;
                (long Offset, ulong Expected, ulong Actual)? first;
                var (bad, _) = rewrite ? MemorySequence.CheckAndFill(Words(i), expected, i, out first) : MemorySequence.Check(Words(i), expected, i, out first);
                if (first is { } f) Found(i, f, bad);
            });
            checks++;
        }
        void Idle(TimeSpan length) { if (length > TimeSpan.Zero) stop.WaitHandle.WaitOne(length); }
        // Bursts of everything at once, then nothing, until the clock reaches the given part of the cycle: at least one burst even when late.
        void Load(double until)
        {
            do
            {
                var burst = Stopwatch.StartNew(); var length = TimeSpan.FromSeconds(Math.Clamp(seconds / 30.0, 0.5, 8));
                using var calm = new CancellationTokenSource();
                var cpu = Enumerable.Range(0, Math.Max(1, Environment.ProcessorCount / 2)).Select(t => Task.Factory.StartNew(() =>
                {
                    double reference = Chain(t + 2);
                    while (!calm.IsCancellationRequested) if (Chain(t + 2) != reference && Interlocked.Increment(ref errors) == 1) say($"fault a processor calculation gave another result for the same input during '{phase}'");
                }, TaskCreationOptions.LongRunning)).ToArray();
                try { do Check(rewrite: true); while (burst.Elapsed < length && !stop.IsCancellationRequested); }
                finally { calm.Cancel(); Task.WaitAll(cpu); }
                Idle(length / 3);
            }
            while (clock.Elapsed < total * until && !stop.IsCancellationRequested);
        }

        try
        {
            int count = (int)Math.Max(1, bytes / BlockBytes);
            Phase("allocate"); Take(0, count);
            Phase("lock"); held = new RamLock([.. blocks.Select(b => b!)]); locked = held.Locked;
            say($"locked {held.Locked} {count}");
            Phase("load"); Load(0.4);
            if (witness && count > 1)
            {
                int keep = Math.Max(1, count / 4);
                Phase("witness kept, the rest freed"); Check(rewrite: false);
                for (int i = keep; i < count; i++) { blocks[i]!.Dispose(); blocks[i] = null; }
                Idle(total * 0.08); Check(rewrite: false);
                Phase("taken again beside the witness"); Take(keep, count - keep);
                int again = blocks.Skip(keep).Count(b => b!.Lock());
                locked = Math.Min(locked, keep + again); Check(rewrite: false);
            }
            else
            {
                Phase("all freed"); Check(rewrite: false);
                for (int i = 0; i < count; i++) { blocks[i]!.Dispose(); blocks[i] = null; }
                Idle(total * 0.08);
                Phase("taken again"); Take(0, count);
                locked = Math.Min(locked, blocks.Count(b => b!.Lock()));
            }
            Phase("load after letting go"); Load(0.85);
            Phase("idle before the end"); Idle(total * 0.08);
            Phase("final check"); Check(rewrite: false);
            Phase("free");
            foreach (var b in blocks) b?.Dispose();
            blocks.Clear(); held.Dispose(); held = null;
            say($"result errors={errors} blocks={count} locked={Math.Min(locked, count)} checks={checks}");
            Phase("exit");
            return 0;
        }
        finally { foreach (var b in blocks) b?.Dispose(); held?.Dispose(); }
    }

    /// <summary>A short chain of floating-point work whose result is the same every time on a sound processor.</summary>
    private static double Chain(int seed)
    {
        double x = seed;
        for (int i = 1; i < 200_000; i++) x = Math.Sqrt(x * 1.0000001 + i);
        return x;
    }

    /// <summary>The child process's entry: the arguments are seconds, bytes and whether a witness is kept. A line on its input asks it to finish.</summary>
    public static int Main(string[] args)
    {
        using var stop = new CancellationTokenSource();
        var listen = new Thread(() => { try { Console.In.ReadLine(); stop.Cancel(); } catch (Exception e) when (e is IOException or ObjectDisposedException) { } }) { IsBackground = true };
        listen.Start();
        object gate = new();
        void Say(string line) { lock (gate) { Console.Out.WriteLine(line); Console.Out.Flush(); } }
        try { return Run(int.Parse(args[1], CultureInfo.InvariantCulture), long.Parse(args[2], CultureInfo.InvariantCulture), args[3] == "1", Say, stop.Token); }
        catch (Exception e) when (e is OutOfMemoryException or AggregateException or InvalidOperationException) { Say($"fault the worker could not go on: {e.GetType().Name}: {e.Message}"); return 3; }
    }
}

/// <summary>Where a cycle runs: a process of its own, or (in unit tests) this one.</summary>
public interface IMemoryWorkerHost
{
    /// <summary>The worker's exit code; its lines go to <paramref name="line"/>. Cancelling asks it to finish and ends it if it does not.</summary>
    Task<int> RunAsync(int seconds, long bytes, bool witness, Action<string> line, CancellationToken ct);
}

/// <summary>Starts this program again as the worker. Only that child is ever ended by force.</summary>
public sealed class ProcessMemoryWorkerHost : IMemoryWorkerHost
{
    public async Task<int> RunAsync(int seconds, long bytes, bool witness, Action<string> line, CancellationToken ct)
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true };
        foreach (var a in new[] { MemoryCycleWorker.Argument, seconds.ToString(CultureInfo.InvariantCulture), bytes.ToString(CultureInfo.InvariantCulture), witness ? "1" : "0" }) start.ArgumentList.Add(a);
        using var child = new Process { StartInfo = start };
        child.OutputDataReceived += (_, e) => { if (e.Data is { } l) line(l); };
        child.Start(); child.BeginOutputReadLine();
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(seconds * 2 + 180));
        using var both = CancellationTokenSource.CreateLinkedTokenSource(ct, limit.Token);
        try { await child.WaitForExitAsync(both.Token).ConfigureAwait(false); }
        catch (OperationCanceledException)
        {
            try { child.StandardInput.WriteLine("stop"); child.StandardInput.Flush(); } catch (IOException) { }
            using var grace = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            try { await child.WaitForExitAsync(grace.Token).ConfigureAwait(false); }
            catch (OperationCanceledException) { child.Kill(); await child.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false); line("fault the worker did not finish in its time and was ended"); }
        }
        child.WaitForExit();   // the last lines of its output
        return child.ExitCode;
    }
}
