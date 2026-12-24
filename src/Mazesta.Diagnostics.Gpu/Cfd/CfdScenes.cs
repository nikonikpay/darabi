using System.Globalization; using System.Numerics; using Mazesta.Diagnostics.Gpu.Scene; using Mazesta.Diagnostics.Benchmarks; using Mazesta.Diagnostics.Cpu; using Mazesta.Diagnostics.Cpu.Cfd;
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
    /// <summary>What the finished work came to, beside its speed.</summary>
    IEnumerable<BenchmarkMetric> Reached();
    /// <summary>What was solved, for the result's details.</summary>
    string Describe();
    /// <summary>What is being computed, for the readout: its name and the lines of figures that are true now.</summary>
    string What { get; }
    IReadOnlyList<SceneOverlay.Row> Computing();
    /// <summary>Where the solving time has gone so far.</summary>
    string Shares();
}

/// <summary>A kind of simulation: how much memory it needs, how to start it, its self-check (the same small case on all threads and on one
/// as the reference) and what its speed is called.</summary>
/// <param name="Round">The steps of one round, the benchmark's fixed work: a step's cost changes as the explosion or the water goes, so
/// every machine solves the same steps from the same start and is timed over all of them.</param>
internal sealed record CfdKind(string Id, long Bytes, Func<IReadOnlyList<(ushort, ulong)>, ICfdScene> Create, Func<ulong> Reference, Func<IReadOnlyList<(ushort, ulong)>, ulong> Check, string SpeedKey, string SpeedUnit, int Round, int PictureWide = 1280, int PictureHigh = 720)
{
    /// <summary>The size's name in the window.</summary>
    public string SizeName { get; init; } = "HEAVY";
    public const string ThreadsOption = "threads";
    /// <summary>The choice of how many threads a simulation runs on, for the benchmarks and the tests alike. All logical processors by
    /// default: measured in the app, within a tenth of one a core, and the whole processor is seen at work.</summary>
    public static readonly TestOption Threads = new(ThreadsOption, "Test_Option_CfdThreads", TestOptionKind.Choice, "all", () => [new("all", "Test_Cfd_AllThreads", true), new("cores", "Test_Cfd_PerCore", true)]);
    public static IReadOnlyList<(ushort Group, ulong Mask)> Processors(TestExecutionRequest request, TestDefinition definition)
        => (request.Options ?? TestOptions.None(definition)).Get(ThreadsOption) == "cores" ? PinnedCrew.OnePerCore() : PinnedCrew.AllProcessors();
    public static readonly CfdKind Blast = BlastAt(BlastScene.FullScale);
    /// <summary>The explosion on a grid of another fineness (tools/BlastBench runs a lighter one).</summary>
    public static CfdKind BlastAt(float scale)
    {
        var (x, y, z) = BlastScene.Size(scale);
        return new("blast", PyroSolver.Bytes(x, y, z), on => new BlastScene(on, scale), CfdCases.PyroReference, CfdCases.PyroCheck, "Bench_Blast_Mcups", "MCUPS", BlastScene.Period, BlastScene.PictureWide, BlastScene.PictureHigh) { SizeName = scale < BlastScene.FullScale ? "LIGHT" : "HEAVY" };
    }
    /// <summary>The professional sizes: scenes of their own, solved more exactly and made to spread over many cores (their data is worked in
    /// blocks that stay in each core's own cache), with checks of their own.</summary>
    internal static readonly CfdKind ProBlast = new("blast", PyroSolver.Bytes(BlastStage.Nx, BlastStage.Ny, BlastStage.Nz, true), on => new BlastStage(on), CfdCases.FinePyroReference, CfdCases.FinePyroCheck, "Bench_Blast_Mcups", "MCUPS", BlastStage.Period, BlastScene.PictureWide, BlastScene.PictureHigh) { SizeName = "PRO" };
    public static readonly CfdKind Water = WaterAt(1);
    private static CfdKind WaterAt(float scale) => new("water", 384L << 20,
        on => new WaterScene(on, scale), CfdCases.WaterReference, CfdCases.WaterCheck, "Bench_Water_Pairs", "Gpairs/s", (int)(WaterScene.Round * scale));
    internal static readonly CfdKind ProWater = new("water", WaterStage.Bytes, on => new WaterStage(on), CfdCases.TankReference, CfdCases.TankCheck, "Bench_Water_Pairs", "Gpairs/s", WaterStage.Round, BlastScene.PictureWide, BlastScene.PictureHigh) { SizeName = "PRO" };

    /// <summary>The size of a simulation: professional (the default); light, a smaller grid or vessel solved by the heavy one's code; heavy, the
    /// one the earlier records were made with (left out of their keys). Each has records and comparison lists of its own.</summary>
    public const string SizeOption = "size", HeavySize = "heavy", LightSize = "light", ProSize = "pro";
    public static readonly TestOption Size = new(SizeOption, "Test_Option_CfdSize", TestOptionKind.Choice, ProSize, () => [new(ProSize, "Test_Cfd_Pro", true), new(HeavySize, "Test_Cfd_Heavy", true), new(LightSize, "Test_Cfd_Light", true)]);
    /// <summary>The light explosion's grid fineness (tools/BlastBench's) and the light water's vessel, over the heavy one's.</summary>
    public const float LightBlast = 1f, LightWater = 0.8f;
    private static readonly CfdKind LightBlastKind = BlastAt(LightBlast), LightWaterKind = WaterAt(LightWater) with { SizeName = "LIGHT" };
    /// <summary>This kind at the size the request asks for.</summary>
    public CfdKind Sized(TestExecutionRequest request, TestDefinition definition)
        => (request.Options ?? TestOptions.None(definition)).Get(SizeOption) switch { ProSize => Id == "water" ? ProWater : ProBlast, LightSize => Id == "water" ? LightWaterKind : LightBlastKind, _ => this };

    internal static string Hardware(PinnedCrew crew, string width) => $"{width}, {crew.Count} threads, one pinned to each {(crew.Count == CpuTopology.Cores.Count ? "physical core" : "logical processor")} ({crew.Pinned} pinned), {crew.Coverage.Describe(CpuTopology.Cores)}";
    internal static string Inv(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);
}

/// <summary>Water pouring as small waterfalls into the hollow logo (<see cref="WaterSolver"/>) while the logo rocks, its right end rising
/// and falling; the logo's two dots only hold the water they start with. Seen from the front and drawn as one body of water
/// (<see cref="WaterSurface"/>), the vessel's edges over it.</summary>
internal sealed class WaterScene : ICfdScene
{
    // The logo's grid, in particle spacings: the logo is about 485 wide, the vessel 34 deep - about 1.2 million particles when full.
    private const int FullHigh = 225, FullWide = 810, FullDepth = 34;
    private readonly int Depth, RockPeriod;
    /// <summary>One round of the benchmark: long enough for the water to be seen rising a good way.</summary>
    public const int Round = 7500;
    private const int FullRockPeriod = 5000;   // the steps of one rock at full size: right end up, level, down, level
    private const float Tilt = 10 * MathF.PI / 180;
    // Less made the logo's water move as in slow motion: one splash stood on the screen for a minute.
    private const float Gravity = 0.15f;
    private const int Dots = 2;   // the logo's two smallest parts, which have no inlet
    private const double Prefill = 0.45, Full = 0.85;
    private readonly WaterSolver _s; private readonly Canvas3D _canvas = new(1280, 720); private readonly int _width, _height;
    private readonly List<(Vector3 A, Vector3 B)> _outline = []; private readonly WaterSurface _surface = new(1280, 720); private int _frame;

    public WaterScene(IReadOnlyList<(ushort, ulong)> processors, float scale = 1)
    {
        int High = (int)MathF.Round(FullHigh * scale), Wide = (int)MathF.Round(FullWide * scale);
        Depth = (int)MathF.Round(FullDepth * scale); RockPeriod = (int)(FullRockPeriod * scale);
        // The logo's columns are the vessel's hollow, with a spacing of wall round it.
        var logo = new CfdLogo(High, Wide);
        var (low, high) = logo.Bounds; int x0 = (int)low.Z - 1, y0 = (int)low.Y - 1;
        _width = (int)MathF.Ceiling(high.Z) - x0 + 2; _height = (int)MathF.Ceiling(high.Y) - y0 + 2;
        _s = new WaterSolver(new(_width, _height, Depth, (x, y) => x > 0 && y > 0 && x + x0 < Wide && y + y0 < High && logo.Front(y + y0, x + x0), Full, Gravity, Tilt, RockPeriod, Dots), Prefill, processors);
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

    internal WaterSolver Solver => _s;
    public PinnedCrew Crew => _s.Crew;
    public long StepsDone => _s.StepsDone;
    public double Work => _s.Pairs / 1e9;
    public TimeSpan Step(int steps) => _s.Step(steps);
    public string? Wrong() => CfdCases.Wrong(_s.Measure());
    public ulong Hash() => _s.Hash();
    public string Title => CfdKind.Inv($"water in the rocking logo — {_s.Particles:N0} particles, {(double)_s.Particles / _s.Capacity:P0} full — step {_s.StepsDone}");
    public string Shares() => _s.Shares();
    public string What => "SPH water: density, pressure and forces of every particle from its neighbours";
    public IReadOnlyList<SceneOverlay.Row> Computing() =>
    [
        new("SIM", SceneOverlay.Game, [new(_s.Particles.ToString("N0", CultureInfo.InvariantCulture), "PARTICLES"), new((100.0 * _s.Particles / _s.Capacity).ToString("F0", CultureInfo.InvariantCulture), "% FULL")]),
        new("PAIRS", SceneOverlay.Game, [new((_s.ParticleSteps > 0 ? (double)_s.Pairs / _s.ParticleSteps : 0).ToString("F0", CultureInfo.InvariantCulture), "NEIGHBOURS EACH"), new((_s.Pairs / 1e9).ToString("N0", CultureInfo.InvariantCulture), "G SOLVED")]),
    ];
    public IEnumerable<BenchmarkMetric> Reached() => [new("Bench_Water_Fill", 100.0 * _s.Particles / _s.Capacity, "%"), new("Bench_Water_Particles", _s.Particles, "")];
    public string Describe() => CfdKind.Inv($"weakly compressible SPH water in the hollow logo ({_s.Parts.Count} separate parts, {Prefill:P0} full at the start; each but the {Dots} dots with an inlet pouring a sheet from its upper left corner up to {Full:P0}), the logo rocking {Tilt * 180 / MathF.PI:0} degrees each way once every {RockPeriod} steps (the water feels gravity turned the other way, not the rocking's own accelerations), {_s.Capacity:N0} particles if every part were full, {(_s.ParticleSteps > 0 ? (double)_s.Pairs / _s.ParticleSteps : 0):F0} neighbours a particle, single precision, {CfdKind.Hardware(Crew, "256-bit vectors")}; {_s.Shares()}");

    public Canvas3D Draw()
    {
        _frame++;
        var centre = new Vector3(_width / 2f, _height / 2f, Depth / 2f);
        // The camera hardly turns, so the logo's own motion is seen.
        _canvas.Look(centre, _width * 1.32f, 90 + 7 * MathF.Sin(_frame * 0.02f), 14);
        var (sin, cos) = MathF.SinCos(_s.Angle);
        Vector3 Turned(Vector3 p) { var r = p - centre; return centre + new Vector3(cos * r.X - sin * r.Y, sin * r.X + cos * r.Y, r.Z); }
        // The speed's colour starts higher than the speed itself would: falling water is fast everywhere.
        _surface.Draw(_canvas, _s.Crew, _s.Particles, i => { var p = _s.Particle(i); return (Turned(new Vector3(p.X, p.Y, p.Z)), 0.65f * p.Speed); });
        // Gold edges at the front (the camera's side, the far end of the depth), faint ones at the back.
        _canvas.Bands(_s.Crew, (_, _) => { foreach (var (a, b) in _outline) _canvas.Segment(Turned(a), Turned(b), a.Z > 0 ? 0x9C8440u : 0x343A46u); });
        return _canvas;
    }

    public void Dispose() => _s.Dispose();
}
