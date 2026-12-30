using System.Diagnostics;
using Mazesta.Core.Pictures; using Mazesta.Tray.Radial; using Mazesta.Core.Health; using Mazesta.Diagnostics.Storage; using Mazesta.Core.Tray; using Mazesta.Core.Providers; using Mazesta.Core.Time; using Mazesta.Hardware.Lhm; using Mazesta.Hardware.Wmi; using Mazesta.Persistence;
using Microsoft.Extensions.Logging.Abstractions;
namespace Mazesta.Tray;

/// <summary>
/// The tray icon and its three schedules. Temperatures are read every <see cref="TrayIntervals.IdleMinutes"/> (hourly by default; every <see cref="TrayIntervals.WatchSeconds"/>
/// while a part is hot at full load, until it has stayed so for the hold or cooled); the drives' health every <see cref="TrayIntervals.HealthMinutes"/> (daily by default);
/// the RAM in use every <see cref="TrayIntervals.RamCheckMinutes"/> (a plain Windows call, no sensor driver).
/// The sensors are the app's: the tray keeps one copy of it running without a window (<see cref="StartResident"/>), which opens the hardware once and rests, and asks it
/// for a reading at each check; the window and the overlay open in that same process. Only when it does not answer does the tray open the sensors itself. Every check is kept in
/// <see cref="TrayCheckLog"/>; a problem is announced as a Windows notification. Double-clicking the icon opens the summary window.
/// The menu also turns the app's on-screen overlay on and off (the app keeps it up after its window closes while the tray runs; see
/// <see cref="OverlaySignals"/>) and switches the GPU profile (<see cref="GpuProfilesMenu"/>), which the tray also puts back at every sign-in.
/// </summary>
internal sealed class TrayContext : ApplicationContext
{
    private static readonly TimeSpan Busy = TimeSpan.FromSeconds(20);
    private readonly TrayIntervals _intervals; private readonly string _logFile;
    private readonly NotifyIcon _icon; private readonly System.Windows.Forms.Timer _temps = new(), _health = new(), _ram = new(); private readonly HealthAlerts _rules; private readonly MemoryPressure _memory; private readonly string _ramFile;
    private readonly Announced _drivesAnnounced = new(); private readonly SystemErrorWatch _errors = new(new StorageEventSource(), new Mazesta.Diagnostics.Whea.WheaErrorSource(), p => Mazesta.Hardware.Details.PciParts.At(p.Segment, p.Bus, p.Device, p.Function, p.Vendor, p.DeviceId)); private DateTimeOffset _errorsRead; private string? _link; private DateTimeOffset _screenWarned;
    private readonly ToolStripMenuItem _status = new() { Enabled = false }, _checkNow, _overlay;
    private readonly GpuProfilesMenu _gpu; private readonly GpuAutoSwitch _auto; private OverlayKeys? _keys; private readonly PowerTimerMenu _power; private readonly System.Windows.Forms.Timer _gpuAtStart = new() { Interval = 15_000 }, _residentAfter = new(); private readonly RgbMenu _rgb; private readonly FanMenu _fans;
    private SummaryForm? _summary; private bool _checking; private FileSearch.FileSearchHost? _files; private readonly ToolStripMenuItem _search, _quick;
    // each program's volume: the panel is made on first use; the app opens it through a named event Windows waits on (nothing polls)
    private readonly Shell.ShellInbox _shell; private readonly Colors.ColorHost _colors; private readonly ToolStripMenuItem _color;
    private readonly string _renameLog; private readonly GameGate _games; private readonly Radial.WheelHost _wheel; private readonly ToolStripMenuItem _wheelItem; private (DateTimeOffset Time, HealthSample Sample)? _wheelRead; private bool _wheelAsking;
    private Space.SpaceForm? _space; private readonly EventWaitHandle _spaceSignal = new(false, EventResetMode.AutoReset, FileSearchSignals.Space); private readonly RegisteredWaitHandle _spaceWait;
    private readonly EventWaitHandle _convertSignal = new(false, EventResetMode.AutoReset, FileSearchSignals.Convert); private readonly RegisteredWaitHandle _convertWait;
    private Volume.VolumeForm? _mixer; private readonly EventWaitHandle _mixerSignal = new(false, EventResetMode.AutoReset, FileSearchSignals.Mixer); private readonly RegisteredWaitHandle _mixerWait; private readonly Control _ui = new();
    private LibreHardwareMonitorProvider? _sensors; private readonly object _sensorLock = new(); private readonly string _configFile, _cableFile, _exitFile;
    private readonly ToolStripMenuItem _cableFixed;

    public IReadOnlyList<TrayCheck> Checks { get; private set; }
    public bool IsChecking => _checking;
    public event Action? Changed;
    /// <summary>The language in the app changed since this menu was built; <see cref="Program"/> builds a new tray.</summary>
    public bool Restart { get; private set; }
    private readonly bool _fa = TrayText.Fa;

    // only while no window of the tray is open: building it again closes them, whatever they are doing
    private bool Renew() { if (TrayText.Fa == _fa || Application.OpenForms.Cast<Form>().Any(f => f.Visible)) return false; Restart = true; _ui.BeginInvoke(ExitThread); return true; }

    public TrayContext(TrayIntervals intervals, string logFile, AppPaths paths)
    {
        _intervals = intervals; _logFile = logFile; _configFile = paths.ConfigFile; _exitFile = Path.Combine(paths.SessionsDir, "exit-watch.json"); _rules = new(TimeSpan.FromMinutes(intervals.HoldMinutes), intervals.CpuAlertC, intervals.GpuAlertC, CpuBaseClock.Mhz, intervals.GpuHotSpotAlertC, intervals.SsdAlertC, intervals.GpuVramAlertC);
        // The RAM warning comes once a day: the last time it came is kept beside the check log, so a restart of the tray does not make it come again.
        _memory = new(intervals.RamAlertPercent, TimeSpan.FromMinutes(intervals.RamHoldMinutes)); _ramFile = Path.Combine(Path.GetDirectoryName(logFile) ?? "", "ram-alert.txt"); _cableFile = CableFile.FileIn(paths);
        try { if (DateTimeOffset.TryParse(File.ReadAllText(_ramFile), null, System.Globalization.DateTimeStyles.RoundtripKind, out var last)) _memory.LastFired = last; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        Checks = TrayCheckLog.Read(logFile);
        // Errors are read from the last check on, also the one of an earlier session (a crash logs its cause at the next start); a week at most.
        _errorsRead = Checks.LastOrDefault(c => c.Kind == "temps")?.Time is { } seen && DateTimeOffset.UtcNow - seen < TimeSpan.FromDays(7) ? seen : DateTimeOffset.UtcNow.AddDays(-7);
        var menu = new ContextMenuStrip { RightToLeft = TrayText.Dir, ShowImageMargin = false };
        var open = new ToolStripMenuItem(TrayText.OpenApp, null, (_, _) => OpenApp()) { Font = new Font(menu.Font, FontStyle.Bold) };
        _checkNow = new ToolStripMenuItem(TrayText.CheckNow, null, async (_, _) => await CheckAllAsync());
        _overlay = new ToolStripMenuItem(TrayText.Overlay, null, (_, _) => ToggleOverlay());
        _gpu = new GpuProfilesMenu(paths, (text, kind) => _icon!.ShowBalloonTip(kind == ToolTipIcon.Info ? 5000 : 15000, TrayText.Title, text, kind));
        _power = new PowerTimerMenu((text, kind) => _icon!.ShowBalloonTip(kind == ToolTipIcon.Info ? 5000 : 15000, TrayText.Title, text, kind));
        _auto = new GpuAutoSwitch(paths, _gpu, Benchmarking);
        _rgb = new RgbMenu(paths, (text, kind) => _icon!.ShowBalloonTip(kind == ToolTipIcon.Info ? 5000 : 15000, TrayText.Title, text, kind));
        _fans = new FanMenu(paths, StartApp, (text, kind) => _icon!.ShowBalloonTip(kind == ToolTipIcon.Info ? 5000 : 15000, TrayText.Title, text, kind));
        _cableFixed = new ToolStripMenuItem(TrayText.CableReplaced, null, async (_, _) => { var all = CableFile.Read(_cableFile); foreach (var k in all.Keys.ToList()) all[k] = CableLedger.Replaced(all[k]); CableFile.Write(_cableFile, all); await CheckHealthAsync(); }) { Visible = false };
        _search = new ToolStripMenuItem(TrayText.Search, null, (_, _) => _files?.Open());
        _quick = new ToolStripMenuItem(TrayText.Quick, null, (_, _) => _files?.OpenQuick());
        _ui.CreateControl();
        _spaceWait = ThreadPool.RegisterWaitForSingleObject(_spaceSignal, (_, _) => { try { _ui.BeginInvoke(ShowSpace); } catch (InvalidOperationException) { } }, null, Timeout.Infinite, false);
        _renameLog = Path.Combine(paths.DataRoot, "rename", "last.json");
        // Explorer's right-click entries for the file tools: a selection gathered here, then the app wakes (or starts) and opens that box with it
        _shell = new Shell.ShellInbox(Path.Combine(paths.DataRoot, "tray", ShellFiles.FileName), () => { if (EventWaitHandle.TryOpenExisting(ShellFiles.Event, out var e)) using (e) e.Set(); else StartApp(""); },
            (tool, files) => OpenTool(tool, files));
        _colors = new Colors.ColorHost(Path.Combine(Path.GetDirectoryName(logFile) ?? "", "colors.txt"), paths.ConfigFile);
        _color = new ToolStripMenuItem(TrayText.Color, null, (_, _) => _colors.Pick());
        _mixerWait = ThreadPool.RegisterWaitForSingleObject(_mixerSignal, (_, _) => { try { _ui.BeginInvoke(ShowMixer); } catch (InvalidOperationException) { } }, null, Timeout.Infinite, false);
        _convertWait = ThreadPool.RegisterWaitForSingleObject(_convertSignal, (_, _) => { try { _ui.BeginInvoke(() => Shell.ConvertForm.Open([])); } catch (InvalidOperationException) { } }, null, Timeout.Infinite, false);
        _games = new GameGate(paths.ConfigFile);
        _wheel = new Radial.WheelHost(paths.ConfigFile, _games, files => files.Length > 0 ? FileWheel(files) : ToolWheel(), WheelTemps, FreshTemps);
        _wheelItem = new ToolStripMenuItem(TrayText.Wheel, null, (_, _) => _wheel.Open(0));
        menu.Items.AddRange([open, new ToolStripMenuItem(TrayText.Summary, null, (_, _) => ShowSummary()), _checkNow, _cableFixed, _quick, _search, new ToolStripMenuItem(TrayText.Space, null, (_, _) => ShowSpace()), new ToolStripMenuItem(TrayText.Mixer, null, (_, _) => ShowMixer()), new ToolStripMenuItem(TrayText.ConvertTitle, null, (_, _) => Shell.ConvertForm.Open([])), _color, _wheelItem, new ToolStripSeparator(), _overlay, _gpu.Menu, _fans.Menu, _rgb.Menu, _power.Menu, ProtectionMenu(), new ToolStripSeparator(),
            _status, new ToolStripSeparator(), new ToolStripMenuItem(TrayText.Exit, null, (_, _) => ExitThread())]);
        menu.Opening += (_, e) => { if (Renew()) { e.Cancel = true; return; } _overlay.Checked = OverlayShown(); _search.Visible = _quick.Visible = _files?.On == true; _quick.Text = TrayText.QuickMenu(_files?.QuickShortcut); _search.Text = TrayText.SearchMenu(_files?.Shortcut); _color.Text = TrayText.ColorMenu(_colors.Shortcut); _wheelItem.Text = TrayText.WheelMenu(_wheel.Shortcut); };
        _icon = new NotifyIcon { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Shield, Text = TrayText.Title, ContextMenuStrip = menu, Visible = true };
        _icon.DoubleClick += (_, _) => ShowSummary();
        _icon.BalloonTipClicked += (_, _) => { if (_link is { } l) OpenLink(l); else ShowSummary(); };
        _icon.BalloonTipClosed += (_, _) => _link = null;
        Refresh();
        _temps.Tick += async (_, _) => { if (Benchmarking() || TrayIntervals.SkipInGames(_configFile) && GpuAutoSwitch.GameInFront()) Schedule(_temps, TimeSpan.FromMinutes(1)); else await CheckTempsAsync(); };
        _health.Tick += async (_, _) => { if (Benchmarking()) Schedule(_health, TimeSpan.FromMinutes(1)); else await CheckHealthAsync(); };
        _ram.Tick += (_, _) => CheckMemory();
        // The first checks come once Windows has loaded (five minutes after sign-in unless set otherwise), and not all at once.
        var first = intervals.FirstDelay(SinceSignIn());
        Schedule(_ram, first + TimeSpan.FromSeconds(20));
        Schedule(_temps, first); Schedule(_health, first + TimeSpan.FromSeconds(40));
        // The GPU profile a little after sign-in, once the driver has settled. The app copy that holds the sensors starts with it, or, while the checks wait for Windows,
        // just ahead of the first of them (a fan profile or the lights still start what they need at once).
        bool waiting = first > TimeSpan.FromSeconds(30);
        if (waiting) { _residentAfter.Tick += (_, _) => { _residentAfter.Stop(); StartResident(); }; Schedule(_residentAfter, first - TimeSpan.FromSeconds(15)); }
        _gpuAtStart.Tick += async (_, _) => { _gpuAtStart.Stop(); if (!waiting) StartResident(); _gpu.ApplyAtStart(); _fans.ApplyAtStart(); await _rgb.ApplyAtStartAsync(); Memory.Release(); };
        _gpuAtStart.Start();
        // the quick file search: its index read a minute after the first checks, unless the shortcut asks for it sooner
        _files = new FileSearch.FileSearchHost(paths.ConfigFile, _games, TimeSpan.FromSeconds(80), Path.Combine(Path.GetDirectoryName(logFile) ?? "", "file-search.txt"),
        [
            (Tool(TrayText.OpenApp, "برنامه تست بنچمارک open app test benchmark", "\uE80F"), OpenApp), (Tool(TrayText.Summary, "دما سلامت temperature health status", "\uE9D9"), ShowSummary), (Tool(TrayText.CheckNow, "دما سلامت check temperature", "\uE73E"), () => _checkNow.PerformClick()),
            (Tool(TrayText.Search, "فایل پوشه file folder search", "\uE721"), () => _files?.Open()), (Tool(TrayText.Space, "حجم درایو پر شده فضای خالی disk space full size", "\uEDA2"), ShowSpace), (Tool(TrayText.Mixer, "ولوم میکسر volume mixer mute", "\uE767"), ShowMixer),
            (Tool(TrayText.ConvertTitle, "تغییر فرمت پی دی اف فتوشاپ جی پی جی تغییر اندازه سایز عکس resize size convert image pdf psd jpg png webp heic format", "\uE8AB"), () => Shell.ConvertForm.Open([])),
            (Tool(TrayText.Color, "کالر پیکر color picker hex", "\uEF3C"), () => _colors.Pick()), (Tool(TrayText.Overlay, "اورلی فریم overlay fps", "\uE9D2"), ToggleOverlay),
        ]);
        _files.SettingsRead += () => { if (Renew()) return; _games.Check(); _wheel.Apply(); _colors.Apply(); _keys?.Apply(OverlayKeysFile.Read(paths.ConfigFile)); };
        static Mazesta.Core.Search.QuickItem Tool(string title, string words, string glyph) => new(Mazesta.Core.Search.QuickKind.Tool, title, words + " مازستا mazesta", title, Glyph: glyph);
        _keys = new OverlayKeys(OverlayKeysFile.Read(paths.ConfigFile), ToggleOverlay);
    }

    /// <summary>The two temperatures for the middle of the round menu: the newest reading there is, with its time once it is a minute old; a part that was not read is left out.</summary>
    private (string, string?) WheelTemps()
    {
        var check = Checks.LastOrDefault(c => c.Kind == "temps" && c.Error is null); var (time, cpu, gpu) = _wheelRead is { } r && !(check?.Time > r.Time) ? (r.Time, r.Sample.CpuTempC, r.Sample.GpuTempC) : (check?.Time ?? default, check?.CpuTempC, check?.GpuTempC);
        string text = string.Join('\n', new[] { cpu is { } a ? $"CPU  {TrayText.Num(a, "0")}°C" : null, gpu is { } b ? $"GPU  {TrayText.Num(b, "0")}°C" : null }.Where(s => s is not null));
        return (text, text.Length > 0 && DateTimeOffset.UtcNow - time > TimeSpan.FromMinutes(1) ? TrayText.WheelRead(time) : null);
    }

    /// <summary>A reading of now for the round menu, from the running app only: the tray does not open the sensors for a menu.</summary>
    private void FreshTemps()
    {
        if (_wheelAsking || !AppRuns()) return;
        _wheelAsking = true;
        Task.Run(() => { var s = AskApp(); try { _ui.BeginInvoke(() => { _wheelAsking = false; if (s is not null) { _wheelRead = (DateTimeOffset.UtcNow, s); _wheel.Temps(); } }); } catch (InvalidOperationException) { } });
    }

    /// <summary>The app is running a benchmark: a scheduled check waits a minute and asks again (one asked for from the menu still runs).</summary>
    private static bool Benchmarking()
    {
        if (!EventWaitHandle.TryOpenExisting(OverlaySignals.BenchmarkBusy, out var busy)) return false;
        using (busy) return busy.WaitOne(0);
    }

    /// <summary>Whether the app shows the overlay now: the app keeps the named event set while it does; no app running means no overlay.</summary>
    private static bool OverlayShown()
    {
        if (!EventWaitHandle.TryOpenExisting(OverlaySignals.Shown, out var shown)) return false;
        using (shown) return shown.WaitOne(0);
    }

    /// <summary>The running app shows or hides it; with no app running, the app is started for the overlay alone.</summary>
    private void ToggleOverlay()
    {
        if (EventWaitHandle.TryOpenExisting(OverlaySignals.Toggle, out var toggle)) { using (toggle) toggle.Set(); return; }
        StartApp(OverlaySignals.Argument);
    }

    /// <summary>How long ago this user's desktop came up (its Explorer). Not the PC's up time: with fast startup that runs on across a shut down. No Explorer yet means just now.</summary>
    private static TimeSpan SinceSignIn()
    {
        using var me = Process.GetCurrentProcess();
        DateTime? started = null;
        foreach (var p in Process.GetProcessesByName("explorer"))
            using (p)
                try { if (p.SessionId == me.SessionId && (started is null || p.StartTime < started)) started = p.StartTime; }
                catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { }   // gone, or not ours to read
        return started is { } at ? DateTime.Now - at : TimeSpan.Zero;
    }

    private static void Schedule(System.Windows.Forms.Timer timer, TimeSpan after) { timer.Stop(); timer.Interval = (int)Math.Clamp(after.TotalMilliseconds, 1000, int.MaxValue); timer.Start(); }

    /// <summary>A plain read of the RAM in use; a warning is a notification only (it is not a check of the log). A benchmark's own load is not a problem, so it waits.</summary>
    private void CheckMemory()
    {
        double? used = Benchmarking() ? null : MemoryLoad.UsedPercent();
        if (_memory.Evaluate(used, DateTimeOffset.UtcNow) && used is { } p)
        {
            Notify(TrayText.MemoryFull(p));
            try { File.WriteAllText(_ramFile, _memory.LastFired!.Value.ToString("O")); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        Schedule(_ram, TimeSpan.FromMinutes(_memory.IsWatching ? 1 : _intervals.RamCheckMinutes));
    }

    public async Task CheckAllAsync() { await CheckTempsAsync(); await CheckHealthAsync(); }

    private async Task CheckTempsAsync()
    {
        if (_checking) { Schedule(_temps, Busy); return; }
        Begin(); _temps.Stop();
        TrayCheck check;
        List<string> hardware = [];   // a stuck disk and Windows' own error log: a row of their own, not the temperatures'
        try
        {
            var sample = await Within(Task.Run(TakeSample), TimeSpan.FromMinutes(3));
            var now = DateTimeOffset.UtcNow;
            var alerts = _rules.Evaluate(sample, now).Select(TrayText.Alert).ToList();
            hardware.AddRange((await StalledDisksAsync()).Select(TrayText.DiskStalled));
            hardware.AddRange((await Within(Task.Run(() => _errors.Since(_errorsRead, now)), TimeSpan.FromMinutes(1))).Select(TrayText.SystemErrors)); _errorsRead = now;
            check = new(now, "temps", sample.CpuTempC, sample.GpuTempC, [], alerts, null, sample.GpuHotSpotC);
            foreach (var a in alerts) Notify(a);
            CheckScreen(now);
        }
        catch (Exception e) { check = new(DateTimeOffset.UtcNow, "temps", null, null, [], [], e.Message); }
        foreach (var a in hardware) Notify(a);
        End(check, hardware.Count > 0 ? new(check.Time, "hardware", null, null, [], hardware, null) : null);
        Schedule(_temps, _rules.IsWatching ? TimeSpan.FromSeconds(_intervals.WatchSeconds) : TimeSpan.FromMinutes(_intervals.IdleMinutes));
    }

    private async Task CheckHealthAsync()
    {
        if (_checking) { Schedule(_health, Busy); return; }
        Begin(); _health.Stop();
        TrayCheck check;
        try
        {
            var raw = await Within(Task.Run(() => new WmiDriveHealthProvider(new WmiQuery()).Read()), TimeSpan.FromMinutes(2));
            // Each drive's report, as the app's storage page shows it; its heat is left to the temperature rule (HealthAlerts), which watches it over time.
            // The cable-error count only grows, so it is kept per drive with the day it last rose: old errors fade out, and "cable replaced" sets them aside.
            var cables = CableFile.Read(_cableFile); var at = DateTimeOffset.UtcNow;
            if (raw.Count == 0) throw new InvalidOperationException(TrayText.DrivesNotRead);   // Windows always has one: an empty answer is a failed read, not healthy drives
            var findings = new List<string[]>();
            var drives = raw.Select(d =>
            {
                CableView? cv = null;
                if (d.Smart?.FirstOrDefault(a => a.Id == 199) is { } crc)
                {
                    string key = CableFile.KeyOf(d); var e = cables[key] = CableLedger.Observe(cables.GetValueOrDefault(key), (long)(crc.Raw & 0xFFFFFFFF), at); cv = CableLedger.View(e, at);
                }
                var r = DriveReport.Of(d, cv, cableKnown: true); var issues = r.Issues.Where(i => i.Code is not ("Hot" or "Warm")).ToList();
                findings.Add([.. issues.Select(i => i.Code + (i.Code == "AttrFailing" ? i.Count : null)), .. DriveAttention.Needs(d) ? ["attention"] : Array.Empty<string>()]);
                return new TrayDrive(d.Name, DriveAttention.Verdict(d.Status, d.WearPercent), d.WearPercent, r.TempC, DriveAttention.Needs(d) || DriveAttention.Verdict(d.Status, d.WearPercent) == "Unhealthy",
                    d.Letters, issues.Count == 0 ? "Good" : issues.Max(i => i.Level).ToString(), r.TempLevel?.ToString(), [.. issues.Select(TrayText.DriveIssue)]);
            }).ToList();
            CableFile.Write(_cableFile, cables); _cableFixed.Visible = cables.Values.Any(e => CableLedger.View(e, at) is not null);
            static bool Flagged(TrayDrive d) => d.NeedsAttention || d.Status == "Warning" || d.Issues is { Count: > 0 };
            var problems = drives.Where(Flagged).Select(TrayText.DriveProblem).ToList();
            // A drive's problem is announced once, by its serial (two drives of one model share a name); a new problem on the same drive is news.
            for (int i = 0; i < drives.Count; i++) if (_drivesAnnounced.News(CableFile.KeyOf(raw[i]), findings[i]) && Flagged(drives[i])) Notify(TrayText.DriveProblem(drives[i]));
            // The practical check besides SMART: can it be written to, does it read back what was written, is it far slower than a drive of its kind.
            foreach (var (i, p) in await ProbeDrivesAsync(raw))
            {
                var d = drives[i]; bool ok = p.Status is ProbeStatus.Ok or ProbeStatus.Skipped, news = _drivesAnnounced.News(CableFile.KeyOf(raw[i]) + "|probe", ok ? [] : [p.Status.ToString()]);
                if (ok) continue;
                string text = TrayText.DriveProbe(d, p); problems.Add(text);
                if (news) Notify(text);
                drives[i] = d with { Status = p.Status == ProbeStatus.Slow ? (d.Status == "Unhealthy" ? d.Status : "Warning") : "Unhealthy", NeedsAttention = d.NeedsAttention || p.Status != ProbeStatus.Slow };
            }
            check = new(DateTimeOffset.UtcNow, "health", null, null, drives, problems, null);
        }
        catch (Exception e) { check = new(DateTimeOffset.UtcNow, "health", null, null, [], [], e.Message); }
        End(check);
        Schedule(_health, TimeSpan.FromMinutes(_intervals.HealthMinutes));
    }

    private readonly HashSet<string> _stalled = [];

    /// <summary>The disks that sat at ~100 % active time moving almost nothing for the whole 6-second look and were not already announced; one that recovers is announced again if it sticks again.</summary>
    private async Task<List<string>> StalledDisksAsync()
    {
        try
        {
            var all = await Within(Task.Run(() => DiskActivity.Sample(new WmiQuery(), 6)), TimeSpan.FromSeconds(40));
            var now = all.Where(kv => DiskStall.IsStalled(kv.Value)).Select(kv => kv.Key).ToList();
            _stalled.RemoveWhere(n => !now.Contains(n));
            return [.. now.Where(_stalled.Add)];
        }
        catch (TimeoutException) { return []; }
    }

    /// <summary>The probe of each internal drive that has a letter (the first one it has; a drive removed or not ready is skipped), by the drive's index in <paramref name="raw"/>.
    /// A probe that does not finish in 20 minutes is left out of the check rather than holding the tray.</summary>
    private static async Task<List<(int Index, DriveProbeResult Result)>> ProbeDrivesAsync(IReadOnlyList<DriveHealth> raw)
    {
        try
        {
            return await Within(Task.Run(() =>
            {
                var done = new List<(int, DriveProbeResult)>();
                for (int i = 0; i < raw.Count; i++)
                {
                    if (System.Text.RegularExpressions.Regex.Matches(raw[i].Letters ?? "", "[A-Za-z]:").Select(m => m.Value + "\\").FirstOrDefault(r => { try { return new DriveInfo(r).DriveType == DriveType.Fixed; } catch (ArgumentException) { return false; } }) is { } root)
                        done.Add((i, DriveProbe.Run(root, raw[i].Media)));
                }
                return done;
            }), TimeSpan.FromMinutes(20));
        }
        catch (TimeoutException) { return []; }
    }

    /// <summary>The work, or a timeout once <paramref name="limit"/> has passed: a sensor open or a WMI query that never returns is reported as a failed
    /// check and the next one runs on time, instead of the tray waiting on it for good with every later check held back behind it. The stuck work is left
    /// to finish (or not) on its own thread.</summary>
    private static async Task<T> Within<T>(Task<T> work, TimeSpan limit)
        => await Task.WhenAny(work, Task.Delay(limit)) == work ? await work : throw new TimeoutException($"no answer in {limit.TotalMinutes:0} min");

    private void Begin() { _checking = true; _checkNow.Enabled = false; Changed?.Invoke(); }

    private void Log(TrayCheck check)
    {
        try { Checks = TrayCheckLog.Append(_logFile, check); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Checks = [.. Checks.TakeLast(TrayCheckLog.Keep - 1), check]; }
    }

    private void End(TrayCheck check, TrayCheck? also = null)
    {
        Log(check); if (also is not null) Log(also);
        _checking = false; _checkNow.Enabled = true;
        Refresh(); Changed?.Invoke();
        Memory.Release();
    }

    private void Refresh()
    {
        var temps = Checks.LastOrDefault(c => c.Kind == "temps" && c.Error is null);
        var last = Checks.LastOrDefault();
        _status.Text = TrayText.Status(last?.Time, last?.Error is { } e ? $"{TrayText.CheckFailed}: {e}" : null);
        _icon.Text = TrayText.Tooltip(temps);
    }

    /// <summary>A desktop with a graphics card whose monitor is plugged into the motherboard runs on the processor's weak graphics. Said once an hour until it is fixed; a laptop
    /// (it has a battery) runs on the processor's graphics by design and is never told.</summary>
    private void CheckScreen(DateTimeOffset now)
    {
        if (now - _screenWarned < TimeSpan.FromHours(1) || SystemInformation.PowerStatus.BatteryChargeStatus != BatteryChargeStatus.NoSystemBattery) return;
        try
        {
            if (Mazesta.Core.Health.Checkup.PlatformCheck.Screen(Mazesta.Hardware.Details.DisplayAdapters.Read(), laptop: false).FirstOrDefault() is not { } f) return;
            _screenWarned = now; Notify(TrayText.ScreenOnIgpu(f.Subject ?? "")); _link = TrayText.ScreenOnIgpuLink;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { }
    }

    private static void OpenLink(string url) { try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose(); } catch (System.ComponentModel.Win32Exception) { } }

    private void Notify(string text) { _link = null; _icon.ShowBalloonTip(15000, TrayText.Title, text, ToolTipIcon.Warning); }

    // closed, the window lets go of its tree and the memory is returned at once (a drive's tree is a hundred megabytes or more)
    private void ShowSpace()
    {
        if (_space is null)
        {
            _space = new Space.SpaceForm();
            _space.FormClosed += (_, _) => { _space = null; _ui.BeginInvoke(() => { GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true); Memory.Release(); }); };   // after Windows Forms has disposed it
        }
        _space.Summon();
    }

    private void ShowMixer() { _mixer ??= new Volume.VolumeForm(); _mixer.Summon(); }

    private void ShowSummary()
    {
        if (_summary is { IsDisposed: false }) { _summary.WindowState = FormWindowState.Normal; Popup.Front(_summary); return; }
        _summary = new SummaryForm(this);
        _summary.Show(); Popup.Front(_summary);
        // Opened after a while, the summary reads fresh temperatures rather than showing an old check as if it were now.
        var temps = Checks.LastOrDefault(c => c.Kind == "temps");
        if (!_checking && (temps is null || DateTimeOffset.UtcNow - temps.Time > TimeSpan.FromMinutes(2))) _ = CheckTempsAsync();
    }

    /// <summary>The antivirus off until the next restart, and the firewall off or on. The app does it (it asks first, then says what Windows did), so the tray carries none of that code.</summary>
    private ToolStripMenuItem ProtectionMenu()
    {
        var menu = new ToolStripMenuItem(TrayText.Protection);
        ToolStripMenuItem off = new(TrayText.FirewallOff, null, (_, _) => StartApp("--fw-off")), on = new(TrayText.FirewallOn, null, (_, _) => StartApp("--fw-on"));
        // Defender blocks any program that switches it off, so the item opens Windows Security's own switch.
        menu.DropDownItems.AddRange([new ToolStripMenuItem(TrayText.AvOff, null, (_, _) => OpenLink("windowsdefender://threatsettings")), off, on]);
        // Only the button that changes something: the firewall's state is read from its profiles each time the menu opens (unknown: both shown).
        menu.DropDownOpening += (_, _) => { bool? fw = FirewallOn(); off.Visible = fw != false; on.Visible = fw != true; };
        return menu;
    }

    private static bool? FirewallOn()
    {
        bool? any = null;
        foreach (var p in new[] { "Domain", "Standard", "Public" })
            if (Microsoft.Win32.Registry.GetValue($@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\{p}Profile", "EnableFirewall", null) is int v) any = (any ?? false) || v != 0;
        return any;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool AllowSetForegroundWindow(int processId);

    /// <summary>The running app opens its window (or brings it forward), told directly: starting a second copy only to tell it takes a second. With none running, it is started.</summary>
    public void OpenApp()
    {
        if (EventWaitHandle.TryOpenExisting(OverlaySignals.Activate, out var open)) { using (open) { AllowSetForegroundWindow(-1); open.Set(); } return; }
        StartApp("");
    }

    private const int MaxStarts = 3; private int _starts;
    /// <summary>Keeps the app running without a window. A copy that keeps ending before it has ever answered is not started for ever, and none is started while the app's
    /// exit test watches the machine without it.</summary>
    private void StartResident()
    {
        if (AppRuns() || _starts >= MaxStarts || AppExe() is not { } exe) return;
        if (Mazesta.Diagnostics.ExitWatch.Load(_exitFile) is { Status: Mazesta.Diagnostics.ExitStatus.Pending } o && Mazesta.Diagnostics.ExitWatch.Alive(o.WatcherPid)) return;
        _starts++;
        try { Process.Start(new ProcessStartInfo(exe, AppArgs.Background) { UseShellExecute = true, WorkingDirectory = AppContext.BaseDirectory })?.Dispose(); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { }   // the tray reads by itself
    }

    private static string? AppExe() => new[] { "Mazesta.exe", "Mazesta-Admin.exe" }.Select(n => Path.Combine(AppContext.BaseDirectory, n)).FirstOrDefault(File.Exists);

    private void StartApp(string arguments)
    {
        if (AppExe() is not { } exe) { _icon.ShowBalloonTip(8000, TrayText.Title, TrayText.NoApp, ToolTipIcon.Error); return; }
        try { Process.Start(new ProcessStartInfo(exe, arguments) { UseShellExecute = true, WorkingDirectory = AppContext.BaseDirectory })?.Dispose(); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { _icon.ShowBalloonTip(8000, TrayText.Title, e.Message, ToolTipIcon.Error); }
    }

    private void OpenTool(string tool, List<string> files)
    {
        if (tool == ShellFiles.Convert) { Shell.ConvertForm.Open(files); return; }
        Form f = tool == ShellFiles.Lock ? new Shell.LockForm(files) : tool == ShellFiles.Resize ? new Shell.ResizeForm(files) : new Shell.RenameForm(files, _renameLog); f.FormClosed += (_, _) => f.Dispose(); f.Show(); Popup.Front(f);
    }

    private WheelItem SearchItem(string[] files) => new("\uE721", TrayText.WheelSearch, () => { if (_files?.On == true) _files.OpenQuick(files); else Notify(TrayText.SearchIsOff); });
    private IReadOnlyList<WheelItem> ToolWheel() =>
    [
        SearchItem([]), new("\uE9D2", TrayText.WheelOverlay, ToggleOverlay), new("\uE767", TrayText.WheelMixer, ShowMixer), new("\uEF3C", TrayText.WheelColor, () => _colors.Pick()),
        new("\uEDA2", TrayText.WheelSpace, ShowSpace), new("\uE7E8", TrayText.WheelPower, Menu: _power.Alone), new("\uE9CA", TrayText.WheelFans, Menu: _fans.Alone), new("\uE7F4", TrayText.WheelGpu, Menu: _gpu.Alone),
    ];

    /// <summary>The round menu while files are chosen in Explorer: only what can be done with them, what the right-click menu offers included, and the tools one step away.</summary>
    private IReadOnlyList<WheelItem> FileWheel(string[] files)
    {
        var all = files.ToList(); var items = new List<WheelItem>(); string? one = files.Length == 1 ? files[0] : null; string name = one is null ? "" : Path.GetFileName(one) is { Length: > 0 } n ? n : one;
        if (files.Any(ConvertFiles.Takes))
        {
            WheelItem To(string glyph, string to) => new(glyph, to, () => Shell.ConvertForm.Open(files, to));
            items.Add(new("\uE8AB", TrayText.WheelConvert, Row: [To("\uE91B", "JPG"), To("\uE8B9", "PNG"), To("\uEA90", "PDF"), new("\uE740", TrayText.WheelSize, () => Shell.ConvertForm.Open(files, smaller: true)), new("\uE712", TrayText.WheelMore, () => Shell.ConvertForm.Open(files))]));
        }
        if (files.Where(f => Path.GetExtension(f).ToLowerInvariant() is ".jpg" or ".jpeg" or ".png" or ".bmp" or ".gif" or ".tif" or ".tiff").ToList() is { Count: > 0 } pictures) items.Add(new("\uE73F", TrayText.WheelResize, () => OpenTool(ShellFiles.Resize, pictures)));
        if (files.All(File.Exists)) items.Add(new("\uE8AC", TrayText.WheelRename, () => OpenTool(ShellFiles.Rename, all)));
        items.Add(new(Theme.Lock, TrayText.WheelLock, () => OpenTool(ShellFiles.Lock, all)));
        // the app does these two; it takes one path, and this tray is elevated, so no question of Windows comes in between: asked here
        if (one is not null)
        {
            void Ask(string title, string text, string yes, string argument) { if (Popup.Ask(null, "\uE83D", title, text, yes, TrayText.PowerNo)) StartApp($"{argument} \"{(one.EndsWith('\\') ? one + '\\' : one)}\""); }
            items.Add(new("\uE83D", TrayText.WheelAntivirus, () => Ask(TrayText.WheelAntivirus, TrayText.AskAntivirus(name), TrayText.WheelAntivirusYes, "--av-exclude")));
            if (Path.GetExtension(one).ToLowerInvariant() is ".exe" or ".lnk" && File.Exists(one)) items.Add(new("\uE774", TrayText.WheelFirewall, () => Ask(TrayText.WheelFirewall, TrayText.AskFirewall(name), TrayText.WheelFirewallYes, "--fw-block"), Barred: true));
        }
        items.Add(SearchItem(files)); items.Add(new("\uE713", TrayText.WheelTools, Next: ToolWheel));
        return items;
    }

    /// <summary>The app's reading, so there is one reader of the hardware and not two. When it has none to give (it could not be started, its sensors failed, the user paused it) the
    /// tray opens its own and keeps them: a new provider is polled twice (load and clocks are deltas, so its first poll reads zero). A read still stuck from before is a failed check.</summary>
    private HealthSample TakeSample()
    {
        if (!Monitor.TryEnter(_sensorLock)) throw new TimeoutException("the last sensor read has not returned");
        try
        {
            StartResident();
            if (AppRuns() || _starts is > 0 and < MaxStarts) { CloseSensors(); if (AskApp() is { } shared) { _starts = 0; return shared; } }
            bool fresh = _sensors is null;
            if (_sensors is null) { _sensors = LibreHardwareMonitorProvider.CreateDefault(new SystemClock(), NullLoggerFactory.Instance); _sensors.Start(); }
            var all = _sensors.Hardware.Select(n => n.Id).ToHashSet();
            if (fresh) { _sensors.Poll(new PollRequest(DateTimeOffset.UtcNow, all)); Thread.Sleep(1000); }
            var result = _sensors.Poll(new PollRequest(DateTimeOffset.UtcNow, all));
            return HealthSampler.From(_sensors.Hardware, result.Readings);
        }
        finally { Monitor.Exit(_sensorLock); }
    }

    /// <summary>Asks the app for a reading and waits for one taken after the asking; a minute covers an app that is only now starting.</summary>
    private static HealthSample? AskApp()
    {
        DateTimeOffset? asked = null;
        for (var waited = Stopwatch.StartNew(); waited.Elapsed < TimeSpan.FromSeconds(60); Thread.Sleep(250))
        {
            if (asked is { } t) { if (HealthShare.Read(DateTimeOffset.UtcNow - t) is { } sample) return sample; }
            else if (EventWaitHandle.TryOpenExisting(OverlaySignals.Sample, out var e)) using (e) { asked = DateTimeOffset.UtcNow; e.Set(); }
        }
        return null;
    }

    private void CloseSensors() { _sensors?.Dispose(); _sensors = null; }
    private static bool AppRuns() { if (!EventWaitHandle.TryOpenExisting(OverlaySignals.Toggle, out var e)) return false; e.Dispose(); return true; }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _power.Dispose(); _keys?.Dispose(); _files?.Dispose(); _mixerWait.Unregister(null); _mixerSignal.Dispose(); _mixer?.Dispose(); _spaceWait.Unregister(null); _spaceSignal.Dispose(); _space?.Dispose(); _shell.Dispose(); _wheel.Dispose(); _games.Dispose(); _convertWait.Unregister(null); _convertSignal.Dispose(); _colors.Dispose(); _ui.Dispose(); _auto.Dispose(); _rgb.Dispose(); _temps.Dispose(); _health.Dispose(); _ram.Dispose(); _residentAfter.Dispose(); _gpuAtStart.Dispose(); _summary?.Dispose(); lock (_sensorLock) CloseSensors(); _icon.Visible = false; _icon.Dispose(); }
        base.Dispose(disposing);
    }
}
