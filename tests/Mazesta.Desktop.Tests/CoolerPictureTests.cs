using System.Drawing; using System.Drawing.Imaging; using System.IO; using Xunit;
using Mazesta.Core.Cooler; using Mazesta.Desktop.Services;
namespace Mazesta.Desktop.Tests;

public class CoolerPictureTests
{
    private static readonly CoolerScreenInfo Screen = MystiqueProtocol.Screen;

    private static byte[] Png(int w, int h)
    {
        using var b = new Bitmap(w, h);
        for (int y = 0; y < h; y += 3) for (int x = 0; x < w; x += 3) b.SetPixel(x, y, Color.FromArgb(x % 256, y % 256, (x + y) % 256));
        using var s = new MemoryStream(); b.Save(s, ImageFormat.Png); return s.ToArray();
    }

    /// <summary>The code counts of the Huffman table <paramref name="id"/> (its class and number), as the file declares them.</summary>
    private static byte[] Counts(byte[] jpeg, byte id)
    {
        for (int at = 2; jpeg[at + 1] != 0xDA; at += 2 + ((jpeg[at + 2] << 8) | jpeg[at + 3]))
        {
            if (jpeg[at + 1] != 0xC4) continue;
            int end = at + 2 + ((jpeg[at + 2] << 8) | jpeg[at + 3]);
            for (int t = at + 4; t < end; t += 17 + jpeg.AsSpan(t + 1, 16).ToArray().Sum(b => b)) if (jpeg[t] == id) return jpeg.AsSpan(t + 1, 16).ToArray();
        }
        return [];
    }

    [Fact] public void A_picture_comes_out_as_a_baseline_jfif_file_with_the_standard_tables()
    {
        var jpeg = CoolerPicture.Jpeg(Png(480, 640), Screen);
        Assert.Null(ScreenJpeg.Problem(jpeg, 480, 640));
        Assert.Equal(new byte[] { 0, 1, 5, 1, 1, 1, 1, 1, 1, 0, 0, 0, 0, 0, 0, 0 }, Counts(jpeg, 0x00));
        Assert.Equal(new byte[] { 0, 2, 1, 3, 3, 2, 4, 3, 5, 5, 4, 4, 0, 0, 1, 0x7D }, Counts(jpeg, 0x10));
    }

    [Fact] public void Another_size_or_no_picture_is_refused()
    {
        Assert.Throws<InvalidDataException>(() => CoolerPicture.Jpeg(Png(640, 480), Screen));
        Assert.Throws<InvalidDataException>(() => CoolerPicture.Jpeg([1, 2, 3, 4], Screen));
    }
}
