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
    private readonly List<ScreenWindow> _screens = [];
    private readonly Listener _listener;
    private readonly System.Windows.Forms.Timer _watch = new() { Interval = 1000 };
    private readonly EventWaitHandle _reload = new(false, EventResetMode.AutoReset, WallpaperSignals.Reload), _stop = new(false, EventResetMode.AutoReset, WallpaperSignals.Stop);
    private readonly RegisteredWaitHandle _reloadWait, _stopWait;
    private WallpaperSettings _settings = new(); private DesktopLayer? _layer;
    private List<string?> _reasons = [];
    private bool _locked, _displayOff; private string? _conflict, _reported; private int _step, _ticks; private long _rotated = Environment.TickCount64;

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
        using var host = new WallpaperHost(paths);
        if (!host._ended) Application.Run(host);
    }

    private bool _ended;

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
        _reloadWait = ThreadPool.RegisterWaitForSingleObject(_reload, (_, _) => ui.Post(_ => Rebuild(), null), null, Timeout.Infinite, false);
        _stopWait = ThreadPool.RegisterWaitForSingleObject(_stop, (_, _) => ui.Post(_ => End(), null), null, Timeout.Infinite, false);
        SystemEvents.DisplaySettingsChanged += OnDisplays;
        SystemEvents.SessionSwitch += OnSession;
        _watch.Tick += (_, _) => Watch();
        Rebuild();
        _watch.Start();
    }

    private void End() { _ended = true; ExitThread(); }
    private void OnDisplays(object? s, EventArgs e) => Rebuild();
    private void OnSession(object? s, SessionSwitchEventArgs e)
    {
        if (e.Reason is SessionSwitchReason.SessionLock or SessionSwitchReason.ConsoleDisconnect) _locked = true;
        else if (e.Reason is SessionSwitchReason.SessionUnlock or SessionSwitchReason.ConsoleConnect) _locked = false;
        Watch();
    }

    private void Clear() { foreach (var s in _screens) s.Dispose(); _screens.Clear(); _reasons = []; }

    private void Rebuild()
    {
        if (_ended) return;
        Clear();
        _settings = WallpaperStore.Load(_paths);
        if (!_settings.Enabled) { End(); return; }
        _conflict = Rival();
        _layer = _conflict is null ? DesktopLayer.Find() : null;
        if (_layer is not null)
        {
            if (_settings.Mode == "span") Add("span", SystemInformation.VirtualScreen, true);
            else foreach (var s in Screen.AllScreens) Add(MonitorIds.Of(s.DeviceName), s.Bounds, s.Primary);   // one screen only plays sound: the same track twice echoes
        }
        Watch();

        void Add(string monitor, Rectangle bounds, bool sound)
        {
            string source = _settings.SourceFor(monitor, _step);
            if (source.Length == 0) return;
            var window = new ScreenWindow(_layer!, monitor, bounds, source, _settings, sound);
            window.Failed += Report;
            _screens.Add(window);
        }
    }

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
        // Every few seconds: another wallpaper program started or gone, or Explorer replaced the desktop under the windows.
        if (++_ticks % 5 == 0 && (Rival() != _conflict || (_conflict is null && (_layer is null || _screens.Any(s => !Native.IsWindow(s.Handle)))))) { Rebuild(); return; }
        if (_settings.RotateMinutes > 0 && Environment.TickCount64 - _rotated >= _settings.RotateMinutes * 60_000L) { _rotated = Environment.TickCount64; _step++; Rebuild(); return; }
        var machine = new WallpaperPause.Machine(_locked, _displayOff, SystemInformation.TerminalServerSession,
            SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Offline,
            Native.IsSet(WallpaperSignals.Busy) || Native.IsSet(Mazesta.Core.Tray.OverlaySignals.BenchmarkBusy));
        var windows = Windows();
        var reasons = new List<string?>(_screens.Count);
        foreach (var s in _screens)
        {
            string? why;
            if (s.Monitor == "span")   // the one picture across all screens stops only when every screen is covered
            {
                var all = Screen.AllScreens.Select(m => WallpaperPause.Reason(_settings, machine, BoxOf(m.Bounds), windows)).ToList();
                why = all.All(r => r is not null) ? all[0] : null;
            }
            else why = WallpaperPause.Reason(_settings, machine, BoxOf(s.Bounds), windows);
            s.SetPaused(why is not null); reasons.Add(why);
        }
        _reasons = reasons;
        Report();
    }

    private void Report()
    {
        var state = new WallpaperState(Environment.ProcessId, _conflict, [.. _screens.Select((s, i) => new WallpaperScreenState(s.Monitor, s.Source, i < _reasons.Count ? _reasons[i] : null, s.Error))]);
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
            if (((long)Native.GetWindowLong(h, -20) & Native.WS_EX_TRANSPARENT) != 0) return true;   // an overlay the mouse goes through covers nothing
            if (Native.ClassOf(h) is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") return true;
            if (!Native.GetWindowRect(h, out var r)) return true;
            list.Add(new(new(r.Left, r.Top, r.Right, r.Bottom), Native.IsZoomed(h)));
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
            _reloadWait.Unregister(null); _stopWait.Unregister(null); _reload.Dispose(); _stop.Dispose();
            _watch.Dispose(); Clear(); _listener.DestroyHandle();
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
            if (m.Msg == (int)_taskbar) _host.Rebuild();
            else if (m.Msg == 0x0218 && m.WParam == 0x8013) { _host._displayOff = System.Runtime.InteropServices.Marshal.ReadInt32(m.LParam, 20) == 0; _host.Watch(); }   // WM_POWERBROADCAST, PBT_POWERSETTINGCHANGE
            base.WndProc(ref m);
        }
    }
}
