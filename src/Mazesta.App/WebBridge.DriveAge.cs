using Microsoft.Extensions.DependencyInjection; using Mazesta.Core.Health; using Microsoft.Extensions.Logging;
namespace Mazesta.App;

public sealed partial class WebBridge
{
    /// <summary>The storage page's used-drive check: every drive's own counters judged as new, doubtful or used. It only reads (WMI and the NVMe log, off the UI thread).</summary>
    private void RegisterDriveAge()
    {
        MethodAsync("drives.age", async _ =>
        {
            var drives = await Task.Run(_sp.GetRequiredService<Mazesta.Core.Providers.IDriveHealthProvider>().Read).ConfigureAwait(true);
            var list = drives.Select(d => (d, r: DriveAgeCheck.Of(d))).ToList();
            foreach (var (d, r) in list) _log.LogInformation("Used-drive check: {Drive} {Verdict} ({Signals})", d.Label, r.Verdict, string.Join(", ", r.Signals.Select(x => $"{x.Key} {x.Value} {x.Verdict}")));
            return new { drives = list.Select(x => new { name = x.d.Label, serial = x.d.Serial, verdict = x.r.Verdict.ToString(), health = x.r.Health.ToString(), signals = x.r.Signals.Select(g => new { key = g.Key, value = g.Value, limit = g.Limit, verdict = g.Verdict.ToString() }) }) };
        });
    }
}
