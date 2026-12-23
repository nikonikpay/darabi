using System.Buffers.Binary; using System.Globalization;
namespace Mazesta.Core.Pictures;

/// <summary>
/// Draws an STL model from the front, the right and a little above, its Z axis up as printers have it. The file keeps no picture, and Windows has no viewer for it. It is read twice from the
/// disk, for its size and then for the drawing, and its triangles are never held: a model of millions of them takes no memory of its own.
/// </summary>
public static class StlPicture
{
    private delegate void Triangle(ReadOnlySpan<double> nine);
    private const double Turn = 35 * Math.PI / 180, Tilt = 25 * Math.PI / 180;

    /// <returns>width × width points, B G R A, nothing drawn being clear; null for a file that is no STL or holds no surface</returns>
    /// <param name="stop">asked now and then: true gives the drawing up</param>
    public static byte[]? Draw(Stream file, int width, Func<bool>? stop = null)
    {
        double[] low = [double.MaxValue, double.MaxValue], high = [double.MinValue, double.MinValue];
        if (!Walk(file, stop, t => { for (int i = 0; i < 9; i += 3) { var (u, v, _) = See(t[i], t[i + 1], t[i + 2]); low[0] = Math.Min(low[0], u); high[0] = Math.Max(high[0], u); low[1] = Math.Min(low[1], v); high[1] = Math.Max(high[1], v); } })) return null;
        double span = Math.Max(high[0] - low[0], high[1] - low[1]); if (!(span > 0) || !double.IsFinite(span)) return null;
        double k = width * 0.94 / span, left = width / 2.0 - k * (low[0] + high[0]) / 2, top = width / 2.0 + k * (low[1] + high[1]) / 2;
        var points = new byte[4 * width * width]; var near = new float[width * width]; Array.Fill(near, float.MaxValue);
        return Walk(file, stop, t =>
        {
            var (ax, ay, az) = See(t[0], t[1], t[2]); var (bx, by, bz) = See(t[3], t[4], t[5]); var (cx, cy, cz) = See(t[6], t[7], t[8]);
            // the side's direction, turned to the eye: many files have it, or their own written one, the wrong way round
            double ex = bx - ax, ey = by - ay, ez = bz - az, fx = cx - ax, fy = cy - ay, fz = cz - az, nx = ey * fz - ez * fy, ny = ez * fx - ex * fz, nz = ex * fy - ey * fx, long1 = Math.Sqrt(nx * nx + ny * ny + nz * nz);
            if (!(long1 > 0)) return; if (nz > 0) long1 = -long1;
            double light = 0.30 + 0.70 * Math.Max(0, (-0.45 * nx + 0.65 * ny - 0.61 * nz) / long1);
            ax = left + k * ax; bx = left + k * bx; cx = left + k * cx; ay = top - k * ay; by = top - k * by; cy = top - k * cy;
            double area = (bx - ax) * (cy - ay) - (by - ay) * (cx - ax); int x0 = Edge(Math.Min(ax, Math.Min(bx, cx))), x1 = Edge(Math.Max(ax, Math.Max(bx, cx))), y0 = Edge(Math.Min(ay, Math.Min(by, cy))), y1 = Edge(Math.Max(ay, Math.Max(by, cy)));
            for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++)
            {
                double z = Math.Min(az, Math.Min(bz, cz));
                if (x1 > x0 || y1 > y0)   // one smaller than a point is that point
                {
                    double px = x + 0.5, py = y + 0.5, q = ((px - ax) * (cy - ay) - (py - ay) * (cx - ax)) / area, r = ((bx - ax) * (py - ay) - (by - ay) * (px - ax)) / area; if (!(q >= 0 && r >= 0 && q + r <= 1)) continue;
                    z = az + q * (bz - az) + r * (cz - az);
                }
                int at = y * width + x; if (z >= near[at]) continue; near[at] = (float)z;
                points[4 * at] = (byte)(214 * light); points[4 * at + 1] = (byte)(190 * light); points[4 * at + 2] = (byte)(170 * light); points[4 * at + 3] = 255;
            }
        }) ? points : null;
        int Edge(double v) => (int)Math.Clamp(v, 0, width - 1);
    }

    // across, up, away from the eye
    private static (double U, double V, double Z) See(double x, double y, double z)
    {
        double u = x * Math.Cos(Turn) + y * Math.Sin(Turn), away = y * Math.Cos(Turn) - x * Math.Sin(Turn); return (u, z * Math.Cos(Tilt) + away * Math.Sin(Tilt), away * Math.Cos(Tilt) - z * Math.Sin(Tilt));
    }

    private static bool Walk(Stream file, Func<bool>? stop, Triangle each)
    {
        Span<double> t = stackalloc double[9]; bool any = false; file.Position = 0; var head = new byte[(int)Math.Min(file.Length, 256)]; file.ReadExactly(head);
        if (Start(head, file.Length, out long count) is var start && start > 0)
        {
            file.Position = start; var part = new byte[50 * 20_000];
            while (count > 0)
            {
                if (stop?.Invoke() == true) return false; int take = (int)Math.Min(count, 20_000); file.ReadExactly(part, 0, take * 50); count -= take;
                for (int i = 0; i < take; i++) { for (int n = 0; n < 9; n++) t[n] = BinaryPrimitives.ReadSingleLittleEndian(part.AsSpan(50 * i + 12 + 4 * n)); if (Whole(t)) { any = true; each(t); } }
            }
            return any;
        }
        if (!head.AsSpan().TrimStart(" \t\r\n"u8).StartsWith("solid"u8)) return false;
        file.Position = 0; using var text = new StreamReader(file, leaveOpen: true); int have = 0, lines = 0;
        while (text.ReadLine() is { } line)
        {
            if (++lines % 20_000 == 0 && stop?.Invoke() == true) return false;
            var s = line.AsSpan().Trim(); if (s.StartsWith("outer", StringComparison.OrdinalIgnoreCase)) have = 0; if (have == 9 || !s.StartsWith("vertex", StringComparison.OrdinalIgnoreCase)) continue;
            s = s[6..]; for (int i = 0; i < 3; i++) { s = s.TrimStart(); int end = s.IndexOfAny(' ', '\t'); if (end < 0) end = s.Length; t[have++] = double.TryParse(s[..end], NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : double.NaN; s = s[end..]; }
            if (have == 9 && Whole(t)) { any = true; each(t); }
        }
        return any;
    }

    private static bool Whole(ReadOnlySpan<double> t) { foreach (double v in t) if (!double.IsFinite(v)) return false; return true; }

    // where the triangles of a binary file begin. Its title is 80 bytes, but some programs write a longer one; the count behind it tells, by the file's length. A binary file may open with "solid" too.
    private static int Start(byte[] head, long length, out long count)
    {
        for (int at = 80; at + 4 <= head.Length; at++) { count = BinaryPrimitives.ReadUInt32LittleEndian(head.AsSpan(at)); if (count > 0 && at + 4 + 50 * count == length) return at + 4; }
        count = head.Length < 84 ? 0 : BinaryPrimitives.ReadUInt32LittleEndian(head.AsSpan(80)); return count > 0 && 84 + 50 * count < length && !head.AsSpan().StartsWith("solid"u8) ? 84 : 0;
    }
}
