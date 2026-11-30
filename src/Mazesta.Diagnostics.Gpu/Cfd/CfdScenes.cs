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
    /// <summary>What the finished work came to, beside its speed.</summary>
    IEnumerable<BenchmarkMetric> Reached();
    /// <summary>What was solved, for the result's details.</summary>
    string Describe();
}

/// <summary>A kind of simulation: how much memory it needs, how to start it, its self-check (the same small case on all threads and on one
/// as the reference) and what its speed is called.</summary>
/// <param name="Round">The steps of one round, the benchmark's fixed work: a step's cost changes as the explosion or the water goes, so
/// every machine solves the same steps from the same start and is timed over all of them.</param>
internal sealed record CfdKind(string Id, long Bytes, Func<IReadOnlyList<(ushort, ulong)>, ICfdScene> Create, Func<ulong> Reference, Func<IReadOnlyList<(ushort, ulong)>, ulong> Check, string SpeedKey, string SpeedUnit, int Round)
{
    public const string ThreadsOption = "threads";
    /// <summary>The choice of how many threads a simulation runs on, for the benchmarks and the tests alike. All logical processors by
    /// default: measured in the app, within a tenth of one a core, and the whole processor is seen at work.</summary>
    public static readonly TestOption Threads = new(ThreadsOption, "Test_Option_CfdThreads", TestOptionKind.Choice, "all", () => [new("all", "Test_Cfd_AllThreads", true), new("cores", "Test_Cfd_PerCore", true)]);
    public static IReadOnlyList<(ushort Group, ulong Mask)> Processors(TestExecutionRequest request, TestDefinition definition)
        => (request.Options ?? TestOptions.None(definition)).Get(ThreadsOption) == "cores" ? PinnedCrew.OnePerCore() : PinnedCrew.AllProcessors();
    public static readonly CfdKind Blast = new("blast", PyroSolver.Bytes(BlastScene.Nx, BlastScene.Ny, BlastScene.Nz),
        on => new BlastScene(on), CfdCases.PyroReference, CfdCases.PyroCheck, "Bench_Blast_Mcups", "MCUPS", BlastScene.Period);
    public static readonly CfdKind Water = new("water", 80L << 20,
        on => new WaterScene(on), CfdCases.WaterReference, CfdCases.WaterCheck, "Bench_Water_Pairs", "Gpairs/s", WaterScene.Round);

    internal static string Hardware(PinnedCrew crew, string width) => $"{width}, {crew.Count} threads, one pinned to each {(crew.Count == CpuTopology.Cores.Count ? "physical core" : "logical processor")} ({crew.Pinned} pinned), {crew.Coverage.Describe(CpuTopology.Cores)}";
    internal static string Inv(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);
}

/// <summary>Water pouring into the hollow logo (<see cref="WaterSolver"/>), seen from the front: every particle a small lit ball,
/// coloured by its speed (slow blue through green and yellow to fast red, as particle fluid programs show it).</summary>
internal sealed class WaterScene : ICfdScene
{
    private const int Depth = 24;
    public const int Round = 4000;
    private readonly WaterSolver _s; private readonly Canvas3D _canvas = new(1280, 720); private readonly int _width, _height;
    private readonly List<(Vector3 A, Vector3 B)> _outline = []; private int _frame;
    private readonly (Vector3 At, float Radius, uint Colour)[] _balls;

    public WaterScene(IReadOnlyList<(ushort, ulong)> processors)
    {
        // The logo about 360 particle spacings wide, its columns the vessel's hollow, with a spacing of wall round it.
        var logo = new CfdLogo(170, 600);
        var (low, high) = logo.Bounds; int x0 = (int)low.Z - 1, y0 = (int)low.Y - 1;
        _width = (int)MathF.Ceiling(high.Z) - x0 + 2; _height = (int)MathF.Ceiling(high.Y) - y0 + 2;
        _s = new WaterSolver(new(_width, _height, Depth, (x, y) => x > 0 && y > 0 && x + x0 < 600 && y + y0 < 170 && logo.Front(y + y0, x + x0)), processors: processors);
        _balls = new (Vector3, float, uint)[_s.Capacity];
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
    public string Title => CfdKind.Inv($"water filling the logo — {_s.Particles:N0} particles, {(double)_s.Particles / _s.Capacity:P0} full — colour = speed — step {_s.StepsDone}");
    public IEnumerable<BenchmarkMetric> Reached() => [new("Bench_Water_Fill", 100.0 * _s.Particles / _s.Capacity, "%"), new("Bench_Water_Particles", _s.Particles, "")];
    public string Describe() => CfdKind.Inv($"weakly compressible SPH water filling the hollow logo ({_s.Parts.Count} separate parts, an inlet at each one's top), {_s.Capacity:N0} particles when full, {(_s.ParticleSteps > 0 ? (double)_s.Pairs / _s.ParticleSteps : 0):F0} neighbours a particle, single precision, {CfdKind.Hardware(Crew, "256-bit vectors")}");

    public Canvas3D Draw()
    {
        _frame++;
        var centre = new Vector3(_width / 2f, _height / 2f, Depth / 2f);
        _canvas.Look(centre, _width * 1.38f, 90 + 20 * MathF.Sin(_frame * 0.025f), 12);
        // Each particle onto the screen once, then each band of rows draws the balls that fall in it; the solver's threads wait between steps.
        int count = _s.Particles;
        _s.Crew.Run(worker => _s.Crew.Each(worker, count, (from, to) =>
        {
            for (int i = from; i < to; i++)
            {
                var p = _s.Particle(i);
                if (!_canvas.Project(new(p.X, p.Y, p.Z), out var at)) { _balls[i] = default; continue; }
                _balls[i] = (at, _canvas.Focal * 0.68f * at.Z, Canvas3D.Ramp([0x1741B8, 0x1E8FE0, 0x2BD0B0, 0x95E35A, 0xF7E14A, 0xF59B27, 0xE23B1B], p.Speed / 2.0f));
            }
        }));
        _canvas.Bands(_s.Crew, (top, bottom) =>
        {
            _canvas.Clear();
            foreach (var (a, b) in _outline) _canvas.Segment(a, b, 0x8A6D1F);
            for (int i = 0; i < count; i++)
            {
                var (at, radius, colour) = _balls[i];
                if (radius > 0 && at.Y + radius >= top - 1 && at.Y - radius < bottom + 1) _canvas.Ball(at, radius, colour, top, bottom);
            }
        });
        return _canvas;
    }

    public void Dispose() => _s.Dispose();
}
