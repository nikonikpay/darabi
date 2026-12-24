using Xunit; using Xunit.Abstractions; using Mazesta.Diagnostics.Cpu.Cfd;
namespace Mazesta.Diagnostics.Tests;

/// <summary>The simulations pin a thread to every processor: beside them the other tests' short, timed runs would starve.</summary>
[CollectionDefinition("Simulations", DisableParallelization = true)] public class Simulations;

[Collection("Simulations")]
public class PyroTests(ITestOutputHelper output)
{
    private static readonly PyroSetup Small = new(48, 56, 40, 24, 10, 20, 7, 1000, (x, y, z) => x is >= 36 and < 40 && y < 16 && z is >= 10 and < 30);

    [Fact] public void The_explosion_is_the_same_bits_on_one_thread_and_on_all()
        => Assert.Equal(CfdCases.PyroReference(), CfdCases.PyroCheck(PinnedCrew.AllProcessors()));

    [Fact] public void The_professional_explosion_is_the_same_bits_on_one_thread_and_on_all()
        => Assert.Equal(CfdCases.FinePyroReference(), CfdCases.FinePyroCheck(PinnedCrew.AllProcessors()));

    /// <summary>The sizes earlier records were made with keep their work to the last bit: their check cases' states before the professional
    /// size came.</summary>
    [Fact] public void The_older_sizes_are_unchanged()
        => Assert.Equal((0x9EFD199DDB6BC1FBul, 0x79ACBB081B4C38DAul), (CfdCases.PyroReference(), CfdCases.WaterReference()));

    [Fact] public void The_professional_explosion_leaves_hardly_any_divergence()
    {
        using var s = new PyroSolver(Small with { Fine = true, Pressure = 80, Detail = true });
        double worst = 0; for (int i = 0; i < 60; i++) { s.Step(1); worst = Math.Max(worst, s.Measure().Residual); }
        output.WriteLine($"most divergence left {worst:P2}"); Assert.Null(CfdCases.Wrong(s.Measure(), CfdCases.FineTolerance)); Assert.True(worst < CfdCases.FineTolerance);
    }

    [Fact] public void The_fireball_burns_expands_and_rises_and_the_pressure_solve_holds_the_divergence()
    {
        using var s = new PyroSolver(Small);
        (double Height, double Hot, double Smoke) Look()
        {
            double heat = 0, up = 0, smoke = 0;
            for (int z = 0; z < s.Nz; z++) for (int y = 0; y < s.Ny; y++) for (int x = 0; x < s.Nx; x++)
            { double t = s.Temperature(x, y, z); heat += t; up += t * y; smoke += s.Smoke(x, y, z); }
            return (heat > 0 ? up / heat : 0, heat, smoke);
        }
        var start = Look();
        s.Step(12); var burning = Look(); var early = s.Measure();
        s.Step(100); var later = Look(); var state = s.Measure();   // the fire burns long before it climbs
        output.WriteLine($"heat centre {start.Height:F1} -> {burning.Height:F1} -> {later.Height:F1}; smoke {start.Smoke:F0} -> {burning.Smoke:F0} -> {later.Smoke:F0}; residual {early.Residual:F3} / {state.Residual:F3}; top speed {early.TopSpeed:F2} / {state.TopSpeed:F2}; least {state.LeastDensity:G3}");
        Assert.Null(CfdCases.Wrong(early)); Assert.Null(CfdCases.Wrong(state));
        Assert.True(burning.Smoke > start.Smoke * 1.5, "burning makes no soot");
        Assert.True(later.Height > start.Height + 6, "the hot gas does not rise");
        Assert.True(s.IsSolid(37, 5, 20) && s.Temperature(37, 5, 20) == 0);
    }

    [Fact] public void A_charge_goes_off_again_after_its_period()
    {
        using var s = new PyroSolver(Small with { Period = 20 });
        double Smoke() { double all = 0; for (int z = 0; z < s.Nz; z++) for (int y = 0; y < s.Ny; y++) for (int x = 0; x < s.Nx; x++) all += s.Smoke(x, y, z); return all; }
        s.Step(20); double before = Smoke();
        s.Step(1);   // the air is cleared and a new charge lit: most of the first one's smoke is gone
        Assert.True(Smoke() < before * 0.7 && s.Age == 1, $"smoke {before:F0} -> {Smoke():F0}, age {s.Age}");
    }

    [Fact] public void The_ground_gives_up_a_ring_of_dust_that_spreads_and_stays_low()
    {
        using var s = new PyroSolver(new(96, 64, 96, 48, 10, 48, 8, 1000, Scale: 4f / 3, Detail: true));
        // The dust near the ground, and how far from the charge it lies on average.
        (double Low, double All, double Far) Dust()
        {
            double low = 0, all = 0, far = 0;
            for (int z = 0; z < s.Nz; z++) for (int y = 0; y < s.Ny; y++) for (int x = 0; x < s.Nx; x++)
            { double d = s.Gases(x + 0.5f, y + 0.5f, z + 0.5f).Dust; all += d; if (y < 12) { low += d; far += d * Math.Sqrt((x - 47.5) * (x - 47.5) + (z - 47.5) * (z - 47.5)); } }
            return (low, all, low > 0 ? far / low : 0);
        }
        Assert.Equal(0, Dust().All);   // nothing is laid there beforehand
        s.Step(8); var early = Dust(); s.Step(90); var later = Dust();
        output.WriteLine($"dust low {early.Low:F0}/{early.All:F0} at {early.Far:F1} -> {later.Low:F0}/{later.All:F0} at {later.Far:F1}");
        Assert.True(early.Low > 50, "the front takes up no dust");
        Assert.True(later.Far > early.Far + 5, "the ring does not spread");
        Assert.True(later.Low > later.All * 0.5, "the dust does not stay low");
        Assert.Null(CfdCases.Wrong(s.Measure()));
    }

    [Fact] public void A_body_hanging_over_the_charge_is_struck_by_the_gas_and_holds_none_of_it()
    {
        static bool Body(int x, int y, int z) => x is >= 12 and < 36 && y is >= 28 and < 36 && z is >= 14 and < 26;
        using var s = new PyroSolver(Small with { Solid = Body, Scale = 4f / 3, Detail = true });
        s.Step(80);
        double under = 0, inside = 0;
        for (int z = 14; z < 26; z++) for (int x = 12; x < 36; x++)
        {
            under += s.Smoke(x, 27, z);
            for (int y = 28; y < 36; y++) inside += s.Smoke(x, y, z) + s.Temperature(x, y, z);
        }
        output.WriteLine($"smoke on the underside {under:F1}, gas inside {inside:G3}");
        Assert.True(under > 5, $"the gas does not reach the body ({under:F2})");
        Assert.Equal(0, inside);
        Assert.Null(CfdCases.Wrong(s.Measure()));
    }

    [Fact] public void Thrown_rocks_bounce_off_the_ground_a_body_and_one_another_and_never_get_inside_either()
    {
        static bool Body(int x, int y, int z) => x is >= 8 and < 40 && y is >= 26 and < 34 && z is >= 8 and < 32;
        using var s = new PyroSolver(Small with { Solid = Body, Scale = 4f / 3, Rocks = 24 });
        for (int step = 0; step < 150; step++)
        {
            s.Step(1);
            for (int i = 0; i < s.RockCount; i++)
            {
                var r = s.RockAt(i); if (r.Gone) continue;
                Assert.True(r.At.Y >= r.Radius - 0.01f, $"step {step}: rock {i} under the ground at {r.At}");
                int x = (int)MathF.Floor(r.At.X), y = (int)MathF.Floor(r.At.Y), z = (int)MathF.Floor(r.At.Z);
                if (x >= 0 && x < s.Nx && y < s.Ny && z >= 0 && z < s.Nz) Assert.False(s.IsSolid(x, y, z), $"step {step}: rock {i} inside the body at {r.At}");
            }
        }
        output.WriteLine($"contacts: ground {s.Contacts.Ground}, body {s.Contacts.Body}, rocks {s.Contacts.Rocks}");
        Assert.True(s.Contacts.Ground > 0 && s.Contacts.Body > 0 && s.Contacts.Rocks > 0, $"{s.Contacts}");
        Assert.Null(CfdCases.Wrong(s.Measure()));
    }

    [Fact] public void Rocks_wait_for_the_fireball_then_come_out_of_it_and_drag_the_gas_with_them()
    {
        var setup = Small with { Scale = 4f / 3, Rocks = 12, RockDelay = 6, RockSpread = 4 };
        using var s = new PyroSolver(setup); using var bare = new PyroSolver(setup with { Rocks = 0 });
        s.Step(6);
        for (int i = 0; i < s.RockCount; i++) Assert.True(s.RockAt(i).Gone, $"rock {i} is there before its time");
        s.Step(7); bare.Step(13);
        int moving = 0, dragged = 0;
        for (int i = 0; i < s.RockCount; i++)
        {
            var r = s.RockAt(i); Assert.False(r.Gone, $"rock {i} has not come");
            // The gas where a rock flies goes its way more than the same explosion's gas does without rocks.
            if (r.At.X is < 4 or > 44 || r.At.Z is < 4 or > 36 || r.At.Y is < 4 or > 40 || r.Speed.Length() < 0.5f) continue;
            float with = System.Numerics.Vector3.Dot(s.Flow(r.At), r.Speed) / r.Speed.LengthSquared(), without = System.Numerics.Vector3.Dot(bare.Flow(r.At), r.Speed) / r.Speed.LengthSquared();
            output.WriteLine($"rock {i}: gas along it {with:F2} of its speed, {without:F2} without rocks");
            moving++; if (with - without > 0.2f) dragged++;
        }
        output.WriteLine($"{dragged} of {moving} rocks have the gas with them");
        Assert.True(moving >= 4 && dragged * 4 >= moving * 3, $"{dragged} of {moving}");
        Assert.Null(CfdCases.Wrong(s.Measure()));
    }

    [Fact] public void A_broken_explosion_is_named()
    {
        Assert.NotNull(CfdCases.Wrong(new PyroState(0.1, 3, 0, false)));
        Assert.NotNull(CfdCases.Wrong(new PyroState(0.9, 3, 0, true)));
        Assert.NotNull(CfdCases.Wrong(new PyroState(0.1, 90, 0, true)));
        Assert.NotNull(CfdCases.Wrong(new PyroState(0.1, 3, -1, true)));
        Assert.Null(CfdCases.Wrong(new PyroState(0.1, 3, 0, true)));
    }
}
