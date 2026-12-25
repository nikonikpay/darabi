using System.Diagnostics; using System.Globalization; using System.Net.Http; using System.Reflection;
using Mazesta.App; using Mazesta.Persistence; using Mazesta.Persistence.Updates;
namespace Mazesta.Desk;

/// <summary>
/// The staff program's own updates, the way the test app does them (see docs/UPDATES.md): the signed manifest <c>update.json</c> on the shop's site names a <c>desk</c>
/// release (MazestaDesk.exe + wwwroot, no Data); a newer one is downloaded (size and SHA-256 checked), unpacked under Data\cache\update and, when the person says so,
/// installed by the unpacked exe itself: it waits for this process to end, moves the old files aside (Data is never touched, the old ones stay in "previous") and
/// starts the new program. If anything fails half-way the old files come back.
/// </summary>
internal sealed class DeskUpdater
{
    public const string ExeName = "MazestaDesk.exe", ApplyArgument = "--apply-update";
    /// <summary>The shop's update folder. MAZESTA_UPDATE_FOLDER may point it at a copy on this computer (loopback http only, for testing a release before it is published).</summary>
    public static readonly Uri Folder = Uri.TryCreate(Environment.GetEnvironmentVariable("MAZESTA_UPDATE_FOLDER"), UriKind.Absolute, out var test) && test.IsLoopback && test.Scheme == Uri.UriSchemeHttp
        ? new Uri(test.AbsoluteUri.TrimEnd('/') + "/") : new("https://www.dfmrendering.com/mazesta/");
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(30), DefaultRequestHeaders = { { "User-Agent", "MazestaDesk/1.0 (+https://www.dfmrendering.com)" } } };
    private static readonly TimeSpan Every = TimeSpan.FromHours(6);

    private readonly string _update; private readonly UpdateClient _client = new(Folder, UpdateKey.Public, Http);
    private readonly SemaphoreSlim _busy = new(1, 1);
    private UpdateManifest? _manifest; private string? _error; private DateTimeOffset? _checkedAt; private DateTime _lastTry = DateTime.MinValue;
    private double _progress; private string _state = "idle";

    public DeskUpdater(string data)
    {
        _update = Path.Combine(data, "cache", "update");
        Current = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "";
        Task.Run(CleanUp);
    }

    public string Current { get; }
    /// <summary>True when it is time for the check on its own (at start, then every few hours); the person's own button does not wait for this.</summary>
    public bool Due => DateTime.UtcNow - _lastTry > Every;

    /// <summary>What the page shows: idle, checking, uptodate, available, downloading, ready, installing or failed, with the release on offer.</summary>
    public object Snapshot()
    {
        var offer = _manifest?.DeskIsNewer(Current) == true ? _manifest.Desk : null;
        return new { current = Current, state = _state, error = _error, progress = Math.Round(_progress, 3), checkedAt = _checkedAt?.ToString("yyyy-MM-dd HH:mm"), version = offer?.Version, notes = offer?.NotesFa, size = offer?.Size };
    }

    private string Staging(string version) => Path.Combine(_update, version, "app");

    public async Task CheckAsync(bool quiet, CancellationToken ct)
    {
        if (!await _busy.WaitAsync(0, ct).ConfigureAwait(false)) return;
        try
        {
            _lastTry = DateTime.UtcNow;
            if (_state is "ready" or "installing") return;   // unpacked and waiting for the person
            _state = "checking";
            var m = await _client.CheckAsync(ct).ConfigureAwait(false);
            _manifest = m; _checkedAt = DateTimeOffset.Now; _error = null;
            _state = m.DeskIsNewer(Current) ? "available" : "uptodate";
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException or UnauthorizedAccessException or UpdateRejectedException or InvalidDataException)
        {
            // the check on its own says nothing when the site is out of reach; one the person asked for says why it failed
            if (quiet) { _state = "idle"; _error = null; } else Fail(e);
        }
        finally { _busy.Release(); }
    }

    /// <summary>Downloads and unpacks the offered release. It is not installed until <see cref="Install"/>.</summary>
    public async Task DownloadAsync(CancellationToken ct)
    {
        if (_manifest?.Desk is not { } release || !_manifest.DeskIsNewer(Current) || !await _busy.WaitAsync(0, ct).ConfigureAwait(false)) return;
        try
        {
            _progress = 0; _state = "downloading"; _error = null;
            string zip = Path.Combine(_update, release.Version + ".zip");
            await _client.DownloadAsync(release.Package, zip, f => _progress = f, ct).ConfigureAwait(false);
            await Task.Run(() => UpdateInstaller.Extract(zip, Staging(release.Version), ExeName), ct).ConfigureAwait(false);
            File.Delete(zip);
            _state = "ready";
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException or UnauthorizedAccessException or InvalidDataException) { Fail(e); }
        finally { _busy.Release(); }
    }

    /// <summary>Starts the unpacked release to put itself in place and returns true: the caller then ends this program so its files are free.</summary>
    public bool Install()
    {
        if (_state != "ready" || _manifest?.Desk is not { } release) return false;
        string exe = Path.Combine(Staging(release.Version), ExeName);
        if (!File.Exists(exe)) { Fail(new FileNotFoundException("The unpacked release is missing.", exe)); return false; }
        var psi = new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe)! };
        psi.ArgumentList.Add(ApplyArgument); psi.ArgumentList.Add(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar)); psi.ArgumentList.Add(Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
        Process.Start(psi)?.Dispose();
        _state = "installing";
        return true;
    }

    private void Fail(Exception e) { _error = e.Message; _state = "failed"; }

    /// <summary>What an earlier update left behind, now that the release it unpacked is running (the replaced files, "previous", stay until the next update).</summary>
    private void CleanUp()
    {
        try
        {
            if (!Directory.Exists(_update)) return;
            foreach (var d in Directory.EnumerateDirectories(_update).Where(d => Path.GetFileName(d) != "previous")) Directory.Delete(d, true);
            foreach (var f in Directory.EnumerateFiles(_update)) File.Delete(f);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }   // tried again at the next start
    }

    /// <summary>
    /// Run by the unpacked new release (<c>--apply-update appDir pid</c>): waits for the old program to end, puts the files in place and starts the program.
    /// There is no window to say anything in, so each step goes to Data\logs\update.log.
    /// </summary>
    public static void Apply(string appDir, int pid)
    {
        string staging = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar), data = Path.Combine(appDir, AppPaths.DataFolderName);
        void Log(string line) { try { Directory.CreateDirectory(Path.Combine(data, "logs")); File.AppendAllText(Path.Combine(data, "logs", "update.log"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {line}{Environment.NewLine}"); } catch (IOException) { } }
        Log($"Applying {staging} to {appDir}");
        try { using var old = Process.GetProcessById(pid); if (!old.WaitForExit(60_000)) Log("The old program did not end within a minute; trying anyway"); }
        catch (ArgumentException) { }   // already gone
        // an AI program's connection (--mcp) runs from the same exe and may stay open for days: it would keep the replaced files in use for the next update too
        foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(ExeName)))
            using (p)
                try { if (p.MainModule?.FileName.StartsWith(appDir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) == true && p.Id != Environment.ProcessId) { p.Kill(); p.WaitForExit(5000); } }
                catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { Log($"An AI connection was not closed: {e.Message}"); }
        bool ok;
        try { ok = UpdateInstaller.Apply(staging, appDir, Path.Combine(data, "cache", "update", "previous"), Log); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log($"Update failed: {e.Message}"); ok = false; }
        Log(ok ? "Done; starting the program" : "Not updated; starting the old program");
        try { Process.Start(new ProcessStartInfo(Path.Combine(appDir, ExeName)) { UseShellExecute = true, WorkingDirectory = appDir })?.Dispose(); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { Log($"Could not start the program: {e.Message}"); }
    }
}
