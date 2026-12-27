namespace Mazesta.Core.Tray;

/// <summary>
/// How the app reaches the tray's quick file search, with two named events (like <see cref="OverlaySignals"/>): <see cref="Show"/> opens its
/// window, <see cref="Settings"/> says the switch or the shortcut changed in appconfig.json, so the tray reads them again without a restart.
/// </summary>
public static class FileSearchSignals
{
    public const string Show = @"Local\Mazesta.FileSearch.Show";
    public const string Settings = @"Local\Mazesta.FileSearch.Settings";
    public const string DefaultKey = "Ctrl+Alt+Shift+F";
    /// <summary>Opens the search for everything (programs, Windows' pages, tools and files), beside the file search's own window.</summary>
    public const string Quick = @"Local\Mazesta.Quick.Show";
    public const string DefaultQuickKey = "Ctrl+Alt+F";
    /// <summary>Opens the tray's per-program volume panel.</summary>
    public const string Mixer = @"Local\Mazesta.Mixer.Show";
    /// <summary>Starts the tray's screen colour picker.</summary>
    public const string ColorPick = @"Local\Mazesta.Color.Pick";
    public const string DefaultColorKey = "Shift+Win+C";   // Hotkey's own spelling: it is compared as text
    /// <summary>Taken instead of the default when another program (PowerToys) holds that; a shortcut the user chose has no such second one.</summary>
    public const string FallbackColorKey = "Ctrl+Alt+C";
    /// <summary>Opens the tray's round menu at the pointer.</summary>
    public const string Wheel = @"Local\Mazesta.Wheel.Show";
    public const string DefaultWheelKey = "Ctrl+Space";
    /// <summary>Opens the tray's converter (pictures, PDF, Photoshop files) with nothing chosen yet.</summary>
    public const string Convert = @"Local\Mazesta.Convert.Show";
    /// <summary>Opens the tray's disk-space window.</summary>
    public const string Space = @"Local\Mazesta.Space.Show";
}
