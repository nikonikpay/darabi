namespace Mazesta.Diagnostics.Cpu.Cfd;

/// <summary>How the simulations the CFD benchmarks and tests solve are checked and judged. A changed scene or kernel changes a benchmark's
/// work: raise its version in BenchmarkRecords.Headlines.</summary>
public static class CfdCases
{
    /// <summary>RAM left to Windows and the app beside a simulation.</summary>
    public const long Reserve = 1L << 30;
    /// <summary>The steps of the water's check case.</summary>
    public const int CheckSteps = 40;

    /// <summary>The median; of an even count, the mean of the two in the middle.</summary>
    public static double Middle(IEnumerable<double> values) { var v = values.Order().ToArray(); return (v[(v.Length - 1) / 2] + v[v.Length / 2]) / 2; }

    /// <summary>Whether the water still behaves; null, or what is wrong with it.</summary>
    public static string? Wrong(WaterState s)
        => s.Outside > 0 ? $"{s.Outside} particle(s) left the vessel or hold a number that is not finite"
         : s.TopDensity > 2 ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"the water was squeezed to {s.TopDensity:G3} times its density") : null;

    private static readonly WaterVessel CheckVessel = new(24, 20, 5, (x, y) => x is >= 1 and < 11 && y is >= 1 and < 18 || x is >= 13 and < 23 && y is >= 1 and < 15, 0.8, 0.15f, Tilt: 0.17f, TiltPeriod: 60, Unfed: 1);

    /// <summary>The water's check case: a small rocking vessel of two parts, one of them fed, stepped from the same start. The reference
    /// is one thread's.</summary>
    public static ulong WaterCheck(IReadOnlyList<(ushort Group, ulong Mask)> processors)
    {
        using var s = new WaterSolver(CheckVessel, 0.35, processors);
        s.Step(CheckSteps);
        return s.Hash();
    }

    public static ulong WaterReference() => WaterCheck([PinnedCrew.AllProcessors()[0]]);

    private static readonly WaterVessel CheckTank = new(36, 24, 20, (_, _) => true, Gravity: 0.2f) { Start = (x, y, z) => y < 3 || x < 14 && y < 18 && z < 12, Solid = (x, y, z) => x is >= 20 and < 24 && y < 12 && z is >= 4 and < 14 };

    /// <summary>The open tank's check case: a small dam bursting against a block, stepped until the wave has struck it.</summary>
    public static ulong TankCheck(IReadOnlyList<(ushort Group, ulong Mask)> processors)
    {
        using var s = new WaterSolver(CheckTank, 0, processors);
        s.Step(200);
        return s.Hash();
    }

    public static ulong TankReference() => TankCheck([PinnedCrew.AllProcessors()[0]]);

    /// <summary>Whether an explosion is still sane; null, or what is wrong with it. The pressure solve runs a fixed number of iterations,
    /// so it leaves some of the divergence it starts each step with.</summary>
    public static string? Wrong(PyroState s, double tolerance = PressureTolerance)
        => !s.Finite ? "a cell holds a number that is not finite"
         : s.LeastDensity < -1e-4 ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"a cell's heat, fuel or smoke went below zero ({s.LeastDensity:G3})")
         : s.TopSpeed > 40 ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"the gas blew up (speed {s.TopSpeed:G3} cells a step)")
         : s.Residual > tolerance ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"the pressure solve left {s.Residual:P0} of the divergence") : null;
    public const double PressureTolerance = 0.6;
    /// <summary>The professional explosion's: its solver leaves under one hundredth.</summary>
    public const double FineTolerance = 0.03;

    private static readonly PyroSetup CheckPyro = new(40, 40, 32, 18, 9, 16, 5, 1000, (x, y, z) => x is >= 28 and < 32 && y < 14 && z is >= 8 and < 24, 20, Detail: true, Rocks: 8, RockDelay: 3, RockSpread: 6);

    /// <summary>The explosion's check case: a small one beside an obstacle, stepped from the same start until its rocks have flown.
    /// The reference is one thread's.</summary>
    public static ulong PyroCheck(IReadOnlyList<(ushort Group, ulong Mask)> processors)
    {
        using var s = new PyroSolver(CheckPyro, processors);
        s.Step(25);
        return s.Hash();
    }

    public static ulong PyroReference() => PyroCheck([PinnedCrew.AllProcessors()[0]]);

    /// <summary>The same small explosion solved the professional size's way.</summary>
    public static ulong FinePyroCheck(IReadOnlyList<(ushort Group, ulong Mask)> processors)
    {
        using var s = new PyroSolver(CheckPyro with { Fine = true, Pressure = 80 }, processors);
        s.Step(25);
        return s.Hash();
    }

    public static ulong FinePyroReference() => FinePyroCheck([PinnedCrew.AllProcessors()[0]]);
}
