using System.Globalization; using System.Numerics; using Mazesta.Diagnostics.Benchmarks; using Mazesta.Diagnostics.Cpu; using Mazesta.Diagnostics.Cpu.Cfd;
namespace Mazesta.Diagnostics.Gpu.Cfd;

/// <summary>One running simulation and its picture, as the benchmarks and tests drive it.</summary>
internal interface ICfdScene : IDisposable
{
    PinnedCrew Crew { get; }
    long StepsDone { get; }
    /// <summary>The work done so far, in the units the speed is reported in (millions of cell updates, billions of neighbour pairs).</summary>
    double Work { get; }
    TimeSpan Step(int steps);
    /// <summary>Null while the simulation is physically sane, else what is wrong.</summary>
    string? Wrong();
    ulong Hash();
    /// <summary>Draws the state as it is now. Called between steps only.</summary>
    Canvas3D Draw();
    /// <summary>The size and how far it got, for the window's title.</summary>
    string Title { get; }
    /// <summary>What the run reached beside its speed.</summary>
    IEnumerable<BenchmarkMetric> Reached();
    /// <summary>What was solved, for the result's details.</summary>
    string Describe();
}

/// <summary>A kind of simulation: how much memory it needs, how to start it, its self-check (the same small case on all threads and on one
/// as the reference) and what its speed is called.</summary>
/// <param name="Window">The speed is measured over the blocks that start within these first steps. The water's cost a step changes as it
/// fills, so every machine is measured on the same stretch of it, whatever it reaches by the run's end.</param>
internal sealed record CfdKind(string Id, long Bytes, Func<ICfdScene> Create, Func<ulong> Reference, Func<ulong> Check, string SpeedKey, string SpeedUnit, long Window = long.MaxValue)
{
    private static ulong OnAll(Func<IReadOnlyList<(ushort, ulong)>, LbmWidth, ulong> check) => check(LbmSolver.AllProcessors(), LbmSolver.BestWidth);

    public static readonly CfdKind Air = new("air", LbmSolver.Bytes(PcCase.Nx, PcCase.Ny, PcCase.Nz) + 16L * PcCase.Nx * PcCase.Ny * PcCase.Nz,
        () => new AirScene(), CfdCases.AirReference, () => OnAll(CfdCases.AirCheck), "Bench_Air_Mlups", "MLUPS");
    public static readonly CfdKind Blast = new("blast", BlastSolver.Bytes(BlastScene.Nx, BlastScene.Ny, BlastScene.Nz),
        () => new BlastScene(), CfdCases.BlastReference, () => OnAll(CfdCases.BlastCheck), "Bench_Blast_Mcups", "MCUPS");
    public static readonly CfdKind Water = new("water", 80L << 20,
        () => new WaterScene(), CfdCases.WaterReference, () => CfdCases.WaterCheck(LbmSolver.AllProcessors()), "Bench_Water_Pairs", "Gpairs/s", 1500);

    public static CfdKind Wind(CfdGrid grid) => new("wind", grid.Bytes, () => new WindScene(grid), CfdCases.Reference, () => OnAll(CfdCases.Check), "Bench_Cfd_Mlups", "MLUPS");

    internal static string Hardware(PinnedCrew crew, string width) => $"{width}, {crew.Count} threads, one pinned to each logical processor ({crew.Pinned} pinned), {crew.Coverage.Describe(CpuTopology.Cores)}";
    internal static string Name(LbmWidth w) => w switch { LbmWidth.Avx512 => "AVX-512", LbmWidth.Avx2 => "AVX2", _ => "scalar (no AVX2)" };
    internal static string Inv(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);
    /// <summary>A flow's colours by speed against the wind's or the fan's: slow blue, that speed pale green, faster orange then red.</summary>
    internal static uint Speed(float s) => Canvas3D.Ramp([0x2B4CE0, 0x19B6E8, 0x9CF0C4, 0xFFD23F, 0xFF5A36], (s - 0.2f) / 1.4f);
}

/// <summary>The wind past the logo (the benchmark's sweep uses one per size).</summary>
internal sealed class WindScene : ICfdScene
{
    private readonly LbmSolver _s; private readonly CfdLogo _logo; private readonly Canvas3D _canvas = new(1280, 720); private readonly Tracers _tracers; private int _frame;

    public WindScene(CfdGrid grid)
    {
        _logo = new CfdLogo(grid);
        _s = new LbmSolver(CfdCases.Tunnel(grid, _logo.Solid));
        var (low, high) = _logo.Bounds; float my = (high.Y - low.Y) * 0.15f, mz = (high.Z - low.Z) * 0.15f;
        // Most tracers start in front of the logo, where the flow has something to show; the rest across the whole inlet.
        Vector3 At(Random r, float x)
        {
            bool near = r.NextDouble() < 0.7;
            float Pick(float from, float to, int n) => Math.Clamp(from + (float)r.NextDouble() * (to - from), 0.5f, n - 1.5f);
            return new(x, near ? Pick(low.Y - my, high.Y + my, grid.Ny) : Pick(0, grid.Ny, grid.Ny), near ? Pick(low.Z - mz, high.Z + mz, grid.Nz) : Pick(0, grid.Nz, grid.Nz));
        }
        _tracers = new Tracers(2600, grid.Nx, grid.Ny, grid.Nz, r => At(r, 0.5f + (float)r.NextDouble() * 3), r => At(r, 1 + (float)r.NextDouble() * (grid.Nx - 4)));
    }

    public LbmSolver Solver => _s;
    public PinnedCrew Crew => _s.Crew;
    public long StepsDone => _s.StepsDone;
    public double Work => _s.Cells * (double)_s.StepsDone / 1e6;
    public TimeSpan Step(int steps) => _s.Step(steps);
    public string? Wrong() => CfdCases.Wrong(_s.Measure(), _s.StepsDone);
    public ulong Hash() => _s.Hash();
    public string Title => CfdKind.Inv($"wind tunnel {_s.Nx}×{_s.Ny}×{_s.Nz} ({_s.Cells / 1e6:0.##} M cells) — step {_s.StepsDone}");
    public IEnumerable<BenchmarkMetric> Reached() => [];
    public string Describe() => CfdKind.Inv($"lattice Boltzmann wind tunnel {_s.Nx}x{_s.Ny}x{_s.Nz} (D3Q19, single precision), {CfdKind.Hardware(Crew, CfdKind.Name(_s.Width))}");

    public Canvas3D Draw()
    {
        _tracers.Move(_s.Velocity, _s.IsSolid, _s.Inflow, _s.Nx / 150f); _frame++;
        _canvas.Clear();
        // It swings slowly from nearly in front of the logo to the tunnel's side and back.
        _canvas.Look(new(_s.Nx * 0.46f, _s.Ny * 0.5f, _s.Nz * 0.5f), _s.Nx * 1.18f, 40 + 28 * MathF.Sin(_frame * 0.03f), 20);
        _canvas.Edges(Vector3.Zero, new(_s.Nx, _s.Ny, _s.Nz), 0x39424F);
        _canvas.Mesh(_logo.Vertices, _logo.Indices, 0xFFD25A);
        _tracers.Draw(_canvas, CfdKind.Speed);
        return _canvas;
    }

    public void Dispose() => _s.Dispose();
}

/// <summary>Air through a PC case (<see cref="PcCase"/>), the logo on its power supply's cover.</summary>
internal sealed class AirScene : ICfdScene
{
    // The logo's outline, 54 cells wide, flat on the cover's face towards the glass.
    private readonly CfdLogo _logo = new(new CfdGrid("case", 16, 43, 90));
    private const int LogoX = 98, LogoY = 18, LogoZ = 88, LogoDeep = 2;
    private readonly LbmSolver _s; private readonly Canvas3D _canvas = new(1280, 720); private readonly Tracers _tracers; private int _frame;

    public AirScene()
    {
        _s = new LbmSolver(PcCase.Setup((x, y, z) => z >= LogoZ && z < LogoZ + LogoDeep && x - LogoX is >= 0 and < 90 && y - LogoY is >= 0 and < 43 && _logo.Front(y - LogoY, x - LogoX)));
        // Tracers are born just inside the fans that take air in or push it on, where the air's journey starts.
        var sources = PcCase.Fans.Where(f => f.Intake || !f.InWall).ToArray();
        Vector3 Born(Random r)
        {
            var f = sources[r.Next(sources.Length)]; float radius = f.Radius * MathF.Sqrt(0.1f + 0.85f * (float)r.NextDouble()), angle = (float)r.NextDouble() * MathF.Tau;
            float a = radius * MathF.Cos(angle), b = radius * MathF.Sin(angle), along = f.Way * (2.5f + (float)r.NextDouble() * 2);
            var o = f.Axis switch { 0 => new Vector3(along, a, b), 1 => new Vector3(b, along, a), _ => new Vector3(a, b, along) };
            return f.Centre + o;
        }
        _tracers = new Tracers(3200, PcCase.Nx, PcCase.Ny, PcCase.Nz, Born);
    }

    public PinnedCrew Crew => _s.Crew;
    public long StepsDone => _s.StepsDone;
    public double Work => _s.Cells * (double)_s.StepsDone / 1e6;
    public TimeSpan Step(int steps) => _s.Step(steps);
    public string? Wrong() => CfdCases.Wrong(_s.Measure(), _s.StepsDone);
    public ulong Hash() => _s.Hash();
    public string Title => CfdKind.Inv($"airflow in a PC case ({_s.Cells / 1e6:0.0} M cells) — step {_s.StepsDone}");
    /// <summary>How many times the air at the fans' speed could have crossed the case's depth since the start.</summary>
    public IEnumerable<BenchmarkMetric> Reached() => [new("Bench_Air_Crossings", StepsDone * PcCase.FanSpeed / (PcCase.High.X - PcCase.Low.X), "")];
    public string Describe() => CfdKind.Inv($"lattice Boltzmann airflow through a simplified PC case, {PcCase.Nx}x{PcCase.Ny}x{PcCase.Nz} (D3Q19, single precision, Smagorinsky eddy model, 3 front and 2 floor intakes, 2 roof and 1 rear exhausts, cooler and graphics card fans; no heat), {CfdKind.Hardware(Crew, CfdKind.Name(_s.Width))}");

    public Canvas3D Draw()
    {
        _tracers.Move(_s.Velocity, _s.IsSolid, PcCase.FanSpeed, 0.9f, 300); _frame++;
        _canvas.Clear();
        var middle = (PcCase.Low + PcCase.High) / 2;
        _canvas.Look(middle, 345, 90 + 28 * MathF.Sin(_frame * 0.025f), 14, 1.05f);
        _canvas.Edges(PcCase.Low, PcCase.High, 0x7C8798);
        foreach (var p in PcCase.Parts) _canvas.Box(p.Min, p.Max, p.Colour);
        // The logo's mesh turned from the tunnel's pose (thin along x) to lie on the cover facing the glass.
        var (low, high) = _logo.Bounds;
        _canvas.Mesh(_logo.Vertices, _logo.Indices, 0xFFD25A, v => new(LogoX + v.Z, LogoY + v.Y, LogoZ + LogoDeep * (high.X - v.X) / Math.Max(1e-3f, high.X - low.X)));
        foreach (var f in PcCase.Fans) Fan(f);
        _tracers.Draw(_canvas, CfdKind.Speed);
        return _canvas;
    }

    /// <summary>A fan's ring and blades, turned by the steps solved so far (a faster processor spins them faster).</summary>
    private void Fan(CaseFan f)
    {
        uint colour = f.InWall ? f.Intake ? 0x4FC3F7u : 0xFF8A65u : 0xB0BEC5u; float turn = StepsDone * 0.05f;
        Vector3 Rim(float angle, float r) { float a = r * MathF.Cos(angle), b = r * MathF.Sin(angle); return f.Centre + (f.Axis == 0 ? new Vector3(0, a, b) : f.Axis == 1 ? new Vector3(b, 0, a) : new Vector3(a, b, 0)); }
        for (int i = 0; i < 40; i++) _canvas.Segment(Rim(i * MathF.Tau / 40, f.Radius), Rim((i + 1) * MathF.Tau / 40, f.Radius), colour, true);
        for (int k = 0; k < 7; k++) { float a = turn + k * MathF.Tau / 7; _canvas.Segment(Rim(a, 5), Rim(a + 0.55f, f.Radius * 0.92f), colour); }
    }

    public void Dispose() => _s.Dispose();
}

/// <summary>A large charge and two small ones going off round the logo in a closed box (<see cref="BlastSolver"/>), seen as a volume: where the density changes sharply
/// (the shock fronts, as a schlieren camera sees them) and where the gas is hot.</summary>
internal sealed class BlastScene : ICfdScene
{
    public const int Nx = 160, Ny = 112, Nz = 112;
    private readonly CfdLogo _logo = new(new CfdGrid("blast", Nx, Ny, Nz), 0.5f);
    private readonly BlastSolver _s; private readonly Canvas3D _canvas = new(640, 360); private int _frame;

    public BlastScene() => _s = new BlastSolver(new(Nx, Ny, Nz, 46, 44, 52, 10, 300, 0.02, _logo.Solid, [(118, 34, 86, 6), (112, 82, 22, 5)]));

    public PinnedCrew Crew => _s.Crew;
    public long StepsDone => _s.StepsDone;
    public double Work => _s.Cells * (double)_s.StepsDone / 1e6;
    public TimeSpan Step(int steps) => _s.Step(steps);
    public string? Wrong() => CfdCases.Wrong(_s.Measure());
    public ulong Hash() => _s.Hash();
    public string Title => CfdKind.Inv($"explosion ({_s.Cells / 1e6:0.0} M cells) — time {_s.Time:0.0} — step {_s.StepsDone}");
    public IEnumerable<BenchmarkMetric> Reached() => [new("Bench_Blast_Time", _s.Time, "")];
    public string Describe() => CfdKind.Inv($"compressible Euler explosion (one large charge, two small) in a closed box with the logo, {Nx}x{Ny}x{Nz} (finite volumes, MUSCL-minmod, HLLC, two stages, double precision), {CfdKind.Hardware(Crew, CfdKind.Name(_s.Width))}");

    public Canvas3D Draw()
    {
        _frame++;
        _canvas.Clear();
        var centre = new Vector3(Nx / 2f, Ny / 2f, Nz / 2f);
        _canvas.Look(centre, Nx * 1.4f, 52 + 28 * MathF.Sin(_frame * 0.03f), 20);
        // The rays are cast on the solver's own threads, which wait between steps: the picture costs processor too, and its time is not counted.
        _s.Crew.Run(worker =>
        {
            for (int y = worker; y < _canvas.Height; y += _s.Crew.Count)
                for (int x = 0; x < _canvas.Width; x++) _canvas.Pixels[y * _canvas.Width + x] = March(_canvas.Ray(x + 0.5f, y + 0.5f));
        });
        _canvas.Edges(Vector3.Zero, new(Nx, Ny, Nz), 0x39424F);
        return _canvas;
    }

    private uint March(Vector3 ray)
    {
        var eye = _canvas.Eye; var inv = Vector3.One / ray;
        var a = -eye * inv; var b = (new Vector3(Nx, Ny, Nz) - eye) * inv; var near = Vector3.Min(a, b); var far = Vector3.Max(a, b);
        float from = MathF.Max(0, MathF.Max(near.X, MathF.Max(near.Y, near.Z))), to = MathF.Min(far.X, MathF.Min(far.Y, far.Z));
        float r = 11, g = 14, bl = 19, through = 1, red = 0, green = 0, blue = 0;
        for (float t = from + 0.5f; t < to && through > 0.04f; t += 1.4f)
        {
            var p = eye + ray * t; int x = (int)p.X, y = (int)p.Y, z = (int)p.Z;
            if (x < 1 || y < 1 || z < 1 || x >= Nx - 1 || y >= Ny - 1 || z >= Nz - 1) continue;
            if (_s.IsSolid(x, y, z))
            {
                // The logo, gilt, shaded by the face the ray met: the gas's pressure beside it lights it up as the shock passes.
                float lit = _s.IsSolid(x, y + 1, z) ? 0.65f : 1f; if (_s.IsSolid(x - 1, y, z) && _s.IsSolid(x, y + 1, z)) lit = 0.8f;
                red += through * 255 * lit; green += through * 205 * lit; blue += through * 85 * lit; through = 0; break;
            }
            double rho = _s.Density(x, y, z);
            float gx = (float)(_s.Density(x + 1, y, z) - _s.Density(x - 1, y, z)), gy = (float)(_s.Density(x, y + 1, z) - _s.Density(x, y - 1, z)), gz = (float)(_s.Density(x, y, z + 1) - _s.Density(x, y, z - 1));
            float edge = MathF.Sqrt(gx * gx + gy * gy + gz * gz), heat = (float)(_s.Pressure(x, y, z) / rho);
            // Only sharp changes show as fronts, so the shells stay thin and what is behind them stays visible.
            float front = Math.Clamp((edge - 0.22f) * 0.055f, 0, 0.1f), glow = MathF.Min(0.09f, MathF.Max(0, MathF.Log10(heat + 1e-3f) - 0.15f) * 0.055f);
            if (front + glow < 0.004f) continue;
            // Hot gas from dull red through orange to white; the sharp fronts pale blue.
            uint hot = Canvas3D.Ramp([0x5A0A00, 0xC62828, 0xFF6D00, 0xFFC107, 0xFFF3C4], MathF.Log10(heat + 1e-3f) / 2.6f);
            red += through * (glow * (hot >> 16 & 255) + front * 120); green += through * (glow * (hot >> 8 & 255) + front * 175); blue += through * (glow * (hot & 255) + front * 255);
            through *= 1 - (front + glow);
        }
        return (uint)((int)Math.Min(255, r * through + red) << 16 | (int)Math.Min(255, g * through + green) << 8 | (int)Math.Min(255, bl * through + blue));
    }

    public void Dispose() => _s.Dispose();
}

/// <summary>Water pouring into the hollow logo (<see cref="WaterSolver"/>), seen from the front: every particle, coloured by its speed.</summary>
internal sealed class WaterScene : ICfdScene
{
    private const int Depth = 24;
    private readonly WaterSolver _s; private readonly Canvas3D _canvas = new(1280, 720); private readonly int _width, _height;
    private readonly List<(Vector3 A, Vector3 B)> _outline = []; private int _frame;

    public WaterScene()
    {
        // The logo about 360 particle spacings wide, its columns the vessel's hollow, with a spacing of wall round it.
        var logo = new CfdLogo(new CfdGrid("water", 16, 170, 600));
        var (low, high) = logo.Bounds; int x0 = (int)low.Z - 1, y0 = (int)low.Y - 1;
        _width = (int)MathF.Ceiling(high.Z) - x0 + 2; _height = (int)MathF.Ceiling(high.Y) - y0 + 2;
        _s = new WaterSolver(new(_width, _height, Depth, (x, y) => x > 0 && y > 0 && x + x0 < 600 && y + y0 < 170 && logo.Front(y + y0, x + x0)));
        // The vessel's edges: each side of a hollow column that borders a wall, at the front and the back.
        for (int y = 0; y < _height; y++)
            for (int x = 0; x < _width; x++)
            {
                if (!_s.IsOpen(x, y)) continue;
                void Edge(float ax, float ay, float bx, float by) { foreach (float z in (ReadOnlySpan<float>)[0, Depth]) _outline.Add((new(ax, ay, z), new(bx, by, z))); }
                if (!_s.IsOpen(x - 1, y)) Edge(x, y, x, y + 1);
                if (!_s.IsOpen(x + 1, y)) Edge(x + 1, y, x + 1, y + 1);
                if (!_s.IsOpen(x, y - 1)) Edge(x, y, x + 1, y);
                if (!_s.IsOpen(x, y + 1)) Edge(x, y + 1, x + 1, y + 1);
            }
    }

    public PinnedCrew Crew => _s.Crew;
    public long StepsDone => _s.StepsDone;
    public double Work => _s.Pairs / 1e9;
    public TimeSpan Step(int steps) => _s.Step(steps);
    public string? Wrong() => CfdCases.Wrong(_s.Measure());
    public ulong Hash() => _s.Hash();
    public string Title => CfdKind.Inv($"water filling the logo — {_s.Particles:N0} particles, {(double)_s.Particles / _s.Capacity:P0} full — step {_s.StepsDone}");
    public IEnumerable<BenchmarkMetric> Reached() => [new("Bench_Water_Fill", 100.0 * _s.Particles / _s.Capacity, "%"), new("Bench_Water_Particles", _s.Particles, ""), new("Bench_Water_Time", _s.Time, "")];
    public string Describe() => CfdKind.Inv($"weakly compressible SPH water filling the hollow logo ({_s.Parts.Count} separate parts, an inlet at each one's top), {_s.Capacity:N0} particles when full, {(_s.ParticleSteps > 0 ? (double)_s.Pairs / _s.ParticleSteps : 0):F0} neighbours a particle, single precision, {CfdKind.Hardware(Crew, "256-bit vectors")}");

    public Canvas3D Draw()
    {
        _frame++;
        _canvas.Clear();
        var centre = new Vector3(_width / 2f, _height / 2f, Depth / 2f);
        _canvas.Look(centre, _width * 1.38f, 90 + 20 * MathF.Sin(_frame * 0.025f), 12);
        foreach (var (a, b) in _outline) _canvas.Segment(a, b, 0x8A6D1F);
        for (int i = 0; i < _s.Particles; i++)
        {
            var p = _s.Particle(i);
            if (!_canvas.Project(new(p.X, p.Y, p.Z), out var at)) continue;
            uint colour = Canvas3D.Ramp([0x0D47A1, 0x1E88E5, 0x4FC3F7, 0xE1F5FE], p.Speed / 2.2f);
            // Nearer water a little brighter, so the depth reads.
            colour = Canvas3D.Mix(Canvas3D.Back, colour, 0.6f + 0.4f * p.Z / Depth);
            int x = (int)at.X, y = (int)at.Y;
            _canvas.Solid(x, y, at.Z, colour); _canvas.Solid(x + 1, y, at.Z, colour); _canvas.Solid(x, y + 1, at.Z, colour); _canvas.Solid(x + 1, y + 1, at.Z, colour);
        }
        return _canvas;
    }

    public void Dispose() => _s.Dispose();
}
