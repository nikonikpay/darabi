using System.Buffers.Binary; using System.IO.Compression;
namespace Mazesta.Core.Pictures;

/// <summary>
/// The small picture a design program keeps inside its own file, for the kinds Windows has no thumbnail for without that program: AutoCAD, 3ds Max, SketchUp, Blender, Photoshop, Illustrator, InDesign and
/// the ones that are a zip (CorelDRAW, Office, 3MF, Krita). Found and handed on as a picture file (PNG, JPEG, BMP or WMF); never drawn from the file's contents. Null when it keeps none.
/// Every length the file gives is checked against what was read.
/// </summary>
public static class FileThumbs
{
    private const int Most = 16 << 20;
    private static readonly byte[] DwgMark = [0x1F, 0x25, 0x6D, 0x07, 0xD4, 0x36, 0x28, 0x28, 0x9D, 0x57, 0xCA, 0x3F, 0x9D, 0x44, 0x10, 0x2B], Png = [0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10];
    private static readonly HashSet<string> Zips = new([".cdr", ".docx", ".xlsx", ".pptx", ".odt", ".ods", ".odp", ".3mf", ".kra", ".ora", ".sketch"], StringComparer.OrdinalIgnoreCase);

    /// <param name="ext">the file's extension, with its dot</param>
    public static byte[]? Read(Stream file, string ext)
    {
        try
        {
            return ext.ToLowerInvariant() switch
            {
                ".dwg" or ".dwt" => Dwg(file), ".skp" => Skp(Head(file, 4 << 20)), ".blend" => Blend(Unzipped(file)), ".psd" or ".psb" => Psd(Head(file, 4 << 20)), ".ai" or ".ait" or ".eps" or ".indd" or ".indt" => Adobe(Head(file, 32 << 20)), var e when Zips.Contains(e) => Zip(file), _ => null,
            };
        }
        catch (Exception e) when (e is ArgumentOutOfRangeException or IndexOutOfRangeException or OverflowException or InvalidDataException or EndOfStreamException) { return null; }
    }

    private static byte[] Head(Stream s, int most) { var b = new byte[(int)Math.Min(most, s.Length)]; s.ReadExactly(b); return b; }
    private static int I32(ReadOnlySpan<byte> b, int at) => BinaryPrimitives.ReadInt32LittleEndian(b[at..]);
    private static int U16(ReadOnlySpan<byte> b, int at) => BinaryPrimitives.ReadUInt16LittleEndian(b[at..]);

    // AutoCAD: the place of the preview is at byte 13; behind its mark a list of pictures: a BMP without its file header, or a PNG in the newer versions
    private static byte[]? Dwg(Stream s)
    {
        var head = Head(s, 32); if (!head.AsSpan().StartsWith("AC10"u8)) return null;
        long at = (uint)I32(head, 13); if (at == 0 || at + 21 > s.Length) return null;
        s.Position = at; var list = new byte[(int)Math.Min(s.Length - at, 21 + 9 * 8)]; s.ReadExactly(list); if (!list.AsSpan().StartsWith(DwgMark)) return null;
        for (int i = 0; i < Math.Min((int)list[20], 8); i++)
        {
            int kind = list[21 + 9 * i], start = I32(list, 22 + 9 * i), size = I32(list, 26 + 9 * i); if (kind is not (2 or 6) || size is < 40 or > Most) continue;
            s.Position = start; var picture = new byte[size]; s.ReadExactly(picture); return kind == 6 ? picture : Bmp(picture);
        }
        return null;
    }

    private static byte[] Bmp(byte[] dib)
    {
        int bits = U16(dib, 14), used = I32(dib, 32), colours = used is > 0 and <= 256 ? used : bits <= 8 ? 1 << bits : 0, masks = I32(dib, 16) == 3 && I32(dib, 0) == 40 ? 12 : 0; var file = new byte[14 + dib.Length];
        file[0] = (byte)'B'; file[1] = (byte)'M'; BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(2), file.Length); BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(10), 14 + I32(dib, 0) + masks + colours * 4); dib.CopyTo(file, 14); return file;
    }

    // SketchUp: the first PNG in the file is the model's picture
    private static byte[]? Skp(byte[] b)
    {
        int from = b.AsSpan().IndexOf(Png); if (from < 0) return null;
        int end = b.AsSpan(from).IndexOf("IEND"u8); return end < 0 ? null : b[from..(from + end + 8)];
    }

    // Blender: the block "TEST" holds width, height and the points from the bottom row up, R G B A. Files of before version 3 may be packed (gzip); the later packing (zstd) is undone by the caller.
    private static byte[] Unzipped(Stream s)
    {
        var b = Head(s, 2 << 20); if (!b.AsSpan().StartsWith((byte[])[0x1F, 0x8B])) return b;
        s.Position = 0; using var open = new System.IO.Compression.GZipStream(s, System.IO.Compression.CompressionMode.Decompress, true); var plain = new byte[2 << 20]; return plain[..open.ReadAtLeast(plain, plain.Length, false)];
    }

    private static byte[]? Blend(byte[] b)
    {
        if (!b.AsSpan().StartsWith("BLENDER"u8)) return null;
        bool long64 = b[7] is (byte)'1'; int at = long64 ? 17 : 12, head = long64 ? 32 : b[7] == '_' ? 20 : 24;   // version 5's file header names its own length, and its blocks have wider ones
        while (at + head + 8 < b.Length)
        {
            long size = long64 ? BinaryPrimitives.ReadInt64LittleEndian(b.AsSpan(at + 16)) : I32(b, at + 4); if (size < 0 || at + head + size > b.Length) return null;
            if (b.AsSpan(at, 4).SequenceEqual("TEST"u8))
            {
                int w = I32(b, at + head), h = I32(b, at + head + 4); if (w is < 1 or > 2048 || h is < 1 or > 2048 || 8 + 4L * w * h > size) return null;
                int from = at + head + 8; return Bmp32(w, h, (x, y) => { int p = from + 4 * ((h - 1 - y) * w + x); return (b[p], b[p + 1], b[p + 2], b[p + 3]); });
            }
            at += head + (int)size;
        }
        return null;
    }

    // Photoshop: resource 1036, a JPEG behind 28 bytes about it
    private static byte[]? Psd(byte[] b)
    {
        int at = b.AsSpan().IndexOf((byte[])[(byte)'8', (byte)'B', (byte)'I', (byte)'M', 0x04, 0x0C]); if (at < 0) return null;
        at += 6; at += (b[at] + 2) & ~1; int size = BinaryPrimitives.ReadInt32BigEndian(b.AsSpan(at)); at += 4 + 28;
        return size > 28 && b[at] == 0xFF && b[at + 1] == 0xD8 ? b[at..(at + size - 28)] : null;
    }

    // Illustrator and InDesign: a JPEG written as letters in the file's description, or the older small picture: a palette of 256 colours and the points, in hex, where FD n v is n times v
    private static byte[]? Adobe(byte[] b)
    {
        int at = b.AsSpan().IndexOf("<xmpGImg:image>"u8), end = at < 0 ? -1 : b.AsSpan(at).IndexOf("</xmpGImg:image>"u8);
        if (end > 15) { try { return Convert.FromBase64String(System.Text.Encoding.ASCII.GetString(b, at + 15, end - 15).Replace("&#xA;", "").Replace("&#xD;", "")); } catch (FormatException) { } }
        at = b.AsSpan().IndexOf("%AI7_Thumbnail: "u8); if (at < 0) return null;
        var head = System.Text.Encoding.ASCII.GetString(b, at + 16, 24).Split([' ', '\r', '\n']); int w = int.TryParse(head[0], out int x) ? x : 0, h = int.TryParse(head[1], out int y) ? y : 0; if (w is < 1 or > 512 || h is < 1 or > 512 || head[2] != "8") return null;
        int from = at + b.AsSpan(at).IndexOf("Hex Bytes"u8) + 9, to = at + b.AsSpan(at).IndexOf("%%EndData"u8); var hex = new List<byte>(); for (int i = from; i < to; i++) if (char.IsAsciiHexDigit((char)b[i])) hex.Add(b[i]);
        var data = Convert.FromHexString(System.Text.Encoding.ASCII.GetString([.. hex])); var points = new List<byte>(w * h);
        for (int i = 768; i < data.Length && points.Count < w * h; i++) if (data[i] == 0xFD && i + 2 < data.Length) { points.AddRange(Enumerable.Repeat(data[i + 2], data[i + 1])); i += 2; } else points.Add(data[i]);
        if (points.Count < w * h) return null;
        return Bmp32(w, h, (px, line) => { int c = 3 * points[line * w + px]; return (data[c], data[c + 1], data[c + 2], (byte)255); });
    }

    private static byte[] Bmp32(int w, int h, Func<int, int, (byte R, byte G, byte B, byte A)> point)
    {
        var dib = new byte[40 + 4 * w * h]; BinaryPrimitives.WriteInt32LittleEndian(dib, 40); BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(4), w); BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(8), h); dib[12] = 1; dib[14] = 32;
        for (int y = h - 1, to = 40; y >= 0; y--) for (int x = 0; x < w; x++, to += 4) (dib[to + 2], dib[to + 1], dib[to], dib[to + 3]) = point(x, y);
        return Bmp(dib);
    }

    private static byte[]? Zip(Stream s)
    {
        using var zip = new ZipArchive(s, ZipArchiveMode.Read, leaveOpen: true);
        var e = zip.Entries.Where(e => e.Length is > 0 and < Most && Path.GetExtension(e.Name).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".bmp" && (e.FullName.Contains("thumbnail", StringComparison.OrdinalIgnoreCase) || e.FullName.StartsWith("preview", StringComparison.OrdinalIgnoreCase))).MaxBy(e => e.Length); if (e is null) return null;
        using var from = e.Open(); var b = new byte[e.Length]; from.ReadExactly(b); return b;
    }

    /// <summary>3ds Max (and other old compound files): the picture in the summary information, a metafile or a bitmap in clipboard form.</summary>
    public static byte[]? Summary(byte[] b)
    {
        try
        {
            int set = I32(b, 44), count = I32(b, set + 4);
            for (int i = 0; i < Math.Min(count, 64); i++)
            {
                if (I32(b, set + 8 + 8 * i) != 17) continue;   // PIDSI_THUMBNAIL
                int at = set + I32(b, set + 12 + 8 * i), size = I32(b, at + 4); if (I32(b, at) != 71 /* VT_CF */ || I32(b, at + 8) != -1 || size < 60) return null;
                int kind = I32(b, at + 12); var data = b.AsSpan(at + 16, size - 8);
                if (kind == 8 /* CF_DIB */) return Bmp(data.ToArray());
                if (kind != 3 /* CF_METAFILEPICT: its unit, width and height, then the metafile */) return null;
                int w = U16(data, 2), h = U16(data, 4); if (U16(data, 0) == 8 || w == 0 || h == 0) { w = 512; h = 384; }
                // the header that says how large it is, which a metafile in a file of its own has
                var file = new byte[22 + data.Length - 8]; var head = file.AsSpan(); BinaryPrimitives.WriteUInt32LittleEndian(head, 0x9AC6CDD7); BinaryPrimitives.WriteUInt16LittleEndian(head[10..], (ushort)w); BinaryPrimitives.WriteUInt16LittleEndian(head[12..], (ushort)h); BinaryPrimitives.WriteUInt16LittleEndian(head[14..], 96);
                int sum = 0; for (int k = 0; k < 20; k += 2) sum ^= U16(file, k); BinaryPrimitives.WriteUInt16LittleEndian(head[20..], (ushort)sum); data[8..].CopyTo(head[22..]); return file;
            }
            return null;
        }
        catch (Exception e) when (e is ArgumentOutOfRangeException or IndexOutOfRangeException or OverflowException) { return null; }
    }
}
