namespace Mazesta.Core.Overlay;

/// <summary>The frame rate of the program in front, from the times it presented frames. <see cref="Low1Fps"/> is null until there are enough
/// frames to say what the slowest 1% were.</summary>
/// <param name="AppFps">The frames the game itself rendered (from its latency markers), null when it sends none. With frame generation
/// <see cref="Fps"/> counts what was presented, generated frames included.</param>
/// <param name="Multiplier">Presented frames per game frame, measured from both rates; null unless both were measured. Never a guessed x2/x3/x4.</param>
public sealed record FrameRateReading(double Fps, double? Low1Fps, double FrameTimeMs, int ProcessId, string? App, double? Low01Fps = null, double? AppFps = null, double? Multiplier = null)
{
    /// <summary>The game's own frame time, generated frames left out; <see cref="FrameTimeMs"/> is between presented frames.</summary>
    public double? AppFrameTimeMs => AppFps > 0 ? 1000 / AppFps : null;
    /// <summary>From a test input reaching the game to the present of the frame that took it; mouse and screen are not in it.</summary>
    public double? InputLagMs { get; init; }
    /// <summary>The size of the window being drawn ("1920×1080"): the surface the game presents, after any upscaling. Null when the window cannot be told.</summary>
    public string? OutputResolution { get; init; }
    /// <summary>The upscalers among the libraries the game has loaded ("DLSS", "FSR", "XeSS"; several joined by " / "). A loaded library is not proof it is the one in use.</summary>
    public string? Upscaler { get; init; }
    /// <summary>The frame-generation libraries the game has loaded, only while frames are really being generated (the measured multiplier is above 1).</summary>
    public string? FrameGenTech { get; init; }
}

/// <summary>
/// Frame statistics from present times (seconds, ascending). FPS and frame time are over the last second of frames; the 1% low is the rate of
/// the 99th-percentile frame time over the last <see cref="LowWindowSeconds"/> seconds (the common "1% low" of frame-rate tools), given only
/// once there are <see cref="MinFramesForLow"/> frame intervals, so a short burst is never reported as a low. No frames recently: no reading.
/// </summary>
public static class FrameTimeStats
{
    public const double LowWindowSeconds = 10, StaleSeconds = 2.5;
    public const int MinFramesForLow = 100;
    /// <summary>The 0.1% low (the 99.9th-percentile frame time) looks back a minute and needs 500 frame intervals before it is given: a
    /// single hitch in a short window would otherwise be the whole "0.1%".</summary>
    public const double Low01WindowSeconds = 60;
    public const int MinFramesForLow01 = 500;   // 1000 within 30 s needed over 33 fps for 30 s, so it stayed a dash on slower games

    /// <param name="presents">Present times in seconds, ascending.</param>
    /// <param name="now">The current time on the same clock; the newest frame must be within <see cref="StaleSeconds"/> of it (events arrive
    /// about a second late, so "the last second" is measured back from the newest frame, not from now).</param>
    /// <param name="appFrames">Times of the game's own frames (latency markers), when it sends them.</param>
    public static FrameRateReading? Compute(IReadOnlyList<double> presents, double now, int processId, string? app, IReadOnlyList<double>? appFrames = null)
    {
        if (now - (presents.Count > 0 ? presents[^1] : double.MinValue) > StaleSeconds || Rate(presents) is not { } fps) return null;
        double newest = presents[^1];
        double? appFps = appFrames is { Count: > 1 } a && now - a[^1] <= StaleSeconds ? Rate(a) : null;
        // Frame generation comes in whole steps or half steps (2x, 3x, 3.5x): a measured 3.1 is 3, never "3.1x".
        double? multiplier = appFps is > 0 ? Math.Round(fps / appFps.Value * 2, MidpointRounding.AwayFromZero) / 2 : null;

        double? low = Low(presents, newest, LowWindowSeconds, MinFramesForLow, 0.99), low01 = Low(presents, newest, Low01WindowSeconds, MinFramesForLow01, 0.999);
        return new FrameRateReading(fps, low, 1000 / fps, processId, app, low01, appFps, multiplier);
    }

    /// <summary>Frames per second over the last second before the newest time; null with under two times.</summary>
    private static double? Rate(IReadOnlyList<double> times)
    {
        if (times.Count < 2) return null;
        double newest = times[^1];
        int first = times.Count - 1;
        while (first > 0 && newest - times[first - 1] <= 1.0) first--;
        if (first == times.Count - 1) first = times.Count - 2;   // under 2 fps: the last interval alone
        double span = newest - times[first];
        return span > 0 ? (times.Count - 1 - first) / span : null;
    }

    private static double? Low(IReadOnlyList<double> presents, double newest, double window, int minFrames, double percentile)
    {
        var intervals = new List<double>();
        for (int i = presents.Count - 1; i > 0 && newest - presents[i - 1] <= window; i--) intervals.Add(presents[i] - presents[i - 1]);
        if (intervals.Count < minFrames) return null;
        intervals.Sort();
        double p = intervals[Math.Min(intervals.Count - 1, (int)Math.Ceiling(intervals.Count * percentile) - 1)];
        return p > 0 ? 1 / p : null;
    }
}
