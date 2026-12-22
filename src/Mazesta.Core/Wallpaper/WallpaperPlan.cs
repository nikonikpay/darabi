namespace Mazesta.Core.Wallpaper;

public sealed record WallpaperMonitor(string Id, Box Bounds, bool Primary);
/// <summary>One wallpaper window: where it is, what it shows and how. <see cref="Volume"/> is 0 on every window but one.</summary>
public sealed record WallpaperPlace(string Id, Box Bounds, string Source, WallpaperLook Look, int Volume);

/// <summary>What every connected screen shows for the given settings: decided here, away from the windows, so any arrangement of screens can be tested.</summary>
public static class WallpaperPlan
{
    public const string Span = "span";

    public static List<WallpaperPlace> For(WallpaperSettings settings, IReadOnlyList<WallpaperMonitor> monitors, int step, int seed, Func<string, bool> exists)
    {
        if (monitors.Count == 0) return [];
        IReadOnlyList<WallpaperMonitor> areas = settings.Mode != "span" ? monitors :
            [new(Span, new(monitors.Min(m => m.Bounds.Left), monitors.Min(m => m.Bounds.Top), monitors.Max(m => m.Bounds.Right), monitors.Max(m => m.Bounds.Bottom)), true)];
        var places = areas.Select(m => (Monitor: m, Source: settings.SourceFor(m.Id, step, seed, exists))).Where(p => p.Source.Length > 0).ToList();
        // One screen only plays sound (the same track twice echoes): the chosen one, else the primary, else the first that has a video at all.
        string? loud = places.Where(p => WallpaperSettings.KindOf(p.Source) == WallpaperKind.Video)
            .OrderByDescending(p => p.Monitor.Id == settings.SoundMonitor).ThenByDescending(p => p.Monitor.Primary).Select(p => p.Monitor.Id).FirstOrDefault();
        return [.. places.Select(p => new WallpaperPlace(p.Monitor.Id, p.Monitor.Bounds, p.Source, settings.LookFor(p.Monitor.Id), p.Monitor.Id == loud ? settings.Volume : 0))];
    }
}
