using System.Runtime.InteropServices; using Mazesta.Hardware.Rgb;
namespace Mazesta.Hardware.Pictures;

/// <summary>
/// Pictures GDI+ cannot read (WebP, HEIC, AVIF, camera RAW), through the picture codecs installed in Windows, and colours turned from a file's own colour
/// profile into the screen's sRGB by Windows' colour management. A format with no codec on this PC gives null, never a wrong picture.
/// </summary>
public sealed unsafe record WindowsPicture(int Width, int Height, double Dpi, byte[] Bgra)
{
    private static readonly Guid Factory = new("cacaf262-9370-4615-a13b-9f5539da4c0a"), IidFactory = new("ec5ec8a9-c395-4314-9c77-54d7a935ff70"), Bgra32 = new("6fddc324-4e03-4bfe-b185-3d77768dc90f");
    [DllImport("ole32.dll")] private static extern int CoCreateInstance(in Guid clsid, nint outer, uint context, in Guid iid, out nint o);

    public static WindowsPicture? Read(string path, long mostPixels = 200_000_000)
    {
        nint factory = 0, decoder = 0, frame = 0, converter = 0, context = 0;
        try
        {
            WinRt.Check(CoCreateInstance(in Factory, 0, 1, in IidFactory, out factory));
            fixed (char* p = path) WinRt.Check(((delegate* unmanaged[Stdcall]<nint, char*, Guid*, uint, int, nint*, int>)WinRt.At(factory, 3))(factory, p, null, 0x80000000, 0, &decoder));   // CreateDecoderFromFilename, for reading
            WinRt.Check(((delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)WinRt.At(decoder, 13))(decoder, 0, &frame));   // GetFrame
            uint w, h; double dx, dy; WinRt.Check(((delegate* unmanaged[Stdcall]<nint, uint*, uint*, int>)WinRt.At(frame, 3))(frame, &w, &h)); if (w == 0 || h == 0 || (long)w * h > mostPixels) throw new NotSupportedException("size");
            if (((delegate* unmanaged[Stdcall]<nint, double*, double*, int>)WinRt.At(frame, 5))(frame, &dx, &dy) < 0 || !(dx >= 1)) dx = 96;
            WinRt.Check(((delegate* unmanaged[Stdcall]<nint, nint*, int>)WinRt.At(factory, 10))(factory, &converter));   // CreateFormatConverter
            var format = Bgra32; WinRt.Check(((delegate* unmanaged[Stdcall]<nint, nint, Guid*, int, nint, double, int, int>)WinRt.At(converter, 8))(converter, frame, &format, 0, 0, 0, 0));
            var px = GC.AllocateUninitializedArray<byte>(checked((int)(w * h * 4L)));
            fixed (byte* p = px) WinRt.Check(((delegate* unmanaged[Stdcall]<nint, void*, uint, uint, byte*, int>)WinRt.At(converter, 7))(converter, null, w * 4, (uint)px.Length, p));   // CopyPixels
            // a phone's photo is often in Display P3: without its profile the colours come out pale
            uint n = 0, size = 0; WinRt.Check(((delegate* unmanaged[Stdcall]<nint, nint*, int>)WinRt.At(factory, 15))(factory, &context));   // CreateColorContext
            if (((delegate* unmanaged[Stdcall]<nint, uint, nint*, uint*, int>)WinRt.At(frame, 9))(frame, 1, &context, &n) >= 0 && n > 0 && ((delegate* unmanaged[Stdcall]<nint, uint, byte*, uint*, int>)WinRt.At(context, 7))(context, 0, null, &size) >= 0 && size is > 128 and < 32 << 20)
            {
                var icc = new byte[size]; fixed (byte* p = icc) if (((delegate* unmanaged[Stdcall]<nint, uint, byte*, uint*, int>)WinRt.At(context, 7))(context, size, p, &size) >= 0) ToSrgb(px, (int)w, (int)h, icc, cmyk: false);
            }
            return new((int)w, (int)h, dx, px);
        }
        catch (COMException) { return null; }
        finally { WinRt.Release(context); WinRt.Release(converter); WinRt.Release(frame); WinRt.Release(decoder); WinRt.Release(factory); }
    }

    [StructLayout(LayoutKind.Sequential)] private struct Profile { public uint Type; public void* Data; public uint Size; }
    [DllImport("mscms.dll")] private static extern nint OpenColorProfileW(Profile* profile, uint access, uint share, uint creation);
    [DllImport("mscms.dll")] private static extern int CloseColorProfile(nint profile);
    [DllImport("mscms.dll", CharSet = CharSet.Unicode)] private static extern int GetStandardColorSpaceProfileW(string? machine, uint space, char[] path, ref uint bytes);
    [DllImport("mscms.dll")] private static extern nint CreateMultiProfileTransform(nint* profiles, uint count, uint* intents, uint intentCount, uint flags, uint cmm);
    [DllImport("mscms.dll")] private static extern int DeleteColorTransform(nint transform);
    [DllImport("mscms.dll")] private static extern int TranslateBitmapBits(nint transform, byte* from, int fromFormat, uint width, uint height, uint fromStride, byte* to, int toFormat, uint toStride, nint callback, nint data);
    private const int BmBgrx = 0x0008, BmCmyk = 0x0305;   // BM_xRGBQUADS is B, G, R, x in memory, BM_KYMCQUADS is C, M, Y, K

    /// <summary>The pixels in place, from the file's own colour profile to sRGB (B, G, R; the fourth byte is kept for a BGRA picture and 255 for a CMYK one). False: the profile cannot be used and nothing changed.</summary>
    public static bool ToSrgb(byte[] px, int width, int height, byte[] icc, bool cmyk)
    {
        nint* pair = stackalloc nint[2]; pair[0] = pair[1] = 0; nint transform = 0;
        try
        {
            var path = new char[520]; uint bytes = 1040; if (GetStandardColorSpaceProfileW(null, 0x73524742 /* 'sRGB' */, path, ref bytes) == 0) return false;
            fixed (byte* i = icc) { var p = new Profile { Type = 2, Data = i, Size = (uint)icc.Length }; pair[0] = OpenColorProfileW(&p, 1, 1, 3); }   // in memory; mscms keeps its own copy
            fixed (char* f = path) { var p = new Profile { Type = 1, Data = f, Size = bytes }; pair[1] = OpenColorProfileW(&p, 1, 1, 3); }
            if (pair[0] == 0 || pair[1] == 0) return false;
            uint* intents = stackalloc uint[2]; intents[0] = intents[1] = cmyk ? 0u : 1u;   // perceptual for ink, whose black is lighter than a screen's; exact colours between screens
            transform = CreateMultiProfileTransform(pair, 2, intents, 2, 3 /* BEST_MODE */, 0); if (transform == 0) return false;
            const int Rows = 128; uint stride = (uint)width * 4; var strip = new byte[checked(width * 4 * Math.Min(Rows, height))];
            for (int y = 0; y < height; y += Rows)
            {
                int rows = Math.Min(Rows, height - y), at = checked(y * width * 4), n = rows * width * 4;
                fixed (byte* from = &px[at]) fixed (byte* to = strip) if (TranslateBitmapBits(transform, from, cmyk ? BmCmyk : BmBgrx, (uint)width, (uint)rows, stride, to, BmBgrx, stride, 0, 0) == 0) return y == 0 ? false : throw new InvalidDataException("Windows could not turn the colours.");
                for (int i = 3; i < n; i += 4) strip[i] = cmyk ? (byte)255 : px[at + i];
                Buffer.BlockCopy(strip, 0, px, at, n);
            }
            return true;
        }
        finally { if (transform != 0) DeleteColorTransform(transform); for (int i = 0; i < 2; i++) if (pair[i] != 0) CloseColorProfile(pair[i]); }
    }
}
