using System.Diagnostics; using Mazesta.Core.Inventory; using Mazesta.Monitoring; using Mazesta.Diagnostics.Gpu.Benchmarks; using Mazesta.Diagnostics.Gpu.Scene;
namespace Mazesta.Diagnostics.Gpu.Cfd;

/// <summary>The simulations' window, for the benchmarks and the tests alike. Made, drawn and closed on one thread; closing it cancels the
/// run (<see cref="Token"/>).</summary>
internal sealed class CfdWindow(CfdKind kind, CancellationToken ct, PollingEngine? engine = null, MemoryFactsSource? memory = null) : IDisposable
{
    private readonly CfdReadout _readout = new(kind, kind.PictureHigh, engine, memory); private bool _hidden;
    private readonly TestWindow _window = new("Mazesta — CFD", kind.PictureWide, kind.PictureHigh, false);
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
        if (!_hidden) _readout.Draw(canvas, scene, progress);
        CpuRenderBenchmark.Blit(_window, canvas.Pixels, canvas.Width, canvas.Height);
        _cost = Stopwatch.GetElapsedTime(_drawn).TotalMilliseconds;
        _window.Title = $"Mazesta — {scene.Title} — {scene.Crew.Count} threads{(status.Length == 0 ? "" : " — " + status)}";
    }

    private void Pump()
    {
        if (!_window.Pump()) _cts.Cancel();
        if (_window.OverlayKey()) _hidden = !_hidden;
    }

    public void Dispose() { _window.Dispose(); _cts.Dispose(); _readout.Dispose(); }
}
