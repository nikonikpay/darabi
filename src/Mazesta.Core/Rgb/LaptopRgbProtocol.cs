using System.Buffers.Binary; using System.Text;
namespace Mazesta.Core.Rgb;

/// <summary>
/// The ASUS TUF laptop keyboard colour, set through the BIOS' own ACPI interface (the "ATKACPI" device of ASUS' driver) instead of any USB report. The two device ids and the argument
/// layout are the Linux kernel's asus-wmi driver (<c>ASUS_WMI_DEVID_TUF_RGB_MODE</c> 0x00100056, <c>..._MODE2</c> 0x0010005A, method DEVS: arg0 = command | mode &lt;&lt; 8 | red &lt;&lt; 16 | green &lt;&lt; 24,
/// arg1 = blue | speed &lt;&lt; 8; command 0xB3 sets, 0xB4 would also save to the BIOS and is never used). The Windows framing (method name, length, device id, arguments, sent with IOCTL 0x0022240C)
/// is what a shipping lighting program (Phoenix Guardian 2.6) sends. One colour for the whole keyboard; not yet tried on a real laptop here.
/// </summary>
public static class AsusTufAcpi
{
    public const uint DeviceMode = 0x00100056, DeviceMode2 = 0x0010005A, Ioctl = 0x0022240C;
    public const byte Set = 0xB3, SpeedNormal = 0xEB, ModeStatic = 0;

    /// <summary>The question "is this device there?" (method DSTS, one argument that is 0).</summary>
    public static byte[] Query(uint device) => Frame("DSTS", device, 0, 0, 8);

    /// <summary>A static colour for the whole keyboard, not saved to the BIOS.</summary>
    public static byte[] SetColor(uint device, byte r, byte g, byte b) => Frame("DEVS", device, Set | (uint)ModeStatic << 8 | (uint)r << 16 | (uint)g << 24, b | (uint)SpeedNormal << 8, 12);

    private static byte[] Frame(string method, uint device, uint arg0, uint arg1, int argBytes)
    {
        var f = new byte[8 + argBytes]; Encoding.ASCII.GetBytes(method).CopyTo(f, 0);
        BinaryPrimitives.WriteInt32LittleEndian(f.AsSpan(4), argBytes); BinaryPrimitives.WriteUInt32LittleEndian(f.AsSpan(8), device);
        if (argBytes >= 12) { BinaryPrimitives.WriteUInt32LittleEndian(f.AsSpan(12), arg0); BinaryPrimitives.WriteUInt32LittleEndian(f.AsSpan(16), arg1); }
        return f;
    }

    /// <summary>Whether the answer to <see cref="Query"/> says the device exists (the kernel's "presence" bit, 0x00010000, with nothing else above it but the two flags a TUF sets).</summary>
    public static bool Present(uint answer) => (answer & 0xFFFF0000u) is 0x10000u or 0x30000u or 0x50000u or 0x70000u;

    /// <summary>The answer to a colour write: 1 when the BIOS took it.</summary>
    public static bool Took(uint answer) => answer == 1;
}

/// <summary>
/// The four-zone keyboards of ASUS ROG laptops (USB 0B05, the HID collection with usage page 0xFF31 and usage 0x79, 64-byte feature reports with id 0x5D). The keyboard says itself what it is
/// (<see cref="Questions"/>, <see cref="FourZoneReply"/>): only one that answers "four zones" is driven this way, whatever its model. A per-key program writing to it leaves half of it dark, as the
/// last packet of a per-key frame is read as this one's whole zone map. The report layouts are the protocol as g-helper uses it (facts only, none of its code); verified on a ROG Strix G713RW
/// (direct colours, static, breathing, colour cycle, rainbow and flashing).
/// </summary>
public static class AsusFourZone
{
    public const ushort Vid = 0x0B05, UsagePage = 0xFF31, Usage = 0x0079;
    public const int ReportSize = 64, Zones = 4, LightbarLeds = 6;
    private const byte Id = 0x5D;
    /// <summary>The keyboard's own effects (the mode byte of <see cref="Mode"/>).</summary>
    public const byte Static = 0, Breathing = 1, Cycle = 2, Rainbow = 3, Flashing = 0x0A;
    public const byte SpeedSlow = 0xE1, SpeedNormal = 0xEB, SpeedFast = 0xF5;

    public static bool IsCollection(ushort usagePage, ushort usage, int featureLength) => usagePage == UsagePage && usage == Usage && featureLength == ReportSize;

    /// <summary>The reports that ask the keyboard what it is, in order; its answer is then read as a feature report.</summary>
    public static IReadOnlyList<byte[]> Questions() => [Report(0xB9), Report("ASUS Tech.Inc."u8), Report(0x05, 0x20, 0x31, 0x00, 0x20)];

    /// <summary>Whether the answer says "four zones" (byte 9 is 2; 3 is a colour for every key, 4 one zone), and if so whether there is a light bar (bit 1 of byte 13). Null for any other answer.</summary>
    public static bool? FourZoneReply(ReadOnlySpan<byte> reply) => reply.Length > 13 && reply[0] == Id && reply[1] == 0x05 && reply[2] == 0x20 && reply[3] == 0x31 && reply[9] == 0x02 ? (reply[13] & 0x02) != 0 : null;

    /// <summary>Sent once before colours given by the program (not before every frame).</summary>
    public static byte[] Direct() => Report(0xBC, 0x01);

    /// <summary>The keyboard's backlight at its highest step: a keyboard whose backlight is off shows no colour.</summary>
    public static byte[] FullBrightness() => Report(0xBA, 0xC5, 0xC4, 0x03);

    /// <summary>One frame of colours (red, green, blue): four keyboard zones left to right, then the light bar's six LEDs left to right (the keyboard takes the bar's right to left); what is not given is dark.</summary>
    public static byte[] Frame(ReadOnlySpan<byte> keys, ReadOnlySpan<byte> bar)
    {
        var r = Report(0xBC, 0x00, 0x01, 0x04);
        keys[..Math.Min(keys.Length, 3 * Zones)].CopyTo(r.AsSpan(9));
        const int barAt = 9 + 3 * 6;   // two places between the keyboard and the bar light nothing
        for (int i = 0; i < LightbarLeds && i * 3 + 3 <= bar.Length; i++) bar.Slice(i * 3, 3).CopyTo(r.AsSpan(barAt + (LightbarLeds - 1 - i) * 3));
        return r;
    }

    /// <summary>One of the keyboard's own effects with its colour and speed; it shows after <see cref="Set"/> and <see cref="Apply"/>.</summary>
    public static byte[] Mode(byte mode, byte r, byte g, byte b, byte speed) => Report(0xB3, 0x00, mode, r, g, b, speed);
    public static byte[] Set() => Report(0xB5);
    public static byte[] Apply() => Report(0xB4);

    private static byte[] Report(params ReadOnlySpan<byte> body) { var r = new byte[ReportSize]; r[0] = Id; body.CopyTo(r.AsSpan(1)); return r; }
}

/// <summary>
/// The four-zone keyboards of Lenovo Legion and LOQ laptops (ITE controller, USB 048D): a 33-byte HID feature report, id 0xCC, on the collection with usage page 0xFF89 and usage 0xCC.
/// Layout (two open-source programs agree, L5P-Keyboard-RGB and Phoenix Guardian): CC 16, effect (1 static), speed (1..4), brightness (1..2), then the red, green and blue of zone 1 to 4 from byte 5.
/// The product ids are the lists of both programs. The 192-byte and 960-byte reports of newer models (per-key "Spectrum") are not documented in any source read and are not used.
/// Not yet tried on a real laptop here.
/// </summary>
public static class LegionFourZone
{
    public const ushort Vid = 0x048D, UsagePage = 0xFF89, Usage = 0x00CC;
    public const int ReportSize = 33, Zones = 4;
    private static readonly ushort[] Pids = [0xC955, 0xC965, 0xC975, 0xC983, 0xC984, 0xC985, 0xC986, 0xC993, 0xC994, 0xC995];

    public static bool Matches(ushort vid, ushort pid) => vid == Vid && Pids.Contains(pid);

    /// <summary>The one HID collection of the controller that takes the lighting report (any other, with its own usage or length, is never written to).</summary>
    public static bool IsCollection(ushort usagePage, ushort usage, int featureLength) => usagePage == UsagePage && usage == Usage && featureLength == ReportSize;

    /// <summary>A Lenovo that calls itself Legion or LOQ.</summary>
    public static bool IsLegion(string? manufacturer, string? model) => (manufacturer ?? "").Trim().Equals("LENOVO", StringComparison.OrdinalIgnoreCase) && (LampArrayAdmission.Has(model ?? "", "Legion") || LampArrayAdmission.Has(model ?? "", "LOQ"));

    /// <summary>The report that gives the four zones these colours (red, green, blue for each, 12 bytes; fewer leaves the rest dark): static, slowest speed, full brightness.</summary>
    public static byte[] Report(ReadOnlySpan<byte> rgb)
    {
        var r = new byte[ReportSize]; r[0] = 0xCC; r[1] = 0x16; r[2] = 0x01; r[3] = 0x01; r[4] = 0x02;
        rgb[..Math.Min(rgb.Length, 3 * Zones)].CopyTo(r.AsSpan(5)); return r;
    }
}
