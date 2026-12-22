namespace Mazesta.Tray.Wallpaper;

/// <summary>
/// The place behind the desktop's icons. The message 0x052C to Progman makes Explorer split its desktop into the icons and the picture. Up to
/// Windows 11 23H2 the picture is then a top-level WorkerW behind the icons', and a child of it is drawn behind them; from 24H2 both are
/// children of Progman, so a window goes into Progman itself, below the icons and above the picture.
/// </summary>
internal sealed record DesktopLayer(nint Parent, nint Below)
{
    /// <summary>Explorer has not replaced its windows since.</summary>
    public bool Alive => Native.IsWindow(Parent) && (Below == 0 || Native.IsWindow(Below));

    public static DesktopLayer? Find()
    {
        nint progman = Native.FindWindow("Progman", null);
        if (progman == 0) return null;
        Native.SendMessageTimeout(progman, 0x052C, 0xD, 1, 0, 1000, out _);
        nint icons = Native.FindWindowEx(progman, 0, "SHELLDLL_DefView", null);
        if (icons != 0 && Native.FindWindowEx(progman, 0, "WorkerW", null) != 0) return new(progman, icons);
        nint worker = 0;
        Native.EnumWindows((h, _) =>
        {
            if (Native.FindWindowEx(h, 0, "SHELLDLL_DefView", null) != 0) worker = Native.FindWindowEx(0, h, "WorkerW", null);
            return worker == 0;
        }, 0);
        return worker != 0 ? new(worker, 0) : null;
    }
}
