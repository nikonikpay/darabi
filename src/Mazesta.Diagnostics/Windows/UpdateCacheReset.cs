using Mazesta.Core.Gaming;
namespace Mazesta.Diagnostics.Windows;

/// <summary>One step of the reset as it went: <see cref="Id"/> is the step ("stop", "rename", "queue", "start", "old"), <see cref="Name"/> the
/// service or folder, <see cref="Error"/> null when it worked.</summary>
public sealed record ResetStep(string Id, string Name, string? Error);

/// <summary>
/// An update that will not finish (Windows keeps asking to restart and nothing installs): the update services are stopped, the download store
/// (SoftwareDistribution) and the signature store (catroot2) are renamed so Windows builds new ones, and the services that were running are
/// started again. Nothing is renamed unless the services that hold those folders really stopped. The renamed folders are the backup until the
/// next reset removes them. Windows' update history list starts empty afterwards, and the computer needs a restart.
/// </summary>
public static class UpdateCacheReset
{
    /// <summary>In the order they are stopped: the orchestrator first, or it starts the update service again.</summary>
    private static readonly string[] Services = ["usosvc", "wuauserv", "bits", "dosvc", "cryptsvc", "msiserver"];
    /// <summary>These hold the folders: without them stopped nothing is renamed.</summary>
    private static readonly string[] Required = ["wuauserv", "bits", "cryptsvc"];

    public static async Task<IReadOnlyList<ResetStep>> RunAsync(IServiceControl services, ICommandRunner runner, string system, string windows, string programData, string stamp, CancellationToken ct)
    {
        var steps = new List<ResetStep>(); var stopped = new List<string>(); var renamed = new List<string>();
        string[] folders = [Path.Combine(windows, "SoftwareDistribution"), Path.Combine(system, "catroot2")];
        try
        {
            foreach (var name in Services)
            {
                if (services.Query(name) is not { Running: true }) continue;
                string? error = await StopAsync(services, runner, name, ct).ConfigureAwait(false);
                steps.Add(new("stop", name, error));
                if (error is null) stopped.Add(name);
                else if (Required.Contains(name)) return steps;
            }
            foreach (var folder in folders)
            {
                if (!Directory.Exists(folder)) continue;
                string? error = null;
                for (int attempt = 0; attempt < 3; attempt++)
                {
                    try { Directory.Move(folder, $"{folder}.old-{stamp}"); renamed.Add(folder); error = null; break; }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                    {
                        error = e.Message;
                        // Windows starts some of these again by itself (the signature service above all): stop them once more and retry.
                        await Task.Delay(1000, ct).ConfigureAwait(false);
                        foreach (var name in Required) if (services.Query(name) is { Running: true }) await StopAsync(services, runner, name, ct).ConfigureAwait(false);
                    }
                }
                steps.Add(new("rename", Path.GetFileName(folder), error));
            }
            // The download queue of the background transfer service: a job stuck in it comes back after every restart.
            var queue = Path.Combine(programData, "Microsoft", "Network", "Downloader");
            if (stopped.Contains("bits") && Directory.Exists(queue))
                foreach (var file in Directory.GetFiles(queue, "qmgr*"))
                    try { File.Delete(file); steps.Add(new("queue", Path.GetFileName(file), null)); }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { steps.Add(new("queue", Path.GetFileName(file), e.Message)); }
        }
        finally
        {
            // Only what was running: a service the Updates page (or the owner) switched off is not switched back on.
            foreach (var name in Enumerable.Reverse(stopped))
            {
                string? error = services.Query(name) is { Running: true } ? null : services.Start(name);
                steps.Add(new("start", name, error));
            }
        }
        // Earlier resets' backups go only now, and only for a folder renamed this time: each can be gigabytes, and they would pile up.
        foreach (var folder in renamed)
            foreach (var old in Directory.GetDirectories(Path.GetDirectoryName(folder)!, Path.GetFileName(folder) + ".old*"))
            {
                if (old.EndsWith($".old-{stamp}", StringComparison.OrdinalIgnoreCase)) continue;
                try { Directory.Delete(old, recursive: true); steps.Add(new("old", Path.GetFileName(old), null)); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { steps.Add(new("old", Path.GetFileName(old), e.Message)); }
            }
        return steps;
    }

    // The service control manager refuses to stop a service others depend on; "net stop /y" stops those first.
    private static async Task<string?> StopAsync(IServiceControl services, ICommandRunner runner, string name, CancellationToken ct)
    {
        string? error = services.Stop(name);
        if (error is null) return null;
        await runner.RunAsync("net.exe", $"stop {name} /y", WindowsTool.Oem, null, ct).ConfigureAwait(false);
        return services.Query(name) is { Running: true } ? error : null;
    }
}
