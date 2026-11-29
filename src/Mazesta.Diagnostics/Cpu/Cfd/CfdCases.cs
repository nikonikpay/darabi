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
    /// <summary>The most the stored density may drift, per cell, from rounding alone; the solver's tests measure how far inside it a good run stays.</summary>
    public const double MassTolerance = 1e-3;

    public static bool Fits(CfdGrid grid, MemoryStatus memory) => memory.AvailableBytes - grid.Bytes >= Reserve;

    public static LbmSetup Tunnel(CfdGrid grid, Func<int, int, int, bool>? solid) => new(grid.Nx, grid.Ny, grid.Nz, Omega, Inflow, 16, solid);

    /// <summary>Whether a flow is still physically sane; null, or what is wrong with it.</summary>
    public static string? Wrong(LbmState s)
        => !s.Finite ? "a cell holds a number that is not finite"
         : Math.Abs(s.MassError) > MassTolerance ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"mass is not conserved (mean density off by {s.MassError:G3})")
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

    public static ulong Reference() => Check([LbmSolver.AllProcessors()[0]], LbmWidth.Scalar);

    /// <summary>
    /// Steps a flow for <paramref name="length"/> of wall time in blocks of about a tenth of a second, calling <paramref name="between"/>
    /// after each with the speed so far (million cells updated a second); the threads wait while it runs and its time is not counted. After
    /// such a pause one uncounted step brings the field back into the caches. Returns the counted steps and their seconds.
    /// </summary>
    public static (long Steps, double Seconds) Measure(LbmSolver solver, TimeSpan length, int minimumSteps, Action<double> between, CancellationToken ct)
    {
        long steps = 0; double seconds = 0; var wall = Stopwatch.StartNew();
        double one = solver.Step(1).TotalSeconds;   // uncounted: the first step finds the cache cold
        while (wall.Elapsed < length || steps < minimumSteps)
        {
            ct.ThrowIfCancellationRequested();
            int block = (int)Math.Clamp(0.1 / Math.Max(one, 1e-7), 1, 100_000);
            if (block > 1) solver.Step(1);
            double took = solver.Step(block).TotalSeconds;
            steps += block; seconds += took; one = took / block;
            between(solver.Cells * (double)steps / seconds / 1e6);
        }
        return (steps, seconds);
    }
}
