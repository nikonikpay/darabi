using System.Buffers.Binary;
namespace Mazesta.Core.Pictures;

/// <summary>
/// The finished picture kept inside a Photoshop file (PSD, or PSB for the large ones), read without Photoshop: the merged image Photoshop writes after the
/// layers, never a guess made from the layers. A file saved without it ("Maximize compatibility" off) is refused. Everything the file says about its own
/// lengths is checked. <see cref="NotSupportedException"/>'s message is the reason's code: "mode", "merged" or "size".
/// </summary>
public sealed record PsdPicture(int Width, int Height, bool Cmyk, bool Alpha, double Dpi, byte[]? Profile, byte[] Pixels)
{
    // Pixels: 4 bytes each; B, G, R, A - or for Cmyk the inks C, M, Y, K (255 = full), which need the file's own colour profile to become a screen colour

    /// <param name="keepAlpha">false: over white, as Photoshop stores it; true: the see-through parts kept, and the white taken back out of the soft edges.</param>
    public static PsdPicture Read(Stream s, bool keepAlpha, long mostPixels = 200_000_000)
    {
        try { return Decode(s, keepAlpha, mostPixels); }
        catch (Exception e) when (e is EndOfStreamException or OverflowException or ArgumentOutOfRangeException or IndexOutOfRangeException) { throw new InvalidDataException("The Photoshop file is damaged or cut short.", e); }
    }

    private static PsdPicture Decode(Stream s, bool keepAlpha, long mostPixels)
    {
        var head = Take(s, 26); int version = U16(head, 4), channels = U16(head, 12), depth = U16(head, 22), mode = U16(head, 24);
        if (!head.AsSpan(0, 4).SequenceEqual("8BPS"u8) || version is not (1 or 2)) throw new InvalidDataException("Not a Photoshop file.");
        bool big = version == 2; long lh = U32(head, 14), lw = U32(head, 18);
        if (lw is < 1 or > 300_000 || lh is < 1 or > 300_000 || lw * lh > mostPixels) throw new NotSupportedException("size");
        int w = (int)lw, h = (int)lh, colours = mode switch { 0 or 1 or 2 or 8 => 1, 3 => 3, 4 => 4, _ => throw new NotSupportedException("mode") };
        if (channels < colours || depth is not (1 or 8 or 16 or 32) || depth == 1 != (mode == 0) || mode == 2 && depth != 8) throw new NotSupportedException("mode");

        var palette = Take(s, Length(s, U32(Take(s, 4), 0))); if (mode == 2 && palette.Length < 768) throw new InvalidDataException("The palette is missing.");
        double dpi = 72; byte[]? profile = null; int clear = -1;
        for (long end = Section(s, U32(Take(s, 4), 0)); s.Position + 12 <= end;)
        {
            var sign = Take(s, 7); if (sign[0] != '8' && sign[0] != 'M') break;   // "8BIM", or an old program's "MeSa"
            int id = U16(sign, 4); s.Position += (sign[6] | 1);   // the name: its length byte and text padded to an even count
            long size = U32(Take(s, 4), 0), next = s.Position + size + (size & 1); if (next > end + 1) throw new InvalidDataException("A resource is longer than its section.");
            if (id == 1005 && size >= 4) dpi = U32(Take(s, 4), 0) / 65536.0;
            else if (id == 1039 && size is > 128 and < 32 << 20) profile = Take(s, (int)size);
            else if (id == 1047 && size >= 2) clear = U16(Take(s, 2), 0);
            else if (id == 1057 && size >= 5 && Take(s, 5)[4] == 0) throw new NotSupportedException("merged");
            s.Position = next;
            if (next >= end) { s.Position = end; break; }
        }
        bool seeThrough = false; long layers = big ? U64(Take(s, 8), 0) : U32(Take(s, 4), 0), layersEnd = Section(s, layers);
        if (layers > 0) seeThrough = MergedTransparency(s, layersEnd, big);
        s.Position = layersEnd;

        int alphaAt = seeThrough && channels > colours ? colours : -1, rowBytes = depth == 1 ? (w + 7) / 8 : checked(w * (depth / 8)), packing = U16(Take(s, 2), 0);
        if (packing > 1) throw new NotSupportedException("mode");
        int[]? counts = null;
        if (packing == 1)
        {
            int each = big ? 4 : 2; var raw = Take(s, Length(s, (long)channels * h * each)); counts = new int[channels * h];
            for (int i = 0; i < counts.Length; i++) counts[i] = big ? checked((int)U32(raw, i * 4)) : U16(raw, i * 2);
        }
        else if (s.Length - s.Position < (long)rowBytes * h * colours) throw new EndOfStreamException();

        bool cmyk = mode == 4, alpha = keepAlpha && !cmyk && (alphaAt > 0 || mode == 2 && clear is >= 0 and < 256);
        var px = GC.AllocateUninitializedArray<byte>(checked(w * h * 4)); if (!cmyk) for (int i = 3; i < px.Length; i += 4) px[i] = 255;
        var row = new byte[rowBytes]; var line = new byte[w]; var packed = Array.Empty<byte>();
        for (int c = 0; c < (alpha && alphaAt > 0 ? colours + 1 : colours); c++)
            for (int y = 0; y < h; y++)
            {
                if (counts is null) s.ReadExactly(row);
                else
                {
                    int n = counts[c * h + y]; if (n > rowBytes * 2 + 64) throw new InvalidDataException("A packed row is too long.");
                    if (packed.Length < n) packed = new byte[n]; s.ReadExactly(packed, 0, n); Unpack(packed.AsSpan(0, n), row);
                }
                To8(row, line, depth, linear: !cmyk && c < colours);
                int at = y * w * 4;
                if (cmyk) for (int x = 0; x < w; x++) px[at + x * 4 + c] = (byte)(255 - line[x]);   // stored the other way round: 0 is full ink
                else if (c == alphaAt) for (int x = 0; x < w; x++) px[at + x * 4 + 3] = line[x];
                else if (mode == 2) for (int x = 0; x < w; x++) { int i = line[x], o = at + x * 4; bool none = i == clear; px[o + 2] = none ? (byte)255 : palette[i]; px[o + 1] = none ? (byte)255 : palette[256 + i]; px[o] = none ? (byte)255 : palette[512 + i]; if (none && alpha) px[o + 3] = 0; }
                else if (colours == 1) for (int x = 0; x < w; x++) { int o = at + x * 4; px[o] = px[o + 1] = px[o + 2] = line[x]; }
                else for (int x = 0; x < w; x++) px[at + x * 4 + 2 - c] = line[x];
            }
        if (alpha && alphaAt > 0) TakeWhiteOut(px);
        return new(w, h, cmyk, alpha, dpi is >= 1 and <= 30_000 ? dpi : 72, depth == 32 || mode is not (3 or 4) ? null : profile, px);
    }

    /// <summary>Whether the first extra channel of the merged picture is its transparency: a negative layer count says so, or in 16 and 32-bit files a block of its own.</summary>
    private static bool MergedTransparency(Stream s, long end, bool big)
    {
        long info = big ? U64(Take(s, 8), 0) : U32(Take(s, 4), 0), after = s.Position + info; if (after > end) throw new InvalidDataException("The layers are longer than their section.");
        if (info >= 2) return (short)U16(Take(s, 2), 0) < 0;
        s.Position = after; if (after + 4 > end) return false;
        s.Position += U32(Take(s, 4), 0);   // the global layer mask
        while (s.Position + 12 <= end)
        {
            var b = Take(s, 8); if (b[0] != '8' || b[1] != 'B') return false;
            string key = System.Text.Encoding.ASCII.GetString(b, 4, 4); if (key is "Mt16" or "Mt32" or "Mtrn") return true;
            long size = big && key is ( "LMsk" or "Lr16" or "Lr32" or "Layr" or "Alph" or "FMsk" or "lnk2" or "FEid" or "FXid" or "PxSD") ? U64(Take(s, 8), 0) : U32(Take(s, 4), 0);
            if (key is "Lr16" or "Lr32" or "Layr") return (short)U16(Take(s, 2), 0) < 0;
            s.Position += (size + 3) & ~3L;
        }
        return false;
    }

    /// <summary>PackBits: a count below 128 copies that many bytes and one more, one above repeats the next byte.</summary>
    internal static void Unpack(ReadOnlySpan<byte> from, Span<byte> to)
    {
        int i = 0, o = 0;
        while (o < to.Length)
        {
            int n = (sbyte)from[i++];
            if (n >= 0) { from.Slice(i, n + 1).CopyTo(to[o..]); i += n + 1; o += n + 1; }
            else if (n != -128) { to.Slice(o, 1 - n).Fill(from[i++]); o += 1 - n; }
        }
    }

    private static void To8(byte[] row, byte[] line, int depth, bool linear)
    {
        switch (depth)
        {
            case 8: row.CopyTo(line, 0); break;
            case 16: for (int x = 0; x < line.Length; x++) line[x] = row[x * 2]; break;
            case 1: for (int x = 0; x < line.Length; x++) line[x] = (row[x >> 3] >> (7 - (x & 7)) & 1) != 0 ? (byte)0 : (byte)255; break;   // a set bit is black
            default:   // 32-bit light values: 1.0 is white, and what is brighter stays white
                for (int x = 0; x < line.Length; x++)
                {
                    float v = BinaryPrimitives.ReadSingleBigEndian(row.AsSpan(x * 4)); v = float.IsNaN(v) ? 0 : Math.Clamp(v, 0, 1);
                    if (linear) v = v <= 0.0031308f ? v * 12.92f : 1.055f * MathF.Pow(v, 1 / 2.4f) - 0.055f;
                    line[x] = (byte)(v * 255 + 0.5f);
                }
                break;
        }
    }

    private static void TakeWhiteOut(byte[] px)
    {
        for (int i = 0; i < px.Length; i += 4)
        {
            int a = px[i + 3]; if (a == 255) continue;
            for (int k = 0; k < 3; k++) px[i + k] = a == 0 ? (byte)0 : (byte)Math.Clamp(((px[i + k] - 255 + a) * 255 + a / 2) / a, 0, 255);
        }
    }

    private static byte[] Take(Stream s, int n) { var b = new byte[n]; s.ReadExactly(b); return b; }
    private static int Length(Stream s, long n) => n <= s.Length - s.Position ? checked((int)n) : throw new EndOfStreamException();
    private static long Section(Stream s, long n) => n >= 0 && n <= s.Length - s.Position ? s.Position + n : throw new EndOfStreamException();
    private static int U16(byte[] b, int at) => BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(at));
    private static long U32(byte[] b, int at) => BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(at));
    private static long U64(byte[] b, int at) => checked((long)BinaryPrimitives.ReadUInt64BigEndian(b.AsSpan(at)));
}
