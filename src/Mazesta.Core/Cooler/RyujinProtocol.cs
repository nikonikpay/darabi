using System.Buffers.Binary; using System.Text;
namespace Mazesta.Core.Cooler;

/// <summary>How an ASUS ROG cooler screen takes a picture: a generation of the Ryujin, or the Strix LC III LCD. <see cref="None"/>: found, but no published way to
/// put one on it, so it is sent nothing.</summary>
public enum RyujinScreen { None, Second, Third, Strix }

/// <summary>One Ryujin model by its USB product id. <see cref="Firmware"/> is how its version has to start before anything is written to it.</summary>
public sealed record RyujinModel(int ProductId, string Name, RyujinScreen Screen, string Firmware = "")
{
    /// <summary>The place on the cooler this app writes to. The third generation has sixteen for each kind of file, of which Armoury Crate uses the first ten, and
    /// the Strix says it has thirty-two; the second is only known to work with the place Armoury Crate itself uses.</summary>
    public byte Slot => Screen == RyujinScreen.Second ? (byte)1 : (byte)15;
    /// <summary>The Strix stores an animation as an AVI (it has no places for GIFs at all), the Ryujin as a GIF. An AVI this app wrote itself hung a Strix's player
    /// until the cooler lost power, so a Strix is sent stills only until the format ASUS's converter writes is known.</summary>
    public bool Film => Screen == RyujinScreen.Strix;
    public CoolerScreenInfo Info => Film ? new(Name, 480, 480, 1) : new(Name, 320, 240, 60);
}

/// <summary>What the cooler says is stored on it. <see cref="FreeKb"/> is null where its place in the answer is not known.</summary>
public readonly record struct RyujinStorage(uint? FreeKb, uint Jpegs, uint Gifs, uint Avis = 0)
{
    /// <summary>Whether a place holds a file: a still, or the kind of animation this model stores (<see cref="RyujinModel.Film"/>).</summary>
    public bool Used(RyujinModel model, bool animated, int slot) => ((!animated ? Jpegs : model.Film ? Avis : Gifs) >> slot & 1) != 0;
}

/// <summary>
/// The messages of the ASUS ROG cooler screens (Ryujin II and III, Strix LC III LCD), as published by several independent projects and, for the Strix, as ASUS's
/// own library builds them (docs/RESEARCH-COOLER-SCREEN.md): 65-byte HID reports opening with EC, events opening with EE. The Ryujin side was not run on a real
/// Ryujin by us. Only the messages below are ever sent: the same channel also reaches the firmware, a format of the storage, and the pump, so nothing is tried out.
/// </summary>
public static class RyujinProtocol
{
    public const int VendorId = 0x0B05, ReportLength = 65, Chunk = 4096;
    /// <summary>The largest file sent. Files of about 1.4 MB were captured from Armoury Crate on a second generation (on a third, 400 KB is the most anyone reports).</summary>
    public const int MaxFile = 1_400_000;

    public static IReadOnlyList<RyujinModel> Models { get; } =
    [
        new(0x18AE, "ASUS ROG Ryujin", RyujinScreen.None),
        new(0x1988, "ASUS ROG Ryujin II", RyujinScreen.Second, "AURJ1-S750"),
        new(0x1AA2, "ASUS ROG Ryujin III", RyujinScreen.Third, "AURJ2-S750"),
        new(0x1ADA, "ASUS ROG Ryujin III White", RyujinScreen.Third, "AURJ2-S750"),
        new(0x1ADE, "ASUS ROG Ryujin III EVA", RyujinScreen.Third, "AURJ2-S750"),
        new(0x1BCB, "ASUS ROG Ryujin III Extreme", RyujinScreen.None),   // 640×480: only a live stream from the PC is published
        new(0x1C76, "ASUS ROG Ryujin IV", RyujinScreen.None),
        new(0x1B4F, "ASUS ROG Strix LC III LCD", RyujinScreen.Strix, "AXLC2-S5F9"),
        new(0x1B4E, "ASUS ROG Strix LC III LCD", RyujinScreen.Strix, "AXLC2-S5F9"),   // ASUS lists it as the same product
    ];

    public static byte[] Report(params ReadOnlySpan<byte> payload) { var r = new byte[ReportLength]; r[0] = 0xEC; payload.CopyTo(r.AsSpan(1)); return r; }

    public static byte[] AskFirmware() => Report(0x82);
    public static byte[] AskDisplay() => Report(0xDC);
    public static byte[] AskStorage() => Report(0xF1);
    public static byte[] RefreshStorage() => Report(0x71, 0x01, 0x01);
    /// <summary>The kinds of file are numbered 0 AVI, 1 JPEG, 2 GIF.</summary>
    public static byte[] Select(RyujinModel m, bool animated) => Report(0x72, 0x01, !animated ? (byte)1 : m.Film ? (byte)0 : (byte)2, m.Slot);
    public static byte[] Begin() => Report(0x73, 0x01);
    public static byte[] Delete() => Report(0x73, 0x03);
    public static byte[] End() => Report(0x73, 0xFF);
    public static byte[] Announce(int size) { var r = Report(0x7F, 0x02); BinaryPrimitives.WriteInt32LittleEndian(r.AsSpan(3), size); return r; }

    /// <summary>The cooler's own ROG animation, which needs no file.</summary>
    public static byte[] BuiltIn() => Report(0x51, 0x14, 0x00, 0x00);
    /// <summary>What is shown while a file is written: the one on the screen cannot be replaced.</summary>
    public static byte[] Leave(RyujinModel m) => m.Screen == RyujinScreen.Second ? Report(0x51, 0x21) : BuiltIn();

    /// <summary>The messages that put a stored file on the screen. A still on the third generation is the background of its text page, whose six lines are left empty.</summary>
    public static IReadOnlyList<byte[]> Show(RyujinModel m, bool gif)
    {
        byte s = m.Slot;
        if (m.Screen == RyujinScreen.Strix)
        {   // a list of one file, then "play it": kind 14 a film, 11 a still; 01 says it was uploaded (the built-in ones carry 00)
            byte kind = gif ? (byte)0x14 : (byte)0x11;
            return [Report(0x5D, 0x00, 0x01, kind, 0x01, s, 0x00, 0x00, gif ? (byte)1 : (byte)5), Report(0x51, kind, 0x01, s)];
        }
        if (gif) return [Report(0x5D, 0x00, 0x01, 0x10, 0x01, s, 0x05), Report(0x51, 0x10, 0x01, s)];
        if (m.Screen == RyujinScreen.Second) return [Report(0x5D, 0x00, 0x01, 0x11, 0x01, s, 0x05), Report(0x51, 0x11, 0x01, s)];
        return [Report(0x60, 0x00, 0x01, 0x10, s), .. Enumerable.Range(0, 6).Select(i => Report(0x60, 0x00, 0x02, (byte)i, 0x03, 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0x08, 0x00, (byte)(0x17 + 0x28 * i))),
            Report(0x5D, 0x00, 0x01, 0x04, 0x00, s, 0x05), Report(0x51, 0x1F)];
    }

    /// <summary>The display settings read from the cooler, written back with only the brightness changed.</summary>
    public static byte[] Brightness(RyujinModel m, ReadOnlySpan<byte> display, int percent)
    {
        var r = display[..ReportLength].ToArray(); r[0] = 0xEC; r[1] = 0x5C; r[2] = 0x01; byte value = (byte)Math.Clamp(percent, 0, 100);
        if (m.Screen == RyujinScreen.Strix) r[5] = r[9] = r[15] = value; else r[7] = value;
        return r;
    }

    /// <summary>The brightness in the display settings, or null when they carry no percentage.</summary>
    public static int? BrightnessOf(RyujinModel m, ReadOnlySpan<byte> display) => display[m.Screen == RyujinScreen.Strix ? 5 : 7] is <= 100 and var p ? p : null;

    public static string Firmware(ReadOnlySpan<byte> reply) { var text = reply[3..]; int end = text.IndexOf((byte)0); return Encoding.ASCII.GetString(end < 0 ? text : text[..end]); }

    public static RyujinStorage Storage(RyujinModel m, ReadOnlySpan<byte> r) => m.Screen == RyujinScreen.Second ? new(null, r[15], r[17])
        : new(BinaryPrimitives.ReadUInt32LittleEndian(r[8..]), BinaryPrimitives.ReadUInt32LittleEndian(r[18..]), BinaryPrimitives.ReadUInt32LittleEndian(r[23..]),
            BinaryPrimitives.ReadUInt32LittleEndian(r[13..]));
}
