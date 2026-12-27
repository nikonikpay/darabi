namespace Mazesta.Core.Cooler;

/// <summary>
/// An animation written as the GIF that cooler screens decode: whole frames, one set of colours for all, looping for ever and never interlaced (a Ryujin shows an
/// interlaced one as squashed copies). When it is over the size allowed, it is written with fewer colours, then with half the frames, each standing twice as long.
/// </summary>
public static class ScreenGif
{
    private const int Clear = 256, End = 257, Bins = 32768;

    /// <param name="frames">Each frame's pixels, three bytes each in the order red, green, blue.</param>
    public static byte[] Encode(IReadOnlyList<byte[]> frames, IReadOnlyList<int> delaysMs, int width, int height, int maxBytes)
    {
        if (frames.Count == 0 || frames.Count != delaysMs.Count || frames.Any(f => f.Length != width * height * 3)) throw new ArgumentException("Frames, delays and size do not agree.", nameof(frames));
        while (true)
        {
            foreach (int colours in new[] { 256, 128, 64 }) if (Write(frames, delaysMs, width, height, colours) is var gif && gif.Length <= maxBytes) return gif;
            if (frames.Count == 1) throw new ArgumentException("The picture does not fit.", nameof(maxBytes));
            var d = delaysMs; frames = [.. frames.Where((_, i) => i % 2 == 0)]; delaysMs = [.. Enumerable.Range(0, frames.Count).Select(i => d[2 * i] + (2 * i + 1 < d.Count ? d[2 * i + 1] : 0))];
        }
    }

    private static byte[] Write(IReadOnlyList<byte[]> frames, IReadOnlyList<int> delaysMs, int width, int height, int colours)
    {
        var (palette, index) = Palette(frames, colours);
        using var o = new MemoryStream();
        void Word(int v) { o.WriteByte((byte)v); o.WriteByte((byte)(v >> 8)); }
        o.Write("GIF89a"u8); Word(width); Word(height); o.Write([0xF7, 0, 0]);   // one table of 256 colours for the whole file
        o.Write(palette);
        o.Write([0x21, 0xFF, 0x0B, .. "NETSCAPE2.0"u8, 0x03, 0x01, 0, 0, 0]);
        var pixels = new byte[width * height];
        for (int f = 0; f < frames.Count; f++)
        {
            var rgb = frames[f];
            for (int i = 0, p = 0; i < pixels.Length; i++, p += 3) pixels[i] = index[Bin(rgb[p], rgb[p + 1], rgb[p + 2])];
            o.Write([0x21, 0xF9, 0x04, 0x04]); Word(Math.Clamp((delaysMs[f] + 5) / 10, 2, ushort.MaxValue)); o.Write([0, 0]);   // decoders stretch anything under 0.02 s
            o.WriteByte(0x2C); Word(0); Word(0); Word(width); Word(height); o.Write([0, 8]);
            var data = Lzw(pixels);
            for (int at = 0; at < data.Length; at += 255) { int n = Math.Min(255, data.Length - at); o.WriteByte((byte)n); o.Write(data, at, n); }
            o.WriteByte(0);
        }
        o.WriteByte(0x3B);
        return o.ToArray();
    }

    private static int Bin(byte r, byte g, byte b) => (r >> 3) << 10 | (g >> 3) << 5 | b >> 3;

    /// <summary>Median cut over the colours used, taken in 32 steps a channel; also which colour stands for each of those steps.</summary>
    private static (byte[] Table, byte[] Index) Palette(IReadOnlyList<byte[]> frames, int colours)
    {
        var count = new long[Bins]; var sum = new long[3 * Bins];
        foreach (var f in frames) for (int p = 0; p < f.Length; p += 3) { int b = Bin(f[p], f[p + 1], f[p + 2]); count[b]++; for (int c = 0; c < 3; c++) sum[3 * b + c] += f[p + c]; }
        static int Part(int bin, int c) => bin >> (10 - 5 * c) & 31;
        static (int Spread, int Channel) Widest(int[] box) => Enumerable.Range(0, 3).Select(c => (box.Max(b => Part(b, c)) - box.Min(b => Part(b, c)), c)).Max();
        var boxes = new List<(int[] Bins, int Spread, int Channel, double Weight)>();
        void Add(int[] box) { var (spread, channel) = Widest(box); boxes.Add((box, spread, channel, spread * Math.Log(1 + box.Sum(b => count[b])))); }
        Add([.. Enumerable.Range(0, Bins).Where(b => count[b] > 0)]);
        while (boxes.Count < colours && boxes.MaxBy(b => b.Weight) is { Spread: > 0 } widest)
        {
            boxes.Remove(widest);
            var sorted = widest.Bins.OrderBy(b => Part(b, widest.Channel)).ToArray(); long half = sorted.Sum(b => count[b]) / 2, seen = count[sorted[0]]; int cut = 1;
            while (cut < sorted.Length - 1 && seen < half) seen += count[sorted[cut++]];
            Add(sorted[..cut]); Add(sorted[cut..]);
        }
        var table = new byte[768]; var index = new byte[Bins];
        for (int i = 0; i < boxes.Count; i++)
        {
            long n = boxes[i].Bins.Sum(b => count[b]);
            for (int c = 0; c < 3; c++) table[3 * i + c] = (byte)(boxes[i].Bins.Sum(b => sum[3 * b + c]) / n);
            foreach (int b in boxes[i].Bins) index[b] = (byte)i;
        }
        return (table, index);
    }

    private static byte[] Lzw(byte[] pixels)
    {
        var output = new List<byte>(pixels.Length / 2); int held = 0, bits = 0, size = 9, next = End + 1, prefix = pixels[0];
        void Put(int code) { held |= code << bits; for (bits += size; bits >= 8; bits -= 8) { output.Add((byte)held); held >>= 8; } }
        var known = new Dictionary<int, int>();
        Put(Clear);
        for (int i = 1; i < pixels.Length; i++)
        {
            int key = prefix << 8 | pixels[i];
            if (known.TryGetValue(key, out int code)) { prefix = code; continue; }
            Put(prefix);
            if (next < 4096) { known[key] = next++; if (next > 1 << size && size < 12) size++; }
            else { Put(Clear); known.Clear(); size = 9; next = End + 1; }
            prefix = pixels[i];
        }
        Put(prefix);
        if (next == 1 << size && size < 12) size++;   // the reader has added one more code by now and may already expect the wider size
        Put(End);
        if (bits > 0) output.Add((byte)held);
        return [.. output];
    }
}
