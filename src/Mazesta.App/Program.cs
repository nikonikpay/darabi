using System.Windows.Forms;
using Mazesta.Core.Tray; using Mazesta.Desktop.Composition; using Mazesta.Desktop.Localization; using Mazesta.Desktop.Services; using Mazesta.Monitoring; using Mazesta.Persistence; using Mazesta.Persistence.Updates;
using Microsoft.Extensions.DependencyInjection; using Microsoft.Extensions.Logging;
namespace Mazesta.App;

/// <summary>
/// The web edition's start-up. It composes the services from the app layer (Mazesta.Desktop's Bootstrapper) and shows one window:
/// a WebView2 showing the local web interface. Only one copy runs at a time (a single-instance mutex): two would drive the same hardware. A second
/// start (a double-click, or the tray's "open") brings the running window forward - or opens it again - instead of complaining.
/// Closing the window ends the process, unless the tray runs and the overlay is on screen or a fan profile is held: then it stays for that alone.
/// While the tray runs there is always one process without a window (<see cref="BackgroundArgument"/>), started by the tray or left behind by a closed
/// window: it has the sensors open and the drives found, and rests - it reads nothing until the window or the overlay is asked for, or the tray wants
/// a reading (<see cref="OverlaySignals.Sample"/>). So the hardware is opened once, and the window and the overlay come up at once.
/// </summary>
internal sealed class Program : ApplicationContext
{
    private static Mutex? s_single; private static bool s_first, s_released;
    /// <summary>Set by a second start; the running instance waits on it and shows its window.</summary>
    internal const string ActivateEventName = OverlaySignals.Activate;
    /// <summary>The first polls' hardware report (Data/logs/hardware-report.txt) and the log it goes to, for the diagnostics export.</summary>
    internal static HardwareDiagnosticsRecorder? Recorder { get; private set; }
    internal static RollingFileLoggerProvider? LogProvider { get; private set; }
    internal static UsageUploader? Uploader { get; private set; }
    internal static MessageInbox? Inbox { get; private set; }
    internal static AccessService? Access { get; private set; }
    /// <summary>The months-long record of temperatures, fans and drives; it listens from the start, so the resting copy records too.</summary>
    internal static TrendRecorder? Trend { get; private set; }
    /// <summary>Started by the update that has just put this release in place (the page says so once).</summary>
    private static bool JustUpdated { get; set; }
    internal static bool TakeJustUpdated() { bool b = JustUpdated; JustUpdated = false; return b; }
    // No settings file yet: the first start after installing (an update keeps Data, so it never counts). Cleared when the welcome is closed,
    // not when it is read: the page may load more than once before it is shown. A flash copy on a customer's PC never greets.
    internal static bool FirstRun { get; set; }
    /// <summary>Ends the app the way closing it from its window does (the update hands over to the new release this way).</summary>
    internal static void Shutdown() => Application.Exit();
    /// <summary>Set by the exit test: closing the window must really end the program, with no resting copy started after it.</summary>
    internal static bool FullExit { get; set; }

    private EventWaitHandle? _busy;
    private UsageUploader? _usageUploader; private EventWaitHandle? _activate, _toggle, _shown, _sample; private RegisteredWaitHandle? _sampleWait, _activateWait, _toggleWait;
    private ServiceProvider? _services;
    private AppPaths? _paths; private AppConfig? _config; private JsonStore<AppConfig>? _store; private bool _configCorrupt; private ILogger? _log;
    private MainWindow? _main; private OverlayService? _overlay; private UiDispatcher? _ui; private FanController? _fans; private GpuFanController? _gpuFan;
    private System.Windows.Forms.Timer? _ending; private readonly System.Windows.Forms.Timer _idle = new() { Interval = 15_000 }; private readonly long _started = Environment.TickCount64; private readonly Mazesta.Core.Health.RestedRead _asked = new(); private bool _again;
    /// <summary>The tray starts the app with no window, to have the sensors ready and to hold a fan profile (see <see cref="FanController"/>); it ends when the tray does.</summary>
    internal const string BackgroundArgument = "--background", InstallDriverArgument = "--install-driver";

    [STAThread]
    private static int Main(string[] args)
    {
        // One load of the tuner, in a process of its own (see ChildProcessGpuLoad): no window, no services, no single-instance check.
        if (args.Length == 7 && args[0] == Mazesta.Diagnostics.Gpu.Tuning.ChildProcessGpuLoad.Argument) return Mazesta.Diagnostics.Gpu.Tuning.ChildProcessGpuLoad.RunChild(args);
        // The render benchmark's run with AVX-512 off (it can only be switched off for a process of its own, see CpuRenderChild): no window, no services, no single-instance check.
        if (args.Length == 3 && args[0] == Mazesta.Diagnostics.Gpu.Benchmarks.CpuRenderChild.Argument) { using var speed = new Mazesta.Diagnostics.FullSpeed(); return Mazesta.Diagnostics.Gpu.Benchmarks.CpuRenderChild.Run(args); }
        Mazesta.Core.Overlay.OverlayCatalog.CcdOfCore = Mazesta.Diagnostics.Benchmarks.HostMetrics.CcdOfCore;   // the overlay's per-CCD clocks need the processor's cache layout, which only the app can read
        // Uninstall, started from Installed apps for a copy the setup installed: it has its own dialogs and needs none of the app's services.
        if (args.Length == 1 && args[0] == Uninstaller.Argument) { Application.EnableVisualStyles(); return Uninstaller.Run(); }
        // The setup (already elevated) asks for the driver to be checked and put in, as a part of installing or updating: no window, no services; exit 0 when PawnIO is in place.
        if (args.Length == 1 && args[0] == InstallDriverArgument)
            return Mazesta.Hardware.Lhm.PawnIoDriver.EnsureInstalled(true, Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance) is Mazesta.Hardware.Lhm.PawnIoInstallResult.AlreadyInstalled or Mazesta.Hardware.Lhm.PawnIoInstallResult.Installed ? 0 : 1;
        // One cycle of the RAM's load-and-let-go test in a process of its own, and the watcher of this program's own exit: no window, no services, no
        // sensors, and before the single-instance check, or they would only bring the running window forward.
        if (args.Length == 4 && args[0] == Mazesta.Diagnostics.Memory.MemoryCycleWorker.Argument) { using var speed = new Mazesta.Diagnostics.FullSpeed(); return Mazesta.Diagnostics.Memory.MemoryCycleWorker.Main(args); }
        if (args.Length == 2 && args[0] == Mazesta.Diagnostics.ExitWatch.Argument) return Mazesta.Diagnostics.ExitWatch.Watch(args[1], since => new Mazesta.Diagnostics.Whea.WheaErrorSource().Since(since).Count);
        // Explorer's right-click entries (block a program in the firewall, exclude a folder from the antivirus): one change, one box, no window of the app.
        if (ShieldCli.Is(args)) return ShieldCli.Run(args, ConfiguredLanguage());
        // A downloaded release, started by the running app to put itself in place: a small window that says so, no services; see AppUpdater.Apply.
        s_single = new Mutex(true, @"Global\Mazesta.Test.SingleInstance", out s_first);
        if (args.Length == 3 && args[0] == AppUpdater.ApplyArgument && int.TryParse(args[2], out int pid))
        {
            var (language, light) = Configured(AppPaths.Create(args[1])); Loc.SetLanguage(language);
            var done = UpdatingWindow.Show(light, Loc.Get("AppUpd_Installing"));
            AppUpdater.Apply(args[1], pid, () => { done(); if (s_first) s_single.ReleaseMutex(); s_single.Dispose(); s_released = true; });
            return 0;
        }
        JustUpdated = args.Contains(AppUpdater.UpdatedArgument);
        bool overlayOnly = args.Contains(OverlaySignals.Argument), background = args.Contains(BackgroundArgument);
        if (!s_first)
        {
            if (background) return 0;   // the tray's request for the fans is in a file the running app reads; nothing to bring forward
            // The app is running: ask it to come forward (or, from the tray, to show the overlay). Otherwise it is an old copy of the retired WPF
            // edition (same mutex), found by its title.
            if (overlayOnly) { if (EventWaitHandle.TryOpenExisting(OverlaySignals.Toggle, out var toggle)) using (toggle) toggle.Set(); }
            else if (EventWaitHandle.TryOpenExisting(ActivateEventName, out var running)) using (running) { AllowSetForegroundWindow(-1); running.Set(); }   // this process was just started by the user, so it may pass the foreground on
            else SingleInstance.ActivateExisting(Loc.Get("App_Title"));
            return 0;
        }
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        using var app = new Program(); s_app = app;
        Thread.CurrentThread.Priority = ThreadPriority.AboveNormal;   // the overlay is drawn here; it must keep up while other programs load every core
        try { app.Start(overlayOnly, background); Application.Run(app); }
        catch (Exception e) { app._log?.LogCritical(e, "The app could not start"); Fatal(e, app._paths); return 1; }
        finally { app.End(); }
        return 0;
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll")] private static extern bool SetProcessWorkingSetSize(IntPtr process, IntPtr min, IntPtr max);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool AllowSetForegroundWindow(int processId);

    private static Program? s_app;
    /// <summary>Whether closing the window now would leave the process running (the overlay or a fan profile, with the tray).</summary>
    internal static bool StaysWithoutWindow => s_app?.Needed() == true && TrayRunning();
    private static int s_fatal;
    /// <summary>A start that fails says so and leaves its reason in Data\logs (or the temp folder when Data cannot be written), never a silent exit: on
    /// older Windows 10 a closed app with no window was all a user saw. No box in an unattended self-test: nobody is there to close it.</summary>
    private static void Fatal(Exception e, AppPaths? paths)
    {
        if (Interlocked.Exchange(ref s_fatal, 1) == 1) return;
        LogProvider?.Flush();
        string file = "";
        foreach (string? dir in new[] { paths?.LogsDir, Path.GetTempPath() })
        {
            if (dir is null) continue;
            try { Directory.CreateDirectory(dir); file = Path.Combine(dir, "startup-error.txt");
                  File.WriteAllText(file, $"{DateTime.Now:O}\nMazesta {System.Reflection.Assembly.GetExecutingAssembly().GetName().Version} on {Environment.OSVersion.VersionString}\n\n{e}\n"); break; }
            catch (Exception w) when (w is IOException or UnauthorizedAccessException) { file = ""; }
        }
        if (SelfTest.Requested() is not null) return;
        try { Loc.SetLanguage(ConfiguredLanguage()); MessageBox.Show(Loc.Format("App_StartFailed", file, e.Message), "Mazesta", MessageBoxButtons.OK, MessageBoxIcon.Error, MessageBoxDefaultButton.Button1, Loc.IsRtl ? MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign : 0); }
        catch (Exception m) when (m is InvalidOperationException or System.ComponentModel.Win32Exception) { }
    }

    /// <summary>The language the user chose, read from the config file alone, with the theme (no store, no services): the right-click actions speak it. Persian when nothing says otherwise.</summary>
    private static string ConfiguredLanguage() => Configured(DetectPaths(out _)).Language;
    private static (string Language, bool Light) Configured(AppPaths paths)
    {
        try
        {
            string file = Path.Combine(paths.ConfigDir, "appconfig.json");
            if (File.Exists(file)) { using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(file)); return (doc.RootElement.TryGetProperty("language", out var l) && l.GetString() is { Length: > 0 } code ? code : "fa", doc.RootElement.TryGetProperty("appLight", out var a) && a.ValueKind == System.Text.Json.JsonValueKind.True); }
        }
        catch (Exception e) when (e is IOException or System.Text.Json.JsonException or UnauthorizedAccessException) { }
        return ("fa", false);
    }
    /// <summary>A copy with <c>flash.json</c> beside it runs from a flash drive on a customer's PC: it takes the installed copy's Data (found through ClientData) and the shop's key from that file, which is never written into the customer's files.</summary>
    internal static AppPaths DetectPaths(out string key)
    {
        key = "";
        string exeDir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar), file = Path.Combine(exeDir, AppPaths.FlashFile);
        if (!File.Exists(file)) return AppPaths.Detect();
        try { using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(file)); if (doc.RootElement.TryGetProperty("siteKey", out var k) && k.GetString() is { } s) key = s.Trim(); }
        catch (Exception e) when (e is IOException or System.Text.Json.JsonException or UnauthorizedAccessException) { }
        // The installed copy keeps each user's Data in the profile (%LocalAppData%\Mazesta Test\Data); a copy installed by an earlier setup kept it beside its exe.
        string? data = ClientData.FindExisting();
        return AppPaths.CreateFlash(exeDir, data);
    }

    /// <summary>A key typed or paired in the flash copy is kept in its <c>flash.json</c> on the drive (the file the key is read from at start), so it is still there next time; never in the customer's Data.</summary>
    private static string s_flashKey = "";
    private static void KeepFlashKey(AppPaths _, string key)
    {
        if (key == s_flashKey || (key.Length > 0 && !SiteClient.IsKey(key))) return;
        try { File.WriteAllText(Path.Combine(AppContext.BaseDirectory, AppPaths.FlashFile), System.Text.Json.JsonSerializer.Serialize(new { siteKey = key })); s_flashKey = key; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private Action? _startOnline; private Action<bool>? _recordStart;
    private void Start(bool overlayOnly, bool background)
    {
        // The UI thread's message-loop context, set now so the dispatcher can post to it from the start (before any window exists).
        var context = new WindowsFormsSynchronizationContext(); SynchronizationContext.SetSynchronizationContext(context);
        _ui = new UiDispatcher(context, Environment.CurrentManagedThreadId); UiDispatcher.Current = _ui;
        var paths = DetectPaths(out string flashKey); s_flashKey = flashKey; paths.EnsureDirectories(); _paths = paths;
        var logProvider = new RollingFileLoggerProvider(paths.LogsDir, "mazesta-web", keepFiles: 14); LogProvider = logProvider;
        var lf = LoggerFactory.Create(b => { b.SetMinimumLevel(LogLevel.Information); b.AddProvider(logProvider); });
        var log = lf.CreateLogger("Web"); _log = log;
        Application.ThreadException += (_, a) => log.LogError(a.Exception, "UI thread exception");
        UiDispatcher.Unhandled += e => log.LogError(e, "Dispatcher exception");
        TaskScheduler.UnobservedTaskException += (_, a) => { log.LogError(a.Exception, "Unobserved task exception"); a.SetObserved(); };
        AppDomain.CurrentDomain.UnhandledException += (_, a) => { log.LogCritical(a.ExceptionObject as Exception, "Unhandled exception"); LogProvider?.Flush(); if (a.IsTerminating && a.ExceptionObject is Exception x) Fatal(x, paths); };
        var store = new JsonStore<AppConfig>(paths.ConfigFile, new SchemaMigrator(AppConfig.Migrations), AppConfig.CurrentSchemaVersion, log); _store = store;
        if (paths.Flash) store.ForDisk = c => { var copy = System.Text.Json.JsonSerializer.Deserialize<AppConfig>(System.Text.Json.JsonSerializer.Serialize(c, JsonStore<AppConfig>.Options), JsonStore<AppConfig>.Options)!; copy.SiteKey = ""; KeepFlashKey(paths, c.SiteKey); return copy; };
        var load = store.Load(); var config = load.Value; if (paths.Flash && flashKey.Length > 0) config.SiteKey = flashKey; _config = config; _configCorrupt = load.Outcome == LoadOutcome.Corrupt; FirstRun = load.Outcome == LoadOutcome.Defaulted && !paths.Flash;
        if (load.Outcome == LoadOutcome.Migrated) WebBridge.SignalTray(Mazesta.Core.Tray.FileSearchSignals.Settings);   // the tray may have read its shortcuts before they were moved
        if (!paths.Flash && SetupChoice.Apply(config, AppContext.BaseDirectory)) store.Save(config);   // the language picked in the setup, once for each install
        if (paths.Portable && FirstRun) config.TrayWithApp = false;   // the tray keeps a resting copy, which would hold the drive after the window is closed; the settings page turns it on
        Loc.SetLanguage(config.Language);
        Mazesta.Hardware.Lhm.LibreHardwareMonitorProvider.OpenSlowPartsLater = overlayOnly;
        _services = Bootstrapper.Build(paths, config, store, lf);
        string version = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "";
        log.LogInformation("Mazesta Web {Version} on {Os}, {Machine}{Mode}", version, Environment.OSVersion.VersionString, Environment.MachineName, overlayOnly ? " (overlay only, started by the tray)" : background ? " (in the background, started by the tray)" : "");
        if (FontSmoothing.IsOff()) log.LogWarning("Windows font smoothing is off: the page's text is drawn without anti-aliasing and looks rough");
        var engine = _services.GetRequiredService<PollingEngine>();
        Recorder = new HardwareDiagnosticsRecorder(engine, paths.LogsDir, $"Mazesta Web {version}", lf.CreateLogger("Hardware"));

        _overlay = _services.GetRequiredService<OverlayService>();
        if (!_overlay.RegisterHotkey()) log.LogInformation("The overlay shortcut {Hotkey} is held by another program (the tray, when it runs, passes it on)", _overlay.HotkeyText);
        _shown = new EventWaitHandle(false, EventResetMode.ManualReset, OverlaySignals.Shown);
        _overlay.VisibilityChanged += OnOverlayVisibility;
        _toggle = new EventWaitHandle(false, EventResetMode.AutoReset, OverlaySignals.Toggle);
        _toggleWait = ThreadPool.RegisterWaitForSingleObject(_toggle, (_, _) => _ui.BeginInvoke(ToggleFromTray), null, Timeout.Infinite, false);
        _overlay.Saved += () => _store!.Save(config);
        _overlay.PlaceChanged += () => _store!.Save(config);

        // What the app does is kept in the usage log; with the setting on (the default) it is sent, anonymously, a few minutes after start and every ten minutes (see UsageUploader).
        var usage = _services.GetRequiredService<UsageRecorder>();
        // A start with no window is not the user starting the app: that is recorded when a window opens.
        _recordStart = overlay => usage.Record("app.start", new System.Text.Json.Nodes.JsonObject { ["version"] = version, ["edition"] = WebBridge.Staff ? "company" : "users", ["language"] = config.Language, ["overlayOnly"] = overlay });
        if (overlayOnly) _recordStart(true);
        // Without a window the app talks to no site: the uploader and the inbox (and their timers) start with the window, if it ever opens.
        _startOnline = () => { _startOnline = null; _usageUploader = Uploader = new UsageUploader(usage.Log, config, AppUpdater.Get(paths, log).Site, _services.GetRequiredService<InventoryCache>(), version, WebBridge.Staff, log, new LogShipper(paths.LogsDir, paths.ConfigDir),
                _services.GetRequiredService<CheckupService>(), _services.GetRequiredService<HardwareDetailsCache>());
            Inbox = new MessageInbox(paths.ConfigDir, usage.Log, config, AppUpdater.Get(paths, log).Site, log);
            Access = new AccessService(paths.ConfigDir, usage.Log, config, AppUpdater.Get(paths, log).Site, log); };
        _fans = FanController.Start(engine, paths, log); _fans.Changed += () => _ui?.BeginInvoke(Settle);
        _gpuFan = GpuFanController.Start(engine, _services.GetRequiredService<Mazesta.Core.Tuning.IGpuTuningProvider>(), paths, log); _gpuFan.Changed += () => _ui?.BeginInvoke(Settle);
        if (overlayOnly) ShowOverlayWhenReady(); else if (!background) ShowMain();
        _idle.Tick += (_, _) => Settle(); _idle.Start();
        _activate = new EventWaitHandle(false, EventResetMode.AutoReset, ActivateEventName);
        _activateWait = ThreadPool.RegisterWaitForSingleObject(_activate, (_, _) => _ui.BeginInvoke(ShowMain), null, Timeout.Infinite, false);
        // The tray reads the temperatures from here while the app runs, instead of opening the hardware a second time (see HealthShare).
        var shared = DateTimeOffset.MinValue;
        _sample = new EventWaitHandle(false, EventResetMode.AutoReset, OverlaySignals.Sample);
        _sampleWait = ThreadPool.RegisterWaitForSingleObject(_sample, (_, _) => _ui.BeginInvoke(() => { _asked.Ask(); engine.RearmStorageNodes(); if (_main is null) engine.Resume(); }), null, Timeout.Infinite, false);
        engine.SnapshotPublished += s =>
        {
            if (_asked.Waiting)
            {
                var cpus = engine.Hardware.Where(n => n.Kind == Mazesta.Core.Hardware.HardwareKind.Cpu).Select(n => n.Id).ToHashSet();
                if (!_asked.Take(s.Readings.Where(r => cpus.Contains(r.Id.Hardware)).Select(r => r.Timestamp).DefaultIfEmpty(s.Timestamp).Max())) return;
                _ui.BeginInvoke(Settle);
            }
            else if (s.Timestamp - shared < TimeSpan.FromSeconds(5)) return;
            shared = s.Timestamp;
            try { HealthShare.Publish(Mazesta.Core.Health.HealthSampler.From(engine.Hardware, s.Readings)); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } };
        Trend = new TrendRecorder(engine, paths, log);
        engine.Start();
        if (SelfTest.Requested() is { } selfTest) SelfTest.Run(selfTest, _services, paths, _ui, log);
        if (!overlayOnly && config.TrayWithApp) StartTray(log);
        if (!overlayOnly) RegisterTrayAtLogon(log);
        if (!overlayOnly) StartWallpaper(paths, log);
    }

    /// <summary>The users' edition starts the tray with Windows from its first run (the owner's choice: on by default); the settings page turns it off, and
    /// that is never undone here. A portable copy, one run from a removable drive and the company's edition are not registered: its path would not outlive the drive.</summary>
    private void RegisterTrayAtLogon(ILogger log)
    {
        if (WebBridge.Staff || _paths!.Portable || _config!.TrayLogonDecided) return;
        try
        {
            if (new DriveInfo(Path.GetPathRoot(AppContext.BaseDirectory)!).DriveType != DriveType.Fixed) return;
            var tray = _services!.GetRequiredService<ITrayController>();
            if (!tray.Query().Registered && tray.Enable() is { } failure) { log.LogInformation("The tray was not set to start with Windows: {Message}", failure); return; }   // asked again at the next start
            _config.TrayLogonDecided = true; _store!.Save(_config);
        }
        catch (Exception e) when (e is IOException or ArgumentException or InvalidOperationException) { log.LogInformation("The tray was not set to start with Windows: {Message}", e.Message); }
    }

    /// <summary>The tray monitor runs whenever the app does (unless the user turned it off); one already running is left alone.</summary>
    private static void StartTray(ILogger log)
    {
        try
        {
            string exe = Path.Combine(AppContext.BaseDirectory, OverlaySignals.TrayProcess + ".exe");
            if (!File.Exists(exe) || TrayRunning()) return;
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = AppContext.BaseDirectory })?.Dispose();
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or IOException) { log.LogInformation("The tray was not started: {Message}", e.Message); }
    }

    /// <summary>The window, brought forward if it is open, or made again (it was closed while the overlay kept the app alive).</summary>
    private void ShowMain()
    {
        if (_main is not null) { _main.BringForward(); return; }
        _recordStart?.Invoke(false); _startOnline?.Invoke();
        _services!.GetRequiredService<PollingEngine>().Resume();
        var window = new MainWindow(_services!, _paths!, _config!, _store!, _configCorrupt, _log!, _ui!);
        _configCorrupt = false;   // said once
        WindowPlacementRestore.Apply(window, _config!.MainWindow);
        window.FormClosed += (_, e) => OnMainClosed(window, e.CloseReason);
        _main = window; UiDispatcher.Owner = window; window.Show(); window.BringForward();   // a resting process is not in front by itself
    }

    private void OnMainClosed(MainWindow window, CloseReason why)
    {
        if (_main != window) return;
        _main = null; UiDispatcher.Owner = null;
        foreach (var w in Application.OpenForms.OfType<ChartWindow>().ToList()) w.Close();   // pop-out charts go with it
        window.Dispose();
        CancelLoads();   // the window is where a run is watched and stopped: without it a test or benchmark would go on unseen
        if (Needed() && TrayRunning()) { _log?.LogInformation("Main window closed; the app stays while the tray runs ({What})", _overlay?.IsVisible == true ? "overlay" : "fan profile"); return; }
        // Everything the window started ends with this process; a fresh one takes its place and rests, so the next opening is quick again.
        _log?.LogInformation("Main window closed ({Why})", why);
        bool again = why == CloseReason.UserClosing && !FullExit;
        if (Loading && why is CloseReason.UserClosing or CloseReason.TaskManagerClosing) EndAfterLoads(again);
        else { _again = again && CanRest(); ExitThread(); }
    }

    /// <summary>A cancelled test can take half a minute to stop (it checks and frees its memory). The app goes on answering meanwhile, so opening it
    /// again brings a window that shows the run; blocked at the exit it would hold the single instance and a new start would do nothing.</summary>
    private void EndAfterLoads(bool again)
    {
        var waited = System.Diagnostics.Stopwatch.StartNew();
        _ending = new System.Windows.Forms.Timer { Interval = 200 };
        _ending.Tick += (_, _) =>
        {
            if (_main is null && Loading && waited.Elapsed < TimeSpan.FromSeconds(45)) return;
            _ending?.Dispose(); _ending = null;
            if (_main is null) { _again = again && CanRest(); ExitThread(); }
        };
        _ending.Start();
    }

    private void OnOverlayVisibility(bool visible)
    {
        if (visible) _shown?.Set(); else _shown?.Reset();
        _ui?.BeginInvoke(Settle);
    }

    /// <summary>What needs live readings with no window: the overlay on screen, or fans held by a profile.</summary>
    private bool Needed() => _overlay?.IsVisible == true || _fans?.Active == true || _gpuFan?.Active == true;
    /// <summary>A copy on a flash drive never stays on a customer's PC, and an unattended self-test ends as it always did.</summary>
    private bool CanRest() => TrayRunning() && _paths?.Flash != true && SelfTest.Requested() is null;

    /// <summary>With no window: reads on while something needs it, rests while only the tray runs, and ends when the tray has gone (looked at every few seconds) or the sensors
    /// have failed (the tray then reads by itself). The first minute is left alone: the drives and memory are still joining, and the first polls go to the hardware report.</summary>
    private void Settle()
    {
        if (_main is not null || _ending is not null || _services is null || SelfTest.Requested() is not null) return;
        var engine = _services.GetRequiredService<PollingEngine>();
        if (Needed() && TrayRunning()) { engine.Resume(); return; }
        if (Environment.TickCount64 - _started < 60_000 && TrayRunning()) return;
        if (!CanRest() || engine.State == EngineState.Failed) { _log?.LogInformation("Nothing needs the app without its window; ending"); ExitThread(); return; }
        if (engine.State != EngineState.Running || _asked.Waiting) return;
        engine.Pause(); GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        SetProcessWorkingSetSize(System.Diagnostics.Process.GetCurrentProcess().Handle, -1, -1);   // what a resting copy does not touch is Windows' to use
    }

    private void ToggleFromTray()
    {
        if (_overlay is null) return;
        if (_overlay.IsVisible) _overlay.SetVisible(false); else ShowOverlayWhenReady();
    }

    /// <summary>The overlay needs the hardware list; right after start-up the first scan takes a few seconds, so it is shown when that is in.</summary>
    private void ShowOverlayWhenReady()
    {
        var engine = _services!.GetRequiredService<PollingEngine>();
        if (engine.Hardware.Count > 0) { ShowOverlay(); return; }
        var timer = new System.Windows.Forms.Timer { Interval = 100 };
        int waited = 0;
        timer.Tick += (_, _) =>
        {
            if (engine.Hardware.Count > 0) { timer.Dispose(); ShowOverlay(); }
            else if (++waited > 1200) { timer.Dispose(); _log?.LogWarning("The overlay was asked for, but no hardware was read in two minutes"); if (_main is null) ExitThread(); }
        };
        timer.Start();
    }

    /// <summary>Logs how long the process had run when the overlay came up: a slow start on a user's PC is then told apart from a slow launch.</summary>
    private void ShowOverlay()
    {
        _overlay!.SetVisible(true);
        using var me = System.Diagnostics.Process.GetCurrentProcess();
        _log?.LogInformation("Overlay shown, {Seconds:F1} s after the app started", (DateTime.Now - me.StartTime).TotalSeconds);
    }

    private static bool TrayRunning() => OverlaySignals.TrayIsRunning();

    /// <summary>The live wallpaper, if it is on, is put back (an update or a restart of the tray ended it); and it is told while the machine is taken.</summary>
    private void StartWallpaper(AppPaths paths, ILogger log)
    {
        var gate = _services!.GetRequiredService<Mazesta.Diagnostics.WorkloadGate>();
        try
        {
            _busy = new EventWaitHandle(false, EventResetMode.ManualReset, Mazesta.Core.Wallpaper.WallpaperSignals.Busy);
            gate.Changed += holder => { if (holder is null) _busy?.Reset(); else _busy?.Set(); };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or WaitHandleCannotBeOpenedException) { log.LogWarning(e, "The busy signal for the wallpaper is not available"); }
        if (paths.Flash) return;
        var settings = WallpaperStore.Load(paths);
        if (settings.Enabled && !WallpaperControl.Running()) WallpaperControl.Apply(paths, settings, log);
    }

    private Mazesta.Diagnostics.TestEngine? Tests => _services?.GetService<Mazesta.Diagnostics.TestEngine>();
    private Mazesta.Diagnostics.Benchmarks.BenchmarkRunner? Benchmarks => _services?.GetService<Mazesta.Diagnostics.Benchmarks.BenchmarkRunner>();
    private bool Loading => Tests?.State == Mazesta.Diagnostics.TestEngineState.Running || Benchmarks?.IsBusy == true;

    private void CancelLoads()
    {
        if (!Loading) return;
        _log?.LogInformation("A test or benchmark is running; it is cancelled");
        Tests?.RequestCancel(); Benchmarks?.Cancel();
    }

    /// <summary>A test or benchmark still running when the program ends is cancelled and waited for: it frees its memory and writes its checkpoint first.</summary>
    private void StopLoads()
    {
        CancelLoads();
        var waited = System.Diagnostics.Stopwatch.StartNew();
        while (Loading && waited.Elapsed < TimeSpan.FromSeconds(45)) Thread.Sleep(50);
        if (Loading) _log?.LogWarning("A test or benchmark had not stopped after 45 seconds; ending all the same");
    }

    private void End()
    {
        _idle.Dispose(); _ending?.Dispose(); _sampleWait?.Unregister(null); _sample?.Dispose();
        _activateWait?.Unregister(null); _activate?.Dispose();
        _toggleWait?.Unregister(null); _toggle?.Dispose(); _shown?.Dispose(); _busy?.Reset(); _busy?.Dispose();
        if (_config is not null) _store?.Save(_config);   // the overlay's last state, when the app ended from the tray with no window to save it
        _usageUploader?.SendAsync().Wait(TimeSpan.FromSeconds(4)); _usageUploader?.Dispose(); Inbox?.Dispose(); Trend?.Dispose();   // what is left is sent on the way out, if the site answers quickly
        StopLoads();   // before anything a running test reads or writes is taken away under it
        _fans?.Dispose(); _gpuFan?.Dispose(); Recorder?.Dispose();
        if (_services is not null) { _services.GetRequiredService<PollingEngine>().Dispose(); _services.Dispose(); }
        LogProvider?.Dispose();
        if (s_first && !s_released) s_single?.ReleaseMutex();
        if (!_again) return;
        s_single?.Dispose();   // the next process counts as the first only once this handle is gone
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!, BackgroundArgument) { UseShellExecute = true, WorkingDirectory = AppContext.BaseDirectory })?.Dispose(); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { }   // the tray starts it at its next check
    }
}
