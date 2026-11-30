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
        Assert.All(s.Parts, p => Assert.True(p.InletTo > p.InletFrom && s.IsOpen(p.InletFrom, p.InletRow) && s.IsOpen(p.InletTo - 1, p.InletRow) && !s.IsOpen(p.InletFrom, p.InletRow + 1)));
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

    [Fact] public void A_swaying_vessel_throws_its_water_from_side_to_side_and_keeps_it_inside()
    {
        // The same box, still and swaying: where the water's weight sits across it is what the motion moves.
        var box = new WaterVessel(42, 30, 6, (x, y) => x is >= 1 and < 41 && y is >= 1 and < 28, 0.4, 0.048f);
        static double Lean(WaterSolver s) { double sum = 0; for (int i = 0; i < s.Particles; i++) sum += s.Particle(i).X; return sum / s.Particles - 21; }
        using var still = new WaterSolver(box, 0.4); using var swaying = new WaterSolver(box with { Sway = 3, SwayPeriod = 1200 }, 0.4);
        double most = 0, calm = 0;
        for (int k = 0; k < 24; k++) { still.Step(100); swaying.Step(100); calm = Math.Max(calm, Math.Abs(Lean(still))); most = Math.Max(most, Math.Abs(Lean(swaying))); }
        output.WriteLine($"lean: still {calm:F2}, swaying {most:F2} spacings");
        Assert.True(most > calm + 1, $"the motion does not move the water ({most:F2} against {calm:F2})");
        Assert.Null(CfdCases.Wrong(swaying.Measure()));
        swaying.Step(300);
        Assert.Equal(3, swaying.Offset, 2);   // 2700 steps: two periods and a quarter
    }

    [Fact] public void The_water_is_the_same_bits_on_one_thread_and_on_all()
        => Assert.Equal(CfdCases.WaterReference(), CfdCases.WaterCheck(PinnedCrew.AllProcessors()));
}
