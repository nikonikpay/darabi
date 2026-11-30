using System.Numerics; using Mazesta.Diagnostics.Cpu.Cfd;
namespace Mazesta.Diagnostics.Gpu.Cfd;

/// <summary>
/// The simulations' pictures, drawn in memory by plain code: a perspective camera over a box of cells, shaded triangles and boxes, and
/// lines and dots hidden where a surface is nearer. Pixels are 0xRRGGBB, the top row first.
/// </summary>
internal sealed class Canvas3D(int width, int height)
{
    public const uint Back = 0x0B0E13;
    public int Width { get; } = width;
    public int Height { get; } = height;
    public uint[] Pixels { get; } = new uint[width * height];
    private readonly float[] _depth = new float[width * height];   // 1/distance: larger is nearer
    private Vector3 _eye, _right, _up, _forward; private float _focal;
    // The band of rows the calling thread draws in while Bands runs (end 0: none, the whole picture).
    [ThreadStatic] private static int _top, _end;
    private int Top => _end == 0 ? 0 : _top;
    private int End => _end == 0 ? Height : _end;

    /// <summary>A camera at <paramref name="distance"/> from <paramref name="centre"/>, <paramref name="turn"/> degrees round from the −x
    /// end towards +z and <paramref name="tilt"/> degrees up.</summary>
    public void Look(Vector3 centre, float distance, float turn, float tilt, float zoom = 1.12f)
    {
        float a = turn * MathF.PI / 180, e = tilt * MathF.PI / 180;
        _eye = centre + distance * new Vector3(-MathF.Cos(a) * MathF.Cos(e), MathF.Sin(e), MathF.Sin(a) * MathF.Cos(e));
        _forward = Vector3.Normalize(centre - _eye); _right = Vector3.Normalize(Vector3.Cross(_forward, Vector3.UnitY)); _up = Vector3.Cross(_right, _forward);
        _focal = Width * zoom;
    }

    public Vector3 Eye => _eye;
    /// <summary>Pixels per unit at distance 1.</summary>
    public float Focal => _focal;
    /// <summary>The direction of the ray through a pixel.</summary>
    public Vector3 Ray(float x, float y) => Vector3.Normalize(_forward + _right * ((x - Width / 2f) / _focal) - _up * ((y - Height / 2f) / _focal));

    public void Clear() { int from = Top * Width, count = (End - Top) * Width; Array.Fill(Pixels, Back, from, count); Array.Fill(_depth, 0, from, count); }

    /// <summary>Screen x and y, and 1/depth.</summary>
    public bool Project(Vector3 p, out Vector3 screen)
    {
        var d = p - _eye; float z = Vector3.Dot(d, _forward);
        if (z < 1) { screen = default; return false; }
        screen = new(Width / 2f + _focal * Vector3.Dot(d, _right) / z, Height / 2f - _focal * Vector3.Dot(d, _up) / z, 1 / z);
        return true;
    }

    /// <summary>How far along a pixel's ray the surface drawn there stands; very far where nothing is drawn.</summary>
    public float Distance(int pixel, Vector3 ray) => _depth[pixel] > 0 ? 1 / (_depth[pixel] * Vector3.Dot(ray, _forward)) : float.MaxValue;

    public static uint Mix(uint a, uint b, float t) => (uint)(((int)((a >> 16 & 255) * (1 - t) + (b >> 16 & 255) * t) << 16) | ((int)((a >> 8 & 255) * (1 - t) + (b >> 8 & 255) * t) << 8) | (int)((a & 255) * (1 - t) + (b & 255) * t));

    /// <summary>The colour at <paramref name="t"/> (0 to 1) along evenly spaced stops.</summary>
    public static uint Ramp(ReadOnlySpan<uint> stops, float t)
    {
        float at = Math.Clamp(t, 0, 1) * (stops.Length - 1); int i = Math.Min(stops.Length - 2, (int)at); return Mix(stops[i], stops[i + 1], at - i);
    }

    /// <summary>A triangle lit from above and in front, the nearest surface winning.</summary>
    public void Triangle(Vector3 va, Vector3 vb, Vector3 vc, uint colour)
    {
        if (!Project(va, out var a) || !Project(vb, out var b) || !Project(vc, out var c)) return;
        float area = (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
        if (MathF.Abs(area) < 1e-3f) return;
        var normal = Vector3.Cross(vb - va, vc - va);
        float lit = normal.LengthSquared() > 0 ? MathF.Abs(Vector3.Dot(Vector3.Normalize(normal), Vector3.Normalize(new Vector3(-0.55f, 0.65f, 0.52f)))) : 0;
        uint shade = Mix(Back, colour, 0.3f + 0.7f * lit);
        int x0 = Math.Max(0, (int)MathF.Min(a.X, MathF.Min(b.X, c.X))), x1 = Math.Min(Width - 1, (int)MathF.Max(a.X, MathF.Max(b.X, c.X)));
        int y0 = Math.Max(Top, (int)MathF.Min(a.Y, MathF.Min(b.Y, c.Y))), y1 = Math.Min(End - 1, (int)MathF.Max(a.Y, MathF.Max(b.Y, c.Y)));
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                float px = x + 0.5f, py = y + 0.5f;
                float u = ((b.X - px) * (c.Y - py) - (b.Y - py) * (c.X - px)) / area, v = ((c.X - px) * (a.Y - py) - (c.Y - py) * (a.X - px)) / area, w = 1 - u - v;
                if (u < -1e-3f || v < -1e-3f || w < -1e-3f) continue;
                float near = u * a.Z + v * b.Z + w * c.Z; int at = y * Width + x;
                if (near > _depth[at]) { _depth[at] = near; Pixels[at] = shade; }
            }
    }

    public void Mesh(Vector3[] vertices, uint[] indices, uint colour, Func<Vector3, Vector3>? place = null)
    {
        for (int t = 0; t + 2 < indices.Length; t += 3)
        {
            Vector3 a = vertices[indices[t]], b = vertices[indices[t + 1]], c = vertices[indices[t + 2]];
            if (place is null) Triangle(a, b, c, colour); else Triangle(place(a), place(b), place(c), colour);
        }
    }

    private static Vector3 Corner(Vector3 low, Vector3 high, int c) => new((c & 1) == 0 ? low.X : high.X, (c & 2) == 0 ? low.Y : high.Y, (c & 4) == 0 ? low.Z : high.Z);

    public void Box(Vector3 low, Vector3 high, uint colour)
    {
        ReadOnlySpan<int> faces = [0, 1, 3, 2, 4, 5, 7, 6, 0, 1, 5, 4, 2, 3, 7, 6, 0, 2, 6, 4, 1, 3, 7, 5];
        for (int f = 0; f < 24; f += 4)
        {
            Vector3 a = Corner(low, high, faces[f]), b = Corner(low, high, faces[f + 1]), c = Corner(low, high, faces[f + 2]), d = Corner(low, high, faces[f + 3]);
            Triangle(a, b, c, colour); Triangle(a, c, d, colour);
        }
    }

    public void Edges(Vector3 low, Vector3 high, uint colour)
    {
        for (int a = 0; a < 8; a++)
            foreach (int bit in (ReadOnlySpan<int>)[1, 2, 4])
                if ((a & bit) == 0) Segment(Corner(low, high, a), Corner(low, high, a | bit), colour);
    }

    public void Segment(Vector3 from, Vector3 to, uint colour, bool thick = false)
    {
        if (Project(from, out var a) && Project(to, out var b)) Line(a, b, colour, thick);
    }

    /// <summary>Draws the picture on all the simulation's threads, in bands of rows: <paramref name="draw"/> draws the whole picture
    /// once for each band [top, bottom), and only what falls in that band is written, in the order it is drawn.</summary>
    public void Bands(PinnedCrew crew, Action<int, int> draw)
    {
        const int rows = 10;   // several bands a thread: those through the thick of the picture cost the most
        crew.Run(worker => crew.Each(worker, (Height + rows - 1) / rows, (from, to) =>
        {
            for (int band = from; band < to; band++)
            {
                _top = band * rows; _end = Math.Min(Height, _top + rows);
                try { draw(_top, _end); } finally { _end = 0; }
            }
        }));
    }

    /// <summary>A line between two projected points, hidden where a surface is nearer; where lines cross, the brighter of each channel
    /// stays.</summary>
    public void Line(Vector3 a, Vector3 b, uint colour, bool thick)
    {
        if (MathF.Max(a.Y, b.Y) + 2 < Top || MathF.Min(a.Y, b.Y) - 1 >= End) return;
        int steps = (int)MathF.Max(MathF.Abs(b.X - a.X), MathF.Abs(b.Y - a.Y)) + 1;
        if (steps > 2 * Width) return;
        for (int s = 0; s <= steps; s++)
        {
            var p = Vector3.Lerp(a, b, (float)s / steps); int x = (int)p.X, y = (int)p.Y;
            Dot(x, y, p.Z, colour);
            if (thick) { Dot(x + 1, y, p.Z, colour); Dot(x, y + 1, p.Z, colour); }
        }
    }

    public void Dot(int x, int y, float near, uint colour)
    {
        if ((uint)x >= Width || y < Top || y >= End) return;
        int at = y * Width + x;
        if (near < _depth[at]) return;
        uint old = Pixels[at];
        Pixels[at] = Math.Max(old & 0xFF0000, colour & 0xFF0000) | Math.Max(old & 0xFF00, colour & 0xFF00) | Math.Max(old & 0xFF, colour & 0xFF);
    }

    /// <summary>A small lit ball at a projected point, <paramref name="radius"/> pixels across its half, drawn only in the rows
    /// [top, bottom), hiding what is behind it.</summary>
    public void Ball(Vector3 at, float radius, uint colour, int top, int bottom)
    {
        radius = Math.Clamp(radius, 0.8f, 24);
        int x0 = Math.Max(0, (int)(at.X - radius)), x1 = Math.Min(Width - 1, (int)(at.X + radius));
        int y0 = Math.Max(top, (int)(at.Y - radius)), y1 = Math.Min(bottom - 1, (int)(at.Y + radius));
        float r = (colour >> 16 & 255), g = (colour >> 8 & 255), b = (colour & 255);
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                float dx = (x + 0.5f - at.X) / radius, dy = (y + 0.5f - at.Y) / radius, d = dx * dx + dy * dy;
                if (d > 1) continue;
                float nz = MathF.Sqrt(1 - d);
                // The ball's front stands a little nearer than its centre, so balls cut into each other as balls do.
                float near = at.Z * (1 + nz * radius / _focal); int i = y * Width + x;
                if (near <= _depth[i]) continue;
                _depth[i] = near;
                float lit = MathF.Max(0, -0.45f * dx - 0.62f * dy + 0.64f * nz), shine = lit * lit; shine *= shine; shine *= shine;
                float k = 0.34f + 0.7f * lit, w = 150 * shine;
                Pixels[i] = (uint)((int)Math.Min(255, r * k + w) << 16 | (int)Math.Min(255, g * k + w) << 8 | (int)Math.Min(255, b * k + w));
            }
    }
}

/// <summary>
/// Tracer points carried by the velocity a flow solver holds at that moment, coloured by speed. A tracer moves on by the simulation's own
/// time (shown <see cref="Speedup"/> times faster), so a faster processor visibly moves the air faster; its tail is drawn back along the
/// flow as it is now.
/// </summary>
internal sealed class Tracers
{
    /// <summary>How much faster than the simulated time the tracers are drawn moving, the same on every machine.</summary>
    public const float Speedup = 4;
    private const int Trail = 14;
    private readonly int _nx, _ny, _nz; private readonly float _spacing; private readonly Func<Random, Vector3> _born; private readonly Random _random = new(1);
    private readonly Vector3[] _head; private readonly Vector3[] _trail; private readonly float[] _speed; private readonly int[] _length; private readonly float[] _left;
    private readonly Vector3[] _screen; private Random[] _randoms = [];   // each thread's own, for the tracers it starts again

    /// <param name="spacing">The cells between two points of a tail, at the unit speed.</param>
    /// <param name="born">Where a tracer starts again.</param>
    /// <param name="anywhere">Where it starts the first time, so the picture is full from the first frame.</param>
    public Tracers(int count, int nx, int ny, int nz, float spacing, Func<Random, Vector3> born, Func<Random, Vector3>? anywhere = null)
    {
        _nx = nx; _ny = ny; _nz = nz; _spacing = spacing; _born = born;
        _head = new Vector3[count]; _trail = new Vector3[count * Trail]; _screen = new Vector3[count * Trail]; _speed = new float[count]; _length = new int[count]; _left = new float[count];
        for (int i = 0; i < count; i++) { _head[i] = (anywhere ?? born)(_random); _left[i] = (float)_random.NextDouble() * Life; }
    }

    private float Life => _nx * 1.6f;

    private bool Out(Vector3 p, Func<int, int, int, bool> solid)
        => !(p.X >= 0 && p.X < _nx - 1 && p.Y >= 0 && p.Y < _ny - 1 && p.Z >= 0 && p.Z < _nz - 1) || solid((int)p.X, (int)p.Y, (int)p.Z);

    /// <summary>Moves every tracer on by <paramref name="travel"/> cells at the unit speed <paramref name="unit"/> and traces its tail,
    /// on all the simulation's threads. Called between its steps only.</summary>
    public void Move(Func<int, int, int, (float X, float Y, float Z)> velocity, Func<int, int, int, bool> solid, float unit, float travel, PinnedCrew crew)
    {
        int moves = Math.Max(1, (int)MathF.Ceiling(MathF.Min(travel, 24) / 2)); float each = MathF.Min(travel, 24) / moves;
        if (_randoms.Length != crew.Count) _randoms = [.. Enumerable.Range(0, crew.Count).Select(_ => new Random(_random.Next()))];
        crew.Run(worker => crew.Each(worker, _head.Length, (from, to) =>
        {
            var random = _randoms[worker];
            for (int i = from; i < to; i++)
            {
                var p = _head[i]; bool gone = false;
                for (int k = 0; k < moves && !gone; k++) { p += Sample(velocity, p) / unit * each; gone = Out(p, solid); }
                _left[i] -= travel;
                if (gone || _left[i] < 0) { p = _born(random); _left[i] = Life * (0.5f + (float)random.NextDouble()); }
                _head[i] = p;
                var q = p; int n = 0; _trail[i * Trail] = p;
                _speed[i] = Sample(velocity, p).Length() / unit;
                for (n = 1; n < Trail; n++)
                {
                    q -= Sample(velocity, q) / unit * _spacing;
                    if (Out(q, solid)) break;
                    _trail[i * Trail + n] = q;
                }
                _length[i] = n;
            }
        }));
    }

    /// <summary>Each point onto the screen once, on all the threads (behind the eye: not a number, which no line is drawn to).</summary>
    public void Project(Canvas3D canvas, PinnedCrew crew)
        => crew.Run(worker => crew.Each(worker, _head.Length, (from, to) =>
        {
            for (int i = from; i < to; i++)
                for (int k = 0; k < _length[i]; k++) _screen[i * Trail + k] = canvas.Project(_trail[i * Trail + k], out var at) ? at : new(float.NaN);
        }));

    /// <summary>The lines between the projected points.</summary>
    public void Draw(Canvas3D canvas, Func<float, uint> colour)
    {
        for (int i = 0; i < _head.Length; i++)
            for (int k = 0; k + 1 < _length[i]; k++)
            {
                Vector3 a = _screen[i * Trail + k], b = _screen[i * Trail + k + 1];
                if (!float.IsNaN(a.X) && !float.IsNaN(b.X)) canvas.Line(a, b, Canvas3D.Mix(Canvas3D.Back, colour(_speed[i]), 1f - (float)k / Trail), k == 0);
            }
    }

    private Vector3 Sample(Func<int, int, int, (float X, float Y, float Z)> velocity, Vector3 p)
    {
        p = Vector3.Clamp(p, Vector3.Zero, new(_nx - 1.001f, _ny - 1.001f, _nz - 1.001f));
        int x = (int)p.X, y = (int)p.Y, z = (int)p.Z; float fx = p.X - x, fy = p.Y - y, fz = p.Z - z; var sum = Vector3.Zero;
        for (int c = 0; c < 8; c++)
        {
            int dx = c & 1, dy = c >> 1 & 1, dz = c >> 2;
            var v = velocity(Math.Min(x + dx, _nx - 1), Math.Min(y + dy, _ny - 1), Math.Min(z + dz, _nz - 1));
            sum += new Vector3(v.X, v.Y, v.Z) * ((dx == 1 ? fx : 1 - fx) * (dy == 1 ? fy : 1 - fy) * (dz == 1 ? fz : 1 - fz));
        }
        return sum;
    }
}
