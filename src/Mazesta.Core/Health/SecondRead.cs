namespace Mazesta.Core.Health;

/// <summary>A reading asked for after a rest is the second one: load and clocks are differences between two reads, and the first spans the whole rest (a machine at full load
/// would look nearly idle). Judged by when the processor itself was read, not by counting polls: two polls can follow each other so closely that the second does not read it again.</summary>
public sealed class SecondRead
{
    private readonly object _gate = new(); private bool _waiting; private DateTimeOffset? _first;

    public bool Waiting { get { lock (_gate) return _waiting; } }
    public void Ask() { lock (_gate) { _waiting = true; _first = null; } }

    /// <summary>One poll, with the time the processor was last read; true when it is the one that was asked for.</summary>
    public bool Take(DateTimeOffset read)
    {
        lock (_gate)
        {
            if (!_waiting) return false;
            if (_first is not { } first) { _first = read; return false; }
            if (read <= first) return false;
            _waiting = false; return true;
        }
    }
}
