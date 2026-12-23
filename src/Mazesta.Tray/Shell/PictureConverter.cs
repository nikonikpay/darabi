using System.Drawing.Drawing2D; using System.Drawing.Imaging; using System.Runtime.InteropServices; using Mazesta.Core.Pictures; using Mazesta.Core.Windows; using Mazesta.Desktop.Services; using Mazesta.Hardware.Pictures;
namespace Mazesta.Tray.Shell;

/// <summary>
/// Pictures, PDF pages and Photoshop files turned into JPG, PNG or PDF with what Windows has and nothing sent anywhere. The original is only read; what is made
/// is a new file beside it, or a new folder when there are several pages. A conversion that fails or is stopped leaves nothing half-made behind.
/// </summary>
internal static class PictureConverter
{
    public sealed record Result(string? Output, int Pages, int Width, int Height, long OldBytes, long NewBytes, string? Error);
    private const double PdfDpi = 200; private const long JpegQuality = 92, MostPixels = 200_000_000;

    /// <param name="to">".jpg", ".png" or ".pdf"</param>
    /// <param name="longest">the longest side in pixels, never made larger; 0 keeps the picture's own size</param>
    /// <param name="page">told each page's number and how many there are</param>
    public static Result Convert(string source, string to, int longest, Action<int, int> page, CancellationToken stop)
    {
        string? made = null; bool folder = false;
        try
        {
            bool same = ConvertFiles.Already(source, to); if (same && (longest == 0 || to == ".pdf")) return Failed("same");   // a PDF made again from pictures would lose its text
            using var pages = new Pages(source, keepAlpha: to == ".png"); if (pages.Count == 0) return Failed("format");
            int w = 0, h = 0; long bytes = 0; bool Taken(string p) => File.Exists(p) || Directory.Exists(p);
            folder = to != ".pdf" && pages.Count > 1; string kind = folder ? "" : to, output = longest == 0 ? ConvertFiles.Beside(source, kind, Taken) : ImageFit.OutputPath(source, longest, kind, Taken);
            if (folder) { Directory.CreateDirectory(output); made = output; }
            using (var file = folder ? null : new FileStream(output, FileMode.CreateNew, FileAccess.ReadWrite))
            {
                made = output; using var pdf = to == ".pdf" ? new PdfOfPictures(file!) : null;
                for (int i = 0; i < pages.Count; i++)
                {
                    stop.ThrowIfCancellationRequested(); page(i + 1, pages.Count);
                    using var read = pages.Read(i); if (same && Math.Max(read.Width, read.Height) <= longest) return Failed("small"); using var picture = Smaller(read, longest); (w, h) = (picture.Width, picture.Height);
                    if (pdf is not null) { using var jpeg = new MemoryStream(); Jpeg(picture, jpeg); pdf.Page(jpeg.ToArray(), w, h, picture.HorizontalResolution); continue; }
                    using var one = folder ? new FileStream(Path.Combine(output, ConvertFiles.PageName(source, i + 1, pages.Count, to)), FileMode.CreateNew, FileAccess.ReadWrite) : null; var target = one ?? file!;
                    if (to == ".png") picture.Save(target, ImageFormat.Png); else Jpeg(picture, target);
                    if (one is not null) bytes += one.Length;
                }
            }
            if (!folder) bytes = new FileInfo(output).Length;
            made = null; return new(output, pages.Count, w, h, new FileInfo(source).Length, bytes, null);
        }
        catch (OperationCanceledException) { return Failed("stopped"); }
        catch (NotSupportedException e) { return Failed(e.Message); }
        catch (UnauthorizedAccessException e) when (e.Message == "password") { return Failed("password"); }
        catch (Exception e) when (e is InvalidDataException or InvalidOperationException) { return Failed("damaged"); }
        catch (Exception e) when (e is OutOfMemoryException or OverflowException) { return Failed("size"); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or ExternalException or TimeoutException) { return Failed(e.Message); }
        finally
        {
            if (made is not null) try { if (folder) Directory.Delete(made, recursive: true); else File.Delete(made); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }   // only what this call made itself
        }
    }

    // the paper size a picture asks for stays: fewer dots, but as many fewer to the inch
    private static Bitmap Smaller(Bitmap picture, int longest)
    {
        if (longest == 0 || Math.Max(picture.Width, picture.Height) <= longest) return picture;
        var b = ImageResizer.Smaller(picture, longest, alpha: Image.IsAlphaPixelFormat(picture.PixelFormat)); b.SetResolution(picture.HorizontalResolution * b.Width / picture.Width, picture.VerticalResolution * b.Height / picture.Height); return b;
    }

    private static Result Failed(string why) => new(null, 0, 0, 0, 0, 0, why);

    private static void Jpeg(Bitmap picture, Stream to)
    {
        // over white: a see-through pixel has no colour in a JPEG
        using var flat = new Bitmap(picture.Width, picture.Height, PixelFormat.Format24bppRgb); flat.SetResolution(picture.HorizontalResolution, picture.VerticalResolution);
        using (var g = Graphics.FromImage(flat)) { g.Clear(Color.White); g.InterpolationMode = InterpolationMode.NearestNeighbor; g.PixelOffsetMode = PixelOffsetMode.Half; g.DrawImage(picture, new Rectangle(0, 0, flat.Width, flat.Height), 0, 0, flat.Width, flat.Height, GraphicsUnit.Pixel); }
        using var p = new EncoderParameters(1); p.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, JpegQuality);
        flat.Save(to, ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid), p);
    }

    /// <summary>A Photoshop file's merged picture in screen colours.</summary>
    public static Bitmap Photoshop(string path, bool keepAlpha, long mostPixels)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 20); var p = PsdPicture.Read(file, keepAlpha, mostPixels);
        bool turned = p.Profile is { } icc && WindowsPicture.ToSrgb(p.Pixels, p.Width, p.Height, icc, p.Cmyk);
        if (p.Cmyk && !turned)   // no profile inside: the plain ink sum, as programs without colour management show it
            for (int o = 0; o < p.Pixels.Length; o += 4) { int c = p.Pixels[o], m = p.Pixels[o + 1], y = p.Pixels[o + 2], k = 255 - p.Pixels[o + 3]; p.Pixels[o] = (byte)((255 - y) * k / 255); p.Pixels[o + 1] = (byte)((255 - m) * k / 255); p.Pixels[o + 2] = (byte)((255 - c) * k / 255); p.Pixels[o + 3] = 255; }
        return Pages.Of(p.Width, p.Height, p.Pixels, p.Dpi, p.Alpha);
    }

    /// <summary>The source's pages, read one at a time: a PDF's, a scanned TIFF's, or the one picture of anything else.</summary>
    private sealed class Pages : IDisposable
    {
        private readonly string _path; private readonly bool _keepAlpha; private readonly PdfPages? _pdf; private readonly Image? _image; private readonly bool _photoshop;
        public int Count { get; } = 1;

        public Pages(string path, bool keepAlpha)
        {
            _path = path; _keepAlpha = keepAlpha;
            switch (Path.GetExtension(path).ToLowerInvariant())
            {
                case ".pdf": _pdf = new PdfPages(path); Count = _pdf.Count; break;
                case ".psd" or ".psb": _photoshop = true; break;
                default:
                    try { _image = Image.FromFile(path, useEmbeddedColorManagement: true); } catch (Exception e) when (e is OutOfMemoryException or ExternalException) { break; }   // GDI+'s answers to a file it cannot read; Windows' codecs are asked then
                    if ((long)_image.Width * _image.Height > MostPixels) { _image.Dispose(); throw new NotSupportedException("size"); }
                    if (_image.FrameDimensionsList.Contains(FrameDimension.Page.Guid)) Count = _image.GetFrameCount(FrameDimension.Page);
                    break;
            }
        }

        public Bitmap Read(int i)
        {
            if (_pdf is not null)
            {
                var (picture, dpi) = _pdf.Render(i, PdfDpi); using var drawn = new Bitmap(new MemoryStream(picture)); var page = Copy(drawn, alpha: false); page.SetResolution((float)dpi, (float)dpi); return page;
            }
            if (_photoshop) return Photoshop(_path, _keepAlpha, MostPixels);
            if (_image is null) return WindowsPicture.Read(_path, MostPixels) is { } w ? Of(w.Width, w.Height, w.Bgra, w.Dpi, alpha: true) : throw new NotSupportedException("format");
            if (Count > 1) _image.SelectActiveFrame(FrameDimension.Page, i);
            ImageResizer.Turn(_image); return Copy(_image, alpha: (_image.Flags & (int)ImageFlags.HasAlpha) != 0);
        }

        private static Bitmap Copy(Image from, bool alpha)
        {
            var b = new Bitmap(from.Width, from.Height, alpha ? PixelFormat.Format32bppArgb : PixelFormat.Format24bppRgb); b.SetResolution(from.HorizontalResolution, from.VerticalResolution);
            using var g = Graphics.FromImage(b); g.CompositingMode = CompositingMode.SourceCopy; g.InterpolationMode = InterpolationMode.NearestNeighbor; g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(from, new Rectangle(0, 0, b.Width, b.Height), 0, 0, b.Width, b.Height, GraphicsUnit.Pixel); return b;
        }

        public static Bitmap Of(int w, int h, byte[] bgra, double dpi, bool alpha)
        {
            var b = new Bitmap(w, h, alpha ? PixelFormat.Format32bppArgb : PixelFormat.Format32bppRgb); b.SetResolution((float)dpi, (float)dpi);
            var d = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, b.PixelFormat); try { Marshal.Copy(bgra, 0, d.Scan0, bgra.Length); } finally { b.UnlockBits(d); }
            return b;
        }

        public void Dispose() { _pdf?.Dispose(); _image?.Dispose(); }
    }
}
