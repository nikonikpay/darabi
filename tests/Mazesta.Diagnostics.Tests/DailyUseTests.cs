using Xunit; using Mazesta.Diagnostics.Cpu; using Mazesta.Diagnostics.Tests.Fakes;
namespace Mazesta.Diagnostics.Tests;

public class DailyUseTests
{
    private static readonly DateTimeOffset T0 = new(2026, 10, 10, 0, 0, 0, TimeSpan.Zero);

    [Fact] public void A_cycle_is_an_hour_unless_the_run_is_shorter() { Assert.Equal(3600, DailyUseExecutor.CycleSeconds(60, 8 * 3600)); Assert.Equal(600, DailyUseExecutor.CycleSeconds(60, 600)); Assert.Equal(1800, DailyUseExecutor.CycleSeconds(30, 3600)); }
    [Fact] public void The_phases_fill_the_cycle_and_idle_comes_twice() { Assert.Equal(1.0, DailyUseExecutor.Cycle.Sum(c => c.Share), 9); Assert.Equal(2, DailyUseExecutor.Cycle.Count(c => c.Phase == DailyUseExecutor.Phase.Idle)); }
    [Fact] public void Sorting_and_json_round_trips_check_clean() { Assert.Equal(0, DailyUseExecutor.SortCheck(5)); Assert.Equal(0, DailyUseExecutor.JsonCheck(5)); }

    [Fact] public async Task A_short_run_goes_through_every_phase_and_passes()
    {
        var options = new TestOptions(DailyUseExecutor.Definition, new Dictionary<string, string> { [DailyUseExecutor.CycleOption] = "1" });
        var stages = new List<string>(); var seen = new List<double>();
        var r = await new DailyUseExecutor([]).RunAsync(new(12, new FakeClock(T0), p => { lock (stages) { if (p.Stage is { } s) stages.Add(s); seen.Add(p.PercentComplete); } }, null, options), CancellationToken.None);
        // Told all through a phase, not only where one starts (the longest is a quarter of the run): the time left on the page is worked out from this.
        Assert.All(seen.Zip(seen.Skip(1)), x => Assert.InRange(x.Second - x.First, 0, 0.2));
        Assert.Equal(TestOutcome.Passed, r.Outcome); Assert.Equal(0, r.ErrorCount);
        foreach (var p in Enum.GetValues<DailyUseExecutor.Phase>()) Assert.Contains($"Test_Daily_Phase_{p}", stages);
        Assert.Contains("1 whole cycle(s)", r.Detail); Assert.DoesNotContain(" 0 unit(s)", r.Detail); Assert.DoesNotContain("; 0 wake(s)", r.Detail);
    }

    [Fact] public async Task A_run_too_short_for_every_phase_is_not_a_full_pass()
    {
        var r = await new DailyUseExecutor([]).RunAsync(new(1, new FakeClock(T0), null, null, TestOptions.None(DailyUseExecutor.Definition)), CancellationToken.None);
        Assert.Equal((TestOutcome.Inconclusive, Mazesta.Core.Testing.ShortReason.Time, 0L), (r.Outcome, r.Short, r.ErrorCount)); Assert.True(r.Checks > 0);
    }
}
