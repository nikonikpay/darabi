using System.Runtime.InteropServices; using Mazesta.Hardware.Rgb;
namespace Mazesta.Hardware.Pictures;

/// <summary>
/// A PDF's pages as pictures, drawn by Windows' own PDF engine (Windows.Data.Pdf, in Windows 10 and 11), so nothing is shipped for it. Called through the
/// objects' vtables, like the lamp array, because the Windows projection would add 23 MB. Not for the UI thread: it waits.
/// </summary>
public sealed unsafe class PdfPages : IDisposable
{
    private static readonly Guid IidDocumentStatics = new("433a0b5f-c007-4788-90f2-08143d922599"), IidRenderOptions = new("3c98056f-b7cf-4c29-9a04-52d90267f425"), IidRandomAccessStream = new("905a0fe1-bc53-11df-8c49-001e4fc686da"), BmpEncoder = new("69be8bb4-d66d-47c8-865a-ed1589433782");
    private const int WrongPassword = unchecked((int)0x8007052B), LoadMs = 60_000, RenderMs = 120_000;
    [DllImport("shcore.dll", CharSet = CharSet.Unicode)] private static extern int CreateRandomAccessStreamOnFile(string path, uint mode, in Guid iid, out nint stream);
    [DllImport("shcore.dll")] private static extern int CreateRandomAccessStreamOverStream(nint stream, int options, in Guid iid, out nint random);
    [DllImport("shlwapi.dll")] private static extern nint SHCreateMemStream(nint data, uint size);
    private nint _file, _document;

    public int Count { get; private set; }

    /// <summary>Throws <see cref="UnauthorizedAccessException"/> when it needs a password, <see cref="InvalidDataException"/> when Windows cannot read it as a PDF.</summary>
    public PdfPages(string path)
    {
        nint statics = 0, op = 0;
        try
        {
            WinRt.Check(CreateRandomAccessStreamOnFile(path, 0, in IidRandomAccessStream, out _file));
            statics = WinRt.Factory("Windows.Data.Pdf.PdfDocument", IidDocumentStatics);
            WinRt.Check(((delegate* unmanaged[Stdcall]<nint, nint, nint*, int>)WinRt.At(statics, 8))(statics, _file, &op));   // LoadFromStreamAsync
            _document = WinRt.Await(op, LoadMs); uint n; WinRt.Check(((delegate* unmanaged[Stdcall]<nint, uint*, int>)WinRt.At(_document, 7))(_document, &n)); Count = (int)n;   // get_PageCount
        }
        catch (Exception e) when (e is COMException or InvalidOperationException) { Dispose(); throw e.HResult == WrongPassword ? new UnauthorizedAccessException("password", e) : new InvalidDataException(e.Message, e); }
        catch { Dispose(); throw; }
        finally { WinRt.Release(op); WinRt.Release(statics); }
    }

    /// <summary>One page on white as a picture file (a plain BMP, which costs no packing and unpacking; a PNG for one so large that a BMP would fill the memory), at this many dots per inch, smaller when its longest side would pass <paramref name="mostPixels"/>; with the dots per inch it got.</summary>
    public (byte[] Picture, double Dpi) Render(int index, double dpi, int mostPixels = 12_000)
    {
        nint page = 0, options = 0, memory = 0, random = 0, action = 0;
        try
        {
            WinRt.Check(((delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)WinRt.At(_document, 6))(_document, (uint)index, &page));   // GetPage
            var size = stackalloc float[2]; WinRt.Check(((delegate* unmanaged[Stdcall]<nint, float*, int>)WinRt.At(page, 10))(page, size));   // get_Size, in 1/96 inch
            if (!(size[0] > 0 && size[1] > 0)) throw new InvalidDataException("The page has no size.");
            dpi = Math.Min(dpi, mostPixels * 96.0 / Math.Max(size[0], size[1]));
            options = WinRt.Activate("Windows.Data.Pdf.PdfPageRenderOptions", IidRenderOptions);
            uint wide = (uint)Math.Max(1, Math.Round(size[0] * dpi / 96)), high = (uint)Math.Max(1, Math.Round(size[1] * dpi / 96));
            WinRt.Check(((delegate* unmanaged[Stdcall]<nint, uint, int>)WinRt.At(options, 9))(options, wide));   // put_DestinationWidth
            WinRt.Check(((delegate* unmanaged[Stdcall]<nint, uint, int>)WinRt.At(options, 11))(options, high));   // put_DestinationHeight
            WinRt.Check(((delegate* unmanaged[Stdcall]<nint, byte, int>)WinRt.At(options, 15))(options, 1));   // put_IsIgnoringHighContrast: the file's own colours, whatever theme Windows is in
            if ((long)wide * high <= 30_000_000) WinRt.Check(((delegate* unmanaged[Stdcall]<nint, Guid, int>)WinRt.At(options, 17))(options, BmpEncoder));   // put_BitmapEncoderId
            memory = SHCreateMemStream(0, 0); if (memory == 0) throw new OutOfMemoryException();
            WinRt.Check(CreateRandomAccessStreamOverStream(memory, 0, in IidRandomAccessStream, out random));
            WinRt.Check(((delegate* unmanaged[Stdcall]<nint, nint, nint, nint*, int>)WinRt.At(page, 7))(page, random, options, &action));   // RenderWithOptionsToStreamAsync
            WinRt.Wait(action, RenderMs); WinRt.Check(((delegate* unmanaged[Stdcall]<nint, int>)WinRt.At(action, 8))(action));   // GetResults: an action has nothing to give back but its error
            long length; WinRt.Check(((delegate* unmanaged[Stdcall]<nint, long, uint, long*, int>)WinRt.At(memory, 5))(memory, 0, 2, &length)); WinRt.Check(((delegate* unmanaged[Stdcall]<nint, long, uint, long*, int>)WinRt.At(memory, 5))(memory, 0, 0, null));   // IStream.Seek: to the end, and back
            var picture = new byte[length]; int at = 0;
            while (at < picture.Length)
            {
                uint got; fixed (byte* p = &picture[at]) WinRt.Check(((delegate* unmanaged[Stdcall]<nint, byte*, uint, uint*, int>)WinRt.At(memory, 3))(memory, p, (uint)(picture.Length - at), &got));   // IStream.Read
                if (got == 0) throw new InvalidDataException("The page's picture is cut short."); at += (int)got;
            }
            return (picture, dpi);
        }
        catch (Exception e) when (e is COMException or InvalidOperationException) { throw new InvalidDataException(e.Message, e); }
        finally { WinRt.Release(action); WinRt.Release(random); WinRt.Release(memory); WinRt.Release(options); WinRt.Release(page); }
    }

    public void Dispose() { WinRt.Release(_document); WinRt.Release(_file); _document = _file = 0; }
}
