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
    private const int Apart = 16, Pieces = 32;
    private readonly int[] _taken;

    public int Count => _threads.Length;
    /// <summary>How many of the threads Windows let pin to their processor.</summary>
    public int Pinned => _pinned;
    public CpuCoverage Coverage { get; } = new();

    /// <summary>Every logical processor Windows reports, core by core and group by group, so neighbouring shares run on neighbouring cores.</summary>
    public static IReadOnlyList<(ushort Group, ulong Mask)> AllProcessors()
        => [.. CpuTopology.Cores.SelectMany(c => Enumerable.Range(0, 64).Where(b => (c.Mask & 1UL << b) != 0).Select(b => (c.Group, 1UL << b)))];

    /// <summary>The first logical processor of every physical core, in every group: how many simulation programs run, since the cores'
    /// second threads add little to this kind of work and, left free, take the other programs.</summary>
    public static IReadOnlyList<(ushort Group, ulong Mask)> OnePerCore() => [.. CpuTopology.Cores.Select(c => (c.Group, c.FirstThreadMask))];

    public PinnedCrew(IReadOnlyList<(ushort Group, ulong Mask)>? processors = null)
    {
        _processors = [.. processors ?? OnePerCore()];
        int n = _processors.Length;
        _taken = new int[n * Apart];
        _go = new Barrier(n + 1); _done = new Barrier(n + 1); _step = new SpinBarrier(n, () => System.Array.Clear(_taken));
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
        _job = job; System.Array.Clear(_taken); _go.SignalAndWait(); _done.SignalAndWait();
        if (_fault is { } e) throw new InvalidOperationException("The simulation failed: " + e.Message, e);
    }

    /// <summary>One pass over <paramref name="items"/> things, called by every thread and followed by <see cref="Meet"/>: each does its
    /// own share in pieces, then pieces other threads have not reached, nearest first. Every thing is done exactly once; which thread does
    /// it must not matter to the result.</summary>
    public void Each(int worker, int items, Action<int, int> range)
    {
        for (int k = 0; k < Count; k++)
        {
            int of = worker + k < Count ? worker + k : worker + k - Count;
            var (from, to) = Share(of, items); int piece = Math.Max(1, (to - from + Pieces - 1) / Pieces);
            while (Volatile.Read(ref _taken[of * Apart]) < to - from)
            {
                int at = Interlocked.Add(ref _taken[of * Apart], piece) - piece;
                if (at >= to - from) break;
                range(from + at, Math.Min(to, from + at + piece));
            }
        }
    }

    /// <summary>Called by every thread inside a job: none goes on until all have arrived.</summary>
    public void Meet() => _step.Wait();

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
    private sealed class SpinBarrier(int parties, Action complete) : IDisposable
    {
        private const int Left = 32, Phase = 64;   // the two counters 128 bytes apart, so those waiting do not slow those arriving
        private const int Spins = 4000;
        private readonly int[] _s = Start(parties);
        private readonly ManualResetEventSlim[] _gate = [new(false, 1), new(false, 1)];
        private static int[] Start(int parties) { var s = new int[96]; s[Left] = parties; return s; }
        public void Wait()
        {
            int phase = Volatile.Read(ref _s[Phase]);
            if (Interlocked.Decrement(ref _s[Left]) == 0)
            {
                complete(); _s[Left] = parties; _gate[(phase + 1) & 1].Reset(); Volatile.Write(ref _s[Phase], phase + 1); _gate[phase & 1].Set();
                return;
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
