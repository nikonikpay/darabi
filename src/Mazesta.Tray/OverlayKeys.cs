using System.Runtime.InteropServices;
namespace Mazesta.Tray;

/// <summary>
/// The overlay's show-or-hide shortcut (Alt+O by default) while only the tray runs. The app registers the same key when it runs, and
/// whichever process asks first holds it (Windows gives a shortcut to one); the tray's press reaches the app through <see cref="Mazesta.Core.Tray.OverlaySignals"/>, so
/// either way the key does the same. A key held elsewhere (the app started before the tray holds it) is asked for again every 10 s until it is
/// free, so closing the app does not leave the shortcut dead. The other overlay shortcuts are the app's alone, and only while the overlay is on screen.
/// </summary>
internal sealed class OverlayKeys : IDisposable
{
    private const int WmHotkey = 0x0312, ModNoRepeat = 0x4000, IdToggle = 0x4D61;
    private readonly Window _window; private Mazesta.Core.Tray.Hotkey _key;
    private readonly System.Windows.Forms.Timer _retry = new() { Interval = 10_000 };

    public OverlayKeys(Mazesta.Core.Tray.OverlayHotkeys keys, Action toggle)
    {
        _window = new Window(toggle); _key = keys.Parsed()[0];
        _retry.Tick += (_, _) => Register(); Register();
    }

    /// <summary>The settings were saved again: the old key is given back and the new one asked for.</summary>
    public void Apply(Mazesta.Core.Tray.OverlayHotkeys keys)
    {
        var key = keys.Parsed()[0];
        if (key == _key) return;
        UnregisterHotKey(_window.Handle, IdToggle); _key = key; Register();
    }

    private void Register() => _retry.Enabled = !RegisterHotKey(_window.Handle, IdToggle, _key.Modifiers | ModNoRepeat, _key.VirtualKey);

    private sealed class Window : NativeWindow
    {
        private readonly Action _pressed;
        public Window(Action pressed) { _pressed = pressed; CreateHandle(new CreateParams { Caption = "Mazesta tray hotkey", Parent = -3 /* HWND_MESSAGE */ }); }
        protected override void WndProc(ref Message m) { if (m.Msg == WmHotkey) { _pressed(); return; } base.WndProc(ref m); }
    }

    public void Dispose() { _retry.Dispose(); UnregisterHotKey(_window.Handle, IdToggle); _window.DestroyHandle(); }

    [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterHotKey(nint hWnd, int id, int modifiers, int vk);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool UnregisterHotKey(nint hWnd, int id);
}
