using System.Numerics; using Mazesta.Diagnostics.Cpu.Cfd;
namespace Mazesta.Diagnostics.Gpu.Cfd;

/// <summary>
/// Particles drawn as one body of water, the way particle programs show it (screen-space fluid rendering): each splats the front of a
/// small ball and its thickness; the depths are smoothed, and every pixel is shaded from the slope of that surface - the backdrop seen
/// through the water, bent and tinted by its thickness, the sky mirrored at grazing angles, a glint of the sun - with white spray where
/// the water moves fast. Picture only: nothing here touches the simulation.
/// </summary>
internal sealed class WaterSurface
{
    private const float Radius = 0.9f, Range = 2.5f, None = float.MaxValue;   // in particle spacings
    private const int Band = 16, Smooth = 5;
    private readonly int _w, _h;
    private readonly float[] _depth, _across, _soft, _thick, _thickAcross, _foam;
    private readonly Vector3[] _back;
    private (float X, float Y, float Z, float Foam)[] _points = [], _sorted = [];
    private readonly int[] _start;
    private static readonly float[] Weights = [.. Enumerable.Range(0, Smooth + 1).Select(i => MathF.Exp(-i * i / (0.5f * Smooth * Smooth)))];
    private static readonly Vector3 Light = Vector3.Normalize(new(-0.45f, -0.65f, -0.6f)), Half = Vector3.Normalize(Light - Vector3.UnitZ);   // x right, y down, z away

    public WaterSurface(int width, int height)
    {
        _w = width; _h = height; int n = width * height; _start = new int[(height + Band - 1) / Band + 1];
        _depth = new float[n]; _across = new float[n]; _soft = new float[n]; _thick = new float[n]; _thickAcross = new float[n]; _foam = new float[n];
        // A studio's backdrop that stands still, so the vessel's own motion shows against it.
        _back = new Vector3[n];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                float down = (float)y / height; bool line = x % 80 == 0 || y % 80 == 0;
                _back[y * width + x] = Vector3.Lerp(new(0.17f, 0.21f, 0.27f), new(0.07f, 0.085f, 0.11f), down) + new Vector3(line ? 0.035f : 0);
            }
    }

    /// <summary>Draws <paramref name="count"/> particles over the backdrop into the canvas, on the simulation's threads.
    /// <paramref name="particle"/> gives a particle's place in the picture's world and its speed.</summary>
    public void Draw(Canvas3D canvas, PinnedCrew crew, int count, Func<int, (Vector3 At, float Speed)> particle)
    {
        if (_points.Length < count) { _points = new (float, float, float, float)[count + count / 4]; _sorted = new (float, float, float, float)[_points.Length]; }
        Parallel(crew, count, (from, to) =>
        {
            for (int i = from; i < to; i++)
            {
                var (at, speed) = particle(i);
                _points[i] = canvas.Project(at, out var s) && s.X > -Band && s.X < _w + Band && s.Y > -Band && s.Y < _h + Band
                    ? (s.X, s.Y, 1 / s.Z, Math.Clamp((speed - 2.5f) / 2, 0, 1)) : (0, 0, 0, 0);
            }
        });
        // The particles in order of the band of rows their centres fall in.
        int bands = _start.Length - 1; var counts = new int[bands];
        for (int i = 0; i < count; i++) if (_points[i].Z > 0) counts[Math.Clamp((int)_points[i].Y / Band, 0, bands - 1)]++;
        for (int b = 0; b < bands; b++) _start[b + 1] = _start[b] + counts[b];
        Array.Clear(counts);
        for (int i = 0; i < count; i++) if (_points[i].Z > 0) { int b = Math.Clamp((int)_points[i].Y / Band, 0, bands - 1); _sorted[_start[b] + counts[b]++] = _points[i]; }
        float focal = canvas.Focal;
        Parallel(crew, bands, (from, to) => { for (int b = from; b < to; b++) Splat(b, focal); });
        Parallel(crew, _h, (from, to) => { for (int y = from; y < to; y++) Blur(y, 1, _depth, _across, _thick, _thickAcross); });
        Parallel(crew, _h, (from, to) => { for (int y = from; y < to; y++) Blur(y, _w, _across, _soft, _thickAcross, _thick); });
        Parallel(crew, _h, (from, to) => { for (int y = from; y < to; y++) for (int x = 0; x < _w; x++) canvas.Pixels[y * _w + x] = Pixel(x, y, focal); });
    }

    private static void Parallel(PinnedCrew crew, int count, Action<int, int> work) => crew.Run(worker => crew.Each(worker, count, work));

    private void Splat(int band, float focal)
    {
        int top = band * Band, bottom = Math.Min(_h, top + Band), from = top * _w, length = (bottom - top) * _w;
        Array.Fill(_depth, None, from, length); Array.Clear(_thick, from, length); Array.Clear(_foam, from, length);
        for (int i = _start[Math.Max(0, band - 1)]; i < _start[Math.Min(_start.Length - 1, band + 2)]; i++)
        {
            var (px, py, z, foam) = _sorted[i];
            float r = Math.Clamp(focal * Radius / z, 1, Band - 1);
            int y0 = Math.Max(top, (int)(py - r)), y1 = Math.Min(bottom - 1, (int)(py + r)), x0 = Math.Max(0, (int)(px - r)), x1 = Math.Min(_w - 1, (int)(px + r));
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    float dx = (x + 0.5f - px) / r, dy = (y + 0.5f - py) / r, d = dx * dx + dy * dy;
                    if (d > 1) continue;
                    float nz = MathF.Sqrt(1 - d); int at = y * _w + x;
                    _depth[at] = MathF.Min(_depth[at], z - nz * Radius);
                    _thick[at] += nz * Radius * 0.5f; _foam[at] += foam * nz;
                }
        }
    }

    /// <summary>One direction of the smoothing: a surface's depth is averaged only with depths near it, so separate sheets of water do not
    /// melt into one; the thickness with all around it.</summary>
    private void Blur(int y, int step, float[] depth, float[] into, float[] thick, float[] thickInto)
    {
        for (int x = 0; x < _w; x++)
        {
            int at = y * _w + x; float z = depth[at], sum = 0, weight = 0, t = 0, tw = 0;
            for (int k = -Smooth; k <= Smooth; k++)
            {
                if (step == 1 ? (uint)(x + k) >= _w : (uint)(y + k) >= _h) continue;
                int j = at + k * step; float w = Weights[Math.Abs(k)];
                t += w * thick[j]; tw += w;
                if (z != None && depth[j] != None && MathF.Abs(depth[j] - z) < Range) { sum += w * depth[j]; weight += w; }
            }
            into[at] = weight > 0 ? sum / weight : None; thickInto[at] = t / tw;
        }
    }

    private uint Pixel(int x, int y, float focal)
    {
        int at = y * _w + x; float z = _soft[at];
        if (z == None) return Rgb(_back[at]);
        // The slope towards whichever neighbour lies nearer in depth, so an edge's drop does not tilt the surface.
        float Slope(bool before, bool after, int step)
        {
            float a = before && _soft[at - step] != None ? z - _soft[at - step] : None, b = after && _soft[at + step] != None ? _soft[at + step] - z : None;
            float d = MathF.Abs(a) < MathF.Abs(b) ? a : b;
            return d == None ? 0 : d * focal / z;
        }
        var n = Vector3.Normalize(new(Slope(x > 0, x < _w - 1, 1), Slope(y > 0, y < _h - 1, _w), -1));
        float facing = Math.Clamp(-n.Z, 0, 1), away = 1 - facing, mirror = 0.03f + 0.97f * away * away * away * away * away, t = _thick[at];
        var behind = _back[Math.Clamp(y + (int)(n.Y * 22), 0, _h - 1) * _w + Math.Clamp(x + (int)(n.X * 22), 0, _w - 1)];
        var clear = new Vector3(MathF.Exp(-0.12f * t), MathF.Exp(-0.032f * t), MathF.Exp(-0.014f * t));
        var deep = new Vector3(0.07f, 0.45f, 0.78f) * (0.72f + 0.5f * MathF.Max(0, Vector3.Dot(n, Light)));
        var colour = Vector3.Lerp(behind * clear * 1.6f, deep, 1 - MathF.Exp(-0.09f * t));
        var sky = Vector3.Lerp(new(0.78f, 0.86f, 0.93f), new(0.36f, 0.58f, 0.88f), Math.Clamp(-n.Y * 1.5f, 0, 1));
        colour = Vector3.Lerp(colour, sky, mirror);
        float shine = MathF.Max(0, Vector3.Dot(n, Half)); shine *= shine; shine *= shine; shine *= shine; shine *= shine; shine *= shine;
        colour += new Vector3(0.75f * shine);
        return Rgb(Vector3.Lerp(colour, new(0.9f, 0.95f, 0.98f), 0.8f * (1 - MathF.Exp(-0.16f * _foam[at]))));
    }

    private static uint Rgb(Vector3 c) => (uint)((int)(255 * Math.Clamp(c.X, 0, 1)) << 16 | (int)(255 * Math.Clamp(c.Y, 0, 1)) << 8 | (int)(255 * Math.Clamp(c.Z, 0, 1)));
}
