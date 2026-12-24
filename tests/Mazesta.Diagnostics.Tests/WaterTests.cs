using Xunit; using Xunit.Abstractions; using Mazesta.Diagnostics.Cpu.Cfd;
namespace Mazesta.Diagnostics.Tests;

[Collection("Simulations")]
public class WaterTests(ITestOutputHelper output)
{
    // Two separate hollow letters: a box and an L, with a wall between them.
    private static readonly WaterVessel Vessel = new(40, 32, 6, (x, y) => x is >= 1 and < 17 && y is >= 1 and < 28 || y is >= 1 and < 9 && x is >= 20 and < 38 || x is >= 20 and < 28 && y is >= 1 and < 30);

    [Fact] public void Every_separate_part_of_the_vessel_gets_an_inlet_at_its_top()
    {
        using var s = new WaterSolver(Vessel);
        Assert.Equal(2, s.Parts.Count);
        Assert.All(s.Parts, p => Assert.True(p.Fed && s.IsOpen(p.InletColumn, p.InletRow) && !s.IsOpen(p.InletColumn - 1, p.InletRow) && !s.IsOpen(p.InletColumn, p.InletRow + 1)));
        Assert.Equal((16 * 27 + 18 * 8 + 8 * 21) * 6, s.Capacity);
    }

    [Fact] public void Water_poured_in_stays_in_the_vessel_and_raises_its_level()
    {
        using var s = new WaterSolver(Vessel);
        double before = s.Measure().Fill;
        s.Step(1500);
        var state = s.Measure();
        output.WriteLine($"fill {before:P0} -> {state.Fill:P0}, {state.Particles} particles, top speed {state.TopSpeed:F2}, top density {state.TopDensity:F3}, outside {state.Outside}, {s.Pairs / (double)s.ParticleSteps:F0} neighbours a particle");
        Assert.Null(CfdCases.Wrong(state));
        Assert.True(state.Fill > before + 0.1);
        Assert.Equal(s.Particles, state.Particles);
    }

    [Fact] public void A_rocking_vessel_runs_its_water_to_the_low_side_and_keeps_it_inside()
    {
        // The same box with no inlet, still and rocked right end up: where the water's weight sits across it is what the tilt moves.
        var box = new WaterVessel(42, 30, 6, (x, y) => x is >= 1 and < 41 && y is >= 1 and < 28, 0.4, 0.15f, Unfed: 1);
        static double Lean(WaterSolver s) { double sum = 0; for (int i = 0; i < s.Particles; i++) sum += s.Particle(i).X; return sum / s.Particles - 21; }
        using var still = new WaterSolver(box, 0.4); using var rocking = new WaterSolver(box with { Tilt = 0.17f, TiltPeriod = 4800 }, 0.4);
        int start = rocking.Particles; double least = 0, calm = 0;
        for (int k = 1; k <= 24; k++)
        {
            still.Step(100); rocking.Step(100); calm = Math.Max(calm, Math.Abs(Lean(still))); least = Math.Min(least, Lean(rocking));
            if (k == 12) Assert.Equal(0.17, rocking.Angle, 4);   // a quarter of the period: the right end is highest
        }
        output.WriteLine($"lean: still {calm:F2}, rocking {least:F2} spacings");
        Assert.True(least < -calm - 1, $"the tilt does not move the water to the left ({least:F2} against {calm:F2})");
        Assert.Equal(start, rocking.Particles);
        Assert.Null(CfdCases.Wrong(rocking.Measure()));
    }

    [Fact] public void Only_the_smallest_parts_asked_for_have_no_inlet_and_they_keep_their_water()
    {
        using var s = new WaterSolver(Vessel with { Unfed = 1 });
        var small = s.Parts.MinBy(p => p.Columns)!;   // the L, right of x = 18
        Assert.Equal([small], s.Parts.Where(p => !p.Fed));
        int InL() { int n = 0; for (int i = 0; i < s.Particles; i++) if (s.Particle(i).X > 18) n++; return n; }
        int kept = InL(), all = s.Particles;
        s.Step(600);
        Assert.Equal(kept, InL());
        Assert.True(s.Particles > all);
    }

    [Fact] public void The_water_is_the_same_bits_on_one_thread_and_on_all()
        => Assert.Equal(CfdCases.WaterReference(), CfdCases.WaterCheck(PinnedCrew.AllProcessors()));

    [Fact] public void The_tank_is_the_same_bits_on_one_thread_and_on_all()
        => Assert.Equal(CfdCases.TankReference(), CfdCases.TankCheck(PinnedCrew.AllProcessors()));

    [Fact] public void A_dam_bursts_over_a_block_and_the_water_stays_in_the_tank_and_out_of_the_block()
    {
        static bool Block(int x, int y, int z) => x is >= 30 and < 36 && y < 14 && z is >= 6 and < 18;
        using var s = new WaterSolver(new(60, 40, 24, (_, _) => true, Gravity: 0.15f) { Start = (x, y, z) => x < 18 && y < 28, Solid = Block });
        int start = s.Particles; Assert.Equal(18 * 28 * 24, start);
        s.Step(1500); var state = s.Measure(); int past = 0, inside = 0;
        for (int i = 0; i < s.Particles; i++) { var p = s.Particle(i); if (p.X > 36) past++; if (Block((int)p.X, (int)p.Y, (int)p.Z)) inside++; }
        output.WriteLine($"{past} of {start} past the block, top speed {state.TopSpeed:F2}, top density {state.TopDensity:F3}, outside {state.Outside}");
        Assert.Null(CfdCases.Wrong(state)); Assert.Equal((start, 0), (s.Particles, inside));
        Assert.True(past > start / 10, "the wave does not pass the block");
    }
}
