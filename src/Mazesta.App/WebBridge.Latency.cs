using Mazesta.Core.Health; using Mazesta.Desktop.Localization; using Mazesta.Monitoring; using Microsoft.Extensions.Logging;
namespace Mazesta.App;

public sealed partial class WebBridge
{
    /// <summary>The box that names the driver behind hitches and sound drop-outs (see <see cref="LatencyTrace"/>): a minute of listening, told as it goes.</summary>
    private void RegisterLatency()
    {
        const int Seconds = 60; LatencyResult? last = null; string? error = null; bool ended = false; CancellationTokenSource? cts = null;
        object State() => new
        {
            running = cts is not null, done = ended && last is not null, error, left = Math.Max(0, Seconds - (int)(last?.Seconds ?? 0)), part = Math.Min(1, (last?.Seconds ?? 0) / Seconds), lost = last?.Lost ?? 0, verdict = (last?.Drivers.FirstOrDefault()?.Hold.Verdict ?? LatencyVerdict.Good).ToString(),
            drivers = last?.Drivers.Take(8).Select(d => new { file = d.Hold.File, name = d.Description, company = d.Company, version = d.Version, area = d.Area, max = d.Hold.MaxMs, over = d.Hold.Over1Ms, state = d.Hold.Verdict.ToString() }),
        };
        void Tell() => PushSoon("latency", State);
        Method("latency.state", _ => State());
        Method("latency.start", _ =>
        {
            if (cts is not null) return State();
            cts = new(); var ct = cts.Token; last = null; error = null; ended = false;
            async void Run()
            {
                try
                {
                    last = await Task.Run(() => LatencyTrace.RunAsync(TimeSpan.FromSeconds(Seconds), r => { last = r; Tell(); }, ct)).ConfigureAwait(true); ended = !ct.IsCancellationRequested;
                    if (last.Events == 0) { error = Loc.Get("Lat_NoEvents"); ended = false; }   // silence is a trace that did not work: a computer without interrupts does not exist
                    if (last.Drivers.FirstOrDefault() is { } w) _log.LogInformation("Driver latency: {Verdict} {File} {Max:F2} ms, {Events} events, {Lost} lost", w.Hold.Verdict, w.Hold.File, w.Hold.MaxMs, last.Events, last.Lost);
                }
                catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { error = e.Message; _log.LogWarning(e, "Driver latency could not be traced"); }
                finally { cts.Dispose(); cts = null; Tell(); }
            }
            Run(); return State();
        });
        Method("latency.stop", _ => { cts?.Cancel(); return State(); });
        _cleanup.Add(() => cts?.Cancel());
    }
}
