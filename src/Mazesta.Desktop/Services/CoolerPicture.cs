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
}
