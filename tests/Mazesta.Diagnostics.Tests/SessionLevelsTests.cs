using Mazesta.Core.Testing;
using Xunit;
namespace Mazesta.Diagnostics.Tests;

public class SessionLevelsTests
{
    private static TestRunResult R(TestOutcome o, long errors = 0, long checks = 0, ShortReason reason = ShortReason.None) => new(new TestId("cpu.x"), o, default, default(DateTimeOffset), errors, null) { Checks = checks, Short = reason };
    private static SessionLevel Part(params TestRunResult[] runs) => SessionLevels.Part(runs, false, false);

    [Theory]
    [InlineData(TestOutcome.Cancelled)] [InlineData(TestOutcome.Unsupported)] [InlineData(TestOutcome.NotRun)] [InlineData(TestOutcome.Error)]
    public void A_test_that_did_not_run_is_incomplete_alone_or_beside_passes(TestOutcome outcome)
    {
        Assert.Equal(SessionLevel.Incomplete, Part(R(outcome), R(outcome), R(outcome)));
        Assert.Equal(SessionLevel.Incomplete, Part(R(TestOutcome.Passed), R(outcome)));
        Assert.Equal(SessionLevel.Incomplete, SessionLevels.Part([R(outcome)], problem: false, attention: true));
    }

    [Fact] public void A_run_that_checked_nothing_is_incomplete() => Assert.Equal(SessionLevel.Incomplete, Part(R(TestOutcome.Inconclusive, reason: ShortReason.NothingChecked)));
    [Fact] public void A_failure_or_a_problem_outranks_the_unfinished() { Assert.Equal(SessionLevel.Problem, Part(R(TestOutcome.Cancelled), R(TestOutcome.Failed, 1))); Assert.Equal(SessionLevel.Problem, SessionLevels.Part([R(TestOutcome.Cancelled)], true, false)); Assert.Equal(SessionLevel.Problem, Part(R(TestOutcome.Error), R(TestOutcome.Failed, 1))); }
    [Fact] public void Passes_and_clean_short_runs_are_good() => Assert.Equal(SessionLevel.Good, Part(R(TestOutcome.Passed), R(TestOutcome.Inconclusive, checks: 5, reason: ShortReason.Time)));
    [Fact] public void An_inconclusive_run_or_a_finding_asks_for_a_look() { Assert.Equal(SessionLevel.Attention, Part(R(TestOutcome.Inconclusive))); Assert.Equal(SessionLevel.Attention, SessionLevels.Part([], false, true)); }

    [Theory]
    [InlineData(false, "storage.smart")] [InlineData(false, "storage.smart", "storage.surface")]
    [InlineData(true, "storage.smart", "storage.sequential")] [InlineData(true, "storage.random4k")] [InlineData(true, "storage.daily")] [InlineData(true, "storage.sustained")]
    public void Only_a_test_that_writes_says_the_data_came_back(bool expected, params string[] ids)
        => Assert.Equal(expected, SessionLevels.WroteAndReadBack([.. ids.Select(id => new TestRunResult(new TestId(id), TestOutcome.Passed, default, default(DateTimeOffset), 0, null))]));

    [Fact]
    public void The_session_is_as_bad_as_its_worst_part_and_nothing_is_not_a_pass()
    {
        Assert.Equal(SessionLevel.Incomplete, SessionLevels.Overall([SessionLevel.Good, SessionLevel.Attention, SessionLevel.Incomplete], false));
        Assert.Equal(SessionLevel.Problem, SessionLevels.Overall([SessionLevel.Incomplete, SessionLevel.Problem], false));
        Assert.Equal(SessionLevel.Problem, SessionLevels.Overall([SessionLevel.Incomplete], true));
        Assert.Equal(SessionLevel.Incomplete, SessionLevels.Overall([], false));
    }
}
