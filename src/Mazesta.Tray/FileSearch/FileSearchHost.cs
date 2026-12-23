using System.Runtime.InteropServices; using Mazesta.Core.Search; using Mazesta.Core.Tray; using Mazesta.Persistence;
namespace Mazesta.Tray.FileSearch;

/// <summary>
/// The quick searches in the tray, the file search (Ctrl+Alt+Shift+F) and the search for everything (Ctrl+Alt+F): their shortcuts, the app's signals (<see cref="FileSearchSignals"/>) and,
/// while they are on, the drives' index both read and the two windows. Turned off in the settings, the index is dropped and its memory returned; turned on,
/// the drives are read again. Waiting for the signals costs nothing: Windows calls back when one is set.
/// </summary>
internal sealed class FileSearchHost : IDisposable
{
    private const int WmHotkey = 0x0312, ModNoRepeat = 0x4000, Id = 0x4D70, QuickId = 0x4D71;
    private readonly string _configFile; private readonly Control _ui = new(); private readonly KeyWindow _keys;
    private readonly EventWaitHandle _show = new(false, EventResetMode.AutoReset, FileSearchSignals.Show), _settings = new(false, EventResetMode.AutoReset, FileSearchSignals.Settings), _quickShow = new(false, EventResetMode.AutoReset, FileSearchSignals.Quick);
    private readonly RegisteredWaitHandle _onShow, _onSettings, _onQuick; private readonly System.Windows.Forms.Timer _retry = new() { Interval = 10_000 }, _later = new();
    private DriveSet? _drives; private SearchForm? _form; private Hotkey? _key, _quickKey; private bool _held, _quickHeld, _told;
    private ShellApps? _apps; private QuickForm? _quick; private QuickUses? _uses; private readonly IReadOnlyList<(QuickItem Item, Action Run)> _tools; private readonly string? _log; private readonly GameGate _games;

    /// <summary>The settings were read again (the app says so with one event for all the tray's shortcuts).</summary>
    public event Action? SettingsRead;
    public bool On => _drives is not null;
    /// <summary>The shortcut's text for the menu ("Ctrl+Alt+Shift+F"), or null while the search is off.</summary>
    public string? Shortcut => On ? _key?.ToString() : null;
    public string? QuickShortcut => On ? _quickKey?.ToString() : null;

    /// <param name="startAfter">The drives are read this long after the tray starts (not during sign-in), or at once when the window is asked for.</param>
    /// <param name="tools">The tray's own tools, which the search for everything opens too.</param>
    public FileSearchHost(string configFile, GameGate games, TimeSpan startAfter, string? log, IReadOnlyList<(QuickItem Item, Action Run)> tools)
    {
        _configFile = configFile; _games = games; _log = log; _tools = tools; _ui.CreateControl(); _keys = new KeyWindow(id => { if (_games.Check()) return; if (id == QuickId) OpenQuick(); else Open(); });
        _retry.Tick += (_, _) => Register();
        _later.Interval = (int)Math.Max(1000, startAfter.TotalMilliseconds); _later.Tick += (_, _) => { _later.Stop(); _drives?.Start(); };
        _onShow = ThreadPool.RegisterWaitForSingleObject(_show, (_, _) => Ui(() => Open()), null, Timeout.Infinite, false);
        _onSettings = ThreadPool.RegisterWaitForSingleObject(_settings, (_, _) => Ui(() => { Apply(); SettingsRead?.Invoke(); }), null, Timeout.Infinite, false);
        _onQuick = ThreadPool.RegisterWaitForSingleObject(_quickShow, (_, _) => Ui(() => OpenQuick()), null, Timeout.Infinite, false);
        _games.Changed += Register; Apply();
    }

    /// <summary>The window, opened from the tray menu, the shortcut or the app; with the search off it is turned on first.</summary>
    public void Open()
    {
        if (_drives is null) return;
        _later.Stop(); _drives.Start();
        _form ??= new SearchForm(_drives, _key?.ToString() ?? "");
        _form.Summon();
    }

    /// <summary>The search for everything, or hidden again when it is in front.</summary>
    /// <param name="chosen">What is chosen in Explorer, when it was read already (the round menu is in front by now); one folder makes the search open in it.</param>
    public void OpenQuick(string[]? chosen = null)
    {
        if (_drives is null) return;
        _later.Stop(); _drives.Start();
        _quick ??= new QuickForm(_drives, _apps ??= new ShellApps(Log), _tools, _uses ??= ReadUses(), KeepUses);
        // a folder on a drive the index does not hold (the network, a camera's card) would find nothing: the search then opens for everything
        string? folder = _quick.Visible || (chosen ?? Shell.ExplorerPick.Read()) is not [var one] || !Directory.Exists(one) || _drives.Locate(one).State is not (ScopeState.Ready or ScopeState.Reading) ? null : one;
        _quick.Toggle(folder);
    }

    // what was opened before, in a small file beside the log; it only orders the results, so one that cannot be read or written changes nothing else
    private string? UsesFile => Path.GetDirectoryName(_log) is { } d ? Path.Combine(d, "quick-uses.json") : null;
    private QuickUses ReadUses() { try { return QuickUses.Parse(File.Exists(UsesFile) ? File.ReadAllText(UsesFile) : null); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return QuickUses.Parse(null); } }
    private void KeepUses() { if (UsesFile is { } f && _uses is { } u) try { File.WriteAllText(f, u.ToJson()); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }

    private void Log(string text) { if (_log is not null) try { File.AppendAllText(_log, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {text}{Environment.NewLine}"); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
    private void CloseForms() { _form?.Dispose(); _form = null; _quick?.Dispose(); _quick = null; }

    /// <summary>The switch and the shortcut read again from the settings file.</summary>
    private void Apply()
    {
        var (on, key, quick) = FileSearchFile.Read(_configFile);
        if (on && _drives is null) { _drives = new DriveSet(_log); _later.Start(); }
        else if (!on && _drives is not null)
        {
            CloseForms(); _apps?.Dispose(); _apps = null; _drives.Dispose(); _drives = null;
            GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true); Memory.Release();   // the names' memory returned at once
            var info = GC.GetGCMemoryInfo(); using var me = System.Diagnostics.Process.GetCurrentProcess();
            Log($"turned off: managed heap {info.HeapSizeBytes >> 20} MB, committed {info.TotalCommittedBytes >> 20} MB, process private {me.PrivateMemorySize64 >> 20} MB");
        }
        if (!on) { Unregister(); _key = _quickKey = null; return; }
        if (_key != key || _quickKey != quick) { Unregister(); _key = key; _quickKey = quick; CloseForms(); }   // the window shows the shortcut
        Register();
    }

    private void Register()
    {
        if (_games.Closed) { Unregister(); return; }
        if (_key is not { } k || _quickKey is not { } q) { _retry.Enabled = false; return; }
        _held = _held || RegisterHotKey(_keys.Handle, Id, k.Modifiers | ModNoRepeat, k.VirtualKey);
        _quickHeld = _quickHeld || RegisterHotKey(_keys.Handle, QuickId, q.Modifiers | ModNoRepeat, q.VirtualKey);
        if ((!_held || !_quickHeld) && !_told) { _told = true; Log($"another program holds {(_held ? q : k)}"); }
        _retry.Enabled = !_held || !_quickHeld;   // another program holds it: asked again every 10 s, as the overlay's keys are
    }

    private void Unregister() { if (_held) UnregisterHotKey(_keys.Handle, Id); if (_quickHeld) UnregisterHotKey(_keys.Handle, QuickId); _held = _quickHeld = _told = false; _retry.Enabled = false; }

    private void Ui(Action a) { try { _ui.BeginInvoke(a); } catch (InvalidOperationException) { } }

    private sealed class KeyWindow : NativeWindow
    {
        private readonly Action<int> _pressed;
        public KeyWindow(Action<int> pressed) { _pressed = pressed; CreateHandle(new CreateParams { Caption = "Mazesta file search hotkey", Parent = -3 /* HWND_MESSAGE */ }); }
        protected override void WndProc(ref Message m) { if (m.Msg == WmHotkey) { _pressed((int)m.WParam); return; } base.WndProc(ref m); }
    }

    public void Dispose()
    {
        _onShow.Unregister(null); _onSettings.Unregister(null); _onQuick.Unregister(null); _quickShow.Dispose(); _show.Dispose(); _settings.Dispose();
        Unregister(); _retry.Dispose(); _later.Dispose(); _keys.DestroyHandle(); CloseForms(); _apps?.Dispose(); _drives?.Dispose(); _ui.Dispose();
    }

    [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterHotKey(nint hWnd, int id, int modifiers, int vk);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool UnregisterHotKey(nint hWnd, int id);
}
