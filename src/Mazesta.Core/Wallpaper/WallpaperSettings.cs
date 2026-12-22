namespace Mazesta.Core.Wallpaper;

public enum WallpaperKind { None, Video, Gif, Image }

/// <summary>How a picture is shown on a screen. <see cref="Align"/>: the side kept when the picture does not have the screen's shape.</summary>
public sealed record WallpaperLook(string Fit = "fill", string Align = "center", int SpeedPercent = 100, int Brightness = 100)
{
    public static readonly string[] Fits = ["fill", "fit", "stretch", "center"], Aligns = ["center", "top", "bottom", "left", "right"];
    public WallpaperLook Normalize() => new(Fits.Contains(Fit) ? Fit : "fill", Aligns.Contains(Align) ? Align : "center", Math.Clamp(SpeedPercent, 25, 200), Math.Clamp(Brightness, 10, 100));
}

/// <summary>What the live wallpaper shows and when it stops moving. Written by the app, read by the wallpaper process.</summary>
public sealed class WallpaperSettings
{
    public bool Enabled { get; set; }
    /// <summary>"same": one picture on every screen; "each": a picture per screen; "span": one picture stretched over all screens together.</summary>
    public string Mode { get; set; } = "same";
    public string Source { get; set; } = "";
    public Dictionary<string, string> PerMonitor { get; set; } = [];
    public string Fit { get; set; } = "fill";
    public string Align { get; set; } = "center";
    /// <summary>100: as the file is; less puts black over it, so the icons are easier to read.</summary>
    public int Brightness { get; set; } = 100;
    /// <summary>The look of a screen that was given its own, used in the "each" mode; the others have the common one above.</summary>
    public Dictionary<string, WallpaperLook> Looks { get; set; } = [];
    /// <summary>0 to 100; 0 is silent, and only one screen ever plays sound.</summary>
    public int Volume { get; set; }
    /// <summary>The screen whose video is heard; empty: the primary one, or the first that shows a video.</summary>
    public string SoundMonitor { get; set; } = "";
    public int SpeedPercent { get; set; } = 100;
    public bool PauseOnMaximized { get; set; } = true;
    public bool PauseOnBattery { get; set; } = true;
    /// <summary>Stopped by hand, the picture staying on screen.</summary>
    public bool Paused { get; set; }
    /// <summary>Change to the next file of the library every so often; 0: never.</summary>
    public int RotateMinutes { get; set; }
    public bool Shuffle { get; set; }
    public List<string> Library { get; set; } = [];
    /// <summary>Counts the files picked by hand: after "next" the first file can be picked again, which changes nothing else here.</summary>
    public int Picks { get; set; }

    public static readonly string[] Modes = ["same", "each", "span"];

    public WallpaperSettings Normalize()
    {
        if (!Modes.Contains(Mode)) Mode = "same";
        SetLook("", new(Fit, Align, SpeedPercent, Brightness));
        Looks = (Looks ?? []).Where(l => l.Value is not null).ToDictionary(l => l.Key, l => l.Value.Normalize());
        Volume = Math.Clamp(Volume, 0, 100);
        RotateMinutes = Math.Clamp(RotateMinutes, 0, 1440);
        Library = [.. (Library ?? []).Where(p => KindOf(p) != WallpaperKind.None).Distinct(StringComparer.OrdinalIgnoreCase)];
        Source ??= ""; SoundMonitor ??= ""; PerMonitor ??= [];
        return this;
    }

    public static WallpaperKind KindOf(string? path) => Path.GetExtension(path ?? "").ToLowerInvariant() switch
    {
        ".mp4" or ".m4v" or ".mov" or ".wmv" or ".avi" or ".mkv" or ".webm" => WallpaperKind.Video,
        ".gif" => WallpaperKind.Gif,
        ".jpg" or ".jpeg" or ".png" or ".bmp" or ".tif" or ".tiff" => WallpaperKind.Image,
        _ => WallpaperKind.None,
    };

    public WallpaperLook LookFor(string monitor) => Mode == "each" && Looks.TryGetValue(monitor, out var own) ? own : new(Fit, Align, SpeedPercent, Brightness);
    /// <summary>Sets one screen's own look, or the common one (an empty name).</summary>
    public void SetLook(string monitor, WallpaperLook look)
    {
        look = look.Normalize();
        if (monitor.Length > 0) Looks[monitor] = look; else (Fit, Align, SpeedPercent, Brightness) = look;
    }

    /// <summary>Nothing was chosen since <paramref name="before"/>, so the changes counted from that choice still hold.</summary>
    public bool SameChoice(WallpaperSettings before) => Picks == before.Picks && Mode == before.Mode && Source == before.Source && Shuffle == before.Shuffle && PerMonitor.OrderBy(p => p.Key).SequenceEqual(before.PerMonitor.OrderBy(p => p.Key));

    /// <summary>The file chosen for a screen; one not chosen for yet has the common one.</summary>
    public string ChosenFor(string monitor) => Mode == "each" && PerMonitor.TryGetValue(monitor, out var own) ? own : Source;

    /// <summary>The file a screen shows now; <paramref name="step"/> counts the changes since the file was chosen. Files that are gone are passed over, and a
    /// shuffled order (the same for one <paramref name="seed"/>) shows every file once before any comes again. Empty: nothing on that screen.</summary>
    public string SourceFor(string monitor, int step, int seed, Func<string, bool> exists)
    {
        string chosen = ChosenFor(monitor);
        if (step == 0 || chosen.Length == 0) return chosen;
        string[] order = [.. Library]; if (Shuffle) new Random(seed).Shuffle(order);
        order = [.. order.Where(p => p.Equals(chosen, StringComparison.OrdinalIgnoreCase) || exists(p))];
        int at = Array.FindIndex(order, p => p.Equals(chosen, StringComparison.OrdinalIgnoreCase));
        return at < 0 ? chosen : order[(at + step) % order.Length];
    }
}
