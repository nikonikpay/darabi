using System.IO; using Mazesta.Desktop.Composition; using Mazesta.Desktop.Localization; using Mazesta.Diagnostics; using Mazesta.Diagnostics.Drivers; using Microsoft.Extensions.DependencyInjection; using Microsoft.Extensions.Logging;
namespace Mazesta.App;

public sealed partial class WebBridge
{
    /// <summary>The drivers page's backup box: all drivers into one file, and from that file's path back into a fresh Windows (see <see cref="DriverBackup"/>).</summary>
    private void RegisterDriverBackup()
    {
        var gate = _sp.GetRequiredService<WorkloadGate>(); string work = Path.Combine(_paths.DataRoot, "drivers", "backup");
        // idle, saving, restoring, saved, restored, failed
        string state = "idle", step = ""; double part = 0; string? error = null, file = null; int count = 0; long bytes = 0; IReadOnlyList<DriverRestoreResult> results = []; CancellationTokenSource? cts = null;
        object State() => new { state, step, part, error, file, count, bytes, reboot = results.Any(r => r.Code == 3010), used = results.Count(r => r.Code is 0 or 3010), spare = results.Count(r => r.Code == 259), failed = results.Where(r => !r.Ok).Select(r => new { name = r.Package, code = r.Code }) };
        void Tell() => PushSoon("driverbackup", State);
        async Task<string?> Board() => (await _sp.GetRequiredService<InventoryCache>().GetAsync().ConfigureAwait(true)).Motherboard?.Product;

        async Task Run(string kind, string path, Func<IProgress<(string, double)>, CancellationToken, Task> job)
        {
            using var lease = gate.TryEnter(Workload.Drivers);
            if (lease is null) { state = "failed"; error = Loc.Get($"Workload_Busy_{gate.Holder}"); Tell(); return; }
            cts = new(); state = kind; file = path; error = null; step = ""; part = 0; results = []; Tell();
            try { await job(new Progress<(string S, double P)>(x => { (step, part) = x; Tell(); }), cts.Token).ConfigureAwait(true); state = kind == "saving" ? "saved" : "restored"; }
            catch (OperationCanceledException) { state = "idle"; }
            catch (Exception e) when (e is IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { state = "failed"; error = e.Message; _log.LogWarning(e, "Driver {Kind} failed", kind); }
            finally { cts.Dispose(); cts = null; Tell(); }
        }
        void Free() { if (cts is not null) throw new InvalidOperationException(Loc.Get("Drivers_Busy")); if (gate.Holder is { } h) throw new InvalidOperationException(Loc.Get($"Workload_Busy_{h}")); }

        Method("driverbackup.state", _ => State());
        Method("driverbackup.save", q =>
        {
            Free();
            using var d = new System.Windows.Forms.SaveFileDialog { Title = Loc.Get("Drivers_Backup_Title"), Filter = "ZIP|*.zip", DefaultExt = "zip", FileName = $"Drivers-{Environment.MachineName}-{DateTime.Now:yyyy-MM-dd}.zip" };
            if (d.ShowDialog(UiDispatcher.Owner) != System.Windows.Forms.DialogResult.OK) return State();
            string target = d.FileName;
            _ = Run("saving", target, async (p, ct) => { var info = await DriverBackup.SaveAsync(target, await Board().ConfigureAwait(true), work, p, ct).ConfigureAwait(true); count = info.Packages.Count; bytes = new FileInfo(target).Length; });
            return State();
        });
        Method("driverbackup.pick", _ =>
        {
            using var f = new System.Windows.Forms.OpenFileDialog { Title = Loc.Get("Drivers_Backup_Pick"), CheckFileExists = true, Filter = "ZIP|*.zip" };
            return f.ShowDialog(UiDispatcher.Owner) == System.Windows.Forms.DialogResult.OK ? f.FileName : null;
        });
        // What the file is, before anything is installed from it: when it was made, for which computer, how many drivers.
        MethodAsync("driverbackup.look", async p =>
        {
            string path = Str(p, "path").Trim().Trim('"');
            if (!File.Exists(path)) throw new FileNotFoundException(Loc.Get("Drivers_Backup_NoFile"));
            var info = await Task.Run(() => DriverBackup.Read(path)).ConfigureAwait(true) ?? throw new InvalidDataException(Loc.Get("Drivers_Backup_NotOne"));
            string? board = await Board().ConfigureAwait(true);
            return new { path, computer = info.Computer, board = info.Board, date = info.MadeAt.LocalDateTime.ToString("yyyy/MM/dd", Loc.Culture), count = info.Packages.Count, other = info.Board is not null && board is not null && !string.Equals(info.Board, board, StringComparison.OrdinalIgnoreCase) };
        });
        Method("driverbackup.restore", p =>
        {
            Free(); string path = Str(p, "path");
            if (!File.Exists(path) || DriverBackup.Read(path) is null) throw new InvalidDataException(Loc.Get("Drivers_Backup_NotOne"));
            _ = Run("restoring", path, async (pr, ct) => { results = await DriverBackup.RestoreAsync(path, work, pr, ct).ConfigureAwait(true); count = results.Count; });
            return State();
        });
        Method("driverbackup.cancel", _ => { cts?.Cancel(); return State(); });
        _cleanup.Add(() => cts?.Cancel());
    }
}
