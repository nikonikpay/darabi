using Mazesta.Core.Hardware;
namespace Mazesta.Core.Health;

public enum ThermalSensor { CpuPackage, CpuHottestCore, GpuCore, GpuHotSpot, GpuVram, Drive, Ram }

/// <summary>What the guard looks at in one poll; a member is null when the machine has no such sensor (a rule never runs on a guess).</summary>
public sealed record ThermalSample(double? CpuPackageC, double? CpuHottestCoreC, double? GpuCoreC, double? GpuHotSpotC, double? GpuVramC, double? DriveC, double? RamC = null);

/// <param name="Hold">How long a part may stay at or above its limit before the test is stopped.</param>
public sealed record ThermalLimits(double CpuC, double GpuC, double GpuHotSpotC, double GpuVramC, double DriveC, TimeSpan Hold);

/// <param name="Sustained">False: the reading passed the part's absolute ceiling at once. True: it stayed at or above the limit for the whole hold.</param>
public sealed record ThermalTrip(ThermalSensor Sensor, double ValueC, double LimitC, bool Sustained, DateTimeOffset At);

/// <summary>
/// The tests' "stop when a part overheats" rule. A part is stopped at once when it reaches its ceiling (<see cref="Ceiling"/>: a processor 5 °C past the limit it holds itself to, 105 °C at least; a card's core 110 °C;
/// GDDR6X slows itself near 110 °C; a drive throttles from about 85 °C; memory modules are rated to 85 °C) and after <see cref="ThermalLimits.Hold"/> (10 minutes by default) of staying at or above its own
/// limit (the tray's temperature limits). The ceilings always hold; without limits they are all there is. A ceiling needs two readings in a row, so one misread value does not end a session. Unlike <see cref="HealthAlerts"/> no load condition applies: the test is the load.
/// </summary>
/// <param name="cpuTjMaxC">The processor's own limit (its maker's or as it reports it): it holds itself there, so a healthy one built for 105 °C sits at it. Null when not known.</param>
public sealed class ThermalGuard(ThermalLimits? limits = null, double? cpuTjMaxC = null)
{
    /// <summary>Above what healthy parts are built to run at, since these stop every session: a processor's own graphics share its limit (105 °C on some), so a card's core has 110.</summary>
    public const double CpuCeilingC = 105, GpuCeilingC = 110, VramCeilingC = 110, DriveCeilingC = 85, RamCeilingC = 85;
    /// <summary>The hottest point of the die, not its edge: Radeon cards are built to hold it at 110 °C, so the ceiling is past that.</summary>
    public const double GpuHotSpotCeilingC = 115;
    private readonly Dictionary<ThermalSensor, DateTimeOffset> _since = [];
    private readonly Dictionary<ThermalSensor, DateTimeOffset> _last = [];
    private readonly HashSet<ThermalSensor> _over = [];

    /// <summary>The part a sensor belongs to: what is named, and whose tests are blamed, when it trips.</summary>
    public static HardwareKind PartOf(ThermalSensor s) => s switch
    {
        ThermalSensor.CpuPackage or ThermalSensor.CpuHottestCore => HardwareKind.Cpu, ThermalSensor.GpuCore or ThermalSensor.GpuHotSpot or ThermalSensor.GpuVram => HardwareKind.Gpu,
        ThermalSensor.Drive => HardwareKind.Storage, ThermalSensor.Ram => HardwareKind.Memory, _ => throw new ArgumentOutOfRangeException(nameof(s)),
    };

    public double Ceiling(ThermalSensor s) => s switch { ThermalSensor.GpuVram => VramCeilingC, ThermalSensor.Drive => DriveCeilingC, ThermalSensor.Ram => RamCeilingC, ThermalSensor.GpuHotSpot => GpuHotSpotCeilingC, ThermalSensor.GpuCore => GpuCeilingC, _ => cpuTjMaxC is { } tj ? Math.Max(CpuCeilingC, tj + 5) : CpuCeilingC + 5 };
    /// <summary>The limit that may be held for a while, or null where only the ceiling counts (no limits given; the memory, which has none in the settings).</summary>
    public double? Limit(ThermalSensor s) => limits is null ? null : s switch
    {
        ThermalSensor.GpuCore => limits.GpuC, ThermalSensor.GpuHotSpot => limits.GpuHotSpotC, ThermalSensor.GpuVram => limits.GpuVramC, ThermalSensor.Drive => limits.DriveC, ThermalSensor.Ram => null, _ => limits.CpuC,
    };

    /// <summary>The first sensor that tripped in this poll, or null.</summary>
    public ThermalTrip? Evaluate(ThermalSample s, DateTimeOffset now)
    {
        foreach (var (sensor, value) in new[] { (ThermalSensor.CpuPackage, s.CpuPackageC), (ThermalSensor.CpuHottestCore, s.CpuHottestCoreC), (ThermalSensor.GpuCore, s.GpuCoreC),
                     (ThermalSensor.GpuHotSpot, s.GpuHotSpotC), (ThermalSensor.GpuVram, s.GpuVramC), (ThermalSensor.Drive, s.DriveC), (ThermalSensor.Ram, s.RamC) })
        {
            if (value is not { } v) continue;   // no reading: the count neither advances nor resets
            if (v < Ceiling(sensor)) _over.Remove(sensor); else if (!_over.Add(sensor)) return new(sensor, v, Ceiling(sensor), false, now);
            if (Limit(sensor) is not { } limit) continue;
            if (v < limit) { _since.Remove(sensor); continue; }
            // A gap longer than the hold (the PC slept, the sensor went away) starts the count over.
            if (!_since.TryGetValue(sensor, out var since) || now - _last[sensor] > limits!.Hold) _since[sensor] = since = now;
            _last[sensor] = now;
            if (now - since >= limits!.Hold) return new(sensor, v, limit, true, now);
        }
        return null;
    }
}
