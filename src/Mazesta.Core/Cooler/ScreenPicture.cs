namespace Mazesta.Core.Cooler;

/// <summary>What a cooler's screen takes: its size in pixels, and how many frames of an animation the app sends it at most.</summary>
public sealed record CoolerScreenInfo(string Name, int Width, int Height, int MaxFrames);

/// <summary>One frame to be shown: a JPEG of the screen's size, and how long it is meant to stay (0 for a still picture). A screen may only take the
/// total of these and show each frame equally long, so the page sends frames of equal length.</summary>
public sealed record ScreenFrame(byte[] Jpeg, int DelayMs);

public static class ScreenJpeg
{
    /// <summary>
    /// What is wrong with a JPEG for these screens, or null when it can be sent: it has to open with a JFIF block, be baseline (not progressive) and carry the
    /// given size. A frame the screen cannot read is reported before anything on it is erased.
    /// </summary>
    public static string? Problem(ReadOnlySpan<byte> jpeg, int width, int height)
    {
        if (jpeg.Length < 20 || jpeg[0] != 0xFF || jpeg[1] != 0xD8 || jpeg[2] != 0xFF || jpeg[3] != 0xE0 || !jpeg.Slice(6, 5).SequenceEqual("JFIF\0"u8)) return "not a JFIF picture";
        for (int at = 2; at + 4 <= jpeg.Length && jpeg[at] == 0xFF;)
        {
            byte marker = jpeg[at + 1];
            if (marker == 0xDA) break;   // the picture's data starts: no frame header was found
            int length = (jpeg[at + 2] << 8) | jpeg[at + 3];
            if (marker is >= 0xC0 and <= 0xCF && marker is not (0xC4 or 0xC8 or 0xCC))
            {
                if (marker != 0xC0) return "not a baseline picture";
                if (at + 9 > jpeg.Length) break;
                int h = (jpeg[at + 5] << 8) | jpeg[at + 6], w = (jpeg[at + 7] << 8) | jpeg[at + 8];
                return w == width && h == height ? null : $"is {w}×{h}, not {width}×{height}";
            }
            at += 2 + length;
        }
        return "has no frame header";
    }
}
