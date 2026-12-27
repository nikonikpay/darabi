using Mazesta.Core.Testing;
namespace Mazesta.Diagnostics;

/// <summary>How the end-of-session window speaks of a part, and of the whole session; a later one outranks an earlier one.</summary>
public enum SessionLevel { Good, Attention, Incomplete, Problem }

public static class SessionLevels
{
    /// <summary><paramref name="problem"/> and <paramref name="attention"/> are what was found beside the runs (a finding, the heat guard's stop).
    /// A test that was cancelled, crashed (Error: nothing is known about the part), unsupported, never run or checked nothing leaves the part Incomplete, never "it works".</summary>
    public static SessionLevel Part(IReadOnlyCollection<TestRunResult> runs, bool problem, bool attention)
    {
        static ShownResult Shown(TestRunResult r) => ShownRule.Of(r.Outcome == TestOutcome.Inconclusive, r.ErrorCount, r.Checks, r.Short);
        if (problem || runs.Any(r => r.Outcome == TestOutcome.Failed)) return SessionLevel.Problem;
        if (runs.Any(r => r.Outcome is TestOutcome.Cancelled or TestOutcome.Error or TestOutcome.Unsupported or TestOutcome.NotRun or TestOutcome.Running || Shown(r) == ShownResult.NotChecked)) return SessionLevel.Incomplete;
        return attention || runs.Any(r => r.Outcome == TestOutcome.Inconclusive && Shown(r) != ShownResult.Passed) ? SessionLevel.Attention : SessionLevel.Good;
    }

    /// <summary>Whether a drive test of the run writes data and reads it back. SMART and the surface scan only read, so a part with only those
    /// must not be told that what was written came back.</summary>
    public static bool WroteAndReadBack(IEnumerable<TestRunResult> runs) => runs.Any(r => r.Id == Storage.StorageSequentialExecutor.Spec.Id || r.Id == Storage.StorageRandom4kExecutor.Spec.Id
        || r.Id == Storage.StorageDailyExecutor.Spec.Id || r.Id == Storage.StorageSustainedExecutor.Spec.Id);

    /// <summary>The worst of the parts; a session stopped for heat is a problem, and one with nothing to show is not a pass.</summary>
    public static SessionLevel Overall(IEnumerable<SessionLevel> parts, bool tripped) => tripped ? SessionLevel.Problem : parts.DefaultIfEmpty(SessionLevel.Incomplete).Max();
}
