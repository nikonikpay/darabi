using Mazesta.Core.Hardware; using Mazesta.Core.Health; using Mazesta.Monitoring;
namespace Mazesta.Diagnostics.Evidence;

/// <summary>Holds a <see cref="ThermalGuard"/> to the monitor's readings while a test session or a benchmark runs, and calls <paramref name="stop"/> once when a
/// part gets too hot. With <paramref name="readDrives"/> the drives' temperatures are read every half minute instead of every 15 minutes, or a drive that heats up
/// during the tests would be seen only afterwards; not more often, so the everyday drive test still lets the drive go to sleep between its rounds.</summary>
internal sealed class ThermalWatch : IDisposable
{
    private static readonly TimeSpan DriveEvery = TimeSpan.FromSeconds(30);
    private readonly PollingEngine _engine; private readonly ThermalGuard _guard; private readonly bool _readDrives; private readonly Action<ThermalTrip> _stop;
    private DateTimeOffset _drivesRead = DateTimeOffset.MinValue; private bool _tripped;

    public ThermalWatch(PollingEngine engine, ThermalLimits? limits, bool readDrives, Action<ThermalTrip> stop)
    {
        _engine = engine; _guard = new(limits); _readDrives = readDrives; _stop = stop;
        engine.SnapshotPublished += OnSnapshot;
    }
    public void Dispose() => _engine.SnapshotPublished -= OnSnapshot;

    /// <summary>What a stopped run says about it, in its detail.</summary>
    public static string Describe(ThermalTrip t) => $"stopped by the temperature guard: {t.Sensor} reached {t.ValueC:F0} °C ({(t.Sustained ? $"limit {t.LimitC:F0} °C held" : $"ceiling {t.LimitC:F0} °C")})";

    private void OnSnapshot(SensorSnapshot snap)
    {
        if (_tripped) return;
        if (_readDrives && snap.Timestamp - _drivesRead >= DriveEvery) { _drivesRead = snap.Timestamp; _engine.RearmStorageNodes(); }
        var h = HealthSampler.From(_engine.Hardware, snap.Readings);
        if (_guard.Evaluate(new(h.CpuTempC, h.CpuHottestCoreC, h.GpuTempC, h.GpuHotSpotC, h.GpuVramC, h.SsdTempC, h.RamC), snap.Timestamp) is not { } trip) return;
        _tripped = true; _stop(trip);
    }
}
