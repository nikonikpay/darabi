using System.Drawing; using System.IO; using System.Runtime.InteropServices; using System.Windows.Forms;
using Mazesta.Desktop.Composition; using Mazesta.Persistence; using Microsoft.Extensions.Logging; using Microsoft.Web.WebView2.Core; using Microsoft.Web.WebView2.WinForms;
namespace Mazesta.App;

/// <summary>
/// The one window of the web edition: a dark-titled frame around a WebView2. The page comes only from the local wwwroot folder, mapped to a
/// private host name; every other navigation, new window, download and permission is refused, so the page can do nothing the bridge does not
/// offer. The browser profile lives in the portable Data folder. With the "software" render mode the browser draws without the GPU.
/// </summary>
public sealed class MainWindow : Form
{
    public const string Host = "mazesta.app";
    private readonly WebView2 _view = new() { Dock = DockStyle.Fill, Visible = false };
    private readonly IServiceProvider _services; private readonly AppPaths _paths; private readonly AppConfig _config; private readonly JsonStore<AppConfig> _store;
    private readonly bool _configCorrupt; private readonly ILogger _log;
    private WebBridge? _bridge; private readonly LoadingPanel _loading;
    private FormWindowState _lastState = FormWindowState.Normal;

    /// <summary>The UI thread, for the bridge and the engines' events.</summary>
    public UiDispatcher Dispatcher { get; }
    /// <summary>The browser environment, shared with the chart windows (one browser process for all of them).</summary>
    public CoreWebView2Environment? WebEnvironment { get; private set; }

    public MainWindow(IServiceProvider services, AppPaths paths, AppConfig config, JsonStore<AppConfig> store, bool configCorrupt, ILogger log, UiDispatcher dispatcher)
    {
        _services = services; _paths = paths; _config = config; _store = store; _configCorrupt = configCorrupt; _log = log; Dispatcher = dispatcher;
        Text = "Mazesta"; BackColor = _view.DefaultBackgroundColor = LoadingPanel.Ink(config.AppLight); _loading = new LoadingPanel(config.AppLight, Desktop.Localization.Loc.Get("Web_Boot_Window")); StartPosition = FormStartPosition.CenterScreen;
        // Sized here in device-independent pixels at the screen's scale (no automatic scaling later, so a restored placement is not scaled twice).
        AutoScaleMode = AutoScaleMode.None; float k = DeviceDpi / 96f;
        var room = Screen.PrimaryScreen?.WorkingArea.Size ?? new Size(int.MaxValue, int.MaxValue);   // 1560 is wider than a laptop's screen at a high scale
        Size = new Size(Math.Min((int)(1560 * k), room.Width), Math.Min((int)(860 * k), room.Height)); MinimumSize = new Size((int)(1024 * k), (int)(640 * k));
        Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!);
        // Until the page has drawn, a native loading panel: starting the browser on an older machine takes seconds, and a blank window looks hung.
        Controls.Add(_view); Controls.Add(_loading);
        Load += async (_, _) => await StartAsync();
        Resize += (_, _) => { if (WindowState != _lastState) { _lastState = WindowState; _bridge?.SetVisible(WindowState != FormWindowState.Minimized); } };
        FormClosing += (_, _) => OnClosing();
    }

    /// <summary>Whether the window is the one in front and not minimised (a notification is then shown on the page instead).</summary>
    public bool InFront => ActiveForm == this && WindowState != FormWindowState.Minimized;

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int on = _config.AppLight ? 0 : 1; _ = DwmSetWindowAttribute(Handle, 20, ref on, sizeof(int));   // DWMWA_USE_IMMERSIVE_DARK_MODE: the frame matches the page
    }

    /// <summary>The oldest WebView2 runtime the window's calls work on (settings 4 and DownloadStarting came with 92); an older one threw NotImplementedException
    /// past the old catch and left the window on its loading panel for good. Windows 10 without updates still has such runtimes.</summary>
    private const string MinRuntime = "92.0.902.49";

    private async Task StartAsync()
    {
        string? runtime = null;
        // Out of Load first: a window closed before its Load has ended never raises FormClosed, so the app went on with no window, holding the
        // single-instance lock, and every later start only "activated" it - the app seemed not to open at all until the next restart.
        await Task.Yield();
        try
        {
            if (!RuntimeReady() && BundledRuntime() is { } installer) await InstallRuntimeAsync(installer);
            runtime = CoreWebView2Environment.GetAvailableBrowserVersionString();   // throws WebView2RuntimeNotFoundException when there is none
            if (runtime is null) throw new WebView2RuntimeNotFoundException();
            if (CoreWebView2Environment.CompareBrowserVersions(runtime, MinRuntime) < 0) { _log.LogError("WebView2 {Version} is older than {Min}", runtime, MinRuntime); OfferRuntime(Desktop.Localization.Loc.Format("Web_OldRuntime", runtime)); return; }
            string args = _config.RenderMode == "software" ? "--disable-gpu --disable-gpu-compositing" : "";
            // For checking the pages in the real app (elevated, real sensors): DevTools on a local port, only when the variable is set.
            if (int.TryParse(Environment.GetEnvironmentVariable("MAZESTA_DEVTOOLS_PORT"), out int port) && port is > 1024 and < 65536)
                args = $"{args} --remote-debugging-port={port} --remote-allow-origins=http://127.0.0.1:{port}".Trim();
            var options = new CoreWebView2EnvironmentOptions { AdditionalBrowserArguments = args };
            var env = await CoreWebView2Environment.CreateAsync(userDataFolder: Path.Combine(_paths.CacheDir, "web-browser"), options: options);
            WebEnvironment = env;
            await _view.EnsureCoreWebView2Async(env);
            var core = _view.CoreWebView2;
            var s = core.Settings;
            s.AreDefaultContextMenusEnabled = false; s.IsStatusBarEnabled = false; s.AreBrowserAcceleratorKeysEnabled = false; s.IsPasswordAutosaveEnabled = false; s.IsGeneralAutofillEnabled = false;
#if !DEBUG
            s.AreDevToolsEnabled = false;
#endif
            string root = Path.Combine(AppContext.BaseDirectory, "wwwroot");
            core.SetVirtualHostNameToFolderMapping(Host, root, CoreWebView2HostResourceAccessKind.DenyCors);
            core.NavigationStarting += (_, a) => { if (!a.Uri.StartsWith($"https://{Host}/", StringComparison.OrdinalIgnoreCase)) a.Cancel = true; };
            core.NewWindowRequested += (_, a) => a.Handled = true;
            core.DownloadStarting += (_, a) => a.Cancel = true;
            // Only the hands-on checks page asks for anything, and only for the microphone (its level meter) and the camera (its live picture); every other request is refused.
            core.PermissionRequested += (_, a) => a.State = a.PermissionKind is CoreWebView2PermissionKind.Microphone or CoreWebView2PermissionKind.Camera && a.Uri.StartsWith($"https://{Host}/", StringComparison.OrdinalIgnoreCase)
                ? CoreWebView2PermissionState.Allow : CoreWebView2PermissionState.Deny;
            // The dead-pixel check puts one element in full screen: the window follows, so the colour covers the whole display.
            FormWindowState? before = null; FormBorderStyle style = FormBorderStyle;
            core.ContainsFullScreenElementChanged += (_, _) =>
            {
                if (core.ContainsFullScreenElement) { before = WindowState; style = FormBorderStyle; FormBorderStyle = FormBorderStyle.None; WindowState = FormWindowState.Normal; WindowState = FormWindowState.Maximized; }
                else { FormBorderStyle = style; WindowState = before ?? FormWindowState.Normal; }
            };
            // The page shows its own loading card from its first paint, so the native one goes as soon as the page has drawn.
            core.DOMContentLoaded += (_, _) => { _view.Visible = true; _loading.Stop(); _loading.Visible = false; };
            // A graphics-driver reset takes the page's own GPU process down with it (a white or frozen page): the page is loaded again and the bridge, which lives in this process, answers it afresh.
            core.ProcessFailed += (_, a) =>
            {
                if (a.ProcessFailedKind is not (CoreWebView2ProcessFailedKind.GpuProcessExited or CoreWebView2ProcessFailedKind.RenderProcessExited or CoreWebView2ProcessFailedKind.RenderProcessUnresponsive)) return;
                _log.LogWarning("WebView2 process failed ({Kind}); the page is reloaded", a.ProcessFailedKind);
                core.Reload();
            };
            _bridge = new WebBridge(core, _services, _paths, _config, _store, _configCorrupt, this, _log);
            // The theme is the page's own (its browser storage): the one picked in the installer is put there before its first paint, once for each install.
            if (_config.SetupTheme is "light" or "dark")
                await core.AddScriptToExecuteOnDocumentCreatedAsync($"try {{ const s = {System.Text.Json.JsonSerializer.Serialize(_config.SetupStamp)}; if (localStorage.getItem('mazesta.setup') !== s) {{ localStorage.setItem('mazesta.theme', '{_config.SetupTheme}'); localStorage.setItem('mazesta.setup', s); }} }} catch {{ }}");
            core.Navigate($"https://{Host}/index.html");
        }
        catch (Exception e)
        {
            // Anything else here also ends with a message: an uncaught one left the loading panel turning forever, which looked like the app not opening.
            _log.LogError(e, "WebView2 could not start (runtime {Version})", runtime ?? "none");
            OfferRuntime((e is NotImplementedException && runtime is not null ? Desktop.Localization.Loc.Format("Web_OldRuntime", runtime) : Desktop.Localization.Loc.Get("Web_NoRuntime")) + "\n\n" + e.Message);
        }
    }

    private static bool RuntimeReady()
    {
        try { return CoreWebView2Environment.GetAvailableBrowserVersionString() is { } v && CoreWebView2Environment.CompareBrowserVersions(v, MinRuntime) >= 0; }
        catch (WebView2RuntimeNotFoundException) { return false; }
    }

    /// <summary>Microsoft's offline installer the portable package carries, or null. The app runs it elevated from a folder anyone can write to, so only with Microsoft's own signature whole.</summary>
    private string? BundledRuntime()
    {
        string file = Path.Combine(AppContext.BaseDirectory, Persistence.AppPaths.WebViewFolder, "MicrosoftEdgeWebView2RuntimeInstallerX64.exe");
        if (!File.Exists(file)) return null;
        if ((Diagnostics.Drivers.Authenticode.Verify(file) ?? (Diagnostics.Drivers.Authenticode.Signer(file) == "Microsoft Corporation" ? null : "not Microsoft's")) is { } why) { _log.LogError("The bundled WebView2 installer is not used: {Why}", why); return null; }
        return file;
    }

    /// <summary>Installs the runtime from the package, with nothing downloaded. A failure is not the end: the caller looks for the runtime again and says when there is still none.</summary>
    private async Task InstallRuntimeAsync(string installer)
    {
        _loading.Say(Desktop.Localization.Loc.Get("Web_Installing")); _log.LogInformation("No usable WebView2 on this PC; installing the bundled one");
        try
        {
            using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(installer, "/silent /install") { UseShellExecute = false, CreateNoWindow = true })!;
            await p.WaitForExitAsync(); _log.LogInformation("The bundled WebView2 installer ended with 0x{Code:X8}", p.ExitCode);
        }
        catch (System.ComponentModel.Win32Exception ex) { _log.LogError(ex, "The bundled WebView2 installer could not be started"); }
        _loading.Say(Desktop.Localization.Loc.Get("Web_Boot_Window"));
    }

    /// <summary>A machine without the runtime, or with one too old (seen on users' systems), is offered Microsoft's own installer instead of the same message at every start.</summary>
    private void OfferRuntime(string text)
    {
        var rtl = Desktop.Localization.Loc.IsRtl ? MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign : 0;
        if (MessageBox.Show(this, text, "Mazesta", MessageBoxButtons.YesNo, MessageBoxIcon.Error, MessageBoxDefaultButton.Button1, rtl) == DialogResult.Yes)
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://go.microsoft.com/fwlink/p/?LinkId=2124703") { UseShellExecute = true }); }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { _log.LogWarning(ex, "The WebView2 download page could not be opened"); }
        Close();
    }

    /// <summary>A second start or the tray asked for the window: restore it if minimised and put it in front.</summary>
    public void BringForward()
    {
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Show(); Activate(); TopMost = true; TopMost = false; Focus();
    }

    private void OnClosing()
    {
        _config.MainWindow = WindowPlacementRestore.Capture(this);
        _store.Save(_config);
        _bridge?.Dispose();
    }

    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);
}
