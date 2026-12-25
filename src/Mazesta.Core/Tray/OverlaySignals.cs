namespace Mazesta.Core.Tray;

/// <summary>
/// How the tray and the app talk about the overlay, with two named events and nothing else (no pipe, no port): the tray sets
/// <see cref="Toggle"/> to show or hide it, and reads <see cref="Shown"/>, which the app keeps set while the overlay is on screen. When the app is
/// not running the tray starts it with <see cref="Argument"/>: it then opens no window, only the overlay, and ends when the overlay is hidden.
/// Both processes run elevated in the same session, so session-local names reach each other.
/// </summary>
public static class OverlaySignals
{
    public const string Toggle = @"Local\Mazesta.Overlay.Toggle";
    public const string Shown = @"Local\Mazesta.Overlay.Shown";
    /// <summary>Set by the tray (its Alt+M) to put the overlay in, or out of, the mode where the mouse moves and resizes it.</summary>
    public const string Move = @"Local\Mazesta.Overlay.Move";
    /// <summary>Set by the tray (its layout and set shortcuts) to take the overlay to its next layout, or to its next set of items.</summary>
    public const string Menu = @"Local\Mazesta.Overlay.Menu";
    public const string Layout = @"Local\Mazesta.Overlay.Layout", Preset = @"Local\Mazesta.Overlay.Preset";
    public const string Argument = "--overlay";
    /// <summary>Set by the tray when it wants a temperature reading: the app, which may be resting with nothing reading the sensors, polls and
    /// hands the result over through the shared block (HealthShare).</summary>
    public const string Sample = @"Local\Mazesta.Sensors.Sample";
    /// <summary>Opens the running app's window, or brings it forward.</summary>
    public const string Activate = @"Local\Mazesta.App.Activate";
    /// <summary>Kept set by the app while a benchmark runs: the tray puts its own sensor checks off, so a second reader of the hardware does not
    /// take time from the run.</summary>
    public const string BenchmarkBusy = @"Local\Mazesta.Benchmark.Busy";
    public const string TrayProcess = "MazestaTray";
    /// <summary>Held by the running tray. The process name alone would not say: the live wallpaper runs from the same exe.</summary>
    public const string TrayMutex = @"Local\MazestaTray";
    /// <summary>Held by each relay of the AI connection (the tray's exe with --mcp), its process id at the end: it is not the tray, and stopping the tray leaves it running.</summary>
    public const string RelayMutex = @"Local\Mazesta.Mcp.Relay.";
    public static bool TrayIsRunning()
    {
        if (!Mutex.TryOpenExisting(TrayMutex, out var m)) return false;
        m.Dispose(); return true;
    }
}
