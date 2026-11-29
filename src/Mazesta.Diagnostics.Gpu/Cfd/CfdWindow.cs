using System.Globalization; using Mazesta.Diagnostics.Cpu.Cfd; using Mazesta.Diagnostics.Gpu.Benchmarks; using Mazesta.Diagnostics.Gpu.Scene;
namespace Mazesta.Diagnostics.Gpu.Cfd;

/// <summary>The window of a wind tunnel run, for the benchmark and the test alike: it makes each grid's solver with the logo in it and draws
/// the flow between the solver's blocks of steps. Made, drawn and closed on one thread; closing it cancels the run (<see cref="Token"/>).</summary>
internal sealed class CfdWindow(CancellationToken ct) : IDisposable
{
    private readonly TestWindow _window = new("Mazesta — CFD wind tunnel", CfdView.Width, CfdView.Height, false);
    private readonly CancellationTokenSource _cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
    private readonly uint[] _pixels = new uint[CfdView.Width * CfdView.Height];
    private CfdView? _view;
    private long _drawn;
    /// <summary>The picture's pace: the solver's threads wait while it is drawn, so more of them would show as idle processor (at ten a
    /// second about a fifth of the run was waiting).</summary>
    private const int FrameMilliseconds = 250;

    public CancellationToken Token => _cts.Token;

    public LbmSolver Open(CfdGrid grid)
    {
        Pump(); Token.ThrowIfCancellationRequested();
        _window.Title = $"Mazesta — CFD wind tunnel — {grid.Nx}×{grid.Ny}×{grid.Nz} — preparing {grid.Bytes >> 20} MB";
        var logo = new CfdLogo(grid);
        var solver = new LbmSolver(CfdCases.Tunnel(grid, logo.Solid));
        _view = new CfdView(grid.Nx, grid.Ny, grid.Nz, logo); _drawn = 0;
        Show(solver, "");
        return solver;
    }

    /// <summary>Draws the flow as it is now. Called between the solver's steps only.</summary>
    public void Show(LbmSolver s, string status)
    {
        Pump();
        if (_drawn != 0 && System.Diagnostics.Stopwatch.GetElapsedTime(_drawn).TotalMilliseconds < FrameMilliseconds) return;
        _drawn = System.Diagnostics.Stopwatch.GetTimestamp();
        _view!.Draw(_pixels, s.Velocity, s.IsSolid, s.Inflow);
        CpuRenderBenchmark.Blit(_window, _pixels, CfdView.Width, CfdView.Height);
        _window.Title = string.Create(CultureInfo.InvariantCulture, $"Mazesta — CFD wind tunnel — {s.Nx}×{s.Ny}×{s.Nz} ({s.Cells / 1e6:0.##} M cells) — {s.Threads} threads — step {s.StepsDone}{(status.Length == 0 ? "" : " — " + status)}");
    }

    private void Pump() { if (!_window.Pump()) _cts.Cancel(); }

    public void Dispose() { _window.Dispose(); _cts.Dispose(); }
}
