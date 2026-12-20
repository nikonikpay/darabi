using System.Runtime.InteropServices; using Mazesta.Core.Tuning; using Microsoft.Extensions.Logging;
namespace Mazesta.Hardware.Amd;

/// <summary>AMD's older ADL (atiadlxx.dll) OverdriveN calls, the interface a Polaris card (RX 580) is tuned through: ADLX opens such a card for nothing. Layouts are the ADL SDK's.</summary>
internal static unsafe class AdlOdn
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate IntPtr Alloc(int size);
    private static readonly Alloc Allocator = size => Marshal.AllocCoTaskMem(size);
    [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)] private static extern int ADL2_Main_Control_Create(Alloc alloc, int enumConnected, out IntPtr ctx);
    [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)] private static extern int ADL2_Adapter_NumberOfAdapters_Get(IntPtr ctx, out int n);
    [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)] private static extern int ADL2_Adapter_AdapterInfo_Get(IntPtr ctx, IntPtr info, int size);
    [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)] private static extern int ADL2_Adapter_Active_Get(IntPtr ctx, int index, out int active);
    [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)] private static extern int ADL2_OverdriveN_CapabilitiesX2_Get(IntPtr ctx, int adapter, IntPtr caps);
    [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)] private static extern int ADL2_OverdriveN_SystemClocksX2_Get(IntPtr ctx, int adapter, IntPtr levels);
    [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)] private static extern int ADL2_OverdriveN_SystemClocksX2_Set(IntPtr ctx, int adapter, IntPtr levels);
    [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)] private static extern int ADL2_OverdriveN_MemoryClocksX2_Get(IntPtr ctx, int adapter, IntPtr levels);
    [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)] private static extern int ADL2_OverdriveN_MemoryClocksX2_Set(IntPtr ctx, int adapter, IntPtr levels);
    [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)] private static extern int ADL2_OverdriveN_PerformanceStatus_Get(IntPtr ctx, int adapter, IntPtr status);
    [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)] private static extern int ADL2_OverdriveN_Temperature_Get(IntPtr ctx, int adapter, int type, out int milli);
    [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)] private static extern int ADL2_Overdrive5_FanSpeed_Get(IntPtr ctx, int adapter, int controller, IntPtr value);
    [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)] private static extern int ADL2_Overdrive6_CurrentPower_Get(IntPtr ctx, int adapter, int type, out int power);

    private const int InfoBytes = 1572, MaxLevels = 32, TableBytes = 8192;
    public sealed record Adapter(int Index, string Name, string Pnp, int Bus);

    public static IntPtr Context() => ADL2_Main_Control_Create(Allocator, 1, out var ctx) == 0 ? ctx : 0;

    /// <summary>The active AMD adapters, one per physical card (ADL lists a card once for every screen on it).</summary>
    public static List<Adapter> Adapters(IntPtr ctx)
    {
        var list = new List<Adapter>();
        if (ADL2_Adapter_NumberOfAdapters_Get(ctx, out int n) != 0 || n <= 0) return list;
        IntPtr buf = Zeroed(n * InfoBytes);
        try
        {
            if (ADL2_Adapter_AdapterInfo_Get(ctx, buf, n * InfoBytes) != 0) return list;
            var seen = new HashSet<int>();
            for (int i = 0; i < n; i++)
            {
                IntPtr p = buf + i * InfoBytes;
                int index = Marshal.ReadInt32(p, 4), bus = Marshal.ReadInt32(p, 264), vendor = Marshal.ReadInt32(p, 276);
                if (vendor != 0x1002 || ADL2_Adapter_Active_Get(ctx, index, out int active) != 0 || active == 0 || !seen.Add(bus)) continue;
                list.Add(new(index, Ansi(p, 280), Ansi(p, 1312), bus));
            }
        }
        finally { Marshal.FreeHGlobal(buf); }
        return list;
    }

    private static string Ansi(IntPtr p, int offset) { string s = Marshal.PtrToStringAnsi(p + offset, 256) ?? ""; int z = s.IndexOf('\0'); return (z >= 0 ? s[..z] : s).Trim(); }
    private static IntPtr Zeroed(int bytes) { IntPtr p = Marshal.AllocHGlobal(bytes); new Span<byte>((void*)p, bytes).Clear(); return p; }
    private static int[] Ints(IntPtr p, int n) { var a = new int[n]; Marshal.Copy(p, a, 0, n); return a; }

    public static int[]? Caps(IntPtr ctx, int adapter)
    {
        IntPtr b = Zeroed(4096);
        try { return ADL2_OverdriveN_CapabilitiesX2_Get(ctx, adapter, b) == 0 ? Ints(b, OdnTable.CapsInts) : null; } finally { Marshal.FreeHGlobal(b); }
    }

    public static int[]? ReadTable(IntPtr ctx, int adapter, bool engine, int mode, int levels)
    {
        IntPtr b = Zeroed(TableBytes);
        try
        {
            Marshal.WriteInt32(b, 0, 12 + 16 * levels); Marshal.WriteInt32(b, 4, mode); Marshal.WriteInt32(b, 8, levels);
            int rc = engine ? ADL2_OverdriveN_SystemClocksX2_Get(ctx, adapter, b) : ADL2_OverdriveN_MemoryClocksX2_Get(ctx, adapter, b);
            return rc == 0 ? Ints(b, OdnTable.Header + OdnTable.LevelInts * levels) : null;
        }
        finally { Marshal.FreeHGlobal(b); }
    }

    /// <summary>Writes a table in this mode; the "enabled" flag of every level is the stock table's.</summary>
    public static int WriteTable(IntPtr ctx, int adapter, bool engine, int mode, int levels, int[] values, int[] stock)
    {
        IntPtr b = Zeroed(TableBytes);
        try
        {
            Marshal.WriteInt32(b, 0, 12 + 16 * levels); Marshal.WriteInt32(b, 4, mode); Marshal.WriteInt32(b, 8, levels);
            for (int i = 0; i < levels; i++)
            {
                int f = OdnTable.Field(i, 0);
                Marshal.WriteInt32(b, f * 4, values[f]); Marshal.WriteInt32(b, (f + 1) * 4, values[f + 1]);
                Marshal.WriteInt32(b, (f + 2) * 4, stock[f + 2]); Marshal.WriteInt32(b, (f + 3) * 4, values[f + 3]);
            }
            return engine ? ADL2_OverdriveN_SystemClocksX2_Set(ctx, adapter, b) : ADL2_OverdriveN_MemoryClocksX2_Set(ctx, adapter, b);
        }
        finally { Marshal.FreeHGlobal(b); }
    }

    /// <summary>The status block: core clock and memory clock (10 kHz) at ints 0 and 1.</summary>
    public static (double CoreMHz, double MemMHz)? Status(IntPtr ctx, int adapter)
    {
        IntPtr b = Zeroed(256);
        try { if (ADL2_OverdriveN_PerformanceStatus_Get(ctx, adapter, b) != 0) return null; var a = Ints(b, 18); return (a[0] / 100.0, a[1] / 100.0); } finally { Marshal.FreeHGlobal(b); }
    }

    public static double? TemperatureC(IntPtr ctx, int adapter) => ADL2_OverdriveN_Temperature_Get(ctx, adapter, 0, out int m) == 0 && m > 0 ? m / 1000.0 : null;
    /// <summary>The current power is a Q8 number (units of 1/256 W).</summary>
    public static double? PowerW(IntPtr ctx, int adapter) => ADL2_Overdrive6_CurrentPower_Get(ctx, adapter, 0, out int p) == 0 && p > 0 ? p / 256.0 : null;
    public static double? FanPercent(IntPtr ctx, int adapter)
    {
        IntPtr b = Zeroed(64);
        try { Marshal.WriteInt32(b, 0, 20); Marshal.WriteInt32(b, 4, 1); return ADL2_Overdrive5_FanSpeed_Get(ctx, adapter, 0, b) == 0 ? Marshal.ReadInt32(b, 8) : null; } finally { Marshal.FreeHGlobal(b); }
    }
    public static int LevelsOf(int[] caps) => Math.Clamp(caps[0], 1, MaxLevels);
}

/// <summary>Opens every AMD card the OverdriveN path is verified for and the driver answers.</summary>
internal static class OverdriveNTuningDevices
{
    public static (IReadOnlyList<IGpuTuningDevice> Devices, string? Detail) Open(ILogger? log)
    {
        try
        {
            IntPtr ctx = AdlOdn.Context();
            if (ctx == 0) return ([], "ADL did not start");
            var devices = new List<IGpuTuningDevice>(); string? why = null;
            foreach (var a in AdlOdn.Adapters(ctx))
            {
                if (!OverdriveNCards.IsVerified(a.Name, a.Pnp)) { why ??= $"{a.Name}: OverdriveN is not verified for this card"; continue; }
                var d = OverdriveNTuningDevice.TryCreate(ctx, a, log, out string? reason);
                if (d is not null) devices.Add(d); else why ??= $"{a.Name}: {reason}";
            }
            return (devices, devices.Count > 0 ? null : why ?? "no AMD card for OverdriveN");
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) { return ([], e.Message); }
    }
}

/// <summary>
/// A Radeon RX 580 through ADL's OverdriveN P-state tables: the top level's clock and the voltage (written down every level above the target, as the card
/// otherwise runs a lower level's higher voltage), the memory's top clock. Every apply is built from the stock tables read at start, so settings never stack;
/// the written table is read back and a value the driver did not keep is an error. The driver drops it all on a reboot or a driver reset, and
/// <see cref="Reset"/> hands the tables back in "auto" mode. A clock cap, a power limit and the fans are not offered here.
/// </summary>
internal sealed class OverdriveNTuningDevice : IGpuTuningDevice
{
    private IntPtr _ctx; private readonly int _adapter, _levels, _engineTop, _memTop; private readonly int[] _stockEngine; private readonly int[]? _stockMemory;
    private readonly OdnRange _clock, _memory, _vddc; private readonly object _gate = new();
    public string Id { get; }
    public string Name { get; }
    public GpuTuningLimits Limits { get; }

    private OverdriveNTuningDevice(IntPtr ctx, AdlOdn.Adapter a, int levels, int[] engine, int engineTop, int[]? memory, int memTop, OdnRange clock, OdnRange mem, OdnRange vddc)
    {
        _ctx = ctx; _adapter = a.Index; _levels = levels; _stockEngine = engine; _engineTop = engineTop; _stockMemory = memory; _memTop = memTop; _clock = clock; _memory = mem; _vddc = vddc;
        Id = "amd:" + (a.Pnp.Length > 0 ? a.Pnp : a.Name); Name = a.Name; Limits = OdnTable.Limits(engine, engineTop, memory, memTop, clock, mem, vddc);
    }

    public static OverdriveNTuningDevice? TryCreate(IntPtr ctx, AdlOdn.Adapter a, ILogger? log, out string? reason)
    {
        reason = null;
        var caps = AdlOdn.Caps(ctx, a.Index);
        if (caps is null) { reason = "the driver gave no OverdriveN capabilities"; return null; }
        int levels = AdlOdn.LevelsOf(caps);
        // The factory tables are read in "default" mode now, while nothing of ours has been written, and are what every later write is built from and handed back to.
        var engine = AdlOdn.ReadTable(ctx, a.Index, true, OdnTable.ModeDefault, levels);
        if (engine is null) { reason = "the engine P-state table could not be read"; return null; }
        int top = OdnTable.Top(engine, levels);
        if (top < 0) { reason = "the engine P-state table is empty"; return null; }
        var memory = AdlOdn.ReadTable(ctx, a.Index, false, OdnTable.ModeDefault, levels);
        int memTop = memory is null ? -1 : OdnTable.Top(memory, levels);
        var dev = new OverdriveNTuningDevice(ctx, a, levels, engine, top, memTop < 0 ? null : memory, memTop, OdnTable.Range(caps, OdnTable.RngEngine), OdnTable.Range(caps, OdnTable.RngMemory), OdnTable.Range(caps, OdnTable.RngVddc));
        log?.LogInformation("GPU tuning (OverdriveN): {Name} {Id} limits {Limits}", dev.Name, dev.Id, dev.Limits);
        return dev;
    }

    public GpuTelemetry ReadTelemetry()
    {
        lock (_gate)
        {
            var s = AdlOdn.Status(_ctx, _adapter);
            return new(DateTimeOffset.UtcNow, s?.CoreMHz, s?.MemMHz, AdlOdn.TemperatureC(_ctx, _adapter), AdlOdn.PowerW(_ctx, _adapter), AdlOdn.FanPercent(_ctx, _adapter));
        }
    }

    public GpuTuningSettings ReadCurrent()
    {
        lock (_gate)
        {
            var e = AdlOdn.ReadTable(_ctx, _adapter, true, OdnTable.ModeCurrent, _levels);
            var m = _stockMemory is null ? null : AdlOdn.ReadTable(_ctx, _adapter, false, OdnTable.ModeCurrent, _levels);
            int core = e is null ? 0 : OdnTable.MhzFromRaw(e[OdnTable.Field(_engineTop, 0)]) - OdnTable.MhzFromRaw(_stockEngine[OdnTable.Field(_engineTop, 0)]);
            int volt = e is null ? 0 : Math.Min(0, e[OdnTable.Field(_engineTop, 1)] - _stockEngine[OdnTable.Field(_engineTop, 1)]);
            int mem = m is null || _stockMemory is null ? 0 : OdnTable.MhzFromRaw(m[OdnTable.Field(_memTop, 0)]) - OdnTable.MhzFromRaw(_stockMemory[OdnTable.Field(_memTop, 0)]);
            return new(core, mem, null, null, null, volt);
        }
    }

    public TuningApplyResult Apply(GpuTuningSettings s)
    {
        lock (_gate)
        {
            var steps = new List<TuningStepResult>();
            if (s.MaxClockMHz is not null) steps.Add(new("Tuning_MaxClock", false, "not offered for this card", Unsupported: true));
            if (s.PowerLimitW is not null) steps.Add(new("Tuning_PowerLimit", false, "not offered for this card", Unsupported: true));
            if (s.FanPercent is not null) steps.Add(new("Tuning_Fan", false, "not offered for this card", Unsupported: true));
            var (rc, err) = Write(true, OdnTable.Engine(_stockEngine, _engineTop, _clock, _vddc, s.CoreOffsetMHz, s.VoltageOffsetMv));
            string? text = rc != 0 ? $"ADL {rc}" : err;
            steps.Add(new("Tuning_CoreOffset", text is null, text));
            steps.Add(new("Tuning_Voltage", text is null, text));
            if (_stockMemory is not null)
            {
                var (mrc, merr) = Write(false, OdnTable.Memory(_stockMemory, _memTop, _memory, s.MemoryOffsetMHz));
                string? mtext = mrc != 0 ? $"ADL {mrc}" : merr;
                steps.Add(new("Tuning_MemoryOffset", mtext is null, mtext));
            }
            else if (s.MemoryOffsetMHz != 0) steps.Add(new("Tuning_MemoryOffset", false, "this card's memory table is not offered", Unsupported: true));
            return new(steps);
        }
    }

    /// <summary>Writes a table in manual mode and reads the top level back: a clock or voltage the driver did not keep is reported, not assumed.</summary>
    private (int Rc, string? Error) Write(bool engine, int[] table)
    {
        int rc = AdlOdn.WriteTable(_ctx, _adapter, engine, OdnTable.ModeManual, _levels, table, engine ? _stockEngine : _stockMemory!);
        if (rc != 0) return (rc, null);
        var back = AdlOdn.ReadTable(_ctx, _adapter, engine, OdnTable.ModeCurrent, _levels);
        int top = engine ? _engineTop : _memTop;
        if (back is null) return (0, "the table could not be read back");
        bool kept = back[OdnTable.Field(top, 0)] == table[OdnTable.Field(top, 0)] && (!engine || back[OdnTable.Field(top, 1)] == table[OdnTable.Field(top, 1)]);
        return (0, kept ? null : "the driver did not keep the value written");
    }

    /// <summary>Both tables back in the driver's automatic mode, with the factory values; read back to be sure.</summary>
    public TuningApplyResult Reset()
    {
        lock (_gate)
        {
            var steps = new List<TuningStepResult>();
            int rc = AdlOdn.WriteTable(_ctx, _adapter, true, OdnTable.ModeAuto, _levels, _stockEngine, _stockEngine);
            var back = rc == 0 ? AdlOdn.ReadTable(_ctx, _adapter, true, OdnTable.ModeCurrent, _levels) : null;
            bool same = back is not null && back[OdnTable.Field(_engineTop, 0)] == _stockEngine[OdnTable.Field(_engineTop, 0)] && back[OdnTable.Field(_engineTop, 1)] == _stockEngine[OdnTable.Field(_engineTop, 1)];
            steps.Add(new("Tuning_CoreOffset", rc == 0 && same, rc != 0 ? $"ADL {rc}" : same ? null : "the card did not return to its factory table"));
            if (_stockMemory is not null)
            {
                int mrc = AdlOdn.WriteTable(_ctx, _adapter, false, OdnTable.ModeAuto, _levels, _stockMemory, _stockMemory);
                steps.Add(new("Tuning_MemoryOffset", mrc == 0, mrc == 0 ? null : $"ADL {mrc}"));
            }
            return new(steps);
        }
    }

    /// <summary>After a driver reset (a crash under load) the context may be dead: a fresh one is made.</summary>
    public void Refresh() { lock (_gate) { var c = AdlOdn.Context(); if (c != 0) _ctx = c; } }
}
