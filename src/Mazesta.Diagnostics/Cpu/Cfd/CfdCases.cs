using System.Diagnostics; using Mazesta.Diagnostics.Memory;
namespace Mazesta.Diagnostics.Cpu.Cfd;

/// <summary>One model size of the wind tunnel.</summary>
/// <param name="Id">Its size in MB, rounded: the name the option, the metric keys and the strings use.</param>
public sealed record CfdGrid(string Id, int Nx, int Ny, int Nz)
{
    public long Cells => (long)Nx * Ny * Nz;
    public long Bytes => LbmSolver.Bytes(Nx, Ny, Nz);
}

/// <summary>The flows the CFD benchmark and test solve, and how they are judged. Changing a grid or the flow changes the work: raise the
/// benchmark's version in BenchmarkRecords.Headlines.</summary>
public static class CfdCases
{
    public const float Inflow = 0.08f, Omega = 1f / 0.6f;
    /// <summary>From a model a desktop processor's cache holds to one of several gigabytes; each about four times the one before at the ends,
    /// closer together between 40 and 560 MB, where large server caches differ from desktop ones.</summary>
    public static readonly IReadOnlyList<CfdGrid> Grids =
    [
        new("12", 64, 32, 32), new("40", 96, 48, 48), new("90", 128, 64, 64), new("230", 176, 88, 88),
        new("560", 240, 120, 120), new("2200", 384, 192, 192), new("8800", 608, 304, 304),
    ];
    /// <summary>The size a run is ranked by: far beyond every cache, and small enough for a machine with 8 GB of RAM.</summary>
    public const string RankedGrid = "2200";
    /// <summary>RAM left to Windows and the app beside a grid.</summary>
    public const long Reserve = 1L << 30;
    /// <summary>The most the stored density may drift, per cell, from rounding alone: a floor, and an allowance for every step taken. A good run
    /// was measured to drift 1.5e-10 a step (1.9e-4 after 1.2 million steps of the 12 MB model), so a fast machine's millions of steps pass.</summary>
    public const double MassTolerance = 1e-3, MassPerStep = 1e-9;

    /// <summary>The median; of an even count, the mean of the two in the middle.</summary>
    public static double Middle(IEnumerable<double> values) { var v = values.Order().ToArray(); return (v[(v.Length - 1) / 2] + v[v.Length / 2]) / 2; }

    public static bool Fits(CfdGrid grid, MemoryStatus memory) => memory.AvailableBytes - grid.Bytes >= Reserve;

    public static LbmSetup Tunnel(CfdGrid grid, Func<int, int, int, bool>? solid) => new(grid.Nx, grid.Ny, grid.Nz, Omega, Inflow, 16, solid);

    /// <summary>Whether a flow is still physically sane; null, or what is wrong with it.</summary>
    public static string? Wrong(LbmState s, long steps)
        => !s.Finite ? "a cell holds a number that is not finite"
         : Math.Abs(s.MassError) > MassTolerance + steps * MassPerStep ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"mass is not conserved (mean density off by {s.MassError:G3})")
         : s.MaxSpeed > 0.5 ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"the flow blew up (speed {s.MaxSpeed:G3} cells a step)") : null;

    private static readonly LbmSetup CheckFlow = new(48, 24, 24, Omega, Inflow, 16, (x, y, z) => x is >= 24 and < 28 && y is >= 7 and < 17 && z is >= 7 and < 17);
    public const int CheckSteps = 40;

    /// <summary>A small flow with an obstacle, stepped from the same start: the hash of its every bit afterwards. On one thread in plain
    /// floats it is the reference; on all threads with the vector unit it must come out the same.</summary>
    public static ulong Check(IReadOnlyList<(ushort Group, ulong Mask)> processors, LbmWidth width)
    {
        using var s = new LbmSolver(CheckFlow, processors, width);
        s.Step(CheckSteps);
        return s.Hash();
    }

    public static ulong Reference() => Check([PinnedCrew.OnePerCore()[0]], LbmWidth.Scalar);

    private static readonly LbmSetup CheckAir = new(48, 24, 24, 1f / 0.52f, 0, 0, (x, y, z) => x is >= 26 and < 30 && y is >= 7 and < 17 && z is >= 7 and < 17, null,
        (x, y, z) => x is >= 4 and < 7 && y is >= 6 and < 18 && z is >= 6 and < 18 ? (0.1f, 0.01f, -0.02f) : x < 2 ? (0f, 0f, 0f) : null, 0.12f);

    /// <summary><see cref="Check"/> for the PC case's flow: held fan cells, an obstacle and the eddy model.</summary>
    public static ulong AirCheck(IReadOnlyList<(ushort Group, ulong Mask)> processors, LbmWidth width)
    {
        using var s = new LbmSolver(CheckAir, processors, width);
        s.Step(CheckSteps);
        return s.Hash();
    }

    public static ulong AirReference() => AirCheck([LbmSolver.AllProcessors()[0]], LbmWidth.Scalar);

    /// <summary>Whether the water still behaves; null, or what is wrong with it.</summary>
    public static string? Wrong(WaterState s)
        => s.Outside > 0 ? $"{s.Outside} particle(s) left the vessel or hold a number that is not finite"
         : s.TopDensity > 2 ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"the water was squeezed to {s.TopDensity:G3} times its density") : null;

    private static readonly WaterVessel CheckVessel = new(24, 20, 5, (x, y) => x is >= 1 and < 11 && y is >= 1 and < 18 || x is >= 13 and < 23 && y is >= 1 and < 15);

    /// <summary><see cref="Check"/> for the water: a small vessel of two parts, stepped from the same start. The reference is one thread's.</summary>
    public static ulong WaterCheck(IReadOnlyList<(ushort Group, ulong Mask)> processors)
    {
        using var s = new WaterSolver(CheckVessel, 0.35, processors);
        s.Step(CheckSteps);
        return s.Hash();
    }

    public static ulong WaterReference() => WaterCheck([LbmSolver.AllProcessors()[0]]);

    /// <summary>Whether an explosion is still sane; null, or what is wrong with it. The pressure solve runs a fixed number of iterations,
    /// so it leaves some of the divergence it starts each step with.</summary>
    public static string? Wrong(PyroState s)
        => !s.Finite ? "a cell holds a number that is not finite"
         : s.LeastDensity < -1e-4 ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"a cell's heat, fuel or smoke went below zero ({s.LeastDensity:G3})")
         : s.TopSpeed > 40 ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"the gas blew up (speed {s.TopSpeed:G3} cells a step)")
         : s.Residual > PressureTolerance ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"the pressure solve left {s.Residual:P0} of the divergence") : null;
    public const double PressureTolerance = 0.6;

    private static readonly PyroSetup CheckPyro = new(40, 40, 32, 18, 9, 16, 5, 1000, (x, y, z) => x is >= 28 and < 32 && y < 14 && z is >= 8 and < 24, 20, Cascade: true);

    /// <summary><see cref="Check"/> for the explosion: a small one beside an obstacle, stepped from the same start past its later charges.
    /// The reference is one thread's.</summary>
    public static ulong PyroCheck(IReadOnlyList<(ushort Group, ulong Mask)> processors)
    {
        using var s = new PyroSolver(CheckPyro, processors);
        s.Step(25);
        return s.Hash();
    }

    public static ulong PyroReference() => PyroCheck([LbmSolver.AllProcessors()[0]]);

    /// <summary>
    /// Steps a flow for <paramref name="length"/> of wall time in blocks of about a tenth of a second, calling <paramref name="between"/>
    /// after each with that block's speed (million cells updated a second); the threads wait while it runs and its time is not counted. After
    /// such a pause one uncounted step brings the field back into the caches. Returns the counted steps, their seconds, and the middle one
    /// of the blocks' speeds: every thread is pinned and they all wait for the slowest, so a moment another program takes one processor stalls
    /// that whole block, and the average would measure that program as much as the machine.
    /// </summary>
    public static (long Steps, double Seconds, double Mlups) Measure(LbmSolver solver, TimeSpan length, int minimumSteps, Action<double> between, CancellationToken ct)
    {
        long steps = 0; double seconds = 0; var wall = Stopwatch.StartNew(); var speeds = new List<double>();
        double one = solver.Step(1).TotalSeconds;   // uncounted: the first step finds the cache cold
        while (wall.Elapsed < length || steps < minimumSteps)
        {
            ct.ThrowIfCancellationRequested();
            int block = (int)Math.Clamp(0.1 / Math.Max(one, 1e-7), 1, 100_000);
            if (block > 1) solver.Step(1);
            double took = solver.Step(block).TotalSeconds;
            steps += block; seconds += took; one = took / block;
            speeds.Add(solver.Cells * (double)block / took / 1e6);
            between(speeds[^1]);
        }
        return (steps, seconds, Middle(speeds));
    }
}
