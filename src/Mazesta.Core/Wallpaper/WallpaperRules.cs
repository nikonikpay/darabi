namespace Mazesta.Core.Wallpaper;

public readonly record struct Box(int Left, int Top, int Right, int Bottom)
{
    public int Width => Right - Left;
    public int Height => Bottom - Top;
    public bool Contains(Box o) => o.Left >= Left && o.Top >= Top && o.Right <= Right && o.Bottom <= Bottom;
}

/// <summary>Where a picture of a given size goes on an area: which part of it is shown (as fractions of the picture) and where on the area.</summary>
public static class WallpaperLayout
{
    public static (double X, double Y, double Width, double Height, Box Target) Place(string fit, int pictureWidth, int pictureHeight, int areaWidth, int areaHeight)
    {
        var all = new Box(0, 0, areaWidth, areaHeight);
        if (pictureWidth <= 0 || pictureHeight <= 0 || areaWidth <= 0 || areaHeight <= 0 || fit == "stretch") return (0, 0, 1, 1, all);
        double wide = (double)areaWidth / pictureWidth, high = (double)areaHeight / pictureHeight;
        if (fit == "fill")   // covers the area, the overflow cut off evenly
        {
            double k = Math.Max(wide, high), w = Math.Min(1, areaWidth / (pictureWidth * k)), h = Math.Min(1, areaHeight / (pictureHeight * k));
            return ((1 - w) / 2, (1 - h) / 2, w, h, all);
        }
        // "fit" shows all of it; "center" keeps its own size, and only a picture larger than the area is made smaller
        double s = Math.Min(wide, high); if (fit == "center") s = Math.Min(s, 1);
        int tw = (int)Math.Round(pictureWidth * s), th = (int)Math.Round(pictureHeight * s), x = (areaWidth - tw) / 2, y = (areaHeight - th) / 2;
        return (0, 0, 1, 1, new Box(x, y, x + tw, y + th));
    }
}

/// <summary>Why a screen's wallpaper stands still. Nothing moves while nobody can see it or while the machine's time is wanted elsewhere.</summary>
public static class WallpaperPause
{
    public sealed record Machine(bool Locked, bool DisplayOff, bool Remote, bool OnBattery, bool Busy);
    public sealed record Window(Box Bounds, bool Maximized);

    /// <summary>The reason, or null to play. A full-screen window (a game, a video) always stops it; a maximised one by the setting.</summary>
    public static string? Reason(WallpaperSettings settings, Machine machine, Box monitor, IEnumerable<Window> windows)
    {
        if (settings.Paused) return "manual";
        if (machine.Locked) return "locked";
        if (machine.DisplayOff) return "display";
        if (machine.Remote) return "remote";
        if (machine.Busy) return "busy";
        if (machine.OnBattery && settings.PauseOnBattery) return "battery";
        foreach (var w in windows)
        {
            if (w.Bounds.Contains(monitor)) return "fullscreen";
            if (!w.Maximized || !settings.PauseOnMaximized) continue;
            // a maximised window belongs to the screen that holds its middle
            int x = (w.Bounds.Left + w.Bounds.Right) / 2, y = (w.Bounds.Top + w.Bounds.Bottom) / 2;
            if (x >= monitor.Left && x < monitor.Right && y >= monitor.Top && y < monitor.Bottom) return "covered";
        }
        return null;
    }
}

/// <summary>How the app and the wallpaper process (the tray's exe with <see cref="Argument"/>, without administrator rights) reach each other.</summary>
public static class WallpaperSignals
{
    public const string Argument = "--wallpaper";
    /// <summary>Held by the running wallpaper process.</summary>
    public const string Running = @"Local\Mazesta.Wallpaper";
    public const string Reload = @"Local\Mazesta.Wallpaper.Reload", Stop = @"Local\Mazesta.Wallpaper.Stop";
    /// <summary>Kept set by the app while a test, benchmark, tuning run or local AI model holds the machine.</summary>
    public const string Busy = @"Local\Mazesta.Workload.Busy";
    /// <summary>The name of its start-with-Windows entry (the user's Run key: no rights needed).</summary>
    public const string RunValue = "MazestaWallpaper";
    /// <summary>Other programs that draw on the same desktop layer: two at once fight over it.</summary>
    public static readonly string[] Rivals = ["wallpaper32", "wallpaper64", "Lively", "livelywpf", "DeskScapes", "VideoWallpaper"];
}
