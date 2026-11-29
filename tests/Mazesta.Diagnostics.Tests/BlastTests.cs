using Xunit; using Xunit.Abstractions; using Mazesta.Diagnostics.Cpu.Cfd;
namespace Mazesta.Diagnostics.Tests;

[Collection("Simulations")]
public class BlastTests(ITestOutputHelper output)
{
    private static IReadOnlyList<(ushort Group, ulong Mask)> One => [PinnedCrew.AllProcessors()[0]];

    [Fact] public void Every_vector_width_and_thread_count_computes_the_same_explosion()
    {
        ulong reference = CfdCases.BlastReference();
        foreach (var width in Enum.GetValues<LbmWidth>().Where(w => w <= LbmSolver.BestWidth))
        {
            Assert.Equal(reference, CfdCases.BlastCheck(One, width));
            Assert.Equal(reference, CfdCases.BlastCheck(PinnedCrew.AllProcessors(), width));
        }
    }

    [Fact] public void An_explosion_among_walls_and_an_obstacle_keeps_its_mass_and_energy_and_stays_positive()
    {
        using var s = new BlastSolver(new(48, 32, 32, 14, 16, 16, 4, Solid: (x, y, z) => x is >= 24 and < 30 && y is >= 8 and < 24 && z is >= 8 and < 24));
        s.Step(400);   // long enough for the shock to reach the walls, come back and pass the obstacle
        var state = s.Measure();
        output.WriteLine($"time {s.Time:F2}: mass {state.MassDrift:G3}, energy {state.EnergyDrift:G3}, least density {state.MinDensity:G3}, least pressure {state.MinPressure:G3}");
        Assert.Null(CfdCases.Wrong(state));
        Assert.True(Math.Abs(state.MassDrift) < 1e-11 && Math.Abs(state.EnergyDrift) < 1e-11);
        Assert.True(s.Density(40, 2, 2) != 1, "nothing reached the far side");
    }

    /// <summary>A strong blast's front grows as t^(2/5) (Sedov and Taylor): the one answer the physics gives, free of any constant.</summary>
    [Fact] public void A_strong_blasts_front_grows_as_the_theory_says()
    {
        const int n = 80; const double mid = n / 2.0;
        using var s = new BlastSolver(new(n, n, n, mid, mid, mid, 3, Pressure: 1000, Ambient: 0.001));
        double Front() { for (int x = n - 1; x > n / 2; x--) if (s.Density(x, n / 2, n / 2) > 1.3) return x + 0.5 - mid; return 0; }
        while (Front() < 14) s.Step(5);
        double r1 = Front(), t1 = s.Time;
        while (Front() < 30) s.Step(5);
        double r2 = Front(), t2 = s.Time, exponent = Math.Log(r2 / r1) / Math.Log(t2 / t1);
        output.WriteLine($"front {r1} at {t1:F3}, {r2} at {t2:F3}: exponent {exponent:F3} (theory 0.4)");
        Assert.InRange(exponent, 0.34, 0.46);
    }
}
