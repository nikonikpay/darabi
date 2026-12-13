using System.Diagnostics; using Mazesta.Diagnostics.Gpu; using Mazesta.Core.Inventory; using Mazesta.Monitoring; using Mazesta.Diagnostics.Gpu.Benchmarks; using Mazesta.Diagnostics.Gpu.Scene;
namespace Mazesta.Diagnostics.Gpu.Cfd;

/// <summary>How far a simulation's run is, for the readout: the speed of the last block of steps and of all of them so far (null: none solved
/// yet), the share of the work done (0 to 1) and what that share is of.</summary>
internal readonly record struct CfdProgress(double? Speed, double? Average, double Fraction, string Stage);

/// <summary>The simulations' window, for the benchmarks and the tests alike. Made, drawn and closed on one thread; closing it cancels the
/// run (<see cref="Token"/>).</summary>
internal sealed class CfdWindow(CfdKind kind, CancellationToken ct, PollingEngine? engine = null, MemoryFactsSource? memory = null) : IDisposable
{
    private readonly CpuReadout _readout = new(kind.PictureHigh, engine, memory); private TestWindow? _made; private bool _hidden;
    private IReadOnlyList<SceneOverlay.Figure> _threads = [];
    private TestWindow _window => _made ??= new("Mazesta — CFD", _readout.Column + kind.PictureWide, kind.PictureHigh, false);
    private readonly CancellationTokenSource _cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
    private long _drawn; private double _cost;
    /// <summary>The picture's pace: the solver waits while it is drawn, so a picture comes at most four times a second, and less often
    /// when one takes long to draw, leaving the solver at least three quarters of the run.</summary>
    private const int FrameMilliseconds = 250;

    public CancellationToken Token => _cts.Token;

    /// <summary>Starts a simulation and shows it as it begins.</summary>
    public ICfdScene Open(CfdKind kind, IReadOnlyList<(ushort, ulong)> processors, string preparing = "")
    {
        Pump(); Token.ThrowIfCancellationRequested();
        _window.Title = $"Mazesta — CFD — preparing {preparing}";
        var scene = kind.Create(processors);
        _threads = CpuReadout.Threads(processors.Count, processors, Mazesta.Diagnostics.Cpu.CpuTopology.Cores);
        _drawn = 0; Show(scene, "", new(null, null, 0, preparing));
        return scene;
    }

    /// <summary>Handles the window's messages and, a few times a second, draws the simulation as it is now. Called between its steps only.</summary>
    public void Show(ICfdScene scene, string status, CfdProgress progress)
    {
        Pump();
        if (_drawn != 0 && Stopwatch.GetElapsedTime(_drawn).TotalMilliseconds < Math.Max(FrameMilliseconds, 4 * _cost)) return;
        _drawn = Stopwatch.GetTimestamp();
        var canvas = scene.Draw();
        var frame = _readout.Beside(canvas.Pixels, canvas.Width, canvas.Height, () => Content(scene, progress), _threads, _hidden);
        CpuRenderBenchmark.Blit(_window, frame, _readout.Column + canvas.Width, canvas.Height);
        _cost = Stopwatch.GetElapsedTime(_drawn).TotalMilliseconds;
        _window.Title = $"Mazesta — {scene.Title} — {scene.Crew.Count} threads{(status.Length == 0 ? "" : " — " + status)}";
    }

    private CpuReadoutContent Content(ICfdScene scene, CfdProgress p)
    {
        var rows = scene.Computing().ToList();
        // What the explosion holds is allocated once and known exactly; the water's figure is a budget, so it is not shown.
        if (kind.Id != "water") rows.Add(new("MEM", SceneOverlay.RamHue, [new((kind.Bytes >> 20).ToString(System.Globalization.CultureInfo.InvariantCulture), "MB HELD BY THE SIMULATION")]));
        return new($"MAZESTA · CPU CFD · {(kind.Id == "water" ? "WATER" : "EXPLOSION")} · {(kind.Light ? "LIGHT" : "HEAVY")}", scene.What, p.Speed, kind.SpeedUnit, p.Average, p.Fraction, p.Stage,
            rows, scene.Shares().Replace("time solving: ", "").Replace("%, ", "%|").Split('|'));
    }

    private void Pump()
    {
        if (!_window.Pump()) _cts.Cancel();
        if (_window.OverlayKey()) _hidden = !_hidden;
    }

    public void Dispose() { _window.Dispose(); _cts.Dispose(); _readout.Dispose(); }
}
