using LibreHardwareMonitor.Hardware;
namespace Mazesta.Hardware.Lhm;
public interface ILhmComputer : IDisposable { void Open(); void Close(); IReadOnlyList<IHardware> Hardware { get; } bool StorageSkipped => false;
    /// <summary>Goes up each time hardware opened late has arrived; <see cref="OpenLater"/> starts what <see cref="Open"/> left out.</summary>
    int Revision => 0; void OpenLater() { } }
