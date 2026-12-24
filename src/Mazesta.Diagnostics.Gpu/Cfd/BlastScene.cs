using System.Globalization; using System.Numerics; using Mazesta.Diagnostics.Benchmarks; using Mazesta.Diagnostics.Cpu.Cfd; using Mazesta.Diagnostics.Gpu.Scene;
namespace Mazesta.Diagnostics.Gpu.Cfd;

/// <summary>
/// An explosion on the ground under the logo (<see cref="PyroSolver"/>), which hangs above it as a solid body: the rising fire and smoke
/// strike its underside, flow round it and through its gaps, and each charge throws burning rocks. Drawn as film programs draw one: rays marched through the gas, soot and dust
/// absorbing and scattering a sun's light (with their own and the logo's shadows, from a light volume swept from above), the hot gas
/// glowing in the blackbody colour of its temperature, a gridded floor and sky behind, and the logo's mesh in it. The picture is cast at
/// the window's own size on the solver's threads, which wait between steps; its time is not counted.
/// </summary>
internal sealed class BlastScene : ICfdScene
{
    public const int Period = 240;
    /// <summary>The picture's size, and its window's.</summary>
    public const int PictureWide = 1920, PictureHigh = 1080;
    /// <summary>How much finer than the grid the explosion's constants were set on, unless asked otherwise.</summary>
    public const float FullScale = 1.25f;
    private const int Half = 2, Block = 8;
    /// <summary>The grid at a scale: the same box, in cells of the block's multiples.</summary>
    public static (int Nx, int Ny, int Nz) Size(float scale)
    {
        int Cells(int full) => (int)MathF.Round(full * scale / FullScale / Block) * Block;
        return (Cells(256), Cells(240), Cells(176));
    }
    private readonly float Fine, Shrink, Fade;   // Shrink: this box over the full one. Fade: the cells before its open sides and top over which the drawn gas thins to nothing (the solved gas is not touched).
    private readonly int Nx, Ny, Nz, LogoDeep, LogoZ, LogoBase, LogoWide, LogoHigh, Lx, Ly, Lz;
    private readonly CfdLogo _logo;
    private readonly int _logoX, _logoY;
    private readonly PyroSolver _s; private readonly Canvas3D _canvas = new(PictureWide, PictureHigh); private int _frame;
    private readonly float[] _light;
    private readonly bool[] _filled;
    private readonly (float R, float G, float B)[] _fire = [.. Enumerable.Range(0, 64).Select(i => Blackbody.Linear(850 + i * 40))];
    private float _glow; private Vector3 _glowAt;
    // The rocks come out of the fireball once it has grown, one after another.
    private const int Rocks = 40, RockDelay = 28, RockSpread = 20;
    // A rough stone: an icosahedron, each face cut in four, whose corners each stand at their own distance.
    private static readonly Vector3[] Corners = [.. new Vector3[] { new(-1, 1.618f, 0), new(1, 1.618f, 0), new(-1, -1.618f, 0), new(1, -1.618f, 0), new(0, -1, 1.618f), new(0, 1, 1.618f), new(0, -1, -1.618f), new(0, 1, -1.618f), new(1.618f, 0, -1), new(1.618f, 0, 1), new(-1.618f, 0, -1), new(-1.618f, 0, 1) }.Select(Vector3.Normalize)];
    private static readonly uint[] Faces = [0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8, 3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1];
    private static readonly (Vector3[] Corners, uint[] Faces) Stone = Cut();
    private static (Vector3[], uint[]) Cut()
    {
        var corners = Corners.ToList(); var faces = new List<uint>();
        for (int i = 0; i < Faces.Length; i += 3)
        {
            uint a = Faces[i], b = Faces[i + 1], c = Faces[i + 2];
            uint Half(uint p, uint q) { corners.Add(Vector3.Normalize(Corners[p] + Corners[q])); return (uint)corners.Count - 1; }
            uint ab = Half(a, b), bc = Half(b, c), ca = Half(c, a);
            faces.AddRange([a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca]);
        }
        return ([.. corners], [.. faces]);
    }

    public BlastScene(IReadOnlyList<(ushort, ulong)> processors, float scale = FullScale)
    {
        Fine = scale; Shrink = scale / FullScale; Fade = 14 * Shrink;
        (Nx, Ny, Nz) = Size(scale); (Lx, Ly, Lz) = (Nx / Half, Ny / Half, Nz / Half);
        // The logo's underside, low enough that the cloud strikes it while still burning (the owner's chosen height); at full size it is about 130 cells wide and 35 high.
        int Sized(int full) => (int)MathF.Round(full * Shrink);
        LogoDeep = Sized(30); LogoBase = Sized(122); LogoWide = Sized(218); LogoHigh = Sized(93); LogoZ = Nz / 2 - LogoDeep / 2;
        _logo = new(LogoHigh, LogoWide); _light = new float[Lx * Ly * Lz]; _filled = new bool[(Nx / Block) * (Ny / Block) * (Nz / Block)];
        var (low, high) = _logo.Bounds;
        _logoX = Nx / 2 - (int)MathF.Round((low.Z + high.Z) / 2); _logoY = LogoBase - (int)low.Y;   // centred over the charge
        _s = new PyroSolver(new(Nx, Ny, Nz, Nx / 2f, 20 * Fine, Nz / 2f, 17 * Fine, Period, Logo, 60, Fine, true, Rocks, RockDelay, RockSpread), processors);
    }

    private bool Logo(int x, int y, int z) => z >= LogoZ && z < LogoZ + LogoDeep && x - _logoX >= 0 && x - _logoX < LogoWide && y - _logoY >= 0 && y - _logoY < LogoHigh && _logo.Front(y - _logoY, x - _logoX);

    internal PyroSolver Solver => _s;
    public PinnedCrew Crew => _s.Crew;
    public long StepsDone => _s.StepsDone;
    public double Work => _s.Cells * (double)_s.StepsDone / 1e6;
    public TimeSpan Step(int steps) => _s.Step(steps);
    public string? Wrong() => CfdCases.Wrong(_s.Measure());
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
    public string Describe() => CfdKind.Inv($"explosion as combustion in an incompressible gas (after Houdini's pyro solver and Feldman et al. 2003: fuel burning to heat, soot and gas; buoyancy, radiative cooling, vorticity confinement, four octaves of noise, burning debris trails), the logo a solid body above the charge that the gas strikes and flows round (it does not move), {Rocks} burning rocks thrown out of each charge's fireball from step {RockDelay} on (rigid spheres drawn as rough stones, bouncing off the ground, the logo and one another; the gas in and round each is drawn along with it before the pressure solve, and the gas carries them a little; {_s.Contacts.Ground} ground, {_s.Contacts.Body} logo and {_s.Contacts.Rocks} rock-to-rock collisions in the steps solved), {Nx}x{Ny}x{Nz} staggered grid, MacCormack advection of fuel, heat, soot and dust along paths traced by third-order Runge-Kutta, {_s.Iterations} Jacobi pressure iterations a step, soot and dust weighing the gas down, dust taken up from the ground by the wind and by the blast front, one charge every {Period} steps; the blast wave itself is not solved (its front follows Sedov and Taylor and pushes the gas on the ground); single precision, {CfdKind.Hardware(Crew, "256-bit vectors in the pressure solve, advection unvectorised")}; {_s.Shares()}");

    public Canvas3D Draw()
    {
        _frame++;
        var centre = new Vector3(Nx / 2f, 93 * Shrink, Nz / 2f);
        // Far enough that the ground round the charge and the plume to its top are in view.
        _canvas.Look(centre, 518 * Shrink, 90 + 13 * MathF.Sin(_frame * 0.02f), 7, 0.86f);
        // The fire's total glow and where it is: it lights the ground and the logo.
        float heat = 0; var at = Vector3.Zero;
        for (int z = 4; z < Nz; z += 8) for (int y = 4; y < Ny; y += 8) for (int x = 4; x < Nx; x += 8)
        { float t = _s.Temperature(x, y, z); if (t > 0.25f) { heat += t * t; at += new Vector3(x, y, z) * t * t; } }
        _glow = MathF.Min(1.6f, heat / (60 * Fine * Fine * Fine)); _glowAt = heat > 0 ? at / heat : centre;
        // The logo, gilt, drawn first (its mesh, not the cells the gas meets): the rays stop at it.
        var (low, high) = _logo.Bounds;
        uint gold = Canvas3D.Mix(0xFFD860, 0xFF9A28, _glow * 0.25f);
        _canvas.Bands(_s.Crew, (_, _) =>
        {
            _canvas.Clear();
            _canvas.Mesh(_logo.Vertices, _logo.Indices, gold, v => new(_logoX + v.Z, _logoY + v.Y, LogoZ + LogoDeep * (high.X - v.X) / MathF.Max(1e-3f, high.X - low.X)));
            Stones(_canvas, _s);
        });
        _s.Crew.Run(Cast);
        return _canvas;
    }

    /// <summary>The rocks, glowing while they burn, turning as far as they have rolled.</summary>
    internal static void Stones(Canvas3D canvas, PyroSolver s)
    {
        for (int i = 0; i < s.RockCount; i++)
        {
            var rock = s.RockAt(i); if (rock.Gone) continue;
            var turn = Quaternion.CreateFromAxisAngle(Vector3.Normalize(new(1 + i % 3, 2 + i % 5, 3 + i % 7)), rock.Turned);
            int seed = i;
            canvas.Mesh(Stone.Corners, Stone.Faces, Canvas3D.Mix(0x66564C, 0xFF7A18, rock.Fire * 0.7f), v =>
            {
                // Rounded first, so that the two copies of a corner between faces get the same bump.
                float bump = MathF.Sin(MathF.Round(v.X * 50) * 0.26f + MathF.Round(v.Y * 50) * 1.565f + MathF.Round(v.Z * 50) * 0.754f + seed) * 43.758f;
                return rock.At + Vector3.Transform(v, turn) * (rock.Radius * (0.72f + 0.55f * (bump - MathF.Floor(bump))));
            }, rock.Fire);
        }
    }

    private void Cast(int worker)
    {
        var crew = _s.Crew;
        // Which blocks hold anything, so rays can stride over empty air.
        int bx = Nx / Block, by = Ny / Block;
        crew.Each(worker, _filled.Length, (a, b) =>
        {
            for (int i = a; i < b; i++)
            {
                int x0 = i % bx * Block, y0 = i / bx % by * Block, z0 = i / (bx * by) * Block; bool any = false;
                for (int z = z0; z < z0 + Block && !any; z++) for (int y = y0; y < y0 + Block && !any; y++) for (int x = x0; x < x0 + Block; x++)
                    if (_s.Smoke(x, y, z) > 0.01f || _s.Temperature(x, y, z) > 0.2f) { any = true; break; }
                _filled[i] = any;
            }
        });
        crew.Meet();
        // The sun's light through the gas, layer by layer from the top (a little from the upper right and front).
        for (int layer = Ly - 1; layer >= 0; layer--)
        {
            int y = layer;
            crew.Each(worker, Lz, (za, zb) =>
            {
                for (int z = za; z < zb; z++)
                    for (int x = 0; x < Lx; x++)
                    {
                        float above = 1;
                        // From the layer above, half a cell towards the sun and a third towards the front, spread over the four cells round
                        // that place: shadows soften with distance instead of falling in hard stripes.
                        if (y < Ly - 1)
                        {
                            int near = Lx * (y + 1 + Ly * z), far = Lx * (y + 1 + Ly * Math.Min(Lz - 1, z + 1)), px = Math.Min(Lx - 1, x + 1);
                            above = (_light[near + x] + _light[near + px]) / 3 + (_light[far + x] + _light[far + px]) / 6;
                        }
                        int cx = x * Half + 1, cy = y * Half + 1, cz = z * Half + 1;
                        // Smoke dims the light; the logo's body shades what is under it, gently: many layers deep it cut a black band.
                        _light[x + Lx * (y + Ly * z)] = above * (_s.IsSolid(cx, cy, cz) ? 0.93f : MathF.Exp(-_s.Smoke(cx, cy, cz) * (0.5f / Fine)));
                    }
            });
            crew.Meet();
        }
        // Rows are taken as threads come free: those through the fire cost many times those through the sky.
        crew.Each(worker, _canvas.Height, (top, bottom) =>
        {
            for (int row = top; row < bottom; row++)
                for (int x = 0; x < _canvas.Width; x++) { int i = row * _canvas.Width + x; _canvas.Pixels[i] = Pixel(i, x + 0.5f, row + 0.5f); }
        });
    }

    /// <summary>The sun's light at a point, between the light volume's eight nearest values.</summary>
    private float Sun(Vector3 p)
    {
        float x = Math.Clamp(p.X / Half - 0.5f, 0, Lx - 1.001f), y = Math.Clamp(p.Y / Half - 0.5f, 0, Ly - 1.001f), z = Math.Clamp(p.Z / Half - 0.5f, 0, Lz - 1.001f);
        int ix = (int)x, iy = (int)y, iz = (int)z; float fx = x - ix, fy = y - iy, fz = z - iz;
        int i = ix + Lx * (iy + Ly * iz); int dy = Lx, dz = Lx * Ly;
        static float L(float a, float b, float t) => a + (b - a) * t;
        return L(L(L(_light[i], _light[i + 1], fx), L(_light[i + dy], _light[i + dy + 1], fx), fy),
                 L(L(_light[i + dz], _light[i + dz + 1], fx), L(_light[i + dz + dy], _light[i + dz + dy + 1], fx), fy), fz);
    }

    private float Line(float v) => MathF.Abs(v - MathF.Round(v / (16 * Fine)) * (16 * Fine)) < 0.45f ? 1 : 0;
    // A film-like curve: bright fire rolls off towards white, then the screen's gamma. And back again, for what is drawn before the rays.
    private static float Show(float v) => MathF.Pow(1 - MathF.Exp(-1.7f * v), 1 / 1.7f);
    private static float Light(uint channel) => -MathF.Log(1 - MathF.Pow(Math.Min(channel / 255f, 0.985f), 1.7f)) / 1.7f;

    private uint Pixel(int index, float px, float py)
    {
        var eye = _canvas.Eye; var ray = _canvas.Ray(px, py);
        // Behind everything: the logo where its mesh stands, else the ground with its grid, lit by the fire, or a grey-blue sky with a
        // faint grid on a far wall.
        Vector3 back;
        float surface = _canvas.Distance(index, ray), ground = ray.Y < -1e-4f ? -eye.Y / ray.Y : float.MaxValue;
        if (surface < ground) { uint c = _canvas.Pixels[index]; back = new(Light(c >> 16 & 255), Light(c >> 8 & 255), Light(c & 255)); }
        else if (ground < 1400 * Fine)
        {
            var p = eye + ray * ground; float near = MathF.Exp(-MathF.Max(0, ground - 250 * Fine) / (500 * Fine));
            var floor = new Vector3(0.03f, 0.027f, 0.026f) + new Vector3(0.012f) * MathF.Max(Line(p.X), Line(p.Z)) * near;
            float d2 = (p.X - _glowAt.X) * (p.X - _glowAt.X) + (p.Z - _glowAt.Z) * (p.Z - _glowAt.Z) + _glowAt.Y * _glowAt.Y;
            floor += new Vector3(0.9f, 0.32f, 0.07f) * (_glow * 650 * Fine * Fine / (d2 + 1400 * Fine * Fine));
            back = Vector3.Lerp(new(0.012f, 0.014f, 0.022f), floor, near);
        }
        else
        {
            float up = Math.Clamp(ray.Y * 2.2f, 0, 1);
            back = Vector3.Lerp(new(0.012f, 0.014f, 0.022f), new(0.003f, 0.004f, 0.008f), up);
            float wall = ray.Z < -1e-3f ? (-220 * Fine - eye.Z) / ray.Z : -1;
            if (wall > 0) { var p = eye + ray * wall; back += new Vector3(0.003f) * MathF.Max(Line(p.X), Line(p.Y)) * (1 - up); }
        }
        var colour = Vector3.Zero; float through = 1;
        var inv = Vector3.One / ray; var t0 = -eye * inv; var t1 = (new Vector3(Nx, Ny, Nz) - eye) * inv; var lo = Vector3.Min(t0, t1); var hi = Vector3.Max(t0, t1);
        float from = MathF.Max(0, MathF.Max(lo.X, MathF.Max(lo.Y, lo.Z))), to = MathF.Min(MathF.Min(ground, surface), MathF.Min(hi.X, MathF.Min(hi.Y, hi.Z)));
        const float Step = 0.7f;
        // Each pixel's first step starts at its own place within a step, so the steps leave no bands.
        static float Part(float v) => v - MathF.Floor(v);
        for (float t = from + 0.6f * Step * Part(52.9829189f * Part(0.06711056f * px + 0.00583715f * py)); t < to; t += Step)
        {
            var p = eye + ray * t; int x = (int)p.X, y = (int)p.Y, z = (int)p.Z;
            if ((uint)x >= Nx || (uint)y >= Ny || (uint)z >= Nz) continue;
            if (!_filled[x / Block + Nx / Block * (y / Block + Ny / Block * (z / Block))]) { t += 3 * Step; continue; }
            var (soot, dust, hot) = _s.Gases(p.X, p.Y, p.Z);
            // The drawn gas thins out before the box's open sides and top, along a rounded and uneven rim, so that neither a flat face
            // of the box nor a straight side shows in it (the picture only; the solved gas is not touched).
            float ax = (p.X - Nx / 2f) / (Nx / 2f), az = (p.Z - Nz / 2f) / (Nz / 2f);
            float rim = 1.08f - MathF.Sqrt(ax * ax * ax * ax + az * az * az * az) - 0.11f * (1 + MathF.Sin(0.13f * p.Y + 0.09f * p.X) * MathF.Sin(0.071f * p.Y - 0.11f * p.Z + 2));
            float edge = Math.Clamp(MathF.Min(MathF.Min(rim * 4, MathF.Min(MathF.Min(p.X, Nx - p.X), MathF.Min(p.Z, Nz - p.Z)) / Fade), (Ny - p.Y) / Fade), 0, 1);
            float dense = (1.1f * soot + 0.24f * dust) / Fine * edge;
            if (dense < 0.003f && hot < 0.25f) continue;
            float taken = 1 - MathF.Exp(-dense * Step);
            var albedo = soot + dust > 1e-4f ? (new Vector3(0.082f, 0.074f, 0.068f) * soot + new Vector3(0.17f, 0.126f, 0.088f) * dust) / (soot + dust) : Vector3.Zero;
            float sun = Sun(p);
            var lit = albedo * (new Vector3(2.6f, 2.375f, 2.06f) * sun + new Vector3(0.16f, 0.2f, 0.3f));
            // Dust in the cloud's shadow is still lit by what the dust and smoke round it scatter, which one ray to the sun does not
            // carry: without it the shaded middle of the ring had the ground's own colour and looked bare.
            if (dust > 1e-4f) lit += albedo * new Vector3(0.47f, 0.39f, 0.32f) * ((1 - sun) * dust / (soot + dust));
            // Smoke near the fire takes its light on.
            lit += albedo * new Vector3(1.9f, 0.62f, 0.12f) * MathF.Min(1, hot * 1.5f);
            colour += through * taken * lit;
            if (hot > 0.25f)
            {
                var c = _fire[Math.Clamp((int)((hot - 0.25f) * 30), 0, 63)];
                // Glow grows steeply with heat (radiation goes as its fourth power), and the soot is what glows.
                float over = hot - 0.25f, power = over * over * (0.12f + 1.1f * over * over);
                colour += through * new Vector3(c.R, c.G * 0.8f, c.B * 0.6f) * (power * edge * (0.12f + MathF.Min(1.5f, soot)) * (1.15f * Step / Fine));
            }
            through *= 1 - taken;
            if (through < 0.01f) { through = 0; break; }
        }
        colour += through * back;
        return (uint)((int)(255 * Show(colour.X)) << 16 | (int)(255 * Show(colour.Y)) << 8 | (int)(255 * Show(colour.Z)));
    }

    public void Dispose() => _s.Dispose();
}
