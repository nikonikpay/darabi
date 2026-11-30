using System.Text.Json; using System.Text.Json.Nodes; using Mazesta.Core.Rgb;
namespace Mazesta.Hardware.Rgb;

/// <summary>
/// The device searches switched off in the lights' server because they crashed it on this machine: written into the server's own settings, and kept in a note beside them so they can
/// be switched on again (a new build of the server, or "search again"). The note's first line is the build they crashed.
/// </summary>
public sealed class RgbQuarantine(string configDir, string? exe)
{
    private string Note => Path.Combine(configDir, "mazesta-skipped.txt");
    private string Settings => Path.Combine(configDir, "OpenRGB.json");
    private string Build => exe is not null && File.Exists(exe) ? $"{new FileInfo(exe).Length}-{File.GetLastWriteTimeUtc(exe).Ticks}" : "";

    public IReadOnlyList<string> Skipped
    {
        get { try { return File.Exists(Note) ? File.ReadAllLines(Note).Skip(1).Where(l => l.Length > 0).ToList() : []; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; } }
    }

    private FileInfo? NewestLog() => new DirectoryInfo(Path.Combine(configDir, "logs")) is { Exists: true } dir ? dir.GetFiles("*.log").OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault() : null;

    /// <summary>The lines of the newest log the server wrote, or none.</summary>
    public IReadOnlyList<string> NewestLogLines()
    {
        try
        {
            if (NewestLog() is not { } file) return [];
            using var fs = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite); using var rd = new StreamReader(fs);
            return rd.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    /// <summary>True while a server is still searching: its newest log is fresh and has not said it is done.</summary>
    public bool Scanning()
    {
        try { return NewestLog() is { } f && DateTime.UtcNow - f.LastWriteTimeUtc < TimeSpan.FromSeconds(15) && !RgbScanLog.Completed(NewestLogLines()); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Switches a search off. False when the server's settings do not list it (nothing is guessed into them) or cannot be written.</summary>
    public bool Skip(string detector)
    {
        if (!Set([detector], false)) return false;
        try { File.WriteAllLines(Note, [Build, .. Skipped.Append(detector).Distinct()]); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Set([detector], true); return false; }
    }

    /// <summary>Switches the skipped searches on again: all of them, or only when they were skipped for another build of the server.</summary>
    public void Restore(bool onlyIfBuildChanged)
    {
        try
        {
            if (!File.Exists(Note) || (onlyIfBuildChanged && File.ReadLines(Note).FirstOrDefault() == Build)) return;
            if (Skipped.Count > 0) Set(Skipped, true);
            File.Delete(Note);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private bool Set(IReadOnlyList<string> names, bool on)
    {
        try
        {
            if (JsonNode.Parse(File.ReadAllText(Settings)) is not JsonObject root || root["Detectors"]?["detectors"] is not JsonObject all) return false;
            bool any = false;
            foreach (var n in names) if (all.ContainsKey(n)) { all[n] = on; any = true; }
            if (any) File.WriteAllText(Settings, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            return any;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException) { return false; }
    }
}
