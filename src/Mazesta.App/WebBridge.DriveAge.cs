using System.IO; using System.Text.Json;
using Microsoft.Extensions.DependencyInjection; using Mazesta.Core.Health; using Mazesta.Core.Providers; using Mazesta.Desktop.Localization; using Microsoft.Extensions.Logging;
namespace Mazesta.App;

public sealed partial class WebBridge
{
    private sealed record SeenDrive(string Name, DateTime First);
    private sealed record SeenDrives(DateTime Baseline, Dictionary<string, SeenDrive> Drives);

    /// <summary>The storage page's used-drive check: every drive's own counters judged as new, doubtful or used. It only reads (WMI and the NVMe log, off the UI thread).
    /// The drives seen are kept in <c>Data/drives-seen.json</c> (the first read is the baseline), so a drive that appears later is marked as added: with several disks, the new one is the one to test.</summary>
    private void RegisterDriveAge()
    {
        string file = Path.Combine(_paths.DataRoot, "drives-seen.json"); object gate = new();
        // Serial first (it survives a move to another port); the model name only when the drive reports none.
        static string Key(DriveHealth d) => string.IsNullOrWhiteSpace(d.Serial) ? "name:" + d.Label : "sn:" + d.Serial.Trim();
        Dictionary<string, DateTime?> Remember(IReadOnlyList<DriveHealth> drives)
        {
            lock (gate)
            {
                SeenDrives? seen = null;
                try { if (File.Exists(file)) seen = JsonSerializer.Deserialize<SeenDrives>(File.ReadAllText(file)); }
                catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { _log.LogWarning(e, "drives-seen.json unreadable; starting a new baseline"); }
                var now = DateTime.UtcNow; bool first = seen is null; seen ??= new(now, []);
                bool changed = first;
                foreach (var d in drives) if (seen.Drives.TryAdd(Key(d), new(d.Label, now))) changed = true;
                if (changed)
                    try { Directory.CreateDirectory(Path.GetDirectoryName(file)!); File.WriteAllText(file, JsonSerializer.Serialize(seen)); }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _log.LogWarning(e, "drives-seen.json not saved"); }
                return drives.ToDictionary(Key, d => seen.Drives[Key(d)].First > seen.Baseline ? (DateTime?)seen.Drives[Key(d)].First : null, StringComparer.Ordinal);
            }
        }
        // Remember the drives at start too, so one plugged in before the first check is still told apart from the baseline.
        _ = Task.Run(async () => { try { await Task.Delay(TimeSpan.FromSeconds(30)).ConfigureAwait(false); Remember(_sp.GetRequiredService<IDriveHealthProvider>().Read()); } catch (Exception e) { _log.LogDebug(e, "drive list not remembered at start"); } });

        MethodAsync("drives.age", async _ =>
        {
            var drives = await Task.Run(_sp.GetRequiredService<IDriveHealthProvider>().Read).ConfigureAwait(true);
            var added = await Task.Run(() => Remember(drives)).ConfigureAwait(true);
            var list = drives.Select(d => (d, r: DriveAgeCheck.Of(d), added: added.GetValueOrDefault(Key(d)))).OrderByDescending(x => x.added is not null).ToList();
            foreach (var (d, r, _) in list) _log.LogInformation("Used-drive check: {Drive} {Verdict} ({Signals})", d.Label, r.Verdict, string.Join(", ", r.Signals.Select(x => $"{x.Key} {x.Value} {x.Verdict}")));
            return new { drives = list.Select(x => new { name = x.d.Label, serial = x.d.Serial, verdict = x.r.Verdict.ToString(), health = x.r.Health.ToString(), added = x.added?.ToLocalTime().ToString("yyyy/MM/dd HH:mm", Loc.Culture), signals = x.r.Signals.Select(g => new { key = g.Key, value = g.Value, limit = g.Limit, verdict = g.Verdict.ToString() }) }) };
        });
    }
}
