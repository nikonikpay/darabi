using System.Globalization;
namespace Mazesta.Core.Rgb;

public enum LampFamily { Lenovo, Asus }

/// <summary>
/// Which laptop keyboards the app drives through Windows' own lighting standard (Dynamic Lighting, a HID "LampArray"), decided from what Windows and the BIOS report and
/// nothing the user names: the keyboard's USB ids and the machine's maker and model text. Anything else is shown as found and is sent nothing. The families are the ones a
/// shipping lighting program (Phoenix Guardian 2.6) also admits: Lenovo Legion and LOQ (ITE 048D:C193, C195, C615, C693) and ASUS ROG and TUF (0B05). Not yet seen on a real laptop here.
/// </summary>
public static class LampArrayAdmission
{
    private static readonly ushort[] LenovoPids = [0xC193, 0xC195, 0xC615, 0xC693];

    /// <summary>The USB ids in a Windows HID device path (<c>\\?\HID#VID_048D&amp;PID_C195&amp;MI_00#...</c>), or null for a path that is not a USB HID's.</summary>
    public static (ushort Vid, ushort Pid)? ParseIds(string? deviceId)
    {
        if (deviceId is null || !deviceId.StartsWith(@"\\?\HID#", StringComparison.OrdinalIgnoreCase)) return null;
        int end = deviceId.IndexOf('#', 8); if (end < 0) return null;
        var parts = deviceId[8..end].ToUpperInvariant().Split('&');
        if (parts.Length < 2 || parts[0].Length != 8 || parts[1].Length != 8 || !parts[0].StartsWith("VID_") || !parts[1].StartsWith("PID_")) return null;
        var hex = NumberStyles.AllowHexSpecifier;
        return ushort.TryParse(parts[0].AsSpan(4), hex, null, out var vid) && ushort.TryParse(parts[1].AsSpan(4), hex, null, out var pid) ? (vid, pid) : null;
    }

    /// <summary>The family of a LampArray whose device path is <paramref name="deviceId"/> on a machine made by <paramref name="manufacturer"/> that calls itself <paramref name="model"/> (product, family and version text joined), or null when it is not one the app drives.</summary>
    public static LampFamily? Match(string? deviceId, string? manufacturer, string? model)
    {
        if (ParseIds(deviceId) is not { } id) return null;
        string maker = (manufacturer ?? "").Trim(), text = model ?? "";
        if (id.Vid == 0x048D && LenovoPids.Contains(id.Pid) && maker.Equals("LENOVO", StringComparison.OrdinalIgnoreCase) && (Has(text, "Legion") || Has(text, "LOQ"))) return LampFamily.Lenovo;
        bool asus = maker.StartsWith("ASUSTEK", StringComparison.OrdinalIgnoreCase) || maker.Equals("ASUS", StringComparison.OrdinalIgnoreCase);
        if (id.Vid == 0x0B05 && asus && (Has(text, "ROG") || Has(text, "TUF"))) return LampFamily.Asus;
        return null;
    }

    internal static bool Has(string text, string word) => text.Split([' ', '_', '-', '(', ')'], StringSplitOptions.RemoveEmptyEntries).Any(t => t.Equals(word, StringComparison.OrdinalIgnoreCase));

    /// <summary>A keyboard that lights every key by itself: many lamps, and almost every letter key has one. Otherwise the lamps are zones and are drawn as a strip.</summary>
    public static bool PerKey(int lamps, int letterKeysWithALamp) => lamps >= 50 && letterKeysWithALamp >= 24;

    /// <summary>The time between two colour updates: 30 a second at most, and never faster than the keyboard says it can take.</summary>
    public static int PeriodMs(double minUpdateMs) => Math.Max(34, (int)Math.Ceiling(minUpdateMs));
}
