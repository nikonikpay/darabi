using System.Numerics; using Mazesta.Diagnostics.Benchmarks; using Mazesta.Diagnostics.Cpu.Cfd;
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
    // Both multiples of Block. The box's top is above the picture's, so smoke leaves the view and is never seen to end there.
    public const int Nx = 192, Ny = 240, Nz = 152, Period = 240;
    /// <summary>How much finer than the 144-cell grid the explosion's constants were set on.</summary>
    private const float Fine = Nx / 144f;
    // The logo's underside, above the charge's first ball (which reaches about 77 cells up); it is about 140 cells wide and 38 high.
    private const int LogoDeep = 32, LogoZ = Nz / 2 - LogoDeep / 2, LogoBase = 100, LogoWide = 232, LogoHigh = 100, Half = 2, Block = 8;
    /// <summary>The cells before the box's open sides and top over which the drawn gas thins to nothing (the solved gas is not touched).</summary>
    private const float Fade = 14;
    private const int Lx = Nx / Half, Ly = Ny / Half, Lz = Nz / Half;
    private readonly CfdLogo _logo = new(LogoHigh, LogoWide);
    private readonly int _logoX, _logoY;
    private readonly PyroSolver _s; private readonly Canvas3D _canvas = new(1280, 720); private int _frame;
    private readonly float[] _light = new float[Lx * Ly * Lz];
    private readonly bool[] _filled = new bool[(Nx / Block) * (Ny / Block) * (Nz / Block)];
    private readonly (float R, float G, float B)[] _fire = [.. Enumerable.Range(0, 64).Select(i => Blackbody.Linear(850 + i * 40))];
    private float _glow; private Vector3 _glowAt;
    private const int Rocks = 40;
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

    public BlastScene(IReadOnlyList<(ushort, ulong)> processors)
    {
        var (low, high) = _logo.Bounds;
        _logoX = Nx / 2 - (int)MathF.Round((low.Z + high.Z) / 2); _logoY = LogoBase - (int)low.Y;   // centred over the charge
        _s = new PyroSolver(new(Nx, Ny, Nz, Nx / 2f, 20 * Fine, Nz / 2f, 22 * Fine, Period, Logo, 60, Fine, true, Rocks), processors);
    }

    private bool Logo(int x, int y, int z) => z >= LogoZ && z < LogoZ + LogoDeep && x - _logoX is >= 0 and < LogoWide && y - _logoY is >= 0 and < LogoHigh && _logo.Front(y - _logoY, x - _logoX);

    public PinnedCrew Crew => _s.Crew;
    public long StepsDone => _s.StepsDone;
    public double Work => _s.Cells * (double)_s.StepsDone / 1e6;
    public TimeSpan Step(int steps) => _s.Step(steps);
    public string? Wrong() => CfdCases.Wrong(_s.Measure());
    public ulong Hash() => _s.Hash();
    public string Title => CfdKind.Inv($"explosion ({_s.Cells / 1e6:0.0} M cells) — blast {_s.StepsDone / Period + 1}, step {_s.Age} of {Period}");
    public IEnumerable<BenchmarkMetric> Reached() => [];
    public string Describe() => CfdKind.Inv($"explosion as combustion in an incompressible gas (after Houdini's pyro solver and Feldman et al. 2003: fuel burning to heat, soot and gas; buoyancy, radiative cooling, vorticity confinement, two scales of noise, burning debris trails), the logo a solid body above the charge that the gas strikes and flows round (it does not move), {Rocks} burning rocks thrown by each charge (rigid spheres drawn as rough stones, carried by the gas, bouncing off the ground, the logo and one another; the gas does not flow round them; {_s.Contacts.Ground} ground, {_s.Contacts.Body} logo and {_s.Contacts.Rocks} rock-to-rock collisions in the steps solved), {Nx}x{Ny}x{Nz} staggered grid, MacCormack advection of fuel, heat, soot and dust, {_s.Iterations} Jacobi pressure iterations a step, a charge and two smaller ones after it every {Period} steps; no blast wave; single precision, {CfdKind.Hardware(Crew, "256-bit vectors in the pressure solve, advection unvectorised")}");

    public Canvas3D Draw()
    {
        _frame++;
        var centre = new Vector3(Nx / 2f, 84, Nz / 2f);
        _canvas.Look(centre, 262 * Fine, 90 + 13 * MathF.Sin(_frame * 0.02f), 5, 0.86f);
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
            Stones();
        });
        _s.Crew.Run(Cast);
        return _canvas;
    }

    /// <summary>The rocks, glowing while they burn, turning as far as they have rolled.</summary>
    private void Stones()
    {
        for (int i = 0; i < _s.RockCount; i++)
        {
            var rock = _s.RockAt(i); if (rock.Gone) continue;
            var turn = Quaternion.CreateFromAxisAngle(Vector3.Normalize(new(1 + i % 3, 2 + i % 5, 3 + i % 7)), rock.Turned);
            int seed = i;
            _canvas.Mesh(Stone.Corners, Stone.Faces, Canvas3D.Mix(0x66564C, 0xFF7A18, rock.Fire * 0.7f), v =>
            {
                // Rounded first, so that the two copies of a corner between faces get the same bump.
                float bump = MathF.Sin(MathF.Round(v.X * 50) * 0.26f + MathF.Round(v.Y * 50) * 1.565f + MathF.Round(v.Z * 50) * 0.754f + seed) * 43.758f;
                return rock.At + Vector3.Transform(v, turn) * (rock.Radius * (0.72f + 0.55f * (bump - MathF.Floor(bump))));
            });
        }
    }

    private void Cast(int worker)
    {
        var crew = _s.Crew;
        // Which blocks hold anything, so rays can stride over empty air.
        const int bx = Nx / Block, by = Ny / Block;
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
                        if (y < Ly - 1) { int px = Math.Min(Lx - 1, x + (y & 1)), pz = Math.Min(Lz - 1, z + (y % 3 == 0 ? 1 : 0)); above = _light[px + Lx * (y + 1 + Ly * pz)]; }
                        int cx = x * Half + 1, cy = y * Half + 1, cz = z * Half + 1;
                        // Smoke dims the light; the logo's body shades what is under it.
                        _light[x + Lx * (y + Ly * z)] = above * (_s.IsSolid(cx, cy, cz) ? 0.55f : MathF.Exp(-_s.Smoke(cx, cy, cz) * (0.34f / Fine)));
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
        int i = ix + Lx * (iy + Ly * iz); const int dy = Lx, dz = Lx * Ly;
        static float L(float a, float b, float t) => a + (b - a) * t;
        return L(L(L(_light[i], _light[i + 1], fx), L(_light[i + dy], _light[i + dy + 1], fx), fy),
                 L(L(_light[i + dz], _light[i + dz + 1], fx), L(_light[i + dz + dy], _light[i + dz + dy + 1], fx), fy), fz);
    }

    private static float Line(float v) => MathF.Abs(v - MathF.Round(v / (16 * Fine)) * (16 * Fine)) < 0.45f ? 1 : 0;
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
            var floor = new Vector3(0.07f, 0.072f, 0.082f) + new Vector3(0.022f) * MathF.Max(Line(p.X), Line(p.Z)) * near;
            float d2 = (p.X - _glowAt.X) * (p.X - _glowAt.X) + (p.Z - _glowAt.Z) * (p.Z - _glowAt.Z) + _glowAt.Y * _glowAt.Y;
            floor += new Vector3(0.9f, 0.32f, 0.07f) * (_glow * 650 * Fine * Fine / (d2 + 1400 * Fine * Fine));
            back = Vector3.Lerp(new(0.05f, 0.064f, 0.09f), floor, near);
        }
        else
        {
            float up = Math.Clamp(ray.Y * 2.2f, 0, 1);
            back = Vector3.Lerp(new(0.055f, 0.07f, 0.1f), new(0.022f, 0.032f, 0.055f), up);
            float wall = ray.Z < -1e-3f ? (-220 * Fine - eye.Z) / ray.Z : -1;
            if (wall > 0) { var p = eye + ray * wall; back += new Vector3(0.012f) * MathF.Max(Line(p.X), Line(p.Y)) * (1 - up); }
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
            // The drawn gas thins out before the box's open sides and top, so no flat face of the box shows in it.
            float edge = Math.Clamp(MathF.Min(MathF.Min(MathF.Min(p.X, Nx - p.X), MathF.Min(p.Z, Nz - p.Z)), Ny - p.Y) / Fade, 0, 1);
            float dense = (0.62f * soot + 0.4f * dust) / Fine * edge;
            if (dense < 0.003f && hot < 0.25f) continue;
            float taken = 1 - MathF.Exp(-dense * Step);
            var albedo = soot + dust > 1e-4f ? (new Vector3(0.045f, 0.037f, 0.033f) * soot + new Vector3(0.36f, 0.31f, 0.26f) * dust) / (soot + dust) : Vector3.Zero;
            var lit = albedo * (new Vector3(2.1f, 1.9f, 1.65f) * Sun(p) + new Vector3(0.16f, 0.2f, 0.3f));
            // Smoke near the fire takes its light on.
            lit += albedo * new Vector3(1.5f, 0.5f, 0.1f) * MathF.Min(1, hot * 1.5f);
            colour += through * taken * lit;
            if (hot > 0.25f)
            {
                var c = _fire[Math.Clamp((int)((hot - 0.25f) * 30), 0, 63)];
                // Glow grows steeply with heat (radiation goes as its fourth power), and the soot is what glows.
                float over = hot - 0.25f, power = over * over * (0.4f + over * over);
                colour += through * new Vector3(c.R, c.G * 0.92f, c.B * 0.8f) * (power * edge * (0.12f + MathF.Min(1.3f, soot)) * (1.05f * Step / Fine));
            }
            through *= 1 - taken;
            if (through < 0.01f) { through = 0; break; }
        }
        colour += through * back;
        return (uint)((int)(255 * Show(colour.X)) << 16 | (int)(255 * Show(colour.Y)) << 8 | (int)(255 * Show(colour.Z)));
    }

    public void Dispose() => _s.Dispose();
}
