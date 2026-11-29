using System.Numerics;
namespace Mazesta.Diagnostics.Gpu.Cfd;

/// <summary>
/// The live picture of the wind tunnel, drawn in memory by plain code: the logo as a shaded solid, the tunnel's edges, and tracer points
/// carried by the velocity the solver holds at that moment, each trailing its last positions, coloured by its speed against the wind's.
/// It is drawn while the solver's threads wait, so it takes nothing from the measured speed. The tracers show the flow's shape now; their
/// pace on screen is a fixed one, not the simulation's time.
/// </summary>
internal sealed class CfdView
{
    public const int Width = 1280, Height = 720;
    private const int Tracers = 2600, Trail = 16, Substeps = 3;
    private const uint Back = 0x0B0E13;

    private readonly int _nx, _ny, _nz; private readonly CfdLogo _logo; private readonly Random _random = new(1);
    private readonly Vector3[] _trail = new Vector3[Tracers * Trail]; private readonly float[] _speed = new float[Tracers * Trail]; private readonly int[] _length = new int[Tracers], _age = new int[Tracers];
    private readonly float[] _depth = new float[Width * Height];
    private int _head, _frames;

    public CfdView(int nx, int ny, int nz, CfdLogo logo)
    {
        _nx = nx; _ny = ny; _nz = nz; _logo = logo;
        for (int i = 0; i < Tracers; i++) { Spawn(i, 1 + (float)_random.NextDouble() * (nx - 4)); _age[i] = _random.Next(200); }
    }

    private void Spawn(int i, float x)
    {
        // Most tracers start in front of the logo, where the flow has something to show; the rest across the whole inlet.
        var (low, high) = _logo.Bounds; bool near = _random.NextDouble() < 0.7;
        float Pick(float from, float to, int n) => Math.Clamp(from + (float)_random.NextDouble() * (to - from), 0.5f, n - 1.5f);
        float my = (high.Y - low.Y) * 0.15f, mz = (high.Z - low.Z) * 0.15f;
        _trail[i * Trail + _head] = new(x, near ? Pick(low.Y - my, high.Y + my, _ny) : Pick(0, _ny, _ny), near ? Pick(low.Z - mz, high.Z + mz, _nz) : Pick(0, _nz, _nz));
        _speed[i * Trail + _head] = 1; _length[i] = 1; _age[i] = 0;
    }

    /// <summary>Moves every tracer on along <paramref name="velocity"/> (in cells a step, the wind being <paramref name="wind"/>) and draws.</summary>
    public void Draw(uint[] pixels, Func<int, int, int, (float X, float Y, float Z)> velocity, Func<int, int, int, bool> solid, float wind)
    {
        int next = (_head + 1) % Trail; float pace = _nx / 240f;
        for (int i = 0; i < Tracers; i++)
        {
            var p = _trail[i * Trail + _head]; float s = 0; bool gone = false;
            for (int k = 0; k < Substeps && !gone; k++)
            {
                var u = Sample(velocity, p) / wind; s = u.Length();
                p += u * pace;
                gone = !(p.X >= 0 && p.X < _nx - 1 && p.Y >= 0 && p.Y < _ny - 1 && p.Z >= 0 && p.Z < _nz - 1) || solid((int)p.X, (int)p.Y, (int)p.Z);
            }
            if (gone || ++_age[i] > 420) { int keep = _head; _head = next; Spawn(i, 0.5f + (float)_random.NextDouble() * 3); _head = keep; }
            else { _trail[i * Trail + next] = p; _speed[i * Trail + next] = s; _length[i] = Math.Min(Trail, _length[i] + 1); }
        }
        _head = next; _frames++;

        Array.Fill(pixels, Back); Array.Fill(_depth, 0);
        var camera = new Camera(_nx, _ny, _nz, _frames);
        Box(pixels, camera);
        Solid(pixels, camera);
        for (int i = 0; i < Tracers; i++)
            for (int k = 0; k + 1 < _length[i]; k++)
            {
                int a = i * Trail + (_head - k + Trail) % Trail, b = i * Trail + (_head - k - 1 + Trail) % Trail;
                if (camera.Project(_trail[a], out var sa) && camera.Project(_trail[b], out var sb))
                    Line(pixels, sa, sb, Scale(Colour(_speed[a]), 1f - (float)k / Trail), k == 0);
            }
    }

    private Vector3 Sample(Func<int, int, int, (float X, float Y, float Z)> velocity, Vector3 p)
    {
        int x = (int)p.X, y = (int)p.Y, z = (int)p.Z; float fx = p.X - x, fy = p.Y - y, fz = p.Z - z; var sum = Vector3.Zero;
        for (int c = 0; c < 8; c++)
        {
            int dx = c & 1, dy = c >> 1 & 1, dz = c >> 2;
            var v = velocity(Math.Min(x + dx, _nx - 1), Math.Min(y + dy, _ny - 1), Math.Min(z + dz, _nz - 1));
            sum += new Vector3(v.X, v.Y, v.Z) * ((dx == 1 ? fx : 1 - fx) * (dy == 1 ? fy : 1 - fy) * (dz == 1 ? fz : 1 - fz));
        }
        return sum;
    }

    /// <summary>Slow blue, the wind's own speed pale green, faster orange then red.</summary>
    private static uint Colour(float speed)
    {
        ReadOnlySpan<uint> stops = [0x2B4CE0, 0x19B6E8, 0x9CF0C4, 0xFFD23F, 0xFF5A36];
        float at = Math.Clamp((speed - 0.2f) / 0.35f, 0, stops.Length - 1.001f); int i = (int)at; return Mix(stops[i], stops[i + 1], at - i);
    }

    private static uint Mix(uint a, uint b, float t) => (uint)(((int)((a >> 16 & 255) * (1 - t) + (b >> 16 & 255) * t) << 16) | ((int)((a >> 8 & 255) * (1 - t) + (b >> 8 & 255) * t) << 8) | (int)((a & 255) * (1 - t) + (b & 255) * t));
    private static uint Scale(uint c, float k) => Mix(Back, c, k);

    private readonly struct Camera
    {
        private readonly Vector3 _eye, _right, _up, _forward; private readonly float _focal;
        public Camera(int nx, int ny, int nz, int frame)
        {
            var centre = new Vector3(nx * 0.46f, ny * 0.5f, nz * 0.5f);
            // It swings slowly from nearly in front of the logo to the tunnel's side and back.
            float turn = (40 + 28 * MathF.Sin(frame * 0.012f)) * MathF.PI / 180, tilt = 20 * MathF.PI / 180, far = nx * 1.18f;
            _eye = centre + far * new Vector3(-MathF.Cos(turn) * MathF.Cos(tilt), MathF.Sin(tilt), MathF.Sin(turn) * MathF.Cos(tilt));
            _forward = Vector3.Normalize(centre - _eye); _right = Vector3.Normalize(Vector3.Cross(_forward, Vector3.UnitY)); _up = Vector3.Cross(_right, _forward);
            _focal = Width * 1.12f;
        }
        /// <summary>Screen x and y, and 1/depth (larger is nearer).</summary>
        public bool Project(Vector3 p, out Vector3 screen)
        {
            var d = p - _eye; float z = Vector3.Dot(d, _forward);
            if (z < 1) { screen = default; return false; }
            screen = new(Width / 2f + _focal * Vector3.Dot(d, _right) / z, Height / 2f - _focal * Vector3.Dot(d, _up) / z, 1 / z);
            return true;
        }
    }

    private void Box(uint[] pixels, Camera camera)
    {
        Span<Vector3> corner = stackalloc Vector3[8];
        for (int c = 0; c < 8; c++) corner[c] = new((c & 1) * _nx, (c >> 1 & 1) * _ny, (c >> 2) * _nz);
        for (int a = 0; a < 8; a++)
            foreach (int bit in (ReadOnlySpan<int>)[1, 2, 4])
                if ((a & bit) == 0 && camera.Project(corner[a], out var from) && camera.Project(corner[a | bit], out var to)) Line(pixels, from, to, 0x39424F, false);
    }

    /// <summary>The logo's triangles, gilt, lit from above and in front, nearest surface winning.</summary>
    private void Solid(uint[] pixels, Camera camera)
    {
        var light = Vector3.Normalize(new Vector3(-0.7f, 0.6f, 0.35f));
        for (int t = 0; t + 2 < _logo.Indices.Length; t += 3)
        {
            Vector3 va = _logo.Vertices[_logo.Indices[t]], vb = _logo.Vertices[_logo.Indices[t + 1]], vc = _logo.Vertices[_logo.Indices[t + 2]];
            if (!camera.Project(va, out var a) || !camera.Project(vb, out var b) || !camera.Project(vc, out var c)) continue;
            float area = (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
            if (MathF.Abs(area) < 1e-3f) continue;
            var normal = Vector3.Cross(vb - va, vc - va); float lit = normal.LengthSquared() > 0 ? MathF.Abs(Vector3.Dot(Vector3.Normalize(normal), light)) : 0;
            uint colour = Mix(0x3A2A08, 0xFFD25A, 0.25f + 0.75f * lit);
            int x0 = Math.Max(0, (int)MathF.Min(a.X, MathF.Min(b.X, c.X))), x1 = Math.Min(Width - 1, (int)MathF.Max(a.X, MathF.Max(b.X, c.X)));
            int y0 = Math.Max(0, (int)MathF.Min(a.Y, MathF.Min(b.Y, c.Y))), y1 = Math.Min(Height - 1, (int)MathF.Max(a.Y, MathF.Max(b.Y, c.Y)));
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    float px = x + 0.5f, py = y + 0.5f;
                    float u = ((b.X - px) * (c.Y - py) - (b.Y - py) * (c.X - px)) / area, v = ((c.X - px) * (a.Y - py) - (c.Y - py) * (a.X - px)) / area, w = 1 - u - v;
                    if (u < -1e-3f || v < -1e-3f || w < -1e-3f) continue;
                    float near = u * a.Z + v * b.Z + w * c.Z; int at = y * Width + x;
                    if (near > _depth[at]) { _depth[at] = near; pixels[at] = colour; }
                }
        }
    }

    /// <summary>A line hidden where the logo is nearer; where lines cross, the brighter colour of each channel stays.</summary>
    private void Line(uint[] pixels, Vector3 a, Vector3 b, uint colour, bool thick)
    {
        int steps = (int)MathF.Max(MathF.Abs(b.X - a.X), MathF.Abs(b.Y - a.Y)) + 1;
        if (steps > 2 * Width) return;
        for (int s = 0; s <= steps; s++)
        {
            var p = Vector3.Lerp(a, b, (float)s / steps); int x = (int)p.X, y = (int)p.Y;
            Dot(pixels, x, y, p.Z, colour);
            if (thick) { Dot(pixels, x + 1, y, p.Z, colour); Dot(pixels, x, y + 1, p.Z, colour); }
        }
    }

    private void Dot(uint[] pixels, int x, int y, float near, uint colour)
    {
        if ((uint)x >= Width || (uint)y >= Height) return;
        int at = y * Width + x;
        if (near < _depth[at]) return;
        uint old = pixels[at];
        pixels[at] = Math.Max(old & 0xFF0000, colour & 0xFF0000) | Math.Max(old & 0xFF00, colour & 0xFF00) | Math.Max(old & 0xFF, colour & 0xFF);
    }
}
