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

    private static byte[] Shot(int w, int h, Color a, Color b)
    {
        using var m = new Bitmap(w, h); using (var g = Graphics.FromImage(m)) { g.Clear(a); using var br = new SolidBrush(b); g.FillRectangle(br, 0, h / 2, w, h / 2); }
        using var s = new MemoryStream(); m.Save(s, ImageFormat.Png); return s.ToArray();
    }

    /// <summary>Read back by Windows' own decoder: the size, the frames, their times and their colours, top and bottom.</summary>
    [Fact] public void An_animation_comes_out_as_a_plain_gif_windows_reads_back()
    {
        var screen = RyujinProtocol.Models.Single(m => m.ProductId == 0x1AA2).Info;
        ScreenFrame[] frames = [new(CoolerPicture.Jpeg(Shot(320, 240, Color.Red, Color.Blue), screen), 100), new(CoolerPicture.Jpeg(Shot(320, 240, Color.Lime, Color.White), screen), 250)];
        var gif = CoolerPicture.Gif(frames, screen, RyujinProtocol.MaxFile);
        using var image = Image.FromStream(new MemoryStream(gif)); var time = new FrameDimension(image.FrameDimensionsList[0]);
        Assert.Equal((320, 240, 2), (image.Width, image.Height, image.GetFrameCount(time)));
        Assert.Equal(new[] { 10, 25 }, Enumerable.Range(0, 2).Select(i => BitConverter.ToInt32(image.GetPropertyItem(0x5100)!.Value!, 4 * i)));
        Assert.Equal(0, BitConverter.ToInt16(image.GetPropertyItem(0x5101)!.Value!));   // for ever
        foreach (var (at, top, bottom) in new[] { (0, Color.Red, Color.Blue), (1, Color.Lime, Color.White) })
        {
            image.SelectActiveFrame(time, at); using var shown = new Bitmap(image);
            foreach (var (y, want) in new[] { (40, top), (200, bottom) }) { var got = shown.GetPixel(160, y); Assert.True(Math.Abs(got.R - want.R) + Math.Abs(got.G - want.G) + Math.Abs(got.B - want.B) < 24, $"frame {at} line {y}: {got} for {want}"); }
        }
        Assert.Equal(0, gif[Array.IndexOf(gif, (byte)0x2C, 13 + 768) + 9] & 0x40);   // not interlaced
    }

    /// <summary>Noise uses every code width up to the full table and the reset after it; too large, it loses colours and then frames, but not time.</summary>
    [Fact] public void A_noisy_animation_survives_the_full_code_table_and_is_cut_to_the_size_allowed()
    {
        var noise = new Random(5); var frames = Enumerable.Range(0, 8).Select(_ => { var f = new byte[320 * 240 * 3]; noise.NextBytes(f); return f; }).ToArray(); int[] times = [.. Enumerable.Repeat(100, 8)];
        using var whole = new Bitmap(new MemoryStream(ScreenGif.Encode(frames[..1], [0], 320, 240, int.MaxValue)));
        int off = 0; for (int i = 0; i < 320 * 240; i += 97) { var got = whole.GetPixel(i % 320, i / 320); off = Math.Max(off, Math.Abs(got.R - frames[0][3 * i]) + Math.Abs(got.G - frames[0][3 * i + 1]) + Math.Abs(got.B - frames[0][3 * i + 2])); }
        Assert.InRange(off, 1, 160);
        var cut = ScreenGif.Encode(frames, times, 320, 240, 300_000); Assert.True(cut.Length <= 300_000);
        using var image = Image.FromStream(new MemoryStream(cut)); int left = image.GetFrameCount(FrameDimension.Time); var delays = image.GetPropertyItem(0x5100)!.Value!;
        Assert.InRange(left, 1, 4); Assert.Equal(80, Enumerable.Range(0, left).Sum(i => BitConverter.ToInt32(delays, 4 * i)));
    }
}
