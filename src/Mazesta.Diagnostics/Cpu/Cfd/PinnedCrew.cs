using System.Runtime.InteropServices;
namespace Mazesta.Diagnostics.Cpu.Cfd;

/// <summary>
/// The simulations' threads: one pinned to each logical processor given (by default one of each physical core, in every processor group),
/// each keeping the same share of the work
/// for the whole run (and writing its memory first, so on a machine with several memory nodes it sits in the node that thread runs on).
/// Pinned, and each on its own share first: work that moves between threads moves between the caches of a many-core processor. In a pass
/// (<see cref="Each"/>) a thread done with its share takes what is left of its neighbours', so one slowed by another program on its core
/// does not hold up all the rest. A job runs on all of them at once; inside it they meet with <see cref="Meet"/>.
/// </summary>
public sealed class PinnedCrew : IDisposable
{
    private readonly (ushort Group, ulong Mask)[] _processors; private readonly Thread[] _threads;
    private readonly Barrier _go, _done; private readonly SpinBarrier _step;
    private Action<int>? _job; private Exception? _fault; private bool _closing, _closed; private int _pinned;
    // Cursors 128 bytes apart. A share is taken in 32 pieces: at the end of a pass the others wait no longer than the last one lasts.
    // Two sets of them, used by turns: each thread clears its own cursor of the set not in use, so no one thread ever clears them all
    // (on a many-threaded processor that kept the rest waiting after every pass).
    private const int Apart = 32, Pieces = 32;
    private readonly int[] _taken, _passes;
    [ThreadStatic] private static int _me;

    public int Count => _threads.Length;
    /// <summary>How many of the threads Windows let pin to their processor.</summary>
    public int Pinned => _pinned;
    public CpuCoverage Coverage { get; } = new();

    /// <summary>For tools/CfdMeasure only (the app never sets it): crews made while this is true run with denormal numbers flushed to zero
    /// (docs/cpu-bench-runs/13900K-denormals.md).</summary>
    internal static bool FlushDenormals;
    private readonly bool _flush;
    [DllImport("ucrtbase.dll", CallingConvention = CallingConvention.Cdecl)] private static extern int _controlfp_s(out uint current, uint value, uint mask);

    /// <summary>Every logical processor Windows reports, core by core and group by group, so neighbouring shares run on neighbouring cores.</summary>
    public static IReadOnlyList<(ushort Group, ulong Mask)> AllProcessors()
        => [.. CpuTopology.Cores.SelectMany(c => Enumerable.Range(0, 64).Where(b => (c.Mask & 1UL << b) != 0).Select(b => (c.Group, 1UL << b)))];

    /// <summary>The first logical processor of every physical core, in every group: how many simulation programs run, since the cores'
    /// second threads add little to this kind of work and, left free, take the other programs.</summary>
    public static IReadOnlyList<(ushort Group, ulong Mask)> OnePerCore() => [.. CpuTopology.Cores.Select(c => (c.Group, c.FirstThreadMask))];

    /// <param name="flush">Denormal numbers count as zero in these threads: they cost some cores several times what others pay for them.</param>
    public PinnedCrew(IReadOnlyList<(ushort Group, ulong Mask)>? processors = null, bool flush = false)
    {
        _flush = flush || FlushDenormals; _processors = [.. processors ?? OnePerCore()];
        int n = _processors.Length;
        _taken = new int[2 * n * Apart]; _passes = new int[n * Apart];
        _go = new Barrier(n + 1); _done = new Barrier(n + 1); _step = new SpinBarrier(n);
        _threads = new Thread[n];
        for (int i = 0; i < n; i++)
        {
            int worker = i;
            _threads[i] = new Thread(() => Work(worker), 256 * 1024) { IsBackground = true, Name = $"Mazesta CFD {worker}" };
            _threads[i].Start();
        }
    }

    private void Work(int worker)
    {
        _me = worker;
        if (_flush) _ = _controlfp_s(out _, 0x01000000 /* _DN_FLUSH */, 0x03000000 /* _MCW_DN */);
        if (CpuTopology.Pin(_processors[worker].Group, _processors[worker].Mask)) Interlocked.Increment(ref _pinned);
        while (true)
        {
            _go.SignalAndWait();
            if (_closing) return;
            try { _job!(worker); }
            catch (Exception e) { Interlocked.CompareExchange(ref _fault, e, null); }
            _done.SignalAndWait();
        }
    }

    /// <summary>Runs <paramref name="job"/> on every thread, each given its number, and returns when all are done.</summary>
    public void Run(Action<int> job)
    {
        _job = job; System.Array.Clear(_taken); System.Array.Clear(_passes); _go.SignalAndWait(); _done.SignalAndWait();
        if (_fault is { } e) throw new InvalidOperationException("The simulation failed: " + e.Message, e);
    }

    /// <summary>One pass over <paramref name="items"/> things, called by every thread and followed by <see cref="Meet"/> (or by the job's
    /// end): each does its own share in pieces, then pieces other threads have not reached, nearest first. Every thing is done exactly
    /// once; which thread does it must not matter to the result.</summary>
    public void Each(int worker, int items, Action<int, int> range)
    {
        int set = _passes[worker * Apart]++ & 1, first = set * Count * Apart;
        for (int k = 0; k < Count; k++)
        {
            int of = worker + k < Count ? worker + k : worker + k - Count;
            var (from, to) = Share(of, items); int piece = Math.Max(1, (to - from + Pieces - 1) / Pieces);
            ref int cursor = ref _taken[first + of * Apart];
            while (Volatile.Read(ref cursor) < to - from)
            {
                int at = Interlocked.Add(ref cursor, piece) - piece;
                if (at >= to - from) break;
                range(from + at, Math.Min(to, from + at + piece));
            }
        }
        // Ready for the next pass: no thread reads this cursor again until all have met after this one.
        _taken[(set ^ 1) * Count * Apart + worker * Apart] = 0;
    }

    /// <summary>Called by every thread inside a job: none goes on until all have arrived.</summary>
    public void Meet() => _step.Wait(_me);

    /// <summary>The worker's share [From, To) of <paramref name="items"/> things.</summary>
    public (int From, int To) Share(int worker, int items) => ((int)((long)items * worker / Count), (int)((long)items * (worker + 1) / Count));

    public void Dispose()
    {
        if (_closed) return;
        _closed = _closing = true; _go.SignalAndWait();
        foreach (var t in _threads) t.Join();
        _go.Dispose(); _done.Dispose(); _step.Dispose();
    }

    /// <summary>The threads' meeting after a step. A thread spins a short while (a pass of a small grid lasts microseconds, and waking a
    /// sleeping thread costs more: measured on 32 threads, a tenth of the spins left the processor 2-5 points less busy and the small
    /// cases up to 3 % slower) and then sleeps until the last one arrives. It never hands its processor over by yielding: Windows then
    /// gives any other ready thread a whole time slice, and every thread waits for it - measured, one busy background program slowed a
    /// 32-thread run to a sixteenth. A sleeping thread that is woken is let back on its processor at once.</summary>
    private sealed class SpinBarrier : IDisposable
    {
        private const int Phase = 0, Root = 32, Group = 64, Line = 32;   // counters 128 bytes apart, so those waiting do not slow those arriving
        private const int Fan = 16, Spins = 4000;
        private readonly int[] _s; private readonly int _parties, _groups;
        private readonly ManualResetEventSlim[] _gate = [new(false, 1), new(false, 1)];
        public SpinBarrier(int parties)
        {
            _parties = parties; _groups = (parties + Fan - 1) / Fan; _s = new int[Group + _groups * Line + Line];
            _s[Root] = _groups; for (int g = 0; g < _groups; g++) _s[Group + g * Line] = Size(g);
        }
        private int Size(int group) => Math.Min(Fan, _parties - group * Fan);
        public void Wait(int worker)
        {
            int phase = Volatile.Read(ref _s[Phase]), group = worker / Fan;
            // The last of a group counts for it at the root, so a hundred threads do not all queue for one counter across the processor.
            if (Interlocked.Decrement(ref _s[Group + group * Line]) == 0)
            {
                _s[Group + group * Line] = Size(group);   // its threads come again only after the phase has moved on
                if (Interlocked.Decrement(ref _s[Root]) == 0)
                {
                    _s[Root] = _groups; _gate[(phase + 1) & 1].Reset(); Volatile.Write(ref _s[Phase], phase + 1); _gate[phase & 1].Set();
                    return;
                }
            }
            for (int i = 0; i < Spins; i++) { if (Volatile.Read(ref _s[Phase]) != phase) return; Thread.SpinWait(20); }
            _gate[phase & 1].Wait();
        }
        public void Dispose() { _gate[0].Dispose(); _gate[1].Dispose(); }
    }
}

/// <summary>Pages Windows hands out untouched: each lands in the memory node of the thread that writes it first.</summary>
internal static unsafe class FreshMemory
{
    public static void* Allocate(nint bytes)
    {
        var p = VirtualAlloc(null, bytes, 0x3000 /* MEM_COMMIT | MEM_RESERVE */, 0x04 /* PAGE_READWRITE */);
        return p != null ? p : throw new OutOfMemoryException($"Windows would not give {bytes >> 20} MB for the simulation (error {Marshal.GetLastPInvokeError()}).");
    }
    public static void Free(void* p) { if (p != null) VirtualFree(p, 0, 0x8000 /* MEM_RELEASE */); }
    [DllImport("kernel32.dll", SetLastError = true)] private static extern void* VirtualAlloc(void* address, nint size, uint type, uint protect);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern int VirtualFree(void* address, nint size, uint type);
}
