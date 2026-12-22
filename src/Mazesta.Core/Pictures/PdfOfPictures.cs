using System.Globalization; using System.Text;
namespace Mazesta.Core.Pictures;

/// <summary>A PDF whose pages are JPEG pictures, one filling each page at its printed size (the JPEG goes in as it is, so nothing is lost a second time).</summary>
public sealed class PdfOfPictures : IDisposable
{
    private const double Longest = 14_400;   // points: no reader takes a longer page
    private readonly Stream _to; private long _at; private readonly SortedDictionary<int, long> _offsets = []; private readonly List<int> _pages = []; private int _last = 2;

    public PdfOfPictures(Stream to) { _to = to; Text("%PDF-1.4\n%\u00e2\u00e3\u00cf\u00d3\n"); }

    public void Page(byte[] jpeg, int width, int height, double dpi)
    {
        double k = Math.Min(72 / (dpi >= 1 ? dpi : 96), Longest / Math.Max(width, height)); string w = Num(Math.Max(3, width * k)), h = Num(Math.Max(3, height * k)), draw = $"q {w} 0 0 {h} 0 0 cm /P Do Q";
        int page = _last + 1, content = _last + 2, image = _last += 3; _pages.Add(page);
        Object(page, $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {w} {h}] /Resources << /XObject << /P {image} 0 R >> >> /Contents {content} 0 R >>");
        Object(content, $"<< /Length {draw.Length} >>\nstream\n{draw}\nendstream");
        Begin(image); Text($"<< /Type /XObject /Subtype /Image /Width {width} /Height {height} /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length {jpeg.Length} >>\nstream\n");
        _to.Write(jpeg); _at += jpeg.Length; Text("\nendstream\nendobj\n");
    }

    /// <summary>The page list and the table of contents; without it the file is not a PDF yet. The stream stays open.</summary>
    public void Dispose()
    {
        Object(1, "<< /Type /Catalog /Pages 2 0 R >>"); Object(2, $"<< /Type /Pages /Count {_pages.Count} /Kids [{string.Join(' ', _pages.Select(p => $"{p} 0 R"))}] >>");
        long table = _at; Text($"xref\n0 {_last + 1}\n0000000000 65535 f \n"); foreach (var o in _offsets.Values) Text($"{o:D10} 00000 n \n");
        Text($"trailer\n<< /Size {_last + 1} /Root 1 0 R >>\nstartxref\n{table}\n%%EOF\n");
    }

    private void Begin(int number) { _offsets[number] = _at; Text($"{number} 0 obj\n"); }
    private void Object(int number, string body) { Begin(number); Text(body + "\nendobj\n"); }
    private void Text(string s) { var b = Encoding.Latin1.GetBytes(s); _to.Write(b); _at += b.Length; }
    private static string Num(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
}
