using System.Globalization; using System.Numerics; using Mazesta.Diagnostics.Benchmarks; using Mazesta.Diagnostics.Cpu.Cfd; using Mazesta.Diagnostics.Gpu.Scene;
namespace Mazesta.Diagnostics.Gpu.Cfd;

/// <summary>
/// The professional water: a dam bursts in an open glass tank. A tall block of water in the rear corner is let go over a shallow pool, sweeps
/// across the floor and strikes the golden logo, a solid body standing in its way, breaks round and over it and comes back off the walls.
/// Drawn as one body of water: the floor and the logo seen through it, bent and tinted by its thickness, the room's lamps and the logo
/// mirrored in it, white where it is thrown about. Its time is not counted.
/// </summary>
internal sealed class WaterStage : ICfdScene
{
    private const int Nx = 300, Ny = 170, Nz = 156, Pool = 6, DamX = 130, DamY = 100, DamZ = 78;
    // The logo's box in spacings (the logo takes six tenths of it), how thick it is and where its back stands.
    private const int LogoWide = 340, LogoHigh = 150, LogoDeep = 14, LogoZ = 92;
    /// <summary>The steps of one round: the wave strikes, breaks over the logo, comes back off the walls and begins to settle.</summary>
    public const int Round = 5000;
    private const float Gravity = 0.05f;
    private const int Wide = BlastScene.PictureWide, High = BlastScene.PictureHigh;
    /// <summary>Its particles' memory, twice their places, and the sort's counts for every thread.</summary>
    public static long Bytes => 19L * 4 * (DamX * DamY * DamZ + Nx * Nz * Pool) + 2L * Nx * Ny * Nz + Environment.ProcessorCount * 4L * (Nx * Ny * Nz / 17);
    private readonly CfdLogo _logo = new(LogoHigh, LogoWide); private readonly int _logoX, _logoY;
    private readonly WaterSolver _s; private readonly Canvas3D _canvas = new(Wide, High) { Surface = new Vector4[Wide * High] };
    private readonly WaterSurface _surface = new(Wide, High, 12, 14); private readonly Vector3[] _behind = new Vector3[Wide * High]; private readonly float[] _limit = new float[Wide * High]; private int _frame;

    public WaterStage(IReadOnlyList<(ushort, ulong)> processors)
    {
        var (low, high) = _logo.Bounds; _logoX = Nx / 2 - (int)MathF.Round((low.Z + high.Z) / 2); _logoY = -(int)low.Y;
        bool Start(int x, int y, int z) => (y < Pool || x < DamX && y < DamY && z < DamZ) && !Logo(x, y, z);
        _s = new WaterSolver(new(Nx, Ny, Nz, (_, _) => true, Gravity: Gravity) { Start = Start, Solid = Logo }, 0, processors);
    }

    private bool Logo(int x, int y, int z) => z >= LogoZ && z < LogoZ + LogoDeep && Front(x, y);
    private bool Front(int x, int y) => (uint)(x - _logoX) < LogoWide && (uint)(y - _logoY) < LogoHigh && _logo.Front(y - _logoY, x - _logoX);

    internal WaterSolver Solver => _s;
    public PinnedCrew Crew => _s.Crew;
    public long StepsDone => _s.StepsDone;
    public double Work => _s.Pairs / 1e9;
    public TimeSpan Step(int steps) => _s.Step(steps);
    public string? Wrong() => CfdCases.Wrong(_s.Measure());
    public ulong Hash() => _s.Hash();
    public string Title => CfdKind.Inv($"a dam bursting over the logo — {_s.Particles:N0} particles — step {_s.StepsDone}");
    public string Shares() => _s.Shares();
    public string What => "SPH water: density, pressure and forces of every particle from its neighbours";
    private double Neighbours => _s.ParticleSteps > 0 ? (double)_s.Pairs / _s.ParticleSteps : 0;
    public IReadOnlyList<SceneOverlay.Row> Computing() =>
    [
        new("SIM", SceneOverlay.Game, [new(_s.Particles.ToString("N0", CultureInfo.InvariantCulture), "PARTICLES")]),
        new("PAIRS", SceneOverlay.Game, [new(Neighbours.ToString("F0", CultureInfo.InvariantCulture), "NEIGHBOURS EACH"), new((_s.Pairs / 1e9).ToString("N0", CultureInfo.InvariantCulture), "G SOLVED")]),
    ];
    public IEnumerable<BenchmarkMetric> Reached() => [new("Bench_Water_Particles", _s.Particles, "")];
    public string Describe() => CfdKind.Inv($"weakly compressible SPH water: a dam {DamX}x{DamY}x{DamZ} spacings bursting in an open tank {Nx}x{Ny}x{Nz} over a pool {Pool} deep, against the logo, a solid body {LogoDeep} thick; {_s.Particles:N0} particles, {Neighbours:F0} neighbours a particle, single precision, {CfdKind.Hardware(Crew, "256-bit vectors")}; {_s.Shares()}");

    public Canvas3D Draw()
    {
        _frame++;
        _canvas.Look(new(Nx / 2f, 44, 84), 335, 90 + 11 * MathF.Sin(_frame * 0.015f), 17, 0.86f);
        var (low, high) = _logo.Bounds; uint glass = 0x3A4652;
        _canvas.Bands(_s.Crew, (_, _) =>
        {
            _canvas.Clear();
            _canvas.Mesh(_logo.Vertices, _logo.Indices, 0xFFB03A, v => new(_logoX + v.Z, _logoY + v.Y, LogoZ + LogoDeep * (high.X - v.X) / MathF.Max(1e-3f, high.X - low.X)));
            _canvas.Segment(new(0, 0, 0), new(0, Ny, 0), glass); _canvas.Segment(new(Nx, 0, 0), new(Nx, Ny, 0), glass);
            foreach (float y in (ReadOnlySpan<float>)[0, Ny]) { _canvas.Segment(new(0, y, 0), new(Nx, y, 0), glass); _canvas.Segment(new(0, y, 0), new(0, y, Nz), glass); _canvas.Segment(new(Nx, y, 0), new(Nx, y, Nz), glass); }
        });
        _s.Crew.Run(worker => _s.Crew.Each(worker, High, (top, bottom) =>
        {
            for (int y = top; y < bottom; y++) for (int x = 0; x < Wide; x++) { int at = y * Wide + x; _behind[at] = Behind(at, _canvas.Ray(x + 0.5f, y + 0.5f)); _limit[at] = _canvas.Depth(at); }
        }));
        _surface.Draw(_canvas, _s.Crew, _s.Particles, i => { var p = _s.Particle(i); return (new Vector3(p.X, p.Y, p.Z), p.Speed); }, _limit, Pixel);
        _canvas.Bands(_s.Crew, (_, _) =>
        {
            foreach (float x in (ReadOnlySpan<float>)[0, Nx]) _canvas.Segment(new(x, 0, Nz), new(x, Ny, Nz), 0x7A8A98);
            foreach (float y in (ReadOnlySpan<float>)[0, Ny]) _canvas.Segment(new(0, y, Nz), new(Nx, y, Nz), 0x7A8A98);
        });
        return _canvas;
    }

    private static readonly Vector3 Key = Vector3.Normalize(new(0.42f, 0.85f, 0.36f)), Gold = new(1, 0.56f, 0.12f);
    private static float Soft(float edge, float wide, float v) { float t = Math.Clamp((v - edge) / wide, 0, 1); return t * t * (3 - 2 * t); }

    /// <summary>The room as a mirror sees it: dark, a long lamp overhead, a cool one to the left and a warm one low on the right.</summary>
    private static Vector3 Room(Vector3 d)
    {
        var c = Vector3.Lerp(new(0.035f, 0.05f, 0.075f), new(0.09f, 0.13f, 0.19f), Math.Clamp(0.5f + 0.5f * d.Y, 0, 1));
        if (d.Y > 0.02f)
        {
            float x = d.X / d.Y, z = d.Z / d.Y;
            c += new Vector3(1.5f, 1.6f, 1.7f) * ((1 - Soft(1.5f, 0.5f, MathF.Abs(x))) * (1 - Soft(0.35f, 0.25f, MathF.Abs(z + 0.9f))));
            c += new Vector3(0.45f, 0.62f, 0.85f) * ((1 - Soft(0.9f, 0.6f, MathF.Abs(x + 3.4f))) * (1 - Soft(2.5f, 1, MathF.Abs(z))));
        }
        c += new Vector3(0.85f, 0.5f, 0.22f) * (Soft(0.55f, 0.3f, d.X) * (1 - Soft(0.1f, 0.25f, MathF.Abs(d.Y - 0.25f))));
        return c + new Vector3(14, 13.4f, 12.4f) * MathF.Pow(MathF.Max(0, Vector3.Dot(d, Key)), 500);
    }

    /// <summary>How bright the two lamps in front stand in a mirror at p.</summary>
    private static float Lamps(Vector3 p, Vector3 back)
    {
        if (back.Z < 0.05f) return 0;
        var q = p + back * (260 / back.Z); float across = q.X + 0.55f * q.Y;
        return MathF.Exp(-MathF.Pow((across - 95) / 26, 2)) + 0.55f * MathF.Exp(-MathF.Pow((across - 285) / 14, 2));
    }

    /// <summary>Polished gold: it mirrors the room, and two long lamps that stand close in front, so their streaks travel over its face as the
    /// camera moves.</summary>
    internal static Vector3 Metal(Vector3 p, Vector3 ray, Vector3 n)
    {
        float edge = MathF.Pow(1 - MathF.Max(0, -Vector3.Dot(n, ray)), 5); var back = Vector3.Reflect(ray, n);
        return Vector3.Lerp(Gold, Vector3.One, edge) * (Room(back) * 0.9f + new Vector3(1.7f * Lamps(p, back))) + Gold * (0.13f + 0.42f * MathF.Max(0, Vector3.Dot(n, Key)));
    }

    /// <summary>What a ray meets where there is no water: the logo, the tank's floor, the ground round it, the room.</summary>
    private Vector3 Behind(int at, Vector3 ray)
    {
        if (_canvas.Depth(at) != float.MaxValue) { var m = _canvas.Surface![at]; return Metal(_canvas.Eye + ray * _canvas.Distance(at, ray), ray, new(m.X, m.Y, m.Z)); }
        uint line = _canvas.Pixels[at]; var edges = line == Canvas3D.Back ? Vector3.Zero : new Vector3(line >> 16 & 255, line >> 8 & 255, line & 255) / 700f;
        var room = new Vector3(0.006f, 0.009f, 0.014f) + new Vector3(0.022f, 0.045f, 0.07f) * MathF.Exp(-14 * (ray.Y + 0.1f) * (ray.Y + 0.1f) - 3 * ray.X * ray.X);
        if (ray.Y > -1e-3f) return room + edges;
        var eye = _canvas.Eye; float far = -eye.Y / ray.Y; var p = eye + ray * far; bool inside = p.X > 0 && p.X < Nx && p.Z > 0 && p.Z < Nz;
        float lit = 1;
        // The logo's shadow on the floor.
        for (float z = LogoZ + 1; z < LogoZ + LogoDeep && lit > 0; z += 4) { float s = (z - p.Z) / Key.Z; if (s > 0 && Front((int)(p.X + Key.X * s), (int)(Key.Y * s))) lit = 0.25f; }
        float Joint(float v) => MathF.Exp(-MathF.Abs(v - MathF.Round(v / 30) * 30) * 1.6f);
        var stone = inside ? new Vector3(0.17f, 0.215f, 0.24f) * (1 - 0.45f * MathF.Max(Joint(p.X), Joint(p.Z))) : new Vector3(0.028f, 0.034f, 0.042f);
        float spot = MathF.Exp(-((p.X - Nx / 2f) * (p.X - Nx / 2f) + (p.Z - Nz / 2f) * (p.Z - Nz / 2f)) / 60000);
        return Vector3.Lerp(room, stone * (0.25f + 0.85f * lit) * spot, MathF.Exp(-MathF.Max(0, far - 420) / 400)) + edges;
    }

    private uint Pixel(int x, int y, float z, Vector3 n, float thick, float foam)
    {
        int at = y * Wide + x; Vector3 c;
        if (z == WaterSurface.None) c = _behind[at];
        else
        {
            var ray = _canvas.Ray(x + 0.5f, y + 0.5f); var w = _canvas.World(n); var back = Vector3.Reflect(ray, w);
            float facing = Math.Clamp(-Vector3.Dot(w, ray), 0, 1), away = 1 - facing, mirror = 0.02f + 0.98f * away * away * away * away * away;
            // Bent more the more water there is to bend it; never a sample of what stands before the water.
            float bend = MathF.Min(46, 5 + 1.2f * thick); int sx = Math.Clamp(x + (int)(n.X * bend), 0, Wide - 1), sy = Math.Clamp(y + (int)(n.Y * bend), 0, High - 1), from = sy * Wide + sx;
            if (_limit[from] < z) from = at;
            var through = _behind[from] * new Vector3(MathF.Exp(-0.052f * thick), MathF.Exp(-0.0155f * thick), MathF.Exp(-0.0095f * thick));
            // The light comes from above and is lost on its way down.
            var p = _canvas.Eye + ray * (z / MathF.Max(0.1f, Vector3.Dot(ray, _canvas.World(Vector3.UnitZ))));
            float light = (0.55f + 0.6f * MathF.Max(0, Vector3.Dot(w, Key))) * (0.45f + 0.95f * Math.Clamp(p.Y / DamY, 0, 1.1f));
            var body = new Vector3(0.008f, 0.13f, 0.24f) * (light * (1 - MathF.Exp(-0.03f * thick)));
            c = Vector3.Lerp(through + body, Mirrored(p, back) + new Vector3(3.2f * Lamps(p, back)), mirror);
            // Foam, and drops on their own: too small to see through, they only catch the light.
            float white = MathF.Max(0.92f * (1 - MathF.Exp(-0.11f * foam)), 0.6f * MathF.Exp(-0.9f * thick));
            c = Vector3.Lerp(c, new Vector3(0.66f, 0.75f, 0.8f) * (0.6f + 0.5f * MathF.Max(0, Vector3.Dot(w, Key))), white);
            c = Vector3.Lerp(_behind[at], c, Soft(0.03f, 0.3f, thick));   // the thinnest edges and lone drops fade out instead of ending as balls
        }
        float dx = (float)x / Wide - 0.5f, dy = (float)y / High - 0.5f; c *= 1 - 0.5f * (dx * dx + dy * dy);
        static int To(float v) => (int)(255 * MathF.Pow(1 - MathF.Exp(-1.6f * MathF.Max(0, v)), 1 / 1.9f));
        return (uint)(To(c.X) << 16 | To(c.Y) << 8 | To(c.Z));
    }

    /// <summary>What the water mirrors: the logo's face where the mirrored ray meets it, else the room.</summary>
    private Vector3 Mirrored(Vector3 p, Vector3 d)
    {
        if (d.Z < -0.01f && p.Z > LogoZ + LogoDeep) { var q = p + d * ((LogoZ + LogoDeep - p.Z) / d.Z); if (q.Y > 0 && Front((int)q.X, (int)q.Y)) return Metal(q, d, Vector3.UnitZ); }
        return Room(d.Y < 0 ? d with { Y = -d.Y } : d);
    }

    public void Dispose() => _s.Dispose();
}
