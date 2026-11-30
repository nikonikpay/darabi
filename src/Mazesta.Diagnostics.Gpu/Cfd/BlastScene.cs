using System.Numerics; using Mazesta.Diagnostics.Benchmarks; using Mazesta.Diagnostics.Cpu.Cfd;
namespace Mazesta.Diagnostics.Gpu.Cfd;

/// <summary>
/// An explosion on the ground beside the logo (<see cref="PyroSolver"/>), drawn as film programs draw one: rays marched through the gas,
/// soot and dust absorbing and scattering a sun's light (with their own shadows, from a light volume swept from above), the hot gas
/// glowing in the blackbody colour of its temperature, a gridded floor and sky behind. The picture is cast on the solver's own threads,
/// which wait between steps; its time is not counted.
/// </summary>
internal sealed class BlastScene : ICfdScene
{
    public const int Nx = 144, Ny = 128, Nz = 112, Period = 220;
    private const int LogoZ = Nz - 16, LogoDeep = 3, Half = 2, Block = 8;
    private readonly CfdLogo _logo = new(new CfdGrid("blast", 16, 27, 90));
    private readonly int _logoX, _logoY;
    private readonly PyroSolver _s; private readonly Canvas3D _canvas = new(640, 360); private int _frame;
    private readonly float[] _light = new float[(Nx / Half) * (Ny / Half) * (Nz / Half)];
    private readonly bool[] _filled = new bool[(Nx / Block) * (Ny / Block) * (Nz / Block)];
    private readonly (float R, float G, float B)[] _fire = [.. Enumerable.Range(0, 64).Select(i => Blackbody.Linear(850 + i * 40))];
    private float _glow; private Vector3 _glowAt;

    public BlastScene(IReadOnlyList<(ushort, ulong)> processors)
    {
        var (low, high) = _logo.Bounds;
        _logoX = Nx - 92; _logoY = -(int)low.Y;   // centred across, standing on the ground
        _s = new PyroSolver(new(Nx, Ny, Nz, Nx * 0.45f, 20, Nz / 2f - 8, 21, Period, Logo, 40), processors);
    }

    private bool Logo(int x, int y, int z) => z >= LogoZ && z < LogoZ + LogoDeep && x - _logoX is >= 0 and < 90 && y - _logoY is >= 0 and < 27 && _logo.Front(y - _logoY, x - _logoX);

    public PinnedCrew Crew => _s.Crew;
    public long StepsDone => _s.StepsDone;
    public double Work => _s.Cells * (double)_s.StepsDone / 1e6;
    public TimeSpan Step(int steps) => _s.Step(steps);
    public string? Wrong() => CfdCases.Wrong(_s.Measure());
    public ulong Hash() => _s.Hash();
    public string Title => CfdKind.Inv($"explosion ({_s.Cells / 1e6:0.0} M cells) — blast {_s.StepsDone / Period + 1}, step {_s.Age} of {Period}");
    public IEnumerable<BenchmarkMetric> Reached() => [new("Bench_Blast_Charges", (double)_s.StepsDone / Period, "")];
    public string Describe() => CfdKind.Inv($"explosion as combustion in an incompressible gas (after Houdini's pyro solver and Feldman et al. 2003: fuel burning to heat, soot and gas; buoyancy, radiative cooling, vorticity confinement, a little noise, debris trails), {Nx}x{Ny}x{Nz} staggered grid, MacCormack advection, {_s.Iterations} Jacobi pressure iterations a step, a new charge every {Period} steps; no blast wave; single precision, {CfdKind.Hardware(Crew, "256-bit vectors in the pressure solve, advection unvectorised")}");

    public Canvas3D Draw()
    {
        _frame++;
        var centre = new Vector3(Nx / 2f, Ny * 0.42f, Nz / 2f);
        _canvas.Look(centre, 262, 90 + 13 * MathF.Sin(_frame * 0.02f), 5, 0.98f);
        // The fire's total glow and where it is: it lights the ground and the logo.
        float heat = 0; var at = Vector3.Zero;
        for (int z = 4; z < Nz; z += 8) for (int y = 4; y < Ny; y += 8) for (int x = 4; x < Nx; x += 8)
        { float t = _s.Temperature(x, y, z); if (t > 0.25f) { heat += t * t; at += new Vector3(x, y, z) * t * t; } }
        _glow = MathF.Min(1.6f, heat / 60); _glowAt = heat > 0 ? at / heat : centre;
        _s.Crew.Run(Cast);
        return _canvas;
    }

    private void Cast(int worker)
    {
        var crew = _s.Crew;
        // Which blocks hold anything, so rays can stride over empty air.
        const int bx = Nx / Block, by = Ny / Block;
        var (a, b) = crew.Share(worker, _filled.Length);
        for (int i = a; i < b; i++)
        {
            int x0 = i % bx * Block, y0 = i / bx % by * Block, z0 = i / (bx * by) * Block; bool any = false;
            for (int z = z0; z < z0 + Block && !any; z++) for (int y = y0; y < y0 + Block && !any; y++) for (int x = x0; x < x0 + Block; x++)
                if (_s.Smoke(x, y, z) > 0.01f || _s.Temperature(x, y, z) > 0.2f || _s.IsSolid(x, y, z)) { any = true; break; }
            _filled[i] = any;
        }
        crew.Meet();
        // The sun's light through the gas, layer by layer from the top (a little from the upper right and front).
        const int lx = Nx / Half, ly = Ny / Half, lz = Nz / Half;
        var (za, zb) = crew.Share(worker, lz);
        for (int y = ly - 1; y >= 0; y--)
        {
            for (int z = za; z < zb; z++)
                for (int x = 0; x < lx; x++)
                {
                    float above = 1;
                    if (y < ly - 1) { int px = Math.Min(lx - 1, x + (y & 1)), pz = Math.Min(lz - 1, z + (y % 3 == 0 ? 1 : 0)); above = _light[px + lx * (y + 1 + ly * pz)]; }
                    float smoke = _s.Smoke(x * Half + 1, y * Half + 1, z * Half + 1);
                    _light[x + lx * (y + ly * z)] = above * MathF.Exp(-smoke * 0.34f);
                }
            crew.Meet();
        }
        for (int row = worker; row < _canvas.Height; row += crew.Count)
            for (int x = 0; x < _canvas.Width; x++) _canvas.Pixels[row * _canvas.Width + x] = Pixel(_canvas.Ray(x + 0.5f, row + 0.5f));
    }

    private static float Line(float v) => MathF.Abs(v - MathF.Round(v / 16) * 16) < 0.45f ? 1 : 0;

    private uint Pixel(Vector3 ray)
    {
        var eye = _canvas.Eye;
        // Behind everything: the ground with its grid, lit by the fire, or a grey-blue sky with a faint grid on a far wall.
        Vector3 back;
        float ground = ray.Y < -1e-4f ? -eye.Y / ray.Y : float.MaxValue;
        if (ground < 1400)
        {
            var p = eye + ray * ground; float near = MathF.Exp(-MathF.Max(0, ground - 250) / 500);
            var floor = new Vector3(0.07f, 0.072f, 0.082f) + new Vector3(0.022f) * MathF.Max(Line(p.X), Line(p.Z)) * near;
            float d2 = (p.X - _glowAt.X) * (p.X - _glowAt.X) + (p.Z - _glowAt.Z) * (p.Z - _glowAt.Z) + _glowAt.Y * _glowAt.Y;
            floor += new Vector3(0.9f, 0.32f, 0.07f) * (_glow * 650 / (d2 + 1400));
            back = Vector3.Lerp(new(0.05f, 0.064f, 0.09f), floor, near);
        }
        else
        {
            float up = Math.Clamp(ray.Y * 2.2f, 0, 1);
            back = Vector3.Lerp(new(0.055f, 0.07f, 0.1f), new(0.022f, 0.032f, 0.055f), up);
            float wall = ray.Z < -1e-3f ? (-220 - eye.Z) / ray.Z : -1;
            if (wall > 0) { var p = eye + ray * wall; back += new Vector3(0.012f) * MathF.Max(Line(p.X), Line(p.Y)) * (1 - up); }
        }
        var colour = Vector3.Zero; float through = 1;
        var inv = Vector3.One / ray; var t0 = -eye * inv; var t1 = (new Vector3(Nx, Ny, Nz) - eye) * inv; var lo = Vector3.Min(t0, t1); var hi = Vector3.Max(t0, t1);
        float from = MathF.Max(0, MathF.Max(lo.X, MathF.Max(lo.Y, lo.Z))), to = MathF.Min(ground, MathF.Min(hi.X, MathF.Min(hi.Y, hi.Z)));
        const float Step = 1.15f; const int lx = Nx / Half, ly = Ny / Half, lz = Nz / Half;
        for (float t = from + 0.4f; t < to; t += Step)
        {
            var p = eye + ray * t; int x = (int)p.X, y = (int)p.Y, z = (int)p.Z;
            if ((uint)x >= Nx || (uint)y >= Ny || (uint)z >= Nz) continue;
            if (!_filled[x / Block + Nx / Block * (y / Block + Ny / Block * (z / Block))]) { t += 3 * Step; continue; }
            if (_s.IsSolid(x, y, z))
            {
                // The logo, gilt: the sun on top, the fire's light on the faces turned to it. The face is the one the ray came in
                // through: found by walking back out in small steps, so every pixel of a face shades alike.
                var at = p; for (int k = 0; k < 8 && _s.IsSolid((int)(at.X - ray.X * 0.2f), (int)(at.Y - ray.Y * 0.2f), (int)(at.Z - ray.Z * 0.2f)); k++) at -= ray * 0.2f;
                var was = at - ray * 0.2f;
                float front = (int)was.Z > (int)at.Z ? 1 : (int)was.Y > (int)at.Y ? 0 : 0.35f, top = (int)was.Y > (int)at.Y && front < 1 ? 1 : 0;
                var gold = new Vector3(1f, 0.68f, 0.2f) * (0.16f + 0.55f * top + 0.3f * front) + new Vector3(1f, 0.45f, 0.1f) * (0.35f * _glow * (1 - front));
                colour += through * gold; through = 0; break;
            }
            var (soot, dust, hot) = _s.Gases(p.X, p.Y, p.Z);
            float dense = 0.62f * soot + 0.4f * dust;
            if (dense < 0.004f && hot < 0.25f) continue;
            float taken = 1 - MathF.Exp(-dense * Step);
            float sun = _light[Math.Min(lx - 1, x / Half) + lx * (Math.Min(ly - 1, y / Half) + ly * Math.Min(lz - 1, z / Half))];
            var albedo = soot + dust > 1e-4f ? (new Vector3(0.045f, 0.037f, 0.033f) * soot + new Vector3(0.36f, 0.31f, 0.26f) * dust) / (soot + dust) : Vector3.Zero;
            var lit = albedo * (new Vector3(2.1f, 1.9f, 1.65f) * sun + new Vector3(0.16f, 0.2f, 0.3f));
            // Smoke near the fire takes its light on.
            lit += albedo * new Vector3(1.5f, 0.5f, 0.1f) * MathF.Min(1, hot * 1.5f);
            colour += through * taken * lit;
            if (hot > 0.25f)
            {
                var c = _fire[Math.Clamp((int)((hot - 0.25f) * 30), 0, 63)];
                // Glow grows steeply with heat (radiation goes as its fourth power), and the soot is what glows.
                float over = hot - 0.25f, power = over * over * (0.4f + over * over);
                colour += through * new Vector3(c.R, c.G * 0.92f, c.B * 0.8f) * (power * (0.12f + MathF.Min(1.3f, soot)) * 0.85f * Step);
            }
            through *= 1 - taken;
            if (through < 0.015f) { through = 0; break; }
        }
        colour += through * back;
        // A film-like curve: bright fire rolls off towards white, then the screen's gamma.
        static float Show(float v) => MathF.Pow(1 - MathF.Exp(-1.7f * v), 1 / 1.7f);
        return (uint)((int)(255 * Show(colour.X)) << 16 | (int)(255 * Show(colour.Y)) << 8 | (int)(255 * Show(colour.Z)));
    }

    public void Dispose() => _s.Dispose();
}
