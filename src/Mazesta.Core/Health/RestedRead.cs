namespace Mazesta.Core.Health;

/// <summary>A reading asked for after a rest is the third one: load and clocks are differences between two reads. The first spans the whole rest (a machine at full load would look
/// nearly idle), and the driver renews the effective clock one read after the load (100 % load beside the resting clock would look like throttling). Judged by when the processor
/// itself was read, not by counting polls: two polls can follow each other so closely that the second does not read it again.</summary>
public sealed class RestedRead
{
    private const int Reads = 3;
    private readonly object _gate = new(); private int _left; private DateTimeOffset _last;

    public bool Waiting { get { lock (_gate) return _left > 0; } }
    public void Ask() { lock (_gate) { _left = Reads; _last = DateTimeOffset.MinValue; } }

    /// <summary>One poll, with the time the processor was last read; true when it is the one that was asked for.</summary>
    public bool Take(DateTimeOffset read)
    {
        lock (_gate)
        {
            if (_left == 0 || read <= _last) return false;
            _last = read; return --_left == 0;
        }
    }
}
