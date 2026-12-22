using System.Diagnostics; using System.Drawing; using System.Windows.Forms;
using Mazesta.Core.Wallpaper; using Mazesta.Persistence;
using Microsoft.Win32;
using Vortice.MediaFoundation;
namespace Mazesta.Tray.Wallpaper;

/// <summary>
/// The live wallpaper's own process: it runs without administrator rights (it opens the user's media files), holds one window per screen
/// behind the desktop's icons and looks once a second at whether anybody can see them. It ends when the wallpaper is switched off.
/// </summary>
internal sealed class WallpaperHost : ApplicationContext
{
    private readonly AppPaths _paths;
    private readonly List<ScreenWindow> _screens = [], _leaving = [];   // leaving: still on the screen until the one that follows it has a picture
    private readonly Listener _listener;
    private readonly System.Windows.Forms.Timer _watch = new() { Interval = 1000 }, _displays = new() { Interval = 700 };
    private readonly EventWaitHandle _reload = new(false, EventResetMode.AutoReset, WallpaperSignals.Reload), _next = new(false, EventResetMode.AutoReset, WallpaperSignals.Next), _stop = new(false, EventResetMode.AutoReset, WallpaperSignals.Stop);
    private readonly RegisteredWaitHandle _reloadWait, _nextWait, _stopWait;
    private WallpaperSettings _settings = new(); private DesktopLayer? _layer;
    private List<string?> _reasons = [];
    private int _yielding; private bool _closed; private readonly Dictionary<string, (string Source, double At)> _left = [];   // closed for a game or a test, and where each video was
    private bool _locked, _displayOff; private string? _conflict, _reported; private readonly int _seed = Environment.TickCount; private int _step, _ticks; private long _rotated = Environment.TickCount64;

    public static void Run()
    {
        using var single = new Mutex(true, WallpaperSignals.Running, out bool first);
        if (!first) { if (EventWaitHandle.TryOpenExisting(WallpaperSignals.Reload, out var reload)) using (reload) reload.Set(); return; }
        var paths = AppPaths.Detect();
        ApplicationConfiguration.Initialize();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => Log(paths, e.Exception);
        if (!WallpaperStore.Load(paths).Enabled) return;
        // a Windows N without the Media Feature Pack has no Media Foundation: pictures still work, a video then says it cannot be played
        try { MediaFactory.MFStartup(true); }
        catch (Exception e) when (e is SharpGen.Runtime.SharpGenException or DllNotFoundException) { Log(paths, e); }
        // switched on again while it was ending: the app saw it still running and only told it to read its settings
        bool stopped = false;
        while (!stopped && WallpaperStore.Load(paths).Enabled)
        {
            using var host = new WallpaperHost(paths);
            if (!host._ended) Application.Run(host);
            stopped = host._stopped;
        }
    }

    private bool _ended, _stopped;

    private static void Log(AppPaths paths, Exception e)
    {
        try { Directory.CreateDirectory(paths.LogsDir); File.AppendAllText(Path.Combine(paths.LogsDir, "wallpaper-errors.log"), $"{DateTime.Now:s} {e}\r\n\r\n"); }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
    }

    private WallpaperHost(AppPaths paths)
    {
        _paths = paths;
        _listener = new Listener(this);
        var ui = SynchronizationContext.Current!;   // set by the listener's window
        _reloadWait = ThreadPool.RegisterWaitForSingleObject(_reload, (_, _) => ui.Post(_ => Sync(), null), null, Timeout.Infinite, false);
        _nextWait = ThreadPool.RegisterWaitForSingleObject(_next, (_, _) => ui.Post(_ => Next(), null), null, Timeout.Infinite, false);
        _stopWait = ThreadPool.RegisterWaitForSingleObject(_stop, (_, _) => ui.Post(_ => { _stopped = true; End(); }, null), null, Timeout.Infinite, false);
        SystemEvents.DisplaySettingsChanged += OnDisplays;
        SystemEvents.SessionSwitch += OnSession;
        _watch.Tick += (_, _) => Watch();
        _displays.Tick += (_, _) => { _displays.Stop(); Sync(); };
        Sync();
        _watch.Start();
    }

    private void End() { _ended = true; ExitThread(); }
    private void OnDisplays(object? s, EventArgs e) { if (_ended) return; _displays.Stop(); _displays.Start(); }   // several come for one change; the last counts
    private void OnSession(object? s, SessionSwitchEventArgs e)
    {
        if (e.Reason is SessionSwitchReason.SessionLock or SessionSwitchReason.ConsoleDisconnect) _locked = true;
        else if (e.Reason is SessionSwitchReason.SessionUnlock or SessionSwitchReason.ConsoleConnect) _locked = false;
        Watch();
    }

    private void Clear() { foreach (var s in _screens.Concat(_leaving)) s.Dispose(); _screens.Clear(); _leaving.Clear(); _reasons = []; }

    private void Next() { if (_ended) return; _step++; _rotated = Environment.TickCount64; Sync(); }

    /// <summary>Makes the windows match the settings and the screens. What stays the same goes on playing: only a screen with another file or place gets a new window.</summary>
    private void Sync()
    {
        if (_ended) return;
        var before = _settings; _settings = WallpaperStore.Load(_paths);
        if (!_settings.Enabled) { End(); return; }
        // a file chosen by hand is shown itself, not the one as many changes after it as there have been
        if (!_settings.SameChoice(before)) (_step, _rotated) = (0, Environment.TickCount64);
        if (before.RotateMinutes != _settings.RotateMinutes) _rotated = Environment.TickCount64;
        _conflict = Rival();
        if (_closed) { Report(); return; }   // opened by Watch when the game is over
        if (_conflict is not null) { Clear(); _layer = null; }
        else if (_layer is not { Alive: true } || _screens.Any(s => !Native.IsWindow(s.Handle))) { Clear(); _layer = DesktopLayer.Find(); }
        if (_layer is not null)
        {
            var plan = WallpaperPlan.For(_settings, Monitors(), _step, _seed, File.Exists);
            var old = _screens.ToList(); _screens.Clear();
            var windows = Windows(); var machine = Machine(windows);
            foreach (var place in plan)
            {
                if (old.Find(s => s.Place.Id == place.Id && s.Place.Bounds == place.Bounds && s.Place.Source == place.Source && s.Error is null) is { } same) { same.Update(place); _screens.Add(same); old.Remove(same); continue; }
                _screens.Add(new ScreenWindow(_layer, place, Reason(place, machine, windows) is not null, _left.TryGetValue(place.Id, out var left) && left.Source == place.Source ? left.At : 0));
            }
            _left.Clear();
            foreach (var s in old) if (s.Ready && s.Error is null && _screens.Exists(n => n.Place.Id == s.Place.Id && n.Place.Bounds == s.Place.Bounds && n is { Ready: false, Error: null })) _leaving.Add(s); else s.Dispose();
            foreach (var s in _screens) { s.Changed -= OnChanged; s.Changed += OnChanged; }
            foreach (var s in _leaving.ToList()) if (!_screens.Exists(n => n.Place.Id == s.Place.Id && n is { Ready: false, Error: null })) { _leaving.Remove(s); s.Dispose(); }
        }
        Watch();
    }

    private void OnChanged(ScreenWindow s)
    {
        foreach (var old in _leaving.Where(o => o.Place.Id == s.Place.Id).ToList()) { _leaving.Remove(old); old.Dispose(); }
        Report();
    }

    private static List<WallpaperMonitor> Monitors() => [.. Screen.AllScreens.Select(s => new WallpaperMonitor(MonitorIds.Of(s.DeviceName), BoxOf(s.Bounds), s.Primary))];

    private static string? Rival()
    {
        foreach (var name in WallpaperSignals.Rivals)
        {
            var found = Process.GetProcessesByName(name);
            foreach (var p in found) p.Dispose();
            if (found.Length > 0) return name;
        }
        return null;
    }

    private void Watch()
    {
        if (_ended) return;
        var windows = Windows(); var machine = Machine(windows);
        // Three looks in a row: what fills the screen for a moment (a screenshot tool) only pauses it.
        _yielding = machine.Yield ? _yielding + 1 : 0;
        if (_closed)
        {
            if (machine.Yield) { Report(); return; }
            _closed = false; Sync(); return;
        }
        if (_yielding >= 3)
        {
            _left.Clear(); foreach (var s in _screens) if (s.At > 0) _left[s.Place.Id] = (s.Place.Source, s.At);
            Clear(); _closed = true; Report();
            GC.Collect(); return;   // a picture's pixels, tens of megabytes, would wait for a collection that an idle process never makes
        }
        // Every few seconds: another wallpaper program started or gone, Explorer replaced or moved the desktop under the windows, or a file can be tried again
        // (a drive that came later than the logon; a graphics driver replaced while a video played).
        if (++_ticks % 5 == 0)
        {
            if (Rival() != _conflict || (_conflict is null && (_layer is not { Alive: true } || _screens.Any(s => !Native.IsWindow(s.Handle) || (s.Error == "missing" && File.Exists(s.Place.Source)) || (s.Error == "lost" && _ticks % 60 == 0))))) { Sync(); return; }
            foreach (var s in _screens) s.Settle();
        }
        _reasons = [.. _screens.Select(s => Reason(s.Place, machine, windows))];
        for (int i = 0; i < _screens.Count; i++) _screens[i].SetPaused(_reasons[i] is not null);
        foreach (var s in _leaving) s.SetPaused(true);
        // the next file is opened only when somebody would see it: not under a game, not during a benchmark
        if (_settings.RotateMinutes > 0 && Environment.TickCount64 - _rotated >= _settings.RotateMinutes * 60_000L && _reasons.Contains(null)) { Next(); return; }
        Report();
    }

    private WallpaperPause.Machine Machine(List<WallpaperPause.Window> windows) => new(_locked, _displayOff, SystemInformation.TerminalServerSession, SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Offline,
        Native.IsSet(WallpaperSignals.Busy) || Native.IsSet(Mazesta.Core.Tray.OverlaySignals.BenchmarkBusy), Screen.AllScreens.Any(s => WallpaperPause.FullScreen(BoxOf(s.Bounds), windows)));

    private string? Reason(WallpaperPlace place, WallpaperPause.Machine machine, List<WallpaperPause.Window> windows)
    {
        if (place.Id != WallpaperPlan.Span) return Why(new(place.Bounds.Left, place.Bounds.Top, place.Bounds.Width, place.Bounds.Height));
        // the one picture across all screens stops only when every screen is covered
        var all = Screen.AllScreens.Select(m => Why(m.Bounds)).ToList();
        return all.Contains(null) ? null : all.FirstOrDefault();
        string? Why(Rectangle screen) => WallpaperPause.Reason(_settings, machine, BoxOf(screen), BoxOf(Rectangle.Intersect(screen, Screen.FromRectangle(screen).WorkingArea)), windows);
    }

    private void Report()
    {
        var state = new WallpaperState(Environment.ProcessId, _conflict, _closed
            ? [.. WallpaperPlan.For(_settings, Monitors(), _step, _seed, File.Exists).Select(p => new WallpaperScreenState(p.Id, p.Source, Reason(p, Machine(Windows()), Windows()), null))]
            : [.. _screens.Select((s, i) => new WallpaperScreenState(s.Place.Id, s.Place.Source, i < _reasons.Count ? _reasons[i] : null, s.Error))]);
        string text = System.Text.Json.JsonSerializer.Serialize(state);
        if (text == _reported) return;   // written only when something changed
        try { WallpaperStore.Save(_paths, state); _reported = text; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private static Box BoxOf(Rectangle r) => new(r.Left, r.Top, r.Right, r.Bottom);

    /// <summary>The other programs' windows a person sees: visible, not minimised, not hidden on another virtual desktop, not the desktop or the taskbar.</summary>
    private static List<WallpaperPause.Window> Windows()
    {
        var list = new List<WallpaperPause.Window>();
        Native.EnumWindows((h, _) =>
        {
            if (!Native.IsWindowVisible(h) || Native.IsIconic(h)) return true;
            if (Native.DwmGetWindowAttribute(h, 14, out int cloaked, sizeof(int)) == 0 && cloaked != 0) return true;   // DWMWA_CLOAKED
            if (((long)Native.GetWindowLong(h, -20) & (Native.WS_EX_TRANSPARENT | Native.WS_EX_NOACTIVATE)) != 0) return true;   // an overlay (the graphics driver's, a game bar) covers nothing: the mouse goes through it, or it can never be the active window
            if (Native.ClassOf(h) is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") return true;
            if (!Native.GetWindowRect(h, out var r)) return true;
            list.Add(new(new(r.Left, r.Top, r.Right, r.Bottom), Native.IsZoomed(h) && ((long)Native.GetWindowLong(h, -16) & 0x00C00000) == 0x00C00000));   // WS_CAPTION: a full-screen window gives its title bar up
            return true;
        }, 0);
        return list;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _ended = true;
            SystemEvents.DisplaySettingsChanged -= OnDisplays; SystemEvents.SessionSwitch -= OnSession;
            _reloadWait.Unregister(null); _nextWait.Unregister(null); _stopWait.Unregister(null); _reload.Dispose(); _next.Dispose(); _stop.Dispose();
            _watch.Dispose(); _displays.Dispose(); Clear(); _listener.DestroyHandle();
            try { File.Delete(WallpaperStore.StateFile(_paths)); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            // Windows' own picture is drawn again where the windows were.
            if (Native.FindWindow("Progman", null) is var progman and not 0) Native.InvalidateRect(progman, 0, true);
        }
        base.Dispose(disposing);
    }

    /// <summary>A hidden window for the two messages only a window gets: Explorer started again, and the screen switched off or on.</summary>
    private sealed class Listener : NativeWindow
    {
        private readonly WallpaperHost _host; private readonly uint _taskbar = Native.RegisterWindowMessage("TaskbarCreated");
        private readonly Control _context = new();
        public Listener(WallpaperHost host)
        {
            _host = host;
            _ = _context.Handle;   // the first control of the thread installs the WinForms synchronization context
            CreateHandle(new CreateParams());
            var display = new Guid("6fe69556-704a-47a0-8f24-c28d936fda47");   // GUID_CONSOLE_DISPLAY_STATE
            Native.RegisterPowerSettingNotification(Handle, ref display, 0);
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == (int)_taskbar) _host.Sync();
            else if (m.Msg == 0x0218 && m.WParam == 0x8013) { _host._displayOff = System.Runtime.InteropServices.Marshal.ReadInt32(m.LParam, 20) == 0; _host.Watch(); }   // WM_POWERBROADCAST, PBT_POWERSETTINGCHANGE
            base.WndProc(ref m);
        }
    }
}
