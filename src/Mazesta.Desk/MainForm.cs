using System.Text.Json;
using Microsoft.Web.WebView2.Core; using Microsoft.Web.WebView2.WinForms;
namespace Mazesta.Desk;

/// <summary>
/// The window: one WebView2 showing the pages in wwwroot (a virtual host, nothing from the internet), and the bridge those pages talk through. The page sends
/// {id, op, ...}; this side answers {id, ...}. Only the ops below exist, every call to the site goes through <see cref="SiteSession"/> (path-checked by
/// <see cref="DeskRules"/>), and messages from any page other than ours are ignored.
/// </summary>
internal sealed class MainForm : Form
{
    private const string Host = "mazesta-desk.local";
    private readonly WebView2 _web = new() { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.FromArgb(0xF4, 0xF5, 0xF7) };
    private readonly SiteSession _site; private readonly PcBackup _backup; private readonly DeskUpdater _updater; private readonly System.Windows.Forms.Timer _tick;
    private readonly string _data = Path.Combine(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar), "Data");
    private readonly string? _selftest; private long _lookedAt;
    private readonly CancellationTokenSource _closing = new();
    private readonly TaskCompletionSource<string> _selftestDone = new();

    public MainForm(string? selftest)
    {
        _selftest = selftest; _site = new SiteSession(_data); _backup = new PcBackup(_data, _site); _updater = new DeskUpdater(_data);
        // every minute: is there anything newer on the site (SiteSync); and the daily backup on this PC, taken once a day while someone is signed in (a failure waits an hour)
        _tick = new System.Windows.Forms.Timer { Interval = 60_000 }; _tick.Tick += async (_, _) => { if (_selftest is null) { await Task.Run(() => _site.TickAsync(_closing.Token)); if (_backup.Due) await _backup.RunAsync(_closing.Token); if (_updater.Due) await _updater.CheckAsync(true, _closing.Token); } }; _tick.Start();
        Activated += async (_, _) => { if (_selftest is null && _web.CoreWebView2 is not null && Environment.TickCount64 - _lookedAt > 20_000) { _lookedAt = Environment.TickCount64; await Task.Run(() => _site.TickAsync(_closing.Token)); } };   // coming back to the window asks at once, but switching to and fro does not ask each time
        Text = "مازستا — میز کار"; var wa = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1920, 1080); ClientSize = new Size(Math.Min(1680, wa.Width - 40), Math.Min(980, wa.Height - 70)); MinimumSize = new Size(980, 600); StartPosition = FormStartPosition.CenterScreen;
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        Controls.Add(_web);
        _site.Changed += what => { try { BeginInvoke(() => _web.CoreWebView2?.PostWebMessageAsString($$"""{"id":0,"changed":"{{what}}"}""")); } catch (InvalidOperationException) { } };   // (closing: nobody to tell)
        Shown += async (_, _) => { _ = Task.Run(() => _site.Preload(_closing.Token)); await StartAsync(); };
        FormClosing += (_, _) => _closing.Cancel();
        FormClosed += (_, _) => { _tick.Dispose(); _closing.Dispose(); _site.Dispose(); };
    }

    private async Task StartAsync()
    {
        try
        {
            var env = await CoreWebView2Environment.CreateAsync(userDataFolder: Path.Combine(_data, "browser"));
            await _web.EnsureCoreWebView2Async(env);
        }
        catch (Exception e) when (e is WebView2RuntimeNotFoundException or InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            MessageBox.Show(this, "مرورگر داخلی (WebView2 Runtime) روی این سیستم نیست. آن را از سایت مایکروسافت نصب کنید.\n" + e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error, MessageBoxDefaultButton.Button1, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
            Close(); return;
        }
        var core = _web.CoreWebView2;
        core.Settings.AreDevToolsEnabled = _selftest is not null; core.Settings.AreDefaultContextMenusEnabled = false; core.Settings.IsStatusBarEnabled = false; core.Settings.IsZoomControlEnabled = true;
        core.Settings.AreBrowserAcceleratorKeysEnabled = false;   // F1–F12 are the accounting's keys: no reload on F5, no caret browsing on F7 (copy and paste still work)
        core.SetVirtualHostNameToFolderMapping(Host, Path.Combine(AppContext.BaseDirectory, "wwwroot"), CoreWebView2HostResourceAccessKind.Allow);
        core.PermissionRequested += (_, a) => a.State = CoreWebView2PermissionState.Deny;
        core.DownloadStarting += (_, a) => a.Cancel = true;
        core.NewWindowRequested += (_, a) => a.Handled = true;
        core.NavigationStarting += (_, a) => { if (!a.Uri.StartsWith($"https://{Host}/", StringComparison.OrdinalIgnoreCase) && !a.Uri.StartsWith("about:", StringComparison.OrdinalIgnoreCase)) a.Cancel = true; };
        core.WebMessageReceived += async (_, a) => await OnMessageAsync(a);
        if (_selftest is not null) core.NavigationCompleted += async (_, _) => await RunSelfTestAsync();
        core.Navigate($"https://{Host}/index.html");
    }

    private async Task OnMessageAsync(CoreWebView2WebMessageReceivedEventArgs a)
    {
        if (!a.Source.StartsWith($"https://{Host}/", StringComparison.OrdinalIgnoreCase)) return;
        JsonElement msg; try { msg = JsonDocument.Parse(a.TryGetWebMessageAsString()).RootElement.Clone(); } catch (Exception e) when (e is JsonException or ArgumentException) { return; }
        int id = msg.TryGetProperty("id", out var i) && i.TryGetInt32(out int n) ? n : 0;
        string Str(string k) => msg.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
        object reply;
        try
        {
            switch (Str("op"))
            {
                case "api": { string method = Str("method"), path = Str("path"), body = Str("body"); reply = Pack(await Task.Run(() => _site.CallAsync(method, path, body, _closing.Token))); break; }   // off the window's thread: reading the copy must not hold the screen
                case "queue": reply = new { status = 200, data = new { pending = _site.Queue.Pending, held = _site.Queue.Held, conflicts = _site.TakeConflicts(), refused = _site.Queue.Refused.Select(q => new { q.Id, q.Path, q.Error, at = q.At.ToString("yyyy-MM-dd HH:mm"), record = q.Temp > 0 ? q.Temp : SiteSession.IdOf(q.Body) }) } }; break;
                case "flush": { var f = await _site.FlushAsync(_closing.Token); reply = new { status = 200, data = new { f.Sent, f.Refused, f.Stopped, pending = _site.Queue.Pending } }; break; }
                case "waiting": { var w = long.TryParse(Str("record"), out long temp) ? _site.Making(temp) : null; reply = new { status = 200, data = new { id = w?.Id, error = w?.Error } }; break; }   // the call that makes this record, while the site has not booked it
                case "discard": _site.Queue.Discard(Str("queueId")); reply = new { status = 200 }; break;
                case "login": reply = Pack(await _site.LoginAsync(Str("username"), Str("password"), _closing.Token)); break;
                // the page asks for the copy to be brought up to date before it opens (and from its button); off the window's thread, so the progress it asks for meanwhile is answered
                case "sync": { await SyncWithLimitAsync(); if (!_site.State.Supported) _ = _site.WarmAsync(_closing.Token); reply = new { status = 200, data = _site.State }; break; }
                case "sync-state": reply = new { status = 200, data = _site.State }; break;
                case "logout": await _site.LogoutAsync(_closing.Token); reply = new { status = 200 }; break;
                case "session": reply = new { status = 200, data = new { server = _site.Server.GetLeftPart(UriPartial.Authority), signedIn = _site.SignedIn, machine = Environment.MachineName, exe = Environment.ProcessPath } }; break;
                case "server": reply = _site.SetServer(Str("server")) ? new { status = 200, data = new { server = _site.Server.GetLeftPart(UriPartial.Authority) } } : new { status = 400, error = "نشانی سایت درست نیست (باید https باشد)." }; break;
                case "backup": reply = new { status = 200, data = _backup.State() }; break;
                case "backup-set": { string e = _backup.Set(Str("dir"), msg.TryGetProperty("keep", out var kp) && kp.TryGetInt32(out int kk) ? kk : 14); reply = e.Length == 0 ? (object)new { status = 200, data = _backup.State() } : new { status = 422, data = _backup.State(), error = e }; break; }
                case "backup-run": { string e = await _backup.RunAsync(_closing.Token); reply = e.Length == 0 ? (object)new { status = 200, data = _backup.State() } : new { status = 422, data = _backup.State(), error = e }; break; }
                // the program's own update: what is on offer, a check the person asked for, the download, and the install (the new release replaces these files, so this window ends)
                case "update": reply = new { status = 200, data = _updater.Snapshot() }; break;
                case "update-check": await _updater.CheckAsync(false, _closing.Token); reply = new { status = 200, data = _updater.Snapshot() }; break;
                case "update-download": _ = _updater.DownloadAsync(_closing.Token); await Task.Delay(50); reply = new { status = 200, data = _updater.Snapshot() }; break;
                case "update-install": { bool go = _updater.Install(); reply = new { status = go ? 200 : 409, data = _updater.Snapshot(), error = go ? null : "نسخهٔ تازه هنوز آماده نیست." }; if (go) BeginInvoke(new Action(Close)); break; }
                case "selftest-done" when _selftest is not null: _selftestDone.TrySetResult(Str("result")); reply = new { status = 200 }; break;
                case "print": _web.CoreWebView2.ShowPrintUI(Str("dialog") == "system" ? CoreWebView2PrintDialogKind.System : CoreWebView2PrintDialogKind.Browser); reply = new { status = 200 }; break;
                case "fonts": reply = new { status = 200, data = new { fonts = WindowsFonts() } }; break;
                default: reply = new { status = 400, error = "درخواست ناشناخته." }; break;
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException) { reply = new { status = 500, error = e.Message }; }
        if (_web.CoreWebView2 is { } core) core.PostWebMessageAsString(JsonSerializer.Serialize(reply, Opts).Insert(1, $"\"id\":{id},"));
    }

    /// <summary>The page's sync is never waited for without end (a first whole copy may take minutes, nothing takes ten): what it ran into goes to Data\logs\sync.log, so a stuck one can be read afterwards.</summary>
    private async Task SyncWithLimitAsync()
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(_closing.Token); limit.CancelAfter(TimeSpan.FromMinutes(10));
        var watch = System.Diagnostics.Stopwatch.StartNew(); bool ok = false; string how = "";
        try { ok = await Task.Run(() => _site.SyncAsync(limit.Token)); }
        catch (OperationCanceledException) { how = "cancelled after " + (int)watch.Elapsed.TotalSeconds + " s"; }
        if (!ok || watch.Elapsed.TotalSeconds > 20)
            try { Directory.CreateDirectory(Path.Combine(_data, "logs")); File.AppendAllText(Path.Combine(_data, "logs", "sync.log"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} sync {(ok ? "ok" : "not done")} in {watch.Elapsed.TotalSeconds:0.#} s {how} {_site.State.Error}\n"); } catch (IOException) { }
    }

    /// <summary>The families installed in Windows, by their English names (the ones a page can ask for).</summary>
    private static string[] WindowsFonts()
    {
        using var all = new System.Drawing.Text.InstalledFontCollection();
        return [.. all.Families.Select(f => f.GetName(1033)).Where(n => n.Length > 0).Distinct().Order(StringComparer.OrdinalIgnoreCase)];
    }

    private static readonly JsonSerializerOptions Opts = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private static object Pack((int Status, JsonElement? Data, string? Error) r) => new { status = r.Status, data = r.Data, error = r.Error };

    /// <summary>Unattended run (<c>--selftest</c>): the page drives its own screens against the site named in MAZESTA_DESK_SELFTEST ("server|user|password") and the result is written to Data\logs\selftest-desk.txt.</summary>
    private async Task RunSelfTestAsync()
    {
        string log = Path.Combine(_data, "logs", "selftest-desk.txt"); Directory.CreateDirectory(Path.GetDirectoryName(log)!);
        string result;
        try
        {
            string[] cfg = (Environment.GetEnvironmentVariable("MAZESTA_DESK_SELFTEST") ?? "").Split('|');
            if (cfg.Length != 3) throw new InvalidOperationException("MAZESTA_DESK_SELFTEST must be server|user|password");
            await _web.CoreWebView2.ExecuteScriptAsync($"window.deskSelfTestRun({JsonSerializer.Serialize(cfg[0])},{JsonSerializer.Serialize(cfg[1])},{JsonSerializer.Serialize(cfg[2])})");
            result = await _selftestDone.Task.WaitAsync(TimeSpan.FromSeconds(180));
        }
        catch (Exception e) { result = "ERROR " + e.Message; }
        File.WriteAllText(log, result);
        Close();
    }
}
