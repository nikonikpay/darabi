using System.Globalization; using System.Numerics; using Mazesta.Diagnostics.Benchmarks; using Mazesta.Diagnostics.Cpu.Cfd; using Mazesta.Diagnostics.Gpu.Scene;
namespace Mazesta.Diagnostics.Gpu.Cfd;

/// <summary>
/// The professional explosion: the fine solver (PyroFine.cs) on a grid of its own, a charge going off behind the logo, which stands on the
/// ground as a solid body: the blast's dust and the fire's wind strike its back and flow round it, and its face stays towards the camera,
/// lit from behind by the fire. Drawn as film programs draw one, by a ray through the gas for every pixel: smoke and dust take up and
/// scatter a key light from above (with the shadows of the cloud and the logo) and the fire's own light, worked out from where the gas glows
/// and how hot it is; gold and stone are lit by the same two; the brightest parts bloom as in a lens. Its time is not counted.
/// </summary>
internal sealed class BlastStage : ICfdScene
{
    public const int Nx = 320, Ny = 224, Nz = 224, Period = 200, Pressure = 80;
    private const float Fine = 1.4f, Fade = 16;
    private const int Half = 2, Block = 8, Lx = Nx / Half, Ly = Ny / Half, Lz = Nz / Half, Bx = Nx / Block, By = Ny / Block, Bz = Nz / Block;
    private const int Rocks = 40, RockDelay = 24, RockSpread = 24;
    // The logo's box in cells (the logo takes six tenths of it), how thick it is and where its back stands; the charge is behind it.
    private const int LogoWide = 370, LogoHigh = 160, LogoDeep = 18, LogoZ = 158, ChargeZ = 88;
    private const int Wide = BlastScene.PictureWide, High = BlastScene.PictureHigh, Small = 4;
    private readonly CfdLogo _logo = new(LogoHigh, LogoWide); private readonly int _logoX, _logoY;
    private readonly PyroSolver _s; private readonly Canvas3D _canvas = new(Wide, High) { Surface = new Vector4[Wide * High] }; private int _frame;
    private readonly float[] _light = new float[Lx * Ly * Lz];   // the key light through the gas
    private readonly bool[] _filled = new bool[Bx * By * Bz];
    private readonly float[] _glow = new float[Bx * By * Bz], _fireLight = new float[Bx * By * Bz];   // what a block of gas gives off; the fire's light at its middle
    private readonly List<(Vector3 At, float Power)> _fires = []; private Vector3 _fireMiddle; private float _fireAll;
    private readonly Vector3[] _bright = new Vector3[Wide * High], _bloom = new Vector3[Wide / Small * (High / Small)], _across = new Vector3[Wide / Small * (High / Small)];
    private static readonly (float R, float G, float B)[] Fire = [.. Enumerable.Range(0, 64).Select(i => Blackbody.Linear(900 + i * 24))];
    private static readonly Vector3 Key = Vector3.Normalize(new(0.5f, 1, 0.33f)), Ember = new(1, 0.38f, 0.1f);

    public BlastStage(IReadOnlyList<(ushort, ulong)> processors)
    {
        var (low, high) = _logo.Bounds;
        _logoX = Nx / 2 - (int)MathF.Round((low.Z + high.Z) / 2); _logoY = -(int)low.Y;   // on the ground, in the middle
        _s = new PyroSolver(new(Nx, Ny, Nz, Nx / 2f, 22 * Fine, ChargeZ, 21 * Fine, Period, Logo, Pressure, Fine, true, Rocks, RockDelay, RockSpread, true), processors);
    }

    private bool Logo(int x, int y, int z) => z >= LogoZ && z < LogoZ + LogoDeep && (uint)(x - _logoX) < LogoWide && (uint)(y - _logoY) < LogoHigh && _logo.Front(y - _logoY, x - _logoX);

    internal PyroSolver Solver => _s;
    public PinnedCrew Crew => _s.Crew;
    public long StepsDone => _s.StepsDone;
    public double Work => _s.Cells * (double)_s.StepsDone / 1e6;
    public TimeSpan Step(int steps) => _s.Step(steps);
    public string? Wrong() => CfdCases.Wrong(_s.Measure(), CfdCases.FineTolerance);
    public ulong Hash() => _s.Hash();
    public string Title => CfdKind.Inv($"explosion ({_s.Cells / 1e6:0.0} M cells) — blast {_s.StepsDone / Period + 1}, step {_s.Age} of {Period}");
    public IEnumerable<BenchmarkMetric> Reached() => [];
    public string Shares() => _s.Shares();
    public string What => "Gas flow, combustion, smoke, dust and thrown rocks on a 3D grid";
    public IReadOnlyList<SceneOverlay.Row> Computing() =>
    [
        new("GRID", SceneOverlay.Game, [new($"{Nx}x{Ny}x{Nz}", ""), new((_s.Cells / 1e6).ToString("F2", CultureInfo.InvariantCulture), "M CELLS")]),
        new("SOLVE", SceneOverlay.Game, [new(_s.Iterations.ToString(CultureInfo.InvariantCulture), "PRESSURE ITERATIONS / STEP"), new((_s.Age).ToString(CultureInfo.InvariantCulture), "/ " + Period.ToString(CultureInfo.InvariantCulture) + " OF BLAST")]),
    ];
    public string Describe() => CfdKind.Inv($"explosion as combustion in an incompressible gas (after Houdini's pyro solver and Feldman et al. 2003: fuel burning to heat, soot and gas; buoyancy, radiative cooling, vorticity confinement), a charge behind the logo, a solid body on the ground that the gas strikes and flows round, {Rocks} burning rocks thrown out of each fireball from step {RockDelay} on (rigid spheres drawn as rough stones; {_s.Contacts.Ground} ground, {_s.Contacts.Body} logo and {_s.Contacts.Rocks} rock-to-rock collisions in the steps solved), {Nx}x{Ny}x{Nz} staggered grid, tricubic advection of the flow, fuel, heat, soot and dust along paths traced by third-order Runge-Kutta, {_s.Iterations} pressure sweeps a step over-relaxed by Chebyshev's factors and solved in blocks that fit a core's cache, soot and dust weighing the gas down, dust taken up from the ground by the wind and by the blast front, one charge every {Period} steps; the blast wave itself is not solved (its front follows Sedov and Taylor and pushes the gas on the ground); single precision, {CfdKind.Hardware(Crew, "256-bit vectors in the pressure solve, 128-bit in the advection")}; {_s.Shares()}");

    public Canvas3D Draw()
    {
        _frame++;
        _canvas.Look(new(Nx / 2f, 84, 120), 410, 90 + 12 * MathF.Sin(_frame * 0.02f), 6.5f, 0.86f);
        var (low, high) = _logo.Bounds;
        _canvas.Bands(_s.Crew, (_, _) =>
        {
            _canvas.Clear();
            _canvas.Mesh(_logo.Vertices, _logo.Indices, 0xFFB03A, v => new(_logoX + v.Z, _logoY + v.Y, LogoZ + LogoDeep * (high.X - v.X) / MathF.Max(1e-3f, high.X - low.X)), Gold);
            BlastScene.Stones(_canvas, _s);
        });
        _s.Crew.Run(Cast);
        return _canvas;
    }
    private const float Gold = -1;

    private void Cast(int worker)
    {
        var crew = _s.Crew;
        // What each block of the gas holds: whether anything (rays stride over empty air), and how much it glows.
        crew.Each(worker, _filled.Length, (a, b) =>
        {
            for (int i = a; i < b; i++)
            {
                int x0 = i % Bx * Block, y0 = i / Bx % By * Block, z0 = i / (Bx * By) * Block; bool any = false; float glow = 0;
                for (int z = z0; z < z0 + Block; z++) for (int y = y0; y < y0 + Block; y++) for (int x = x0; x < x0 + Block; x++)
                {
                    float t = _s.Temperature(x, y, z); any |= t > 0.2f || _s.Smoke(x, y, z) > 0.01f;
                    if (t > 0.25f) glow += Power(t);
                }
                _filled[i] = any; _glow[i] = glow;
            }
        });
        crew.Meet();
        if (worker == 0)
        {
            _fires.Clear();
            // Blocks of blocks: the fire lights from some hundreds of places, not from every cell.
            for (int z = 0; z < Bz; z += 2) for (int y = 0; y < By; y += 2) for (int x = 0; x < Bx; x += 2)
            {
                float sum = 0; var at = Vector3.Zero;
                for (int k = 0; k < 8; k++) { int cx = x + (k & 1), cy = y + (k >> 1 & 1), cz = z + (k >> 2); float g = _glow[cx + Bx * (cy + By * cz)]; sum += g; at += g * new Vector3(cx + 0.5f, cy + 0.5f, cz + 0.5f); }
                if (sum > 0.5f) _fires.Add((at / sum * Block, sum));
            }
            float all = _fires.Sum(f => f.Power); _fireAll = MathF.Min(1.5f, all / 9000);
            _fireMiddle = all > 0 ? _fires.Aggregate(Vector3.Zero, (m, f) => m + f.At * f.Power) / all : new(Nx / 2f, 40, ChargeZ);
        }
        crew.Meet();
        crew.Each(worker, _fireLight.Length, (a, b) =>
        {
            for (int i = a; i < b; i++) _fireLight[i] = Lit(new((i % Bx + 0.5f) * Block, (i / Bx % By + 0.5f) * Block, (i / (Bx * By) + 0.5f) * Block));
        });
        crew.Meet();
        // The key light through the gas, layer by layer from the top.
        for (int layer = Ly - 1; layer >= 0; layer--)
        {
            int y = layer;
            crew.Each(worker, Lz, (za, zb) =>
            {
                for (int z = za; z < zb; z++)
                    for (int x = 0; x < Lx; x++)
                    {
                        float above = 1;
                        if (y < Ly - 1)
                        {
                            int near = Lx * (y + 1 + Ly * z), far = Lx * (y + 1 + Ly * Math.Min(Lz - 1, z + 1)), px = Math.Min(Lx - 1, x + 1);
                            above = (_light[near + x] + _light[near + px]) / 3 + (_light[far + x] + _light[far + px]) / 6;
                        }
                        int cx = x * Half + 1, cy = y * Half + 1, cz = z * Half + 1;
                        _light[x + Lx * (y + Ly * z)] = above * (_s.IsSolid(cx, cy, cz) ? 0.9f : MathF.Exp(-_s.Smoke(cx, cy, cz) * (0.5f / Fine)));
                    }
            });
            crew.Meet();
        }
        crew.Each(worker, High, (top, bottom) =>
        {
            for (int row = top; row < bottom; row++) for (int x = 0; x < Wide; x++) { int i = row * Wide + x; _bright[i] = Pixel(i, x + 0.5f, row + 0.5f); }
        });
        crew.Meet();
        Bloom(worker);
        crew.Each(worker, High, (top, bottom) =>
        {
            for (int row = top; row < bottom; row++)
                for (int x = 0; x < Wide; x++)
                {
                    var c = _bright[row * Wide + x] + 0.35f * Between(_bloom, (x + 0.5f) / Small - 0.5f, (row + 0.5f) / Small - 0.5f);
                    float dx = (float)x / Wide - 0.5f, dy = (float)row / High - 0.5f; c *= 1 - 0.55f * (dx * dx + dy * dy);
                    _canvas.Pixels[row * Wide + x] = (uint)((int)(255 * Show(c.X)) << 16 | (int)(255 * Show(c.Y)) << 8 | (int)(255 * Show(c.Z)));
                }
        });
    }

    /// <summary>How brightly gas glows at a temperature: steeply, as radiation does.</summary>
    private static float Power(float hot) { float over = hot - 0.25f; return over * over * (0.12f + 1.1f * over * over); }

    /// <summary>The fire's light at a place, from every glowing part of the gas by its distance.</summary>
    private float Lit(Vector3 p)
    {
        float sum = 0; foreach (var (at, power) in _fires) sum += power / (Vector3.DistanceSquared(at, p) + 260);
        return MathF.Min(3, 0.12f * sum);
    }

    /// <summary>The brightest of the picture spread round it, as a lens does.</summary>
    private void Bloom(int worker)
    {
        const int w = Wide / Small, h = High / Small, Reach = 14; var crew = _s.Crew;
        crew.Each(worker, h, (a, b) =>
        {
            for (int y = a; y < b; y++) for (int x = 0; x < w; x++)
            {
                var sum = Vector3.Zero;
                for (int j = 0; j < Small; j++) for (int i = 0; i < Small; i++) sum += Vector3.Min(new(4), Vector3.Max(Vector3.Zero, _bright[(y * Small + j) * Wide + x * Small + i] - new Vector3(0.8f)));
                _across[y * w + x] = sum / (Small * Small);
            }
        });
        crew.Meet();
        foreach (bool side in (ReadOnlySpan<bool>)[true, false])
        {
            var from = side ? _across : _bloom; var into = side ? _bloom : _across;
            crew.Each(worker, h, (a, b) =>
            {
                for (int y = a; y < b; y++) for (int x = 0; x < w; x++)
                {
                    var sum = Vector3.Zero; float weight = 0;
                    for (int k = -Reach; k <= Reach; k++)
                    {
                        int cx = side ? x + k : x, cy = side ? y : y + k; if ((uint)cx >= w || (uint)cy >= h) continue;
                        float g = MathF.Exp(-k * k / 60f); sum += g * from[cy * w + cx]; weight += g;
                    }
                    into[y * w + x] = sum / weight;
                }
            });
            crew.Meet();
        }
        crew.Each(worker, h, (a, b) => Array.Copy(_across, a * w, _bloom, a * w, (b - a) * w));
        crew.Meet();
    }

    private static Vector3 Between(Vector3[] from, float x, float y)
    {
        const int w = Wide / Small, h = High / Small; x = Math.Clamp(x, 0, w - 1.001f); y = Math.Clamp(y, 0, h - 1.001f); int ix = (int)x, iy = (int)y, i = iy * w + ix;
        return Vector3.Lerp(Vector3.Lerp(from[i], from[i + 1], x - ix), Vector3.Lerp(from[i + w], from[i + w + 1], x - ix), y - iy);
    }

    /// <summary>A coarse volume between its eight nearest values; <paramref name="cell"/> is one value's width.</summary>
    private static float Between(float[] of, int nx, int ny, int nz, float cell, Vector3 p)
    {
        float x = Math.Clamp(p.X / cell - 0.5f, 0, nx - 1.001f), y = Math.Clamp(p.Y / cell - 0.5f, 0, ny - 1.001f), z = Math.Clamp(p.Z / cell - 0.5f, 0, nz - 1.001f);
        int ix = (int)x, iy = (int)y, iz = (int)z; float fx = x - ix, fy = y - iy, fz = z - iz; int i = ix + nx * (iy + ny * iz), dy = nx, dz = nx * ny;
        static float L(float a, float b, float t) => a + (b - a) * t;
        return L(L(L(of[i], of[i + 1], fx), L(of[i + dy], of[i + dy + 1], fx), fy), L(L(of[i + dz], of[i + dz + 1], fx), L(of[i + dz + dy], of[i + dz + dy + 1], fx), fy), fz);
    }
    private float KeyAt(Vector3 p) => p.X < 0 || p.X > Nx || p.Z < 0 || p.Z > Nz || p.Y > Ny ? 1 : Between(_light, Lx, Ly, Lz, Half, p);
    private float FireAt(Vector3 p) => p.X < 0 || p.X > Nx || p.Z < 0 || p.Z > Nz || p.Y > Ny ? Lit(p) : Between(_fireLight, Bx, By, Bz, Block, p);

    private static float Show(float v) => MathF.Pow(1 - MathF.Exp(-1.7f * MathF.Max(0, v)), 1 / 1.9f);

    private static float Hash(int x, int y) { uint h = (uint)(x * 374761393 + y * 668265263); h = (h ^ h >> 13) * 1274126177u; return ((h ^ h >> 16) & 0xFFFF) / 65536f; }
    private static float Noise(float x, float y)
    {
        int ix = (int)MathF.Floor(x), iy = (int)MathF.Floor(y); float fx = x - ix, fy = y - iy; fx *= fx * (3 - 2 * fx); fy *= fy * (3 - 2 * fy);
        float a = Hash(ix, iy) + (Hash(ix + 1, iy) - Hash(ix, iy)) * fx, b = Hash(ix, iy + 1) + (Hash(ix + 1, iy + 1) - Hash(ix, iy + 1)) * fx; return a + (b - a) * fy;
    }

    /// <summary>What stands where a ray ends: gold, a stone, the ground, or the night behind.</summary>
    private Vector3 Behind(int index, Vector3 eye, Vector3 ray, float surface, float ground)
    {
        var night = Vector3.Lerp(new(0.016f, 0.021f, 0.034f), new(0.003f, 0.005f, 0.011f), Math.Clamp(ray.Y * 3.2f + 0.1f, 0, 1));
        if (surface < ground)
        {
            var p = eye + ray * surface; var m = _canvas.Surface![index]; var n = new Vector3(m.X, m.Y, m.Z); uint c = _canvas.Pixels[index];
            var own = new Vector3(c >> 16 & 255, c >> 8 & 255, c & 255) / 255; own *= own;
            float key = KeyAt(p + n * 3 + new Vector3(0, 2, 0)), fire = FireAt(p + n * 4);
            var toFire = Vector3.Normalize(_fireMiddle - p); float glance = 0.5f + 0.5f * Vector3.Dot(n, toFire);
            if (m.W == Gold)
            {
                // Metal mirrors more than it scatters: the key light, a soft panel in front, and the fire, as they stand in its polish.
                var back = Vector3.Reflect(ray, n); float edge = MathF.Pow(1 - MathF.Max(0, -Vector3.Dot(n, ray)), 4);
                float spark = MathF.Pow(MathF.Max(0, Vector3.Dot(back, Key)), 24), sweep = back.Y + 0.35f * back.X, panel = 0.22f + 0.75f * MathF.Exp(-MathF.Pow((sweep - 0.1f) / 0.09f, 2)) + 0.4f * MathF.Exp(-MathF.Pow((sweep + 0.12f) / 0.05f, 2));
                float flame = MathF.Pow(MathF.Max(0, Vector3.Dot(back, toFire)), 6);
                return own * (0.1f + 0.5f * panel * (0.35f + 0.65f * key) + 0.5f * MathF.Max(0, Vector3.Dot(n, Key)) * key) + new Vector3(1, 0.86f, 0.6f) * (1.3f * spark * key)
                    + own * Ember * (fire * (1.1f * glance * glance + 2.4f * flame + 1.5f * edge));
            }
            return own * (new Vector3(0.05f, 0.06f, 0.08f) + new Vector3(0.75f) * (MathF.Max(0, Vector3.Dot(n, Key)) * key) + Ember * (1.6f * fire * glance)) + Ember * (1.2f * m.W * m.W);
        }
        if (ground < 2200)
        {
            var p = eye + ray * ground; float far = MathF.Exp(-MathF.Max(0, ground - 380) / 620);
            float grain = 0.55f + 0.5f * Noise(p.X * 0.035f, p.Z * 0.035f) + 0.32f * Noise(p.X * 0.17f, p.Z * 0.17f) + 0.2f * Noise(p.X * 0.9f, p.Z * 0.9f);
            // Cast slabs with joints between them.
            float Joint(float v) => MathF.Exp(-MathF.Abs(v - MathF.Round(v / 48) * 48) * 1.4f); float joint = 1 - 0.55f * MathF.Max(Joint(p.X), Joint(p.Z)) * far;
            var slab = new Vector3(0.062f, 0.06f, 0.062f) * (grain * joint); float fire = FireAt(p with { Y = 3 });
            // A damp sheen: the fire stands mirrored in the ground, stretched towards the eye.
            var mirror = ray with { Y = -ray.Y }; float sheen = MathF.Pow(MathF.Max(0, Vector3.Dot(mirror, Vector3.Normalize(_fireMiddle - p))), 18) * _fireAll;
            return Vector3.Lerp(night, slab * (new Vector3(0.5f, 0.56f, 0.68f) * KeyAt(p) + new Vector3(0.07f, 0.09f, 0.13f)) + slab * Ember * (1.5f * fire) + Ember * (0.16f * sheen * grain * joint), far);
        }
        float s = Hash((int)(MathF.Atan2(ray.X, -ray.Z) * 900), (int)(ray.Y * 900)); return night + new Vector3(s > 0.9985f && ray.Y > 0.03f ? 0.25f * (s - 0.9985f) / 0.0015f : 0);
    }

    private Vector3 Pixel(int index, float px, float py)
    {
        var eye = _canvas.Eye; var ray = _canvas.Ray(px, py);
        float surface = _canvas.Distance(index, ray), ground = ray.Y < -1e-4f ? -eye.Y / ray.Y : float.MaxValue;
        var colour = Vector3.Zero; float through = 1;
        var inv = Vector3.One / ray; var t0 = -eye * inv; var t1 = (new Vector3(Nx, Ny, Nz) - eye) * inv; var lo = Vector3.Min(t0, t1); var hi = Vector3.Max(t0, t1);
        float from = MathF.Max(0, MathF.Max(lo.X, MathF.Max(lo.Y, lo.Z))), to = MathF.Min(MathF.Min(ground, surface), MathF.Min(hi.X, MathF.Min(hi.Y, hi.Z)));
        const float Step = 0.8f;
        static float Part(float v) => v - MathF.Floor(v);
        for (float t = from + 0.6f * Step * Part(52.9829189f * Part(0.06711056f * px + 0.00583715f * py)); t < to; t += Step)
        {
            var p = eye + ray * t; int x = (int)p.X, y = (int)p.Y, z = (int)p.Z;
            if ((uint)x >= Nx || (uint)y >= Ny || (uint)z >= Nz) continue;
            if (!_filled[x / Block + Bx * (y / Block + By * (z / Block))]) { t += 3 * Step; continue; }
            var (soot, dust, hot) = _s.Gases(p.X, p.Y, p.Z);
            // The drawn gas thins out before the box's open sides, along an uneven rim, so that no flat face of the box shows in it.
            float rim = Fade * (0.7f + 0.6f * Noise(p.X * 0.05f + p.Z * 0.05f, p.Y * 0.05f));
            float edge = Math.Clamp(MathF.Min(MathF.Min(MathF.Min(p.X, Nx - p.X), MathF.Min(p.Z, Nz - p.Z)), Ny - p.Y) / rim, 0, 1); edge *= edge * (3 - 2 * edge);
            float dense = (1.1f * soot + 0.24f * dust) / Fine * edge;
            if (dense < 0.003f && hot < 0.25f) continue;
            float taken = 1 - MathF.Exp(-dense * Step);
            var albedo = soot + dust > 1e-4f ? (new Vector3(0.06f, 0.056f, 0.055f) * soot + new Vector3(0.16f, 0.13f, 0.1f) * dust) / (soot + dust) : Vector3.Zero;
            float key = KeyAt(p);
            var lit = albedo * (new Vector3(1.15f, 1.18f, 1.25f) * key + new Vector3(0.18f, 0.22f, 0.32f) + new Vector3(1.3f, 0.32f, 0.06f) * FireAt(p));
            if (dust > 1e-4f) lit += albedo * new Vector3(0.42f, 0.38f, 0.34f) * ((1 - key) * dust / (soot + dust));
            colour += through * taken * lit;
            if (hot > 0.25f)
            {
                var c = Fire[Math.Clamp((int)((hot - 0.25f) * 30), 0, 63)];
                colour += through * new Vector3(c.R, c.G * 0.6f, c.B * 0.4f) * (Power(hot) * edge * (0.12f + MathF.Min(1.5f, soot)) * (1.7f * Step / Fine));
            }
            through *= 1 - taken;
            if (through < 0.01f) return colour;
        }
        return colour + through * Behind(index, eye, ray, surface, ground);
    }

    public void Dispose() => _s.Dispose();
}
