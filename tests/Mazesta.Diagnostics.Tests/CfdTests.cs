using Xunit; using Xunit.Abstractions; using Mazesta.Diagnostics.Cpu.Cfd; using Mazesta.Diagnostics.Memory;
namespace Mazesta.Diagnostics.Tests;

/// <summary>The simulations pin a thread to every processor: beside them the other tests' short, timed runs would starve.</summary>
[CollectionDefinition("Simulations", DisableParallelization = true)] public class Simulations;

[Collection("Simulations")]
public class CfdTests(ITestOutputHelper output)
{
    private static IReadOnlyList<(ushort Group, ulong Mask)> One => [LbmSolver.AllProcessors()[0]];

    [Fact] public void Every_vector_width_and_thread_count_computes_the_same_bits()
    {
        ulong reference = CfdCases.Reference();
        foreach (var width in Enum.GetValues<LbmWidth>().Where(w => w <= LbmSolver.BestWidth))
        {
            Assert.Equal(reference, CfdCases.Check(One, width));
            Assert.Equal(reference, CfdCases.Check(LbmSolver.AllProcessors(), width));
        }
    }

    /// <summary>A shear wave in a periodic box fades as exp(-ν·k²·t), ν = (1/ω − ½)/3: the one answer the physics gives, so this checks the
    /// collision and the streaming against theory, not against themselves.</summary>
    [Fact] public void A_shear_wave_fades_at_the_viscosity_the_theory_gives()
    {
        const int n = 64, steps = 1000; const float a = 0.01f; double k = 2 * Math.PI / n, nu = (1 / CfdCases.Omega - 0.5) / 3;
        using var s = new LbmSolver(new(n, 4, 4, CfdCases.Omega, 0, Fringe: 0, Start: (x, _, _) => (0f, a * (float)Math.Sin(k * x), 0f)));
        s.Step(steps);
        double left = s.Velocity(n / 4, 1, 1).Y / a, expected = Math.Exp(-nu * k * k * steps);
        output.WriteLine($"amplitude left {left:F5}, theory {expected:F5}");
        Assert.InRange(left, expected * 0.99, expected * 1.01);
    }

    [Fact] public void Wind_round_an_obstacle_keeps_its_mass_stays_bounded_and_leaves_a_wake()
    {
        var grid = new CfdGrid("test", 96, 48, 48);
        using var s = new LbmSolver(CfdCases.Tunnel(grid, (x, y, z) => x is >= 30 and < 34 && y is >= 14 and < 34 && z is >= 14 and < 34));
        s.Step(3000);
        var state = s.Measure();
        output.WriteLine($"mass error {state.MassError:G3}, max speed {state.MaxSpeed:G3}");
        Assert.Null(CfdCases.Wrong(state, s.StepsDone));
        Assert.True(Math.Abs(state.MassError) < CfdCases.MassTolerance / 10);
        Assert.True(s.IsSolid(31, 24, 24));
        Assert.True(s.Velocity(40, 24, 24).X < s.Velocity(40, 4, 4).X / 2, "the flow behind the plate is not slower than beside it");
        Assert.Equal(s.Threads, s.Pinned);
    }

    [Fact] public void The_fans_and_the_eddy_model_give_the_same_bits_on_every_width_and_thread_count()
    {
        ulong reference = CfdCases.AirReference();
        foreach (var width in Enum.GetValues<LbmWidth>().Where(w => w <= LbmSolver.BestWidth))
        {
            Assert.Equal(reference, CfdCases.AirCheck(One, width));
            Assert.Equal(reference, CfdCases.AirCheck(PinnedCrew.AllProcessors(), width));
        }
    }

    [Fact] public void Air_enters_a_PC_case_by_the_intake_fans_and_leaves_by_the_exhausts()
    {
        using var s = new LbmSolver(PcCase.Setup(null));
        s.Step(600);
        var state = s.Measure();
        output.WriteLine($"mass error {state.MassError:G3}, max speed {state.MaxSpeed:G3}");
        Assert.Null(CfdCases.Wrong(state, s.StepsDone));
        foreach (var f in PcCase.Fans.Where(f => f.InWall))
        {
            // Beyond the wall on the case's inner or outer side, a few cells from the fan's middle, beside its hub.
            int way = f.Way; var c = f.Centre; (int X, int Y, int Z) at = ((int)c.X, (int)c.Y, (int)(c.Z + 11));
            if (f.Axis == 0) at.X += 6 * way; else at.Y += 6 * way;
            var u = s.Velocity(at.X, at.Y, at.Z); float along = (f.Axis == 0 ? u.X : u.Y) * way;
            output.WriteLine($"{(f.Intake ? "intake " : "exhaust")} axis {f.Axis} at {c}: {along:F3}");
            Assert.True(along > PcCase.FanSpeed / 5, $"fan at {c}: the air moves at {along}");
        }
        Assert.True(s.IsSolid(103, 120, 40) || s.IsSolid(102, 120, 40), "no cooler fin");
        Assert.Equal((0f, 0f, 0f), PcCase.Held(0, 50, 50));
    }

    [Fact] public void A_broken_flow_is_named()
    {
        Assert.NotNull(CfdCases.Wrong(new(0, 0.1, false), 10));
        Assert.NotNull(CfdCases.Wrong(new(0.5, 0.1, true), 10));
        Assert.NotNull(CfdCases.Wrong(new(0, 2, true), 10));
        Assert.Null(CfdCases.Wrong(new(1e-6, 0.1, true), 10));
        // rounding's drift after ten million steps is not a fault; the same drift after a thousand is
        Assert.Null(CfdCases.Wrong(new(2e-3, 0.1, true), 10_000_000));
        Assert.NotNull(CfdCases.Wrong(new(2e-3, 0.1, true), 1000));
    }

    [Fact] public void A_grid_runs_only_with_room_to_spare_and_the_ranked_one_suits_an_8_GB_machine()
    {
        var ranked = CfdCases.Grids.Single(g => g.Id == CfdCases.RankedGrid);
        Assert.InRange(ranked.Bytes, 2L << 30, 5L << 29);
        Assert.True(CfdCases.Fits(ranked, new MemoryStatus(8L << 30, 4L << 30)));
        Assert.False(CfdCases.Fits(ranked, new MemoryStatus(8L << 30, ranked.Bytes)));
        // A grid's name is its size in MB, within a tenth.
        foreach (var g in CfdCases.Grids) { double named = double.Parse(g.Id, System.Globalization.CultureInfo.InvariantCulture); Assert.InRange(g.Bytes / 1048576.0, named * 0.9, named * 1.1); }
    }

    [Fact] public void Measuring_counts_its_steps_and_stops_when_cancelled()
    {
        using var s = new LbmSolver(CfdCases.Tunnel(CfdCases.Grids[0], null));
        int calls = 0; var (steps, seconds, speed) = CfdCases.Measure(s, TimeSpan.FromMilliseconds(500), 3, _ => calls++, CancellationToken.None);
        Assert.True(steps >= 3 && seconds > 0 && speed > 0 && calls > 0);
        using var cts = new CancellationTokenSource(); cts.Cancel();
        Assert.Throws<OperationCanceledException>(() => CfdCases.Measure(s, TimeSpan.FromSeconds(5), 3, _ => { }, cts.Token));
    }
}
