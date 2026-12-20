using System.Text.RegularExpressions;
namespace Mazesta.Core.Tuning;

/// <summary>One range of AMD's OverdriveN capabilities: the driver's own minimum, maximum, step and default (raw units: clocks in 10 kHz, voltage in mV).</summary>
public readonly record struct OdnRange(int Min, int Max, int Step, int Default);

/// <summary>
/// The P-state table of AMD's older OverdriveN interface (Polaris, the RX 580 among them) as the driver hands it over: three header ints (size, mode, level
/// count), then four ints for each DPM level (clock, voltage, enabled, control). Pure functions on that int array, so every rule is testable without a card.
/// Layout and the plateau rule are those of AMD's ADL SDK as another vendor's tool was measured to need on an RX 580 (writing only the top level's voltage left
/// the lower levels at their own higher voltage, and the card then ran one of those).
/// </summary>
public static class OdnTable
{
    public const int Header = 3, LevelInts = 4, FieldClock = 0, FieldVddc = 1, FieldEnabled = 2, FieldControl = 3;
    public const int ModeCurrent = 0, ModeDefault = 1, ModeAuto = 2, ModeManual = 3;
    public const int CapsInts = 52, CapsHeader = 2, RangeInts = 5, RngEngine = 0, RngMemory = 1, RngVddc = 2;

    public static int Field(int level, int field) => Header + LevelInts * level + field;
    public static int RawFromMhz(int mhz) => mhz * 100;
    public static int MhzFromRaw(int raw) => (raw + 50) / 100;

    /// <summary>One range out of the capabilities block (two header ints, then five per range: mode, min, max, step, default).</summary>
    public static OdnRange Range(int[] caps, int which) { int n = CapsHeader + RangeInts * which; return new(caps[n + 1], caps[n + 2], caps[n + 3], caps[n + 4]); }

    /// <summary>The highest level that has a clock, or -1 for a table with none.</summary>
    public static int Top(int[] t, int maxLevels)
    {
        for (int i = Math.Min(maxLevels, (t.Length - Header) / LevelInts) - 1; i >= 0; i--) if (t[Field(i, FieldClock)] > 0) return i;
        return -1;
    }

    public static int Snap(int raw, OdnRange r) { int step = r.Step <= 0 ? 1 : r.Step; return Math.Clamp((int)(Math.Round(raw / (double)step) * step), r.Min, r.Max); }

    /// <summary>Writes the target voltage on every level from the top down until one is already at or below it; returns how many levels were written.</summary>
    public static int ClampVoltagePlateau(int[] t, int top, int target)
    {
        if (top < 0) return 0;
        int topCell = Field(top, FieldVddc);
        if (target >= t[topCell]) { t[topCell] = target; return 1; }
        int n = 0;
        for (int i = top; i >= 0; i--) { int c = Field(i, FieldVddc); if (t[c] <= target) break; t[c] = target; n++; }
        return n;
    }

    /// <summary>A top level lowered under the ones beneath it does not lower the clock (the card runs one of those): the levels above the top are brought down to it.</summary>
    public static int ClampLadderToTop(int[] t, int top)
    {
        if (top <= 0) return 0;
        int cap = t[Field(top, FieldClock)], n = 0;
        if (cap <= 0) return 0;
        for (int i = 0; i < top; i++) { int c = Field(i, FieldClock); if (t[c] > cap) { t[c] = cap; n++; } }
        return n;
    }

    /// <summary>The engine table for these settings, from the stock table (so every apply is absolute, never stacked on the last one). The voltage offset (never above 0) is
    /// below the stock top level's voltage; the clock offset moves the top level's clock.</summary>
    public static int[] Engine(int[] stock, int top, OdnRange clock, OdnRange vddc, int coreOffsetMHz, int voltageOffsetMv)
    {
        var t = (int[])stock.Clone();
        if (top < 0) return t;
        if (coreOffsetMHz != 0) t[Field(top, FieldClock)] = Snap(stock[Field(top, FieldClock)] + RawFromMhz(coreOffsetMHz), clock);
        if (voltageOffsetMv < 0) ClampVoltagePlateau(t, top, Snap(stock[Field(top, FieldVddc)] + voltageOffsetMv, vddc));
        ClampLadderToTop(t, top);
        return t;
    }

    public static int[] Memory(int[] stock, int top, OdnRange memory, int offsetMHz)
    {
        var t = (int[])stock.Clone();
        if (top >= 0 && offsetMHz != 0) t[Field(top, FieldClock)] = Snap(stock[Field(top, FieldClock)] + RawFromMhz(offsetMHz), memory);
        return t;
    }

    /// <summary>The limits to offer from what the driver reported: offsets around the stock top level, the voltage down to the driver's own minimum.</summary>
    public static GpuTuningLimits Limits(int[] stockEngine, int engineTop, int[]? stockMemory, int memTop, OdnRange clock, OdnRange memory, OdnRange vddc)
    {
        int stockMhz = MhzFromRaw(stockEngine[Field(engineTop, FieldClock)]), stockMv = stockEngine[Field(engineTop, FieldVddc)];
        int coreMin = (clock.Min + 99) / 100 - stockMhz, coreMax = clock.Max / 100 - stockMhz;
        int memMax = stockMemory is not null && memTop >= 0 ? memory.Max / 100 - MhzFromRaw(stockMemory[Field(memTop, FieldClock)]) : 0;
        int voltMin = vddc.Max > vddc.Min && stockMv > vddc.Min ? vddc.Min - stockMv : 0;
        return new(coreMin, coreMax, 0, Math.Max(0, memMax), null, null, null, null, 0, null, null, voltMin);
    }
}

/// <summary>
/// Which Radeons may be sent OverdriveN writes. Only a card another vendor's tool was measured on (RX 580 and its 2048SP variant: PCI device 67DF / 6FDF)
/// is let through; every other Polaris, Vega or older card is shown as found and left alone, the same rule as for every other part.
/// Not yet tried on a real RX 580 by this program.
/// </summary>
public static partial class OverdriveNCards
{
    [GeneratedRegex(@"\bRX\s*580\b", RegexOptions.IgnoreCase)] private static partial Regex Rx580();
    [GeneratedRegex(@"VEN_1002&DEV_([0-9A-F]{4})", RegexOptions.IgnoreCase)] private static partial Regex Dev();

    public static bool IsVerified(string? name, string? pnp)
    {
        if (name is null || !Rx580().IsMatch(name)) return false;
        var m = Dev().Match(pnp ?? "");
        // The card's name says 580; if its PCI id is known it must be the 580's.
        return !m.Success || m.Groups[1].Value.ToUpperInvariant() is "67DF" or "6FDF";
    }
}
