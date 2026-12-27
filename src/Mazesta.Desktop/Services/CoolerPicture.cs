using System.Drawing; using System.Drawing.Imaging; using System.IO;
using Mazesta.Core.Cooler;
namespace Mazesta.Desktop.Services;

/// <summary>
/// A picture the page laid out for a cooler's screen, written again as the JPEG those screens read. Windows' own encoder writes a baseline JFIF file with the
/// standard Huffman tables, which a browser's does not promise.
/// </summary>
public static class CoolerPicture
{
    private const long Quality = 85;

    /// <exception cref="InvalidDataException">The bytes are not a picture, or not one of the screen's size.</exception>
    public static byte[] Jpeg(byte[] picture, CoolerScreenInfo screen)
    {
        try
        {
            using var read = new MemoryStream(picture, false); using var source = Image.FromStream(read);
            if (source.Width != screen.Width || source.Height != screen.Height) throw new InvalidDataException($"{source.Width}×{source.Height}, not {screen.Width}×{screen.Height}");
            using var canvas = new Bitmap(screen.Width, screen.Height, PixelFormat.Format24bppRgb);
            using (var g = Graphics.FromImage(canvas)) { g.Clear(Color.Black); g.DrawImage(source, new Rectangle(0, 0, screen.Width, screen.Height)); }
            var codec = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);
            using var how = new EncoderParameters(1); how.Param[0] = new EncoderParameter(Encoder.Quality, Quality);
            using var written = new MemoryStream(); canvas.Save(written, codec, how);
            var jpeg = written.ToArray();
            return ScreenJpeg.Problem(jpeg, screen.Width, screen.Height) is { } problem ? throw new InvalidDataException(problem) : jpeg;
        }
        catch (ArgumentException e) { throw new InvalidDataException("not a picture", e); }
    }

    /// <summary>The frames as the one GIF a Ryujin takes, no larger than <paramref name="maxBytes"/>.</summary>
    public static byte[] Gif(IReadOnlyList<ScreenFrame> frames, CoolerScreenInfo screen, int maxBytes)
        => ScreenGif.Encode([.. frames.Select(f => Pixels(f.Jpeg, screen))], [.. frames.Select(f => f.DelayMs)], screen.Width, screen.Height, maxBytes);

    private static byte[] Pixels(byte[] jpeg, CoolerScreenInfo screen)
    {
        using var read = new MemoryStream(jpeg, false); using var bitmap = new Bitmap(read);
        var data = bitmap.LockBits(new Rectangle(0, 0, screen.Width, screen.Height), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
        try
        {
            var rgb = new byte[screen.Width * screen.Height * 3]; int line = screen.Width * 3;
            for (int y = 0; y < screen.Height; y++) System.Runtime.InteropServices.Marshal.Copy(data.Scan0 + y * data.Stride, rgb, y * line, line);
            for (int i = 0; i < rgb.Length; i += 3) (rgb[i], rgb[i + 2]) = (rgb[i + 2], rgb[i]);   // Windows keeps blue first
            return rgb;
        }
        finally { bitmap.UnlockBits(data); }
    }
}
