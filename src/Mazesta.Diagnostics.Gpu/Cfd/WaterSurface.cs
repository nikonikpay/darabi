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
    public const float None = float.MaxValue;
    private const float Radius = 0.9f;   // in particle spacings
    private const int Band = 8;   // a band of rows is wider than a particle's radius on the screen
    private readonly int _w, _h, _smooth; private readonly float _range;   // the range in particle spacings
    private readonly float[] _depth, _across, _soft, _thick, _thickAcross, _foam, _speed, _speedAcross;
    private readonly Vector3[] _back;
    private (float X, float Y, float Z, float Speed)[] _points = [], _sorted = [];
    private readonly int[] _start; private int[][] _counts = [];
    private readonly float[] _weights; private float[]? _limit;
    private static readonly Vector3 Light = Vector3.Normalize(new(-0.45f, -0.65f, -0.6f)), Half = Vector3.Normalize(Light - Vector3.UnitZ);   // x right, y down, z away

    /// <param name="smooth">How many pixels each way the surface is smoothed over.</param>
    /// <param name="range">How far apart in depth, in particle spacings, two pixels may be and still be one surface.</param>
    public WaterSurface(int width, int height, int smooth = 5, float range = 2.5f)
    {
        _smooth = smooth; _range = range; _weights = [.. Enumerable.Range(0, smooth + 1).Select(i => MathF.Exp(-i * i / (0.5f * smooth * smooth)))];
        _w = width; _h = height; int n = width * height; _start = new int[(height + Band - 1) / Band + 1];
        _depth = new float[n]; _across = new float[n]; _soft = new float[n]; _thick = new float[n]; _thickAcross = new float[n]; _foam = new float[n]; _speed = new float[n]; _speedAcross = new float[n];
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
    /// <paramref name="particle"/> gives a particle's place in the picture's world and its speed.
    /// <paramref name="limit"/>, where given, is the depth of what stands before the water at each pixel, and <paramref name="shade"/> colours
    /// a pixel itself from the water's depth there (None: no water), its slope as the camera sees it, its thickness and its foam.</summary>
    public void Draw(Canvas3D canvas, PinnedCrew crew, int count, Func<int, (Vector3 At, float Speed)> particle, float[]? limit = null, Func<int, int, float, Vector3, float, float, uint>? shade = null)
    {
        _limit = limit;
        if (_points.Length < count) { _points = new (float, float, float, float)[count + count / 4]; _sorted = new (float, float, float, float)[_points.Length]; }
        // The particles onto the screen and into the order of the bands of rows their centres fall in: counted by thread, then placed
        // thread after thread within each band, so the order is the particles' own.
        int bands = _start.Length - 1;
        if (_counts.Length != crew.Count) _counts = [.. Enumerable.Range(0, crew.Count).Select(_ => new int[bands])];
        int BandOf(float y) => Math.Clamp((int)y / Band, 0, bands - 1);
        crew.Run(worker =>
        {
            var (from, to) = crew.Share(worker, count); var mine = _counts[worker]; Array.Clear(mine);
            for (int i = from; i < to; i++)
            {
                var (at, speed) = particle(i);
                _points[i] = canvas.Project(at, out var s) && s.X > -Band && s.X < _w + Band && s.Y > -Band && s.Y < _h + Band
                    ? (s.X, s.Y, 1 / s.Z, speed) : default;
                if (_points[i].Z > 0) mine[BandOf(_points[i].Y)]++;
            }
            crew.Meet();
            if (worker == 0)
            {
                int next = 0;
                for (int b = 0; b < bands; b++) { _start[b] = next; foreach (var c in _counts) { int n = c[b]; c[b] = next; next += n; } }
                _start[bands] = next;
            }
            crew.Meet();
            for (int i = from; i < to; i++) if (_points[i].Z > 0) _sorted[mine[BandOf(_points[i].Y)]++] = _points[i];
        });
        float focal = canvas.Focal;
        Parallel(crew, bands, (from, to) => { for (int b = from; b < to; b++) Splat(b, focal); });
        Parallel(crew, _h, (from, to) => { for (int y = from; y < to; y++) Blur(y, 1, _depth, _across, _thick, _thickAcross, _speed, _speedAcross); });
        Parallel(crew, _h, (from, to) => { for (int y = from; y < to; y++) Blur(y, _w, _across, _soft, _thickAcross, _thick, _speedAcross, _speed); });
        Parallel(crew, _h, (from, to) => { for (int y = from; y < to; y++) for (int x = 0; x < _w; x++) canvas.Pixels[y * _w + x] = shade is null ? Pixel(x, y, focal) : _soft[y * _w + x] is var z && z == None ? shade(x, y, None, default, 0, 0) : shade(x, y, z, Slopes(x, y, focal), _thick[y * _w + x], _foam[y * _w + x]); });
    }

    private static void Parallel(PinnedCrew crew, int count, Action<int, int> work) => crew.Run(worker => crew.Each(worker, count, work));

    private void Splat(int band, float focal)
    {
        int top = band * Band, bottom = Math.Min(_h, top + Band), from = top * _w, length = (bottom - top) * _w;
        Array.Fill(_depth, None, from, length); Array.Clear(_thick, from, length); Array.Clear(_foam, from, length); Array.Clear(_speed, from, length);
        for (int i = _start[Math.Max(0, band - 1)]; i < _start[Math.Min(_start.Length - 1, band + 2)]; i++)
        {
            var (px, py, z, speed) = _sorted[i];
            float foam = Math.Clamp((speed - 2.5f) / 2, 0, 1);
            float r = Math.Clamp(focal * Radius / z, 1, Band - 1);
            int y0 = Math.Max(top, (int)(py - r)), y1 = Math.Min(bottom - 1, (int)(py + r)), x0 = Math.Max(0, (int)(px - r)), x1 = Math.Min(_w - 1, (int)(px + r));
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    float dx = (x + 0.5f - px) / r, dy = (y + 0.5f - py) / r, d = dx * dx + dy * dy;
                    if (d > 1) continue;
                    float nz = MathF.Sqrt(1 - d); int at = y * _w + x; if (_limit is not null && z > _limit[at]) continue;
                    _depth[at] = MathF.Min(_depth[at], z - nz * Radius);
                    _thick[at] += nz * Radius * 0.5f; _foam[at] += foam * nz; _speed[at] += speed * nz;
                }
        }
    }

    /// <summary>One direction of the smoothing: a surface's depth is averaged only with depths near it, so separate sheets of water do not
    /// melt into one, and only in pairs, one from each side, so that a surface seen at a low angle is not pulled to the side that stays in
    /// range; the thickness and the speed with all around them.</summary>
    private void Blur(int y, int step, float[] depth, float[] into, float[] thick, float[] thickInto, float[] speed, float[] speedInto)
    {
        for (int x = 0; x < _w; x++)
        {
            int at = y * _w + x; float z = depth[at], sum = 0, weight = 0, t = 0, v = 0, tw = 0;
            int place = step == 1 ? x : y, end = step == 1 ? _w : _h;
            for (int k = -_smooth; k <= _smooth; k++)
            {
                if ((uint)(place + k) >= end) continue;
                int j = at + k * step; float w = _weights[Math.Abs(k)];
                t += w * thick[j]; v += w * speed[j]; tw += w;
            }
            if (z != None)
            {
                sum = z; weight = 1;
                for (int k = 1; k <= _smooth && place - k >= 0 && place + k < end; k++)
                {
                    float a = depth[at - k * step], b = depth[at + k * step];
                    if (a != None && b != None && MathF.Abs(a - z) < _range && MathF.Abs(b - z) < _range) { sum += _weights[k] * (a + b); weight += 2 * _weights[k]; }
                }
            }
            into[at] = weight > 0 ? sum / weight : None; thickInto[at] = t / tw; speedInto[at] = v / tw;
        }
    }

    /// <summary>The way the surface faces at a pixel (x right, y down, z away).</summary>
    private Vector3 Slopes(int x, int y, float focal)
    {
        int at = y * _w + x; float z = _soft[at];
        // The slope towards whichever neighbour lies nearer in depth, so an edge's drop does not tilt the surface.
        float Slope(bool before, bool after, int step)
        {
            float a = before && _soft[at - step] != None ? z - _soft[at - step] : None, b = after && _soft[at + step] != None ? _soft[at + step] - z : None;
            float d = MathF.Abs(a) < MathF.Abs(b) ? a : b;
            return d == None ? 0 : d * focal / z;
        }
        return Vector3.Normalize(new(Slope(x > 0, x < _w - 1, 1), Slope(y > 0, y < _h - 1, _w), -1));
    }

    private uint Pixel(int x, int y, float focal)
    {
        int at = y * _w + x; if (_soft[at] == None) return Rgb(_back[at]);
        var n = Slopes(x, y, focal);
        float facing = Math.Clamp(-n.Z, 0, 1), away = 1 - facing, mirror = 0.03f + 0.97f * away * away * away * away * away, t = _thick[at];
        var behind = _back[Math.Clamp(y + (int)(n.Y * 22), 0, _h - 1) * _w + Math.Clamp(x + (int)(n.X * 22), 0, _w - 1)];
        var clear = new Vector3(MathF.Exp(-0.12f * t), MathF.Exp(-0.032f * t), MathF.Exp(-0.014f * t));
        // A faint wash of the colour of the water's speed here (cyan, green, yellow, orange as it quickens); still water stays blue.
        float fast = Math.Clamp((_speed[at] / MathF.Max(1e-3f, t * (2 / Radius)) - 0.2f) / 2.2f, 0, 1);
        uint hue = Canvas3D.Ramp([0x1273C7, 0x2BD0B0, 0x95E35A, 0xF7E14A, 0xF59B27], fast);
        var deep = Vector3.Lerp(new(0.07f, 0.45f, 0.78f), new Vector3(hue >> 16 & 255, hue >> 8 & 255, hue & 255) / 255, 0.6f * Math.Min(1, 3 * fast))
            * (0.72f + 0.5f * MathF.Max(0, Vector3.Dot(n, Light)));
        var colour = Vector3.Lerp(behind * clear * 1.6f, deep, 1 - MathF.Exp(-0.09f * t));
        var sky = Vector3.Lerp(new(0.78f, 0.86f, 0.93f), new(0.36f, 0.58f, 0.88f), Math.Clamp(-n.Y * 1.5f, 0, 1));
        colour = Vector3.Lerp(colour, sky, mirror);
        float shine = MathF.Max(0, Vector3.Dot(n, Half)); shine *= shine; shine *= shine; shine *= shine; shine *= shine; shine *= shine;
        colour += new Vector3(0.75f * shine);
        return Rgb(Vector3.Lerp(colour, new(0.9f, 0.95f, 0.98f), 0.8f * (1 - MathF.Exp(-0.16f * _foam[at]))));
    }

    private static uint Rgb(Vector3 c) => (uint)((int)(255 * Math.Clamp(c.X, 0, 1)) << 16 | (int)(255 * Math.Clamp(c.Y, 0, 1)) << 8 | (int)(255 * Math.Clamp(c.Z, 0, 1)));
}
