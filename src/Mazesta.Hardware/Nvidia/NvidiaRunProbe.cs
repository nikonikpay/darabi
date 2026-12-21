using System.Text; using Mazesta.Core.Health.Checkup;
namespace Mazesta.Hardware.Nvidia;

/// <summary>
/// Samples an NVIDIA card once a second while a benchmark runs on it: the driver's own word on what holds its clock (power cap, thermal slowdown,
/// hardware slowdown, an external power brake) and the PCIe link it runs at, counted only over the seconds the card was busy (70 % or more), as
/// at rest the reasons are "idle" and the link drops to save power. Read-only: nothing is set on the card. No NVIDIA driver, or no card of that
/// name: <see cref="Start"/> gives null.
/// </summary>
public sealed class NvidiaRunProbe : IDisposable
{
    // nvmlClocksEventReasons bits.
    private const ulong SwPowerCap = 0x4, HwSlowdown = 0x8, SwThermal = 0x20, HwThermal = 0x40, HwPowerBrake = 0x80;
    private readonly IntPtr _device; private readonly Timer _timer; private readonly object _lock = new();
    private readonly int? _slowdownC, _limitW;
    private readonly List<(DateTimeOffset At, ulong Reasons)> _seen = []; private int _gen, _width; private bool _stopped;

    private NvidiaRunProbe(IntPtr device)
    {
        _device = device;
        uint c = 0, mw = 0;
        _slowdownC = Nvml.Call(() => Nvml.nvmlDeviceGetTemperatureThreshold(device, Nvml.TemperatureThresholdSlowdown, out c)) == Nvml.Success && c > 0 ? (int)c : null;
        _limitW = Nvml.Call(() => Nvml.nvmlDeviceGetEnforcedPowerLimit(device, out mw)) == Nvml.Success && mw > 0 ? (int)(mw / 1000) : null;
        _timer = new Timer(_ => Sample(), null, TimeSpan.Zero, TimeSpan.FromSeconds(1));
    }

    /// <summary>Starts sampling the card named <paramref name="gpuName"/> (the only NVIDIA card when there is one and the name is an NVIDIA one), or null.</summary>
    public static NvidiaRunProbe? Start(string? gpuName)
    {
        try
        {
            if (Nvml.Call(Nvml.nvmlInit_v2) != Nvml.Success || Nvml.nvmlDeviceGetCount_v2(out uint count) != Nvml.Success || count == 0) return null;
            var found = new List<(IntPtr Device, string Name)>();
            for (uint i = 0; i < count; i++)
                if (Nvml.nvmlDeviceGetHandleByIndex_v2(i, out var d) == Nvml.Success) found.Add((d, Nvml.Text(b => Nvml.nvmlDeviceGetName(d, b, (uint)b.Length)) ?? ""));
            // The only NVIDIA card stands in for its own name only: a run on an AMD or Intel adapter is not credited with the NVIDIA card's link and throttling.
            var pick = found.Count == 1 && (gpuName is null || Norm(gpuName).Contains("NVIDIA", StringComparison.Ordinal)) ? found[0] : found.FirstOrDefault(f => gpuName is not null && Norm(f.Name) == Norm(gpuName));
            return pick.Device == IntPtr.Zero ? null : new NvidiaRunProbe(pick.Device);
        }
        catch (DllNotFoundException) { return null; }
    }

    private static string Norm(string s) { var t = new StringBuilder(); foreach (char c in s) if (char.IsLetterOrDigit(c)) t.Append(char.ToUpperInvariant(c)); return t.ToString(); }

    private void Sample()
    {
        lock (_lock)
        {
            if (_stopped) return;
            var use = new Nvml.Utilization();
            if (Nvml.Call(() => Nvml.nvmlDeviceGetUtilizationRates(_device, out use)) != Nvml.Success || use.Gpu < 70) return;
            ulong reasons = 0;
            int result = Nvml.Call(() => Nvml.nvmlDeviceGetCurrentClocksEventReasons(_device, out reasons));
            if (result != Nvml.Success) result = Nvml.Call(() => Nvml.nvmlDeviceGetCurrentClocksThrottleReasons(_device, out reasons));
            if (result == Nvml.Success) _seen.Add((DateTimeOffset.UtcNow, reasons));
            uint gen = 0, width = 0;
            if (Nvml.Call(() => Nvml.nvmlDeviceGetCurrPcieLinkGeneration(_device, out gen)) == Nvml.Success) _gen = Math.Max(_gen, (int)gen);
            if (Nvml.Call(() => Nvml.nvmlDeviceGetCurrPcieLinkWidth(_device, out width)) == Nvml.Success) _width = Math.Max(_width, (int)width);
        }
    }

    /// <summary>What the driver says now: its version and the PCIe link the card runs at, with the most it can do. A value it does not give is null.</summary>
    public readonly record struct Live(string? Driver, int? Gen, int? Width, int? MaxGen, int? MaxWidth);

    /// <summary>The driver's version and the link as it is this moment (a link at rest is slowed to save power: read it under load).</summary>
    public Live Now()
    {
        uint gen = 0, width = 0, maxGen = 0, maxWidth = 0;
        int? Got(int result, uint v) => result == Nvml.Success ? (int)v : null;
        string? driver = Nvml.Text(b => Nvml.nvmlSystemGetDriverVersion(b, (uint)b.Length));
        return new(driver, Got(Nvml.Call(() => Nvml.nvmlDeviceGetCurrPcieLinkGeneration(_device, out gen)), gen), Got(Nvml.Call(() => Nvml.nvmlDeviceGetCurrPcieLinkWidth(_device, out width)), width),
            Got(Nvml.Call(() => Nvml.nvmlDeviceGetMaxPcieLinkGeneration(_device, out maxGen)), maxGen), Got(Nvml.Call(() => Nvml.nvmlDeviceGetMaxPcieLinkWidth(_device, out maxWidth)), maxWidth));
    }

    /// <summary>What was counted between two moments: a session's tests are judged one by one, or a card slowed by heat in one of them would be lost among the others' seconds.</summary>
    public GpuThrottleCounts Counts(DateTimeOffset from, DateTimeOffset to) { lock (_lock) return Count(_seen.Where(s => s.At >= from && s.At <= to).Select(s => s.Reasons), _slowdownC, _limitW); }

    internal static GpuThrottleCounts Count(IEnumerable<ulong> seen, int? slowdownC, int? limitW)
    {
        var all = seen.ToList(); int With(ulong bit) => all.Count(r => (r & bit) != 0);
        return new(all.Count, With(SwPowerCap), With(SwThermal), With(HwSlowdown), With(HwThermal), With(HwPowerBrake), slowdownC, limitW);
    }

    /// <summary>Stops sampling and gives what was counted; the link is the fastest and widest seen while busy (null when never busy).</summary>
    public (GpuThrottleCounts Counts, int? Gen, int? Width) Stop()
    {
        _timer.Dispose();
        lock (_lock)
        {
            _stopped = true;
            return (Counts(DateTimeOffset.MinValue, DateTimeOffset.MaxValue), _gen > 0 ? _gen : null, _width > 0 ? _width : null);
        }
    }

    public void Dispose() { _timer.Dispose(); lock (_lock) _stopped = true; }
}
