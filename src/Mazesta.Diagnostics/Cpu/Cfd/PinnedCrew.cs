using System.Runtime.InteropServices;
namespace Mazesta.Diagnostics.Cpu.Cfd;

/// <summary>
/// The simulations' threads: one pinned to each logical processor given, in every processor group, each keeping the same share of the work
/// for the whole run (and writing its memory first, so on a machine with several memory nodes it sits in the node that thread runs on).
/// Static and pinned on purpose: work that moves between threads moves between the caches of a many-core processor. A job runs on all of
/// them at once; inside it they meet with <see cref="Meet"/>.
/// </summary>
public sealed class PinnedCrew : IDisposable
{
    private readonly (ushort Group, ulong Mask)[] _processors; private readonly Thread[] _threads;
    private readonly Barrier _go, _done; private readonly SpinBarrier _step;
    private Action<int>? _job; private Exception? _fault; private bool _closing, _closed; private int _pinned;

    public int Count => _threads.Length;
    /// <summary>How many of the threads Windows let pin to their processor.</summary>
    public int Pinned => _pinned;
    public CpuCoverage Coverage { get; } = new();

    /// <summary>Every logical processor Windows reports, core by core and group by group, so neighbouring shares run on neighbouring cores.</summary>
    public static IReadOnlyList<(ushort Group, ulong Mask)> AllProcessors()
        => [.. CpuTopology.Cores.SelectMany(c => Enumerable.Range(0, 64).Where(b => (c.Mask & 1UL << b) != 0).Select(b => (c.Group, 1UL << b)))];

    public PinnedCrew(IReadOnlyList<(ushort Group, ulong Mask)>? processors = null)
    {
        _processors = [.. processors ?? AllProcessors()];
        int n = _processors.Length;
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
        _job = job; _go.SignalAndWait(); _done.SignalAndWait();
        if (_fault is { } e) throw new InvalidOperationException("The simulation failed: " + e.Message, e);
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
        _go.Dispose(); _done.Dispose();
    }

    /// <summary>The threads' meeting after a step. It spins (a step of a small grid lasts microseconds, far less than putting a thread to
    /// sleep and waking it) but gives the processor up when another thread is waiting for it.</summary>
    private sealed class SpinBarrier(int parties)
    {
        private const int Left = 32, Phase = 64;   // the two counters 128 bytes apart, so those waiting do not slow those arriving
        private readonly int[] _s = Start(parties);
        private static int[] Start(int parties) { var s = new int[96]; s[Left] = parties; return s; }
        public void Wait()
        {
            int phase = Volatile.Read(ref _s[Phase]);
            if (Interlocked.Decrement(ref _s[Left]) == 0) { _s[Left] = parties; Volatile.Write(ref _s[Phase], phase + 1); return; }
            var spin = new SpinWait();
            while (Volatile.Read(ref _s[Phase]) == phase) spin.SpinOnce(sleep1Threshold: -1);
        }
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
