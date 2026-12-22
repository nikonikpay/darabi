namespace Mazesta.Core.Fans;

/// <summary>
/// Whether a held output does what it is told, from what the chip reads back. Two ways it does not: the duty read is not the duty written (the board's own control or a
/// maker's program took the output back, or the write never got through), or the duty changed a lot and the fan's speed did not (a header in the wrong mode, or a controller that ignores the write).
/// </summary>
public sealed class FanResponse
{
    public const string Overridden = "overridden", Unmoved = "unmoved";
    /// <summary>How far the duty read may be from the duty written before it counts as not held.</summary>
    public const double DutyTolerance = 4;
    private const int Misses = 3; private const long SettleMs = 8000; private const double Settled = 2, BigStep = 25;

    private double? _set; private long _since; private int _missed; private (double Duty, double Rpm)? _reference; private bool _unmoved;

    /// <summary>True when the last reading did not show the duty written: it is to be written again.</summary>
    public bool Lost => _missed > 0;
    public string? Problem => _missed >= Misses ? Overridden : _unmoved ? Unmoved : null;

    /// <summary>Called once a tick, before the next write, with the duty this app last wrote and what the chip reads now.</summary>
    public void Observe(double written, double? duty, double? rpm, long nowMs)
    {
        // No duty at all after a write is a miss too: an ITE chip reads none while the output is still in its automatic mode.
        _missed = duty is not { } d || Math.Abs(d - written) > DutyTolerance ? Math.Min(_missed + 1, Misses) : 0;
        if (_set is not { } held || Math.Abs(held - written) > Settled) { _set = written; _since = nowMs; return; }
        if (nowMs - _since < SettleMs || rpm is not { } speed) return;
        if (_reference is not { } r) { _reference = (written, speed); return; }
        if (Math.Abs(written - r.Duty) < BigStep || Math.Max(written, r.Duty) < 50) return;   // small or low steps: many fans hold one speed there
        if (Math.Abs(speed - r.Rpm) <= r.Rpm * 0.05) _unmoved = true;
        else { _unmoved = false; _reference = (written, speed); }
    }
}
