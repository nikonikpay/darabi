using System.Diagnostics; using System.IO; using System.IO.Compression;
using Mazesta.Core.Inventory; using Mazesta.Desktop.Composition; using Mazesta.Desktop.ViewModels; using Mazesta.Monitoring; using Mazesta.Persistence;
using Microsoft.Extensions.DependencyInjection; using Microsoft.Extensions.Logging;
namespace Mazesta.App;

public sealed partial class WebBridge
{
    private void RegisterDiagnostics()
    {
        var engine = _sp.GetRequiredService<PollingEngine>(); var inventory = _sp.GetRequiredService<InventoryCache>();

        // What the first polls found missing or unreadable on this machine, for the Settings page.
        Method("diag.state", _ =>
        {
            var (findings, notes) = Program.Recorder?.Current() ?? (HardwareDiagnosticsReport.Problems(engine.Hardware, new Dictionary<Core.Hardware.SensorId, SensorTally>()), []);
            return new { findings, notes, logs = _paths.LogsDir, polled = Program.Recorder is not null };
        });

        // One press, two things: the anonymous usage statistics not sent yet go to the site now (even with the automatic sending off - the user asked), and one zip is made to bring back: the app's logs
        // (every failed test and benchmark with its reason), the newest reports, the hardware report, the inventory as text, the settings and the tray's checks. The zip is not sent; the folder opens with it selected.
        MethodAsync("diag.export", async _ =>
        {
            bool sent = Program.Uploader is { } up && await up.SendAsync(force: true).ConfigureAwait(true);
            Program.Recorder?.Write();
            Program.LogProvider?.Flush();
            HardwareInventory? inv = null;
            try { inv = await inventory.GetAsync().ConfigureAwait(true); } catch (Exception e) when (e is not OutOfMemoryException) { _log.LogWarning(e, "Inventory for the export failed"); }
            string dir = Path.Combine(_paths.DataRoot, "diagnostics"); Directory.CreateDirectory(dir);
            string zip = Path.Combine(dir, $"mazesta-diag-{Environment.MachineName}-{DateTime.Now:yyyyMMdd-HHmmss}.zip");
            await Task.Run(() =>
            {
                using var archive = ZipFile.Open(zip, ZipArchiveMode.Create);
                foreach (var f in Directory.EnumerateFiles(_paths.LogsDir)) Add(archive, f, "logs/" + Path.GetFileName(f));
                Add(archive, _paths.ConfigFile, "config/appconfig.json");
                Add(archive, TrayCheckLog.FileIn(_paths), "tray/checks.json");
                // The lights' server's own settings and newest logs: what it was searching for when it crashed is written only there.
                string lights = Path.Combine(_paths.DataRoot, "openrgb"), lightLogs = Path.Combine(lights, "logs");
                foreach (var n in new[] { "OpenRGB.json", "mazesta-skipped.txt" }) Add(archive, Path.Combine(lights, n), "lights/" + n);
                if (Directory.Exists(lightLogs))
                    foreach (var f in new DirectoryInfo(lightLogs).GetFiles("*.log").OrderByDescending(f => f.LastWriteTimeUtc).Take(5)) Add(archive, f.FullName, "lights/" + f.Name);
                // The newest reports: what each test found, and why one broke (its detail), beside the log lines of the same minute.
                if (Directory.Exists(_paths.ReportsDir))
                    foreach (var d in new DirectoryInfo(_paths.ReportsDir).EnumerateDirectories().OrderByDescending(x => x.Name).Take(5))
                        foreach (var n in new[] { "report.json", "report.txt" }) Add(archive, Path.Combine(d.FullName, n), $"reports/{d.Name}/{n}");
                if (engine.Provider is Core.Providers.IProcessorReport cpuReport && cpuReport.ProcessorReport() is { Length: > 0 } dump)
                    using (var w = new StreamWriter(archive.CreateEntry("processor-report.txt").Open())) w.Write(dump);
                WindowsEvidence.AddTo(archive);   // not only the app: Windows' own crash events, error reports and dumps
                using (var w = new StreamWriter(archive.CreateEntry("about.txt").Open()))
                    w.Write($"Mazesta {System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString(3)} ({(Staff ? "Admin" : "Client")}){Environment.NewLine}{Environment.OSVersion} {(Environment.Is64BitOperatingSystem ? "x64" : "x86")}{Environment.NewLine}{Environment.MachineName}{Environment.NewLine}{DateTime.Now:yyyy-MM-dd HH:mm:ss}{Environment.NewLine}");
                if (inv is not null)
                {
                    var text = string.Join(Environment.NewLine + Environment.NewLine, SystemInfoViewModel.Describe(inv).Select(s => s.Title + Environment.NewLine + string.Join(Environment.NewLine, s.Rows.Select(r => $"  {r.Label}: {r.Value}"))));
                    if (inv.Errors.Count > 0) text += Environment.NewLine + Environment.NewLine + "Errors" + Environment.NewLine + string.Join(Environment.NewLine, inv.Errors);
                    using var w = new StreamWriter(archive.CreateEntry("inventory.txt").Open()); w.Write(text);
                }
            }).ConfigureAwait(true);
            _log.LogInformation("Diagnostics exported to {Zip}", zip);
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{zip}\"") { UseShellExecute = true })?.Dispose();
            return new { zip, sent };
        });

        // The page's own errors go to the same log as the host's.
        Method("app.logError", p => { var m = Str(p, "message"); _log.LogWarning("Page error: {Message}", m.Length > 4000 ? m[..4000] : m); return null; });
    }

    /// <summary>Copies a file that may be open for writing (today's log is): read shared, so the app keeps logging while it is zipped.</summary>
    private static void Add(ZipArchive archive, string file, string name)
    {
        if (!File.Exists(file)) return;
        try
        {
            using var src = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var dst = archive.CreateEntry(name, CompressionLevel.Optimal).Open();
            src.CopyTo(dst);
        }
        catch (IOException) { }
    }
}
