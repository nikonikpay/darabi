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
