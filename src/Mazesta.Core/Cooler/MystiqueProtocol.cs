using System.Text;
namespace Mazesta.Core.Cooler;

/// <summary>What the cooler's screen is told to be: following its tilt sensor (<see cref="Gyro"/>) or turned a set number of quarter turns clockwise, and how bright.
/// A rotation is obeyed only with the sensor off. Brightness 0 blanks the screen, so nothing under <see cref="Dimmest"/> is ever sent.</summary>
public sealed record ScreenSetting(bool Gyro, int Rotation, int Brightness)
{
    public const int Dimmest = 10, Brightest = 100;
}

/// <summary>
/// The 48-byte messages of the DeepCool MYSTIQUE screen (USB 3633:0009), as published by others and confirmed on one cooler (revision 0247), see
/// docs/RESEARCH-COOLER-SCREEN.md. The status question and the display setting are here, the pictures in <see cref="MystiqueUpload"/>: nothing changes the
/// cooler's firmware.
/// </summary>
public static class MystiqueProtocol
{
    /// <summary>The screen, upright: 480 wide, 640 high. The app sends at most 60 frames: the cooler's storage size is published nowhere.</summary>
    public static CoolerScreenInfo Screen { get; } = new("DeepCool MYSTIQUE", 480, 640, 60);
    public const int Length = 48;
    public const byte Status = 0x10, Display = 0x02;

    public static byte[] StatusRequest() => Packet(Status, []);

    public static byte[] DisplayRequest(ScreenSetting s)
    {
        if (s.Rotation is < 0 or > 3) throw new ArgumentOutOfRangeException(nameof(s), s.Rotation, "A rotation is 0 to 3 quarter turns.");
        if (s.Brightness is < ScreenSetting.Dimmest or > ScreenSetting.Brightest) throw new ArgumentOutOfRangeException(nameof(s), s.Brightness, "Brightness is 10 to 100.");
        // the first byte is fixed; the fourth is the screen's own light effect, left following the motherboard
        return Packet(Display, [0x01, (byte)(s.Gyro ? 1 : 0), (byte)s.Rotation, 0x00, (byte)s.Brightness]);
    }

    /// <summary>A reply to <paramref name="command"/> starts "55 2E" and names the command, or 0 for a bare acknowledgement.</summary>
    public static bool IsReply(ReadOnlySpan<byte> reply, byte command) => reply.Length >= 6 && reply[0] == 0x55 && reply[1] == 0x2E && (reply[2] == command || reply[2] == 0);

    /// <summary>The rotation a status reply reports, or null when the reply is not a status or the value is no rotation. It follows a change by about a tenth of a second.</summary>
    public static int? Rotation(ReadOnlySpan<byte> reply) => reply.Length >= 6 && reply[0] == 0x55 && reply[1] == 0x2E && reply[2] == Status && reply[4] <= 3 ? reply[4] : null;

    internal static byte[] Packet(byte command, ReadOnlySpan<byte> payload)
    {
        var p = new byte[Length]; p[0] = 0xAA; p[1] = 0x2E; p[2] = command; payload.CopyTo(p.AsSpan(3));
        Encoding.ASCII.GetBytes("HIDC").CopyTo(p, 42);
        int sum = 0; for (int i = 0; i < 46; i++) sum += p[i];
        p[46] = (byte)sum; p[47] = (byte)(sum >> 8);
        return p;
    }
}
