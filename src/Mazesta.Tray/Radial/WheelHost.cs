using System.Runtime.InteropServices; using Mazesta.Core.Tray; using Mazesta.Persistence;
namespace Mazesta.Tray.Radial;

/// <summary>
/// The round menu's shortcut (Ctrl+Alt+W by default), its switch in the settings and the app's button (a named event Windows waits on). Off, the shortcut is given back.
/// A shortcut another program holds is asked for again every 10 s, as the search's is, and the tray's menu says so. Nothing runs while the menu is closed.
/// </summary>
internal sealed class WheelHost : IDisposable
{
    private const int WmHotkey = 0x0312, ModNoRepeat = 0x4000, Id = 0x4D72;
    private readonly string _configFile; private readonly Func<string[], IReadOnlyList<WheelItem>> _items; private readonly Func<(string, string?)> _temps; private readonly Action _fresh; private readonly KeyWindow _window; private readonly Control _ui = new();
    private readonly EventWaitHandle _signal = new(false, EventResetMode.AutoReset, FileSearchSignals.Wheel); private readonly RegisteredWaitHandle _wait; private readonly System.Windows.Forms.Timer _retry = new() { Interval = 10_000 };
    private readonly GameGate _games; private WheelForm? _form; private Hotkey? _key; private bool _held; private string[] _chosen = [];

    /// <summary>For the tray's menu: null while it is off, otherwise its shortcut and whether it is held here.</summary>
    public (string Key, bool Held)? Shortcut => _key is { } k ? (k.ToString(), _held) : null;

    /// <param name="items">Asked at each opening, so the names follow the language, with the files chosen in Explorer (none: an empty list).</param>
    /// <param name="temps">The last temperatures and, when they are not of now, the time they were read.</param>
    /// <param name="fresh">Asks for a new reading; <see cref="Temps"/> is called when it is there.</param>
    public WheelHost(string configFile, GameGate games, Func<string[], IReadOnlyList<WheelItem>> items, Func<(string, string?)> temps, Action fresh)
    {
        _configFile = configFile; _games = games; _items = items; _temps = temps; _fresh = fresh; _ui.CreateControl(); _window = new KeyWindow(() => { if (!_games.Check()) Open(_key?.VirtualKey ?? 0); }); _retry.Tick += (_, _) => Register();
        _wait = ThreadPool.RegisterWaitForSingleObject(_signal, (_, _) => { try { _ui.BeginInvoke(() => Open(0)); } catch (InvalidOperationException) { } }, null, Timeout.Infinite, false);
        _games.Changed += Register; Apply();
    }

    public void Open(int key)
    {
        _chosen = _form?.Visible == true ? [] : Shell.ExplorerPick.Read(); (_form ??= new WheelForm()).Open(_items(_chosen), key, Middle()); if (_form.Visible && _chosen.Length == 0) _fresh();
    }
    public void Temps() => _form?.Temps(Middle());
    private (string, string?) Middle() => _chosen switch { [] => _temps(), [var one] => (Path.GetFileName(one) is { Length: > 0 } name ? name : one, null), _ => (TrayText.Many(_chosen.Length), null) };   // what the options will act on

    /// <summary>The switch and the shortcut read again from the settings file.</summary>
    public void Apply() { var (on, key) = WheelFile.Read(_configFile); if (_held) UnregisterHotKey(_window.Handle, Id); _held = false; _key = on ? key : null; Register(); }
    private void Register()
    {
        if (_games.Closed) { if (_held) UnregisterHotKey(_window.Handle, Id); _held = _retry.Enabled = false; return; }
        if (_key is { } k && !_held) _held = RegisterHotKey(_window.Handle, Id, k.Modifiers | ModNoRepeat, k.VirtualKey); _retry.Enabled = _key is not null && !_held;
    }

    private sealed class KeyWindow : NativeWindow
    {
        private readonly Action _pressed;
        public KeyWindow(Action pressed) { _pressed = pressed; CreateHandle(new CreateParams { Caption = "Mazesta round menu hotkey", Parent = -3 /* HWND_MESSAGE */ }); }
        protected override void WndProc(ref Message m) { if (m.Msg == WmHotkey) { _pressed(); return; } base.WndProc(ref m); }
    }

    public void Dispose() { _wait.Unregister(null); _signal.Dispose(); _retry.Dispose(); if (_held) UnregisterHotKey(_window.Handle, Id); _window.DestroyHandle(); _form?.Dispose(); _ui.Dispose(); }

    [DllImport("user32.dll")] private static extern bool RegisterHotKey(nint window, int id, int modifiers, int vk);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(nint window, int id);
}
