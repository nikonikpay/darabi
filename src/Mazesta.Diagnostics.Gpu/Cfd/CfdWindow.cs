using System.Diagnostics; using Mazesta.Diagnostics.Gpu.Benchmarks; using Mazesta.Diagnostics.Gpu.Scene;
namespace Mazesta.Diagnostics.Gpu.Cfd;

/// <summary>The simulations' window, for the benchmarks and the tests alike. Made, drawn and closed on one thread; closing it cancels the
/// run (<see cref="Token"/>).</summary>
internal sealed class CfdWindow(CancellationToken ct) : IDisposable
{
    private readonly TestWindow _window = new("Mazesta — CFD", 1280, 720, false);
    private readonly CancellationTokenSource _cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
    private long _drawn;
    /// <summary>The picture's pace: the solver waits while it is drawn, so more pictures would show as idle processor (at ten a second
    /// about a fifth of the run was waiting).</summary>
    private const int FrameMilliseconds = 250;

    public CancellationToken Token => _cts.Token;

    /// <summary>Starts a simulation and shows it as it begins.</summary>
    public ICfdScene Open(CfdKind kind, IReadOnlyList<(ushort, ulong)> processors, string preparing = "")
    {
        Pump(); Token.ThrowIfCancellationRequested();
        _window.Title = $"Mazesta — CFD — preparing {preparing}";
        var scene = kind.Create(processors);
        _drawn = 0; Show(scene, "");
        return scene;
    }

    /// <summary>Handles the window's messages and, a few times a second, draws the simulation as it is now. Called between its steps only.</summary>
    public void Show(ICfdScene scene, string status)
    {
        Pump();
        if (_drawn != 0 && Stopwatch.GetElapsedTime(_drawn).TotalMilliseconds < FrameMilliseconds) return;
        _drawn = Stopwatch.GetTimestamp();
        var canvas = scene.Draw();
        CpuRenderBenchmark.Blit(_window, canvas.Pixels, canvas.Width, canvas.Height);
        _window.Title = $"Mazesta — {scene.Title} — {scene.Crew.Count} threads{(status.Length == 0 ? "" : " — " + status)}";
    }

    private void Pump() { if (!_window.Pump()) _cts.Cancel(); }

    public void Dispose() { _window.Dispose(); _cts.Dispose(); }
}
