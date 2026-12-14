namespace Mazesta.Core.Testing;

/// <summary>Why a run that saw no error still fell short of a full result, as the executor knows it. None: no reason it can vouch for.</summary>
[Flags]
public enum ShortReason
{
    None = 0,
    /// <summary>Too little time to finish everything the test does.</summary>
    Time = 1,
    /// <summary>Only part of what was to be tested could be reached (RAM that could be had, processor cores).</summary>
    Coverage = 2,
    /// <summary>Windows would not lock every memory block, so some may have been paged out.</summary>
    Lock = 4,
    /// <summary>Not one real comparison was made: the run says nothing about the part.</summary>
    NothingChecked = 8,
}

/// <summary>Raw: shown as saved. Passed: no error, something really was checked, only short of a full result. NotChecked: nothing was checked.</summary>
public enum ShownResult { Raw, Passed, NotChecked }

/// <summary>The one rule every page, window and report shows a result by. The saved outcome never changes.</summary>
public static class ShownRule
{
    public static ShownResult Of(bool inconclusive, long errors, long checks, ShortReason reason)
    {
        if (!inconclusive || errors != 0) return ShownResult.Raw;
        // "Nothing checked" beside real checks (a stage or a repeat that did check) is only a shortfall.
        if (checks <= 0) return reason.HasFlag(ShortReason.NothingChecked) ? ShownResult.NotChecked : ShownResult.Raw;
        return reason != ShortReason.None ? ShownResult.Passed : ShownResult.Raw;
    }
}
