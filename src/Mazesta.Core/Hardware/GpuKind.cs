using System.Text.RegularExpressions;
namespace Mazesta.Core.Hardware;

/// <summary>
/// Whether an adapter is the processor's own graphics. Its "dedicated" memory says nothing: an AMD APU's is the share of RAM the firmware sets
/// aside (2-8 GB, up to 96 GB on Ryzen AI Max), more than the RTX 4050 next to it has, so ranking by memory put the tests on the wrong GPU of a
/// hybrid laptop. DirectX's unified-memory flag marks them; should a driver not set it, they are known by name - an AMD "Radeon ... Graphics" that
/// is not an RX or Pro card, and every Intel adapter but the Arc A/B cards.
/// </summary>
public static partial class GpuKind
{
    public static bool Integrated(string name, bool unifiedMemory)
    {
        if (unifiedMemory) return true;
        if (name.Contains("AMD", StringComparison.OrdinalIgnoreCase) || name.Contains("Radeon", StringComparison.OrdinalIgnoreCase))
            return name.Contains("Graphics", StringComparison.OrdinalIgnoreCase) && !AmdCard().IsMatch(name);
        return name.Contains("Intel", StringComparison.OrdinalIgnoreCase) && !IntelCard().IsMatch(name);
    }

    /// <summary>A card the 3-D scene starts light on: less than 4 GB of its own memory, or a generation before GeForce 10 (and AMD's HD and R5/R7/R9).
    /// A "4 GB" card reports a little under 4 GiB, so the line is at 3.5. A name not known as old is judged by its memory alone.</summary>
    public static bool Modest(string name, ulong dedicatedBytes) => dedicatedBytes < 7UL << 29 || Old().IsMatch(name.Replace("(TM)", "").Replace("(R)", ""));

    // GeForce 3-digit models (GTX 980 Ti, GT 710, 940MX, GTX 960M - not MX150, GT 1030 or RTX), the Maxwell and Kepler Titans, Quadro K/M and older, Radeon HD / R5 / R7 / R9
    [GeneratedRegex(@"GeForce\s+(?:(?:GTX|GTS|GT)\s*)?\d{3}(?!\d)|GTX\s+TITAN|Quadro\s+[KM]?\d{3,4}(?!\d)|Radeon\s+(?:HD\s*\d{4}|R[579]\b)", RegexOptions.IgnoreCase)] private static partial Regex Old();
    [GeneratedRegex(@"\b(RX|Pro|FirePro|Instinct)\b", RegexOptions.IgnoreCase)] private static partial Regex AmdCard();
    [GeneratedRegex(@"\bArc\b.*\b[AB]\d{3}", RegexOptions.IgnoreCase)] private static partial Regex IntelCard();
}
