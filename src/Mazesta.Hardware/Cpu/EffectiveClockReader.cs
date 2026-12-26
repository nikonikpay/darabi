using System.Globalization; using System.Runtime.InteropServices;
namespace Mazesta.Hardware.Cpu;

/// <summary>
/// The effective clock of every core from Windows' own counters: a logical processor's nominal clock times its "% Processor Utility", the work it did since the
/// last read against its nominal clock (the processor's own cycle counters, idle time counted as no work, above 100 % in boost). No driver is needed. The counters are asked for by their
/// English names, so a localized Windows has them too.
/// </summary>
internal sealed class EffectiveClockReader : IDisposable
{
    private readonly IntPtr _query, _utility, _nominal; private bool _primed;

    private EffectiveClockReader(IntPtr query, IntPtr utility, IntPtr nominal) { _query = query; _utility = utility; _nominal = nominal; }

    /// <summary>Null when this Windows does not have the counters.</summary>
    public static EffectiveClockReader? Open()
    {
        if (PdhOpenQuery(null, 0, out var q) != 0) return null;
        if (PdhAddEnglishCounter(q, @"\Processor Information(*)\% Processor Utility", 0, out var u) == 0 && PdhAddEnglishCounter(q, @"\Processor Information(*)\Processor Frequency", 0, out var n) == 0) return new(q, u, n);
        _ = PdhCloseQuery(q); return null;
    }

    /// <summary>MHz of each logical processor (group, number) since the last read; empty on the first read, which only starts the counters.</summary>
    public IReadOnlyDictionary<(int Group, int Number), double> Read()
    {
        var clocks = new Dictionary<(int, int), double>();
        if (PdhCollectQueryData(_query) != 0) return clocks;
        if (!_primed) { _primed = true; return clocks; }
        var nominal = Values(_nominal);
        foreach (var (cpu, percent) in Values(_utility)) if (nominal.TryGetValue(cpu, out var mhz)) clocks[cpu] = mhz * percent / 100;
        return clocks;
    }

    private static Dictionary<(int, int), double> Values(IntPtr counter)
    {
        var values = new Dictionary<(int, int), double>(); uint size = 0;
        if (PdhGetFormattedCounterArray(counter, Format, ref size, out _, IntPtr.Zero) != MoreData || size == 0) return values;
        var buffer = Marshal.AllocHGlobal((int)size);
        try
        {
            if (PdhGetFormattedCounterArray(counter, Format, ref size, out uint count, buffer) != 0) return values;
            for (int i = 0; i < count; i++)
            {
                // PDH_FMT_COUNTERVALUE_ITEM: name (pointer), CStatus (4 + 4 padding), value (double). "0,3" is processor 3 of group 0; "0,_Total" and "_Total" are not a core.
                var p = buffer + i * 24;
                if (Marshal.ReadInt32(p, 8) is not (0 or 1) || Marshal.PtrToStringUni(Marshal.ReadIntPtr(p))?.Split(',') is not [var g, var n]) continue;
                if (int.TryParse(g, NumberStyles.None, CultureInfo.InvariantCulture, out int group) && int.TryParse(n, NumberStyles.None, CultureInfo.InvariantCulture, out int number)) values[(group, number)] = BitConverter.Int64BitsToDouble(Marshal.ReadInt64(p, 16));
            }
            return values;
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    public void Dispose() => _ = PdhCloseQuery(_query);

    private const uint Format = 0x200 | 0x8000 /* double, not capped at 100 */, MoreData = 0x800007D2;
    [DllImport("pdh.dll", CharSet = CharSet.Unicode, EntryPoint = "PdhOpenQueryW")] private static extern uint PdhOpenQuery(string? source, nint user, out IntPtr query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode, EntryPoint = "PdhAddEnglishCounterW")] private static extern uint PdhAddEnglishCounter(IntPtr query, string path, nint user, out IntPtr counter);
    [DllImport("pdh.dll")] private static extern uint PdhCollectQueryData(IntPtr query);
    [DllImport("pdh.dll", EntryPoint = "PdhGetFormattedCounterArrayW")] private static extern uint PdhGetFormattedCounterArray(IntPtr counter, uint format, ref uint size, out uint count, IntPtr buffer);
    [DllImport("pdh.dll")] private static extern uint PdhCloseQuery(IntPtr query);
}
