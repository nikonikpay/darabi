using System.Diagnostics; using System.IO.Compression; using System.Text.Json;
namespace Mazesta.Diagnostics.Drivers;

/// <summary>What a driver backup says about itself (<see cref="DriverBackup.InfoName"/> inside the file).</summary>
public sealed record DriverBackupInfo(string Computer, string? Board, string Windows, DateTimeOffset MadeAt, IReadOnlyList<string> Packages);
/// <summary>One package put back: Windows's own answer. 0 installed, 3010 installed after a restart, 259 kept in Windows but no device here needs it.</summary>
public sealed record DriverRestoreResult(string Package, int Code) { public bool Ok => Code is 0 or 3010 or 259; }

/// <summary>
/// Every driver Windows did not bring itself, in one ordinary zip file, and back again on a fresh Windows. Windows's own pnputil does both halves: it exports the
/// packages of its driver store and, on the way back, checks each one's signature and installs it only where it suits a device and ranks above the driver in place.
/// </summary>
public static class DriverBackup
{
    public const string InfoName = "mazesta-drivers.json";

    public static async Task<DriverBackupInfo> SaveAsync(string file, string? board, string work, IProgress<(string Step, double Part)>? progress, CancellationToken ct)
    {
        string dir = Path.Combine(work, "backup-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir);
        string partial = file + ".part";
        try
        {
            int expected = Directory.EnumerateFiles(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "INF"), "oem*.inf").Count();
            using (var counting = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                var watch = Task.Run(async () =>
                {
                    while (!counting.IsCancellationRequested) { progress?.Report(("export", expected == 0 ? 0 : Math.Min(1, Directory.GetDirectories(dir).Length / (double)expected))); try { await Task.Delay(700, counting.Token).ConfigureAwait(false); } catch (OperationCanceledException) { } }
                }, CancellationToken.None);
                int code;
                try { code = await PnpUtilAsync(["/export-driver", "*", dir], ct).ConfigureAwait(false); }
                finally { counting.Cancel(); await watch.ConfigureAwait(false); }
                // one broken package makes the whole export end with an error although the others were written: what is there is what counts
                if (Directory.GetDirectories(dir).Length == 0) throw new InvalidOperationException($"pnputil: {code}");
            }
            var info = new DriverBackupInfo(Environment.MachineName, board, Environment.OSVersion.Version.ToString(), DateTimeOffset.Now, [.. Packages(dir).Select(p => Path.GetFileName(p)!)]);
            var files = Directory.GetFiles(dir, "*", SearchOption.AllDirectories); long total = Math.Max(1, files.Sum(f => new FileInfo(f).Length)), done = 0;
            await Task.Run(() =>
            {
                using var zip = new ZipArchive(File.Create(partial), ZipArchiveMode.Create);
                using (var s = zip.CreateEntry(InfoName).Open()) JsonSerializer.Serialize(s, info);
                foreach (var f in files)
                {
                    ct.ThrowIfCancellationRequested();
                    zip.CreateEntryFromFile(f, Path.GetRelativePath(dir, f).Replace('\\', '/'), CompressionLevel.Optimal);
                    done += new FileInfo(f).Length; progress?.Report(("pack", done / (double)total));
                }
            }, ct).ConfigureAwait(false);
            File.Move(partial, file, overwrite: true);   // an older backup is only replaced by a finished one
            return info;
        }
        finally { Clean(dir); try { File.Delete(partial); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
    }

    /// <summary>What the file holds, or null when it is not a driver backup.</summary>
    public static DriverBackupInfo? Read(string file)
    {
        try
        {
            using var zip = ZipFile.OpenRead(file); var entry = zip.GetEntry(InfoName); if (entry is null) return null;
            using var s = entry.Open(); return JsonSerializer.Deserialize<DriverBackupInfo>(s) is { Packages: not null } info ? info : null;
        }
        catch (Exception e) when (e is InvalidDataException or JsonException) { return null; }
    }

    public static async Task<IReadOnlyList<DriverRestoreResult>> RestoreAsync(string file, string work, IProgress<(string Step, double Part)>? progress, CancellationToken ct)
    {
        string dir = Path.Combine(work, "restore-" + Guid.NewGuid().ToString("N"));
        try
        {
            progress?.Report(("unpack", 0));
            await Task.Run(() => ZipFile.ExtractToDirectory(file, dir), ct).ConfigureAwait(false);   // refuses an entry that points outside the folder
            var packages = Packages(dir); var results = new List<DriverRestoreResult>();
            foreach (var p in packages)
            {
                // between two packages only: one half-installed driver is worse than a late stop
                if (ct.IsCancellationRequested) break;
                progress?.Report(("install", results.Count / (double)packages.Count));
                results.Add(new(Path.GetFileName(p), await PnpUtilAsync(["/add-driver", Path.Combine(p, "*.inf"), "/install"], CancellationToken.None).ConfigureAwait(false)));
            }
            return results;
        }
        finally { Clean(dir); }
    }

    private static List<string> Packages(string dir) => [.. Directory.GetFiles(dir, "*.inf", SearchOption.AllDirectories).Select(f => Path.GetDirectoryName(f)!).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)];

    private static async Task<int> PnpUtilAsync(string[] args, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "pnputil.exe"), args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
        using var proc = Process.Start(psi) ?? throw new InvalidOperationException("pnputil did not start");
        try { await proc.StandardOutput.ReadToEndAsync(ct).ConfigureAwait(false); await proc.WaitForExitAsync(ct).ConfigureAwait(false); }
        catch (OperationCanceledException) { proc.Kill(); await proc.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false); throw; }
        return proc.ExitCode;
    }

    private static void Clean(string dir) { try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
}
