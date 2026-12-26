using System.IO; using System.Text.Json; using Mazesta.Desktop.Localization; using Mazesta.Diagnostics.Windows;
using Microsoft.Extensions.DependencyInjection; using Microsoft.Extensions.Logging;
namespace Mazesta.App;

public sealed partial class WebBridge
{
    /// <summary>
    /// The clean-up box of the Windows tools page. "clean.scan" only measures; "clean.run" removes what the page ticked and says, per item, what
    /// is gone and what Windows kept; "clean.updates" resets a stuck Windows Update; "clean.restart" restarts the computer (the page asks first).
    /// </summary>
    private void RegisterCleanup()
    {
        var runner = _sp.GetRequiredService<ICommandRunner>();
        string[] all = [Cleanup.UserTemp, Cleanup.WindowsTemp, Cleanup.ErrorReports, Cleanup.ShaderCache, Cleanup.Delivery, Cleanup.Components, Cleanup.Recycle];
        bool busy = false;

        static CleanResult Sum(string id, bool measure) => Cleanup.Folders(id).Aggregate(new CleanResult(0, 0, 0), (t, f) => t + Cleanup.Empty(f.Folder, f.Skip, measure));

        MethodAsync("clean.scan", async _ => new
        {
            temp = Path.GetTempPath(),
            servicing = System.Diagnostics.Process.GetProcessesByName("TiWorker").Length > 0,
            // A size Windows will not give (its own delivery cache and component store) stays null, not zero.
            items = await Task.Run(() => all.Select(id =>
            {
                long? bytes = null;
                try { bytes = id == Cleanup.Recycle ? Cleanup.RecycleBin()?.Bytes : Cleanup.Folders(id).Count > 0 ? Sum(id, true).Bytes : null; }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException) { _log.LogWarning(e, "Measuring {Item} failed", id); }
                return new { id, bytes };
            }).ToList()).ConfigureAwait(true),
        });

        MethodAsync("clean.run", async p =>
        {
            if (busy) throw new InvalidOperationException(Loc.Get("Tweaks_Busy"));
            var ids = p.TryGetProperty("ids", out var a) && a.ValueKind == JsonValueKind.Array ? a.EnumerateArray().Select(e => e.GetString()).ToHashSet() : [];
            var results = new List<object>();
            busy = true;
            try
            {
                foreach (var id in all.Where(ids.Contains))
                {
                    CleanResult? done = null; string? error = null;
                    try
                    {
                        if (id == Cleanup.Delivery) error = await Tool(@"WindowsPowerShell\v1.0\powershell.exe", "-NoProfile -NonInteractive -Command \"$ErrorActionPreference='Stop'; Delete-DeliveryOptimizationCache -Force\"").ConfigureAwait(true);
                        else if (id == Cleanup.Components) error = await Tool("Dism.exe", "/Online /Cleanup-Image /StartComponentCleanup").ConfigureAwait(true);
                        else if (id == Cleanup.Recycle)
                        {
                            var before = Cleanup.RecycleBin();
                            error = await Task.Run(Cleanup.EmptyRecycleBin).ConfigureAwait(true);
                            if (error is null && before is { } b) done = new(b.Bytes, (int)b.Items, 0);
                        }
                        else done = await Task.Run(() => Sum(id, false)).ConfigureAwait(true);
                    }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception) { error = e.Message; }
                    _log.LogInformation("Clean-up {Item}: {Bytes} bytes, {Deleted} removed, {Kept} kept; {Result}", id, done?.Bytes, done?.Deleted, done?.Kept, error ?? "ok");
                    results.Add(new { id, bytes = done?.Bytes, deleted = done?.Deleted, kept = done?.Kept, error });
                }
            }
            finally { busy = false; }
            return new { results };
        });

        MethodAsync("clean.updates", async _ =>
        {
            if (busy) throw new InvalidOperationException(Loc.Get("Tweaks_Busy"));
            busy = true;
            try
            {
                var steps = await Task.Run(() => UpdateCacheReset.RunAsync(new WindowsServiceControl(), runner, Environment.SystemDirectory,
                    Environment.GetFolderPath(Environment.SpecialFolder.Windows), Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                    DateTime.Now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture), CancellationToken.None)).ConfigureAwait(true);
                _log.LogInformation("Windows Update reset: {Steps}", string.Join(" | ", steps.Select(s => $"{s.Id} {s.Name} {s.Error ?? "ok"}")));
                // Done means both stores were renamed; a step that failed besides is still listed.
                return new { steps = steps.Select(s => new { id = s.Id, name = s.Name, error = s.Error }), done = steps.Count(s => s is { Id: "rename", Error: null }) == 2 };
            }
            finally { busy = false; }
        });

        MethodAsync("clean.restart", async _ => new { error = await Tool("shutdown.exe", "/r /t 5").ConfigureAwait(true) });

        async Task<string?> Tool(string file, string args)
        {
            var r = await runner.RunAsync(file, args, WindowsTool.Oem, null, CancellationToken.None).ConfigureAwait(true);
            return r.ExitCode == 0 ? null : r.Output.LastOrDefault(l => l.Trim().Length > 0) ?? $"exit code {r.ExitCode}";
        }
    }
}
