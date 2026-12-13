using LibreHardwareMonitor.Hardware;
namespace Mazesta.Hardware.Lhm;
internal sealed class LhmComputerAdapter : ILhmComputer
{
    private readonly Computer _computer = new()
    { IsCpuEnabled = true, IsGpuEnabled = true, IsMemoryEnabled = true, IsMotherboardEnabled = true, IsStorageEnabled = false, IsNetworkEnabled = true,
      IsControllerEnabled = true, /* USB fan/pump controllers (Aquacomputer, Corsair…) are fans too */ IsPsuEnabled = false, IsBatteryEnabled = false, IsPowerMonitorEnabled = false };
    private bool _closed;
    private Task _late = Task.CompletedTask;
    private int _revision;
    /// <summary>Set for a start that shows the overlay alone: the memory modules (about 2 s of SMBus reads, two thirds of the whole opening) and the
    /// drives are then opened after the rest is on screen, and join when they answer.</summary>
    public bool SlowPartsLater { get; init; }
    /// <summary>Drives are opened after the rest and waited for 10 s at most: a USB stick or external disk still being recognised held the
    /// whole start (and the overlay the tray asks for) until it was pulled out. LHM opens every drive in one call, so they cannot be waited on one
    /// by one; past the wait the start goes on and the drives join once that call returns (see <see cref="LibreHardwareMonitorProvider"/>.Poll).</summary>
    public void Open()
    {
        if (SlowPartsLater) { _computer.IsMemoryEnabled = false; _computer.IsStorageEnabled = false; _computer.Open(); return; }
        _computer.Open();
        _late = Task.Run(() => { _computer.IsStorageEnabled = true; Interlocked.Increment(ref _revision); }); _late.Wait(TimeSpan.FromSeconds(10));
    }
    public void OpenLater()
    {
        if (!SlowPartsLater) return;
        _late = Task.Run(() => { _computer.IsMemoryEnabled = true; Interlocked.Increment(ref _revision); _computer.IsStorageEnabled = true; Interlocked.Increment(ref _revision); });
    }
    public bool StorageSkipped => !SlowPartsLater && !_late.IsCompleted;
    public int Revision => Volatile.Read(ref _revision);
    public void Close() { if (_closed) return; _closed = true; if (SlowPartsLater) Task.WaitAny([_late], TimeSpan.FromSeconds(5)); _computer.Close(); }
    public IReadOnlyList<IHardware> Hardware => _computer.Hardware.ToList();
    public void Dispose() => Close();
}
