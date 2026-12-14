namespace Mazesta.Core.Wallpaper;

public enum WallpaperKind { None, Video, Gif, Image }

/// <summary>What the live wallpaper shows and when it stops moving. Written by the app, read by the wallpaper process.</summary>
public sealed class WallpaperSettings
{
    public bool Enabled { get; set; }
    /// <summary>"same": one picture on every screen; "each": a picture per screen; "span": one picture stretched over all screens together.</summary>
    public string Mode { get; set; } = "same";
    public string Source { get; set; } = "";
    public Dictionary<string, string> PerMonitor { get; set; } = [];
    public string Fit { get; set; } = "fill";
    /// <summary>0 to 100; 0 is silent, and only one screen ever plays sound.</summary>
    public int Volume { get; set; }
    public int SpeedPercent { get; set; } = 100;
    public bool PauseOnMaximized { get; set; } = true;
    public bool PauseOnBattery { get; set; } = true;
    /// <summary>Stopped by hand, the picture staying on screen.</summary>
    public bool Paused { get; set; }
    /// <summary>Change to the next file of the library every so often; 0: never.</summary>
    public int RotateMinutes { get; set; }
    public List<string> Library { get; set; } = [];

    public static readonly string[] Modes = ["same", "each", "span"], Fits = ["fill", "fit", "stretch", "center"];

    public WallpaperSettings Normalize()
    {
        if (!Modes.Contains(Mode)) Mode = "same";
        if (!Fits.Contains(Fit)) Fit = "fill";
        Volume = Math.Clamp(Volume, 0, 100);
        SpeedPercent = Math.Clamp(SpeedPercent, 25, 200);
        RotateMinutes = Math.Clamp(RotateMinutes, 0, 1440);
        Library = [.. (Library ?? []).Where(p => KindOf(p) != WallpaperKind.None).Distinct(StringComparer.OrdinalIgnoreCase)];
        Source ??= ""; PerMonitor ??= [];
        return this;
    }

    public static WallpaperKind KindOf(string? path) => Path.GetExtension(path ?? "").ToLowerInvariant() switch
    {
        ".mp4" or ".m4v" or ".mov" or ".wmv" or ".avi" or ".mkv" or ".webm" => WallpaperKind.Video,
        ".gif" => WallpaperKind.Gif,
        ".jpg" or ".jpeg" or ".png" or ".bmp" or ".tif" or ".tiff" => WallpaperKind.Image,
        _ => WallpaperKind.None,
    };

    /// <summary>The file a screen shows now; <paramref name="step"/> counts the rotations since the start. Empty: nothing on that screen.</summary>
    public string SourceFor(string monitor, int step)
    {
        string chosen = Mode == "each" && PerMonitor.TryGetValue(monitor, out var own) ? own : Source;   // a screen not chosen for yet shows the common one
        if (RotateMinutes == 0 || step == 0 || chosen.Length == 0 || Library.Count < 2) return chosen;
        int at = Library.FindIndex(p => p.Equals(chosen, StringComparison.OrdinalIgnoreCase));
        return at < 0 ? chosen : Library[(at + step) % Library.Count];
    }
}
