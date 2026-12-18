using Mazesta.Core.Hardware;
namespace Mazesta.Monitoring;
public sealed class MonitoringOptions
{
    public static readonly int[] AllowedFastSeconds = [1, 2, 5, 30];
    /// <summary>The overlay's own refresh may be any time from 0.05 s ("realtime": the sensors are read back to back, as fast as they answer) to 10 s; the app's own interval stays one of the whole seconds above.</summary>
    public const double MinOverlaySeconds = 0.05, MaxOverlaySeconds = 10;
    public static bool IsAllowed(TimeSpan interval) { double s = interval.TotalSeconds; return s is >= MinOverlaySeconds and < 1 || (s == Math.Floor(s) && AllowedFastSeconds.Contains((int)s)); }
    /// <summary>What the overlay may ask for while it is shown (any time in its range, not only the app's own intervals).</summary>
    public static bool IsOverlayAllowed(TimeSpan interval) => interval.TotalSeconds is >= MinOverlaySeconds and <= MaxOverlaySeconds;
    public TimeSpan FastInterval { get; set; } = TimeSpan.FromSeconds(2);
    public TimeSpan StorageInterval { get; set; } = TimeSpan.FromMinutes(15);
    public TimeSpan CadenceFor(HardwareKind kind) => kind == HardwareKind.Storage ? StorageInterval : FastInterval;
}
