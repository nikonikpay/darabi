using Mazesta.Desktop.Composition; using Mazesta.Desktop.ViewModels; using Mazesta.Persistence;
using Microsoft.Extensions.DependencyInjection; using Microsoft.Extensions.Logging;
namespace Mazesta.App;

/// <summary>
/// <c>Mazesta.exe --selftest=undervolt|overclock|plus|scene|scenert</c>: runs that tuning feature on the real card with nobody at the screen and writes every step and the
/// outcome to <c>logs/selftest-&lt;kind&gt;.txt</c>. It only measures - the finding is not applied (see <see cref="TuningViewModel.SelfTest"/>). It opens no port and takes no input.
/// <c>--selftest=shield</c> blocks a copy of the program in the firewall and leaves a folder out of Defender's scans, reads both back and removes them (see <see cref="SelfTestShield"/>).
/// <c>--selftest=lights</c> puts the lights out and back from the note, ends and starts their server as a wake does, and runs the effects and a spectrum on every device (see <see cref="SelfTestLights"/>).
/// <c>--selftest=report</c> sends the usage statistics not sent yet, as the Settings button does, and writes whether the site took them.
/// <c>--selftest=bitlocker</c> writes what the storage page's BitLocker box reads, volume by volume. <c>--selftest=tests[N][:id,id]</c> runs every test this machine can (or just the listed ones), N seconds each (15 by default), and writes what each result's page would show: its figures and lines, a line
/// that is still the executor's English marked <c>[LATIN]</c>.
/// </summary>
internal static class SelfTest
{
    private const string Prefix = "--selftest=";
    public static string? Requested() => Environment.GetCommandLineArgs().FirstOrDefault(a => a.StartsWith(Prefix, StringComparison.Ordinal))?[Prefix.Length..];

    public static void Run(string kind, IServiceProvider services, AppPaths paths, UiDispatcher ui, ILogger log) => _ = Task.Run(async () =>
    {
        string file = Path.Combine(paths.LogsDir, $"selftest-{kind.Replace(':', '-').Replace(',', '+')}.txt");   // (a colon would name a stream of another file)
        void Say(string line) { try { File.AppendAllText(file, $"{DateTime.Now:HH:mm:ss}  {line}{Environment.NewLine}"); } catch (IOException) { } }
        try
        {
            File.WriteAllText(file, "");
            if (kind.StartsWith("tests", StringComparison.Ordinal)) { await RunTests(kind, services, ui, Say); Say("DONE"); return; }
            if (kind.StartsWith("bench", StringComparison.Ordinal)) { await RunBenchmarks(kind, services, ui, Say); Say("DONE"); return; }
            if (kind.StartsWith("watch", StringComparison.Ordinal))   // the card's sensors only, for N seconds, while another program loads it (to compare a fur test's heat with ours)
            {
                var engine = services.GetRequiredService<Mazesta.Monitoring.PollingEngine>(); var from = DateTimeOffset.UtcNow;
                await Task.Delay(TimeSpan.FromSeconds(int.Parse(kind[5..], System.Globalization.CultureInfo.InvariantCulture)));
                foreach (var (role, name, unit) in new[] { (Mazesta.Core.Hardware.SensorRole.GpuVramTemp, "VRAM", "°C"), (Mazesta.Core.Hardware.SensorRole.GpuCoreTemp, "core", "°C"), (Mazesta.Core.Hardware.SensorRole.GpuHotSpotTemp, "hot spot", "°C"), (Mazesta.Core.Hardware.SensorRole.GpuPower, "power", " W"), (Mazesta.Core.Hardware.SensorRole.GpuCoreClock, "clock", " MHz") })
                    Say($"FIG  {Mazesta.Diagnostics.Evidence.SensorEvidence.Read(engine, Mazesta.Core.Hardware.HardwareKind.Gpu, role, from, DateTimeOffset.UtcNow)?.Format(name, unit, includeMax: true) ?? name + " not read"}");
                Say("DONE"); return;
            }
            if (kind == "shield") { await SelfTestShield.RunAsync(Say); Say("DONE"); return; }
            if (kind == "driverbackup")   // every driver into a file and back again from it, on this Windows (where each is in place already, so nothing changes)
            {
                string zip = Path.Combine(paths.DataRoot, "selftest-drivers.zip"), work = Path.Combine(paths.DataRoot, "drivers", "backup"); var clock = System.Diagnostics.Stopwatch.StartNew(); string step = "";
                var told = new Progress<(string Step, double Part)>(p => { if (p.Step != step) Say($"{step = p.Step}"); });
                try
                {
                    var made = await Mazesta.Diagnostics.Drivers.DriverBackup.SaveAsync(zip, null, work, told, default); Say($"saved {made.Packages.Count} packages, {new FileInfo(zip).Length / 1e6:F0} MB in {clock.Elapsed.TotalSeconds:F0} s"); clock.Restart();
                    Say($"read back: {Mazesta.Diagnostics.Drivers.DriverBackup.Read(zip)?.Packages.Count} packages");
                    foreach (var g in (await Mazesta.Diagnostics.Drivers.DriverBackup.RestoreAsync(zip, work, told, default)).GroupBy(r => r.Code)) Say($"code {g.Key}: {g.Count()} packages, e.g. {string.Join(", ", g.Take(4).Select(r => r.Package))}");
                    Say($"restored in {clock.Elapsed.TotalSeconds:F0} s"); Say($"left in the work folder: {(Directory.Exists(work) ? Directory.GetFileSystemEntries(work).Length : 0)}");
                }
                finally { File.Delete(zip); }
                Say("DONE"); return;
            }
            if (kind.StartsWith("latency", StringComparison.Ordinal))   // latency[seconds]: which driver holds the processors, from the kernel's own trace
            {
                var r = await Mazesta.Monitoring.LatencyTrace.RunAsync(TimeSpan.FromSeconds(int.TryParse(kind[7..], out int secs) ? secs : 30), null, default); Say($"{r.Seconds:F0} s, {r.Events} events, {r.Lost} lost");
                foreach (var d in r.Drivers) Say($"{d.Hold.Verdict} {d.Hold.File} max {d.Hold.MaxMs:F3} ms, >1ms {d.Hold.Over1Ms}, >2ms {d.Hold.Over2Ms}, n {d.Hold.Count}, total {d.Hold.TotalMs:F1} ms | {d.Area ?? "-"} | {d.Company} | {d.Description} | {d.Version} | {d.Path}");
                Say("DONE"); return;
            }
            if (kind == "duplicates")   // the copies in a real folder (the user's Downloads; only read), then three made here sent to the recycle bin for real
            {
                var clock = System.Diagnostics.Stopwatch.StartNew(); string home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"), own = Path.Combine(paths.DataRoot, "selftest-dup");
                var real = await Task.Run(() => Mazesta.Diagnostics.Windows.DuplicateFinder.Find([home], 1 << 20, null, default));
                Say($"{home}: {real.FilesSeen} files, {real.Groups.Count} groups, {real.Groups.Sum(g => g.Wasted) / 1e6:F0} MB wasted, {real.Unreadable} unreadable, {clock.Elapsed.TotalSeconds:F1} s");
                Directory.CreateDirectory(own); foreach (var n in new[] { "a", "b", "c" }) File.WriteAllBytes(Path.Combine(own, n), new byte[100_000]);
                try
                {
                    var made = Mazesta.Diagnostics.Windows.DuplicateFinder.Find([own], 1, null, default).Groups; var r = Mazesta.Diagnostics.Windows.DuplicateFinder.Remove(made, made[0].Files.Select(f => f.Path).ToHashSet());
                    Say($"asked for all 3: {r.Removed.Count} to the recycle bin, left {string.Join(", ", r.Left.Select(l => l.Why))}, {Directory.GetFiles(own).Length} still in the folder");
                }
                finally { Directory.Delete(own, true); }
                Say("DONE"); return;
            }
            if (kind == "trend")   // the trend page's record on this computer, series by series
            {
                var inv = await services.GetRequiredService<Mazesta.Desktop.Composition.InventoryCache>().GetAsync();
                var (series, since, days) = Program.Trend!.Read(d => d.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture), inv.Motherboard?.Product); Say($"since {since}, {days} days");
                foreach (var (key, months) in series) { var v = Mazesta.Core.Health.HealthTrend.Judge(key[..key.IndexOf('|')], months); Say($"{key}: {v.State} {v.Change:F1} | {string.Join("  ", months.Select(m => $"{m.Month}={m.Average:F1} (n {m.Readings}, {m.Days} d)"))}"); }
                Say("DONE"); return;
            }
            if (kind == "gpufan") { await GpuFan(Say); Say("DONE"); return; }
            if (kind == "fans") { await BoardFans(Say); Say("DONE"); return; }
            if (kind == "bitlocker")
            {
                var volumes = Mazesta.Hardware.Wmi.BitLockerReader.Read();
                Say(volumes is null ? "not readable" : string.Join(Environment.NewLine, volumes.Select(v => $"{v.Letter} {v.State} canLock={v.CanLock} protection={v.Protection} conversion={v.Conversion} protectors={v.Protectors} recovery={v.RecoveryPassword}")));
                Say("DONE"); return;
            }
            if (kind == "health" && Program.Uploader is { } uploader)   // the health block the statistics carry (blue screens and restarts with their dates), sending nothing
            {
                for (int i = 0; i < 90 && (await uploader.MachineAsync()).ContainsKey("health") is false; i++) await Task.Delay(1000);
                Say((await uploader.MachineAsync())["health"]?.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }) ?? "no health block"); Say("DONE"); return;
            }
            if (kind == "specs")   // the storage cards as the page gets them (specs.get), to compare with other disk tools
            {
                var (inv, d, _) = await services.GetRequiredService<Mazesta.Desktop.Composition.HardwareSnapshot>().DetailsAsync();
                var health = await Task.Run(() => services.GetRequiredService<Mazesta.Core.Providers.IDriveHealthProvider>().Read());
                foreach (var c in PartSpecs.For(Mazesta.Core.Hardware.HardwareKind.Storage, inv, d, health)) { Say($"== {c.Title}"); foreach (var a in c.Alerts ?? []) Say($"   ! [{a.Level}] {a.Text}"); foreach (var r in c.Rows) Say($"   {r.Label}: {r.Value}{(r.Level is { } l ? $"  [{l}{(r.Bar is { } b ? $" bar {b:0.00}" : "")}]" : "")}{(r.More ? "  (more)" : "")}"); }
                Say("DONE"); return;
            }
            if (kind == "driveage")   // the used-drive box's verdicts, drive by drive, from the real drives
            {
                foreach (var d in await Task.Run(() => services.GetRequiredService<Mazesta.Core.Providers.IDriveHealthProvider>().Read())) { var r = Mazesta.Core.Health.DriveAgeCheck.Of(d); Say($"== {d.Label}: {r.Verdict} (health {r.Health})"); foreach (var g in r.Signals) Say($"   {g.Key}: {g.Value} [new/used limits {g.Limit}] -> {g.Verdict}"); }
                Say("DONE"); return;
            }
            if (kind == "lights") { await SelfTestLights.RunAsync(paths, Say); Say("DONE"); return; }
            if (kind == "makers") { await SelfTestLights.RunMakersAsync(paths, Say); Say("DONE"); return; }
            if (kind == "report")
            {
                // What the Settings button does for the statistics: send everything not sent yet, switch or no switch, and say whether the site took it.
                var log = services.GetRequiredService<Mazesta.Desktop.Services.UsageRecorder>().Log;
                int waiting = log.Unsent(100000).Count; bool sent = Program.Uploader is { } up && await up.SendAsync(force: true);
                Say($"{waiting} events were waiting; sent = {sent}; still unsent: {log.Unsent(100000).Count}"); Say("DONE"); return;
            }
            TuningViewModel.SelfTest = true;
            await Task.Delay(TimeSpan.FromSeconds(25));   // the sensor scan has found the card's voltage by then
            var t = await Ui(ui, () => services.GetRequiredService<TuningViewModel>());
            if (!t.HasDevice) { Say("No tunable card: " + t.Unavailable); return; }
            Say("Card: " + t.Device!.Name);
            await Ui(ui, () => { t.AutoLog.CollectionChanged += (_, e) => { if (e.NewItems is not null) foreach (AutoLogRow r in e.NewItems) Say($"step {r.Step} {r.Kind} | {r.Settings} | {r.Result}{(r.Problem is null ? "" : " | PROBLEM " + r.Problem)}"); }; return 0; });
            if (kind == "manual") { await Manual(t, Say); Say("DONE"); return; }
            Task run = await Ui(ui, () => kind switch
            {
                "undervolt" => t.AutoUndervoltCommand.ExecuteAsync(null),
                "overclock" => t.AutoOverclockCommand.ExecuteAsync(null),
                "plus" => t.AutoOverclockPlusCommand.ExecuteAsync(null),
                "scene" => t.SceneTestCommand.ExecuteAsync(null),
                "scenert" => RayTracedScene(t),
                _ => throw new ArgumentException("unknown self-test: " + kind),
            });
            await run;
            var (result, status, scene) = await Ui(ui, () => (t.AutoResult, t.Status, t.SceneTests.FirstOrDefault()));
            Say("RESULT: " + result.Replace("\n", " // "));
            if (status.Length > 0) Say("STATUS: " + status);
            if (scene is not null) Say($"SCENE: {scene.Settings} | {scene.Result} | clean={scene.Clean} {scene.Problem}");
            Say("DONE");
        }
        catch (Exception e) { log.LogError(e, "Self-test {Kind} failed", kind); Say("FAILED: " + e); }
    });

    /// <summary>--selftest=gpufan: holds the card's fans on a flat curve at two duties, then on the ready-made curves, reads what the driver and nvidia-smi (another process) say after each, and gives the fans back.</summary>
    private static async Task GpuFan(Action<string> say)
    {
        await Task.Delay(TimeSpan.FromSeconds(20));   // the sensor scan has found the card by then
        var f = GpuFanController.Current; string Show() => System.Text.Json.JsonSerializer.Serialize(f.State());
        string Smi() { using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("nvidia-smi", "--query-gpu=fan.speed,temperature.gpu --format=csv,noheader") { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true })!; var o = p.StandardOutput.ReadToEnd().Trim(); p.WaitForExit(); return o; }
        async Task Step(string title, Action act, int seconds = 7) { try { act(); } catch (Exception e) { say($"{title}: FAILED {e.Message}"); return; } await Task.Delay(TimeSpan.FromSeconds(seconds)); say($"{title}: nvidia-smi [{Smi()}] | {Show()}"); }
        say($"before: nvidia-smi [{Smi()}] | {Show()}");
        await Step("flat curve at 40 %", () => f.Set("curve", "core", [new(20, 40), new(100, 40)]));
        await Step("flat curve at 65 %", () => f.Set("curve", "core", [new(20, 65), new(100, 65)]));
        await Step("flat curve at 40 % on the hot spot", () => f.Set("curve", "hot", [new(20, 40), new(100, 40)]));
        await Step("performance profile", () => f.Apply("performance"));
        await Step("silent profile (slows 3 % every 2 s)", () => f.Apply("silent"), 25);
        await Step("saved profile test-night", () => { f.Save("test-night"); f.Apply("full"); f.Apply("test-night"); });
        await Step("profile test-night deleted, back to automatic", () => { f.Delete("test-night"); f.Reset(); });
    }

    /// <summary>--selftest=fans: every fan output of the board, one after the other, at full for eight seconds (only up, so nothing can overheat): the duty written, the duty the chip
    /// reads back and the fan's speed before and after, then given back. The report to ask for from a board whose fans do not follow.</summary>
    private static async Task BoardFans(Action<string> say)
    {
        await Task.Delay(TimeSpan.FromSeconds(20));   // the sensors are up by then
        var f = FanController.Current; var channels = f.Channels();
        if (channels.Count == 0) say("no fan output the driver can write on this board");
        foreach (var c in channels) say($"{c.Name} | {c.Part} | duty {c.Percent:0}% {c.Rpm:0} rpm | {System.Text.Json.JsonSerializer.Serialize(await f.IdentifyAsync(c.Id))}");
        await Task.Delay(TimeSpan.FromSeconds(6));
        foreach (var c in f.Channels()) say($"after: {c.Name} | duty {c.Percent:0}% {c.Rpm:0} rpm | held by the app: {c.Manual}");
    }

    /// <summary>--selftest=manual: applies a manual core offset, voltage offset, memory offset and fan duty to the card, reads each back from the driver and from the telemetry, and puts the card back as it was.</summary>
    private static async Task Manual(TuningViewModel t, Action<string> say)
    {
        var d = t.Device!; var l = d.Limits; say($"limits: {l}");
        string Show(Mazesta.Core.Tuning.GpuTuningSettings s) => $"core {s.CoreOffsetMHz} MHz, memory {s.MemoryOffsetMHz} MHz, voltage {s.VoltageOffsetMv} mV, fan {s.FanPercent?.ToString() ?? "auto"}";
        say("before: " + Show(d.ReadCurrent()));
        async Task Try(string title, Mazesta.Core.Tuning.GpuTuningSettings s, int wait = 8)
        {
            var r = d.Apply(s); say($"{title}: " + string.Join("; ", r.Steps.Select(x => $"{x.SettingKey}={(x.Ok ? "ok" : "FAILED " + x.Error)}")));
            await Task.Delay(TimeSpan.FromSeconds(wait)); var back = d.ReadCurrent(); var tel = d.ReadTelemetry();
            say($"  read back: {Show(back)} | telemetry: clock {tel.CoreClockMHz} MHz, fan {tel.FanPercent} %, temp {tel.TemperatureC} C, power {tel.PowerW} W");
        }
        var stock = Mazesta.Core.Tuning.GpuTuningSettings.Stock;
        await Try("core +60", stock with { CoreOffsetMHz = 60 });
        await Try("voltage -60 mV", stock with { VoltageOffsetMv = -60 });
        await Try("memory +40", stock with { MemoryOffsetMHz = 40 });
        if (l.FanMaxPercent is { } max) { await Try("fan 70 %", stock with { FanPercent = 70 }, 12); await Try("fan 35 %", stock with { FanPercent = 35 }, 12); }
        await Try("all together", stock with { CoreOffsetMHz = 60, VoltageOffsetMv = -60, MemoryOffsetMHz = 40, FanPercent = l.FanMaxPercent is null ? null : 50 }, 12);
        var back0 = d.Reset(); say("reset: " + string.Join("; ", back0.Steps.Select(x => $"{x.SettingKey}={(x.Ok ? "ok" : "FAILED " + x.Error)}"))); await Task.Delay(8000);
        say("after reset: " + Show(d.ReadCurrent()) + $" | telemetry fan {d.ReadTelemetry().FanPercent} %");
    }

    private static Task RayTracedScene(TuningViewModel t) { t.SceneRayTracing = true; return t.SceneTestCommand.ExecuteAsync(null); }

    private static async Task RunTests(string kind, IServiceProvider services, UiDispatcher ui, Action<string> say)
    {
        await Task.Delay(TimeSpan.FromSeconds(25));   // the sensor scan has listed the parts by then
        // tests180:gpu.vram@thermal=85 - the temperature guard on, with the VRAM limit at 85 C held for one minute (the other limits are the defaults).
        int? guardVram = null; if (kind.IndexOf("@thermal=", StringComparison.Ordinal) is var at and >= 0) { guardVram = int.Parse(kind[(at + 9)..], System.Globalization.CultureInfo.InvariantCulture); kind = kind[..at]; }
        // tests60:gpu.steady@cancel=8 - cancelled after 8 s; then the page's own question (is each test still available?) is asked for half a minute.
        int? cancelAfter = null; if (kind.IndexOf("@cancel=", StringComparison.Ordinal) is var cut and >= 0) { cancelAfter = int.Parse(kind[(cut + 8)..], System.Globalization.CultureInfo.InvariantCulture); kind = kind[..cut]; }
        // tests60:gpu.scene.d3d@opt=raytracing:off - that option of the chosen tests set to that value (here: the scene without rays, to compare its power with the ray-traced one).
        // tests60:gpu.scene.d3d@opt=raytracing:off+load:4 - several, joined by '+'.
        (string Key, string Value)[] opts = []; if (kind.IndexOf("@opt=", StringComparison.Ordinal) is var opt and >= 0) { opts = [.. kind[(opt + 5)..].Split('+').Select(p => p.Split(':')).Select(kv => (kv[0], kv[1]))]; kind = kind[..opt]; }
        // tests:gpu.scene.d3d,gpu.thermal@profile=quick - the profile's own tests, times and options (as its button sets them), cut to the ones named
        string? profile = null; if (kind.IndexOf("@profile=", StringComparison.Ordinal) is var pr and >= 0) { profile = kind[(pr + 9)..]; kind = kind[..pr]; }
        string[] only = kind.Contains(':') ? kind[(kind.IndexOf(':') + 1)..].Split(',') : [];   // tests15:gpu.vram,gpu.render - just these
        string count = kind.Contains(':') ? kind[5..kind.IndexOf(':')] : kind[5..];
        string seconds = int.TryParse(count, out int n) && n > 0 ? n.ToString(System.Globalization.CultureInfo.InvariantCulture) : "15";
        services.GetRequiredService<Mazesta.Desktop.Services.CheckupService>().SessionJudged += j =>
        {
            if (j.Trip is { } t) say($"THERMAL STOP: {t.Sensor} {t.ValueC:F0} C, {(t.Sustained ? "held at the limit " : "over the ceiling ")}{t.LimitC:F0} C, running: {string.Join(", ", (j.TripTests ?? []).Select(x => x.Value))}");
            foreach (var p in j.Parts) say($"POPUP {p.Part} {p.Name}: " + string.Join(", ", p.Temps?.Select(x => $"{x.Key} {x.C:F0} C") ?? []));
            foreach (var p in j.Parts) foreach (var f in p.Findings) say($"FINDING {p.Part} {f.Level} {f.Code}");
        };
        var center = await Ui(ui, () => services.GetRequiredService<Func<TestCenterViewModel>>()());
        var chosen = await Ui(ui, () =>
        {
            foreach (var r in center.Rows) r.RefreshAvailability();
            if (profile is not null) center.ApplyProfile(profile); else center.SelectAllCommand.Execute(null);
            if (only.Length > 0) foreach (var r in center.Rows) r.IsSelected &= only.Contains(r.Definition.Id.Value);
            if (profile is null) foreach (var r in center.Rows.Where(r => r.IsSelected)) r.DurationText = seconds;
            foreach (var (optKey, optValue) in opts) foreach (var r in center.Rows.Where(r => r.IsSelected))
                if (r.Options.FirstOrDefault(o => o.Option.Key == optKey) is { } o) { if (o.IsChoice) o.SelectedChoice = o.Choices.FirstOrDefault(c => c.Value == optValue) ?? o.SelectedChoice; else o.Text = optValue; }
            if (guardVram is { } vram) { center.ThermalStop = true; center.ThermalLimits = () => new(98, 90, 98, vram, 70, TimeSpan.FromMinutes(1)); }
            _ = center.StartCommand.ExecuteAsync(null);
            return center.Rows.Where(r => r.IsSelected).Select(r => r.Definition.Id.Value).ToList();
        });
        say($"{chosen.Count} tests, {seconds} s each: {string.Join(", ", chosen)}");
        if (cancelAfter is { } stopAt)
        {
            await Task.Delay(TimeSpan.FromSeconds(stopAt)); await Ui(ui, () => { center.CancelCommand.Execute(null); return 0; });
            for (int i = 0; i < 15; i++)
            {
                await Task.Delay(TimeSpan.FromSeconds(2));
                var seen = await Ui(ui, () => { bool running = center.IsRunning; if (!running) foreach (var r in center.Rows) r.RefreshAvailability(); return (running, string.Join(" | ", center.Rows.Where(r => r.Definition.Id.Value.StartsWith("gpu.", StringComparison.Ordinal)).Select(r => $"{r.Definition.Id.Value}:{r.UnavailableText ?? "ok"}"))); });
                say($"after cancel +{(i + 1) * 2} s: running={seen.running} {seen.Item2}");
            }
        }
        await Task.Delay(TimeSpan.FromSeconds(5));
        while (await Ui(ui, () => center.IsRunning)) await Task.Delay(TimeSpan.FromSeconds(2));
        foreach (var row in await Ui(ui, () => center.Rows.Where(r => chosen.Contains(r.Definition.Id.Value)).ToList()))
        {
            var (id, name, outcome, errors, detail, advice) = await Ui(ui, () => (row.Definition.Id.Value, row.Name, row.Outcome, row.ErrorCount, row.Detail, row.Advice));
            say($"=== {id} | {outcome} | errors {errors} | {name}");
            if (detail is null) { say("    (no detail)"); continue; }
            var view = Mazesta.Desktop.Services.TestDetailText.View(detail);
            foreach (var f in view.Figures) say($"    FIG  {f.Name} = {f.Value}{(f.Note is null ? "" : "  (" + f.Note + ")")}");
            foreach (var l in view.Lines) say($"    {(l.Latin ? "[LATIN] " : "")}{l.Text}");
            if (advice is not null) say("    ADVICE: " + advice);
        }
    }

    /// <summary>--selftest=bench[:id,id]: runs the benchmarks (the graphics card's by default) at their own lengths (an id may carry choices, id@size=light) and writes each one's status, figures and detail.</summary>
    private static async Task RunBenchmarks(string kind, IServiceProvider services, UiDispatcher ui, Action<string> say)
    {
        await Task.Delay(TimeSpan.FromSeconds(25));   // the sensor scan has listed the parts by then
        string[] only = kind.Contains(':') ? kind[(kind.IndexOf(':') + 1)..].Split(',') : [];
        var choices = only.Select(o => o.Split('@')).Where(o => o.Length > 1).ToDictionary(o => o[0], o => o[1..].Select(c => c.Split('=')).ToArray());
        only = [.. only.Select(o => o.Split('@')[0])];
        var vm = await Ui(ui, () => services.GetRequiredService<Func<BenchmarksViewModel>>()());
        var chosen = await Ui(ui, () =>
        {
            foreach (var r in vm.Rows) { r.RefreshAvailability(); string id = r.Benchmark.Definition.Id.Value; r.IsSelected = r.IsAvailable && (only.Length > 0 ? only.Contains(id) : id.StartsWith("bench.gpu", StringComparison.Ordinal)); }
            foreach (var r in vm.Rows.Where(r => !r.IsAvailable)) say($"not available: {r.Benchmark.Definition.Id.Value}: {r.UnavailableText}");
            foreach (var r in vm.Rows)
                foreach (var c in choices.GetValueOrDefault(r.Benchmark.Definition.Id.Value) ?? [])
                    if (r.Options.FirstOrDefault(o => o.Option.Key == c[0]) is { } o) o.SelectedChoice = o.Choices.First(x => x.Value == c[1]);
            _ = vm.RunSelectedCommand.ExecuteAsync(null);
            return vm.Rows.Where(r => r.IsSelected).Select(r => r.Benchmark.Definition.Id.Value).ToList();
        });
        say($"{chosen.Count} benchmarks: {string.Join(", ", chosen)}");
        await Task.Delay(TimeSpan.FromSeconds(5));
        while (await Ui(ui, () => vm.IsRunning)) await Task.Delay(TimeSpan.FromSeconds(2));
        foreach (var row in await Ui(ui, () => vm.Rows.Where(r => chosen.Contains(r.Benchmark.Definition.Id.Value)).ToList()))
        {
            var (id, status, metrics, detail) = await Ui(ui, () => (row.Benchmark.Definition.Id.Value, row.StatusText, row.Metrics.Select(m => $"{m.Name} = {m.Value}").ToList(), row.Detail));
            say($"=== {id} | {status}");
            foreach (var m in metrics) say("    " + m);
            if (detail is not null) say("    DETAIL " + detail.Replace("\n", " // "));
        }
    }

    private static Task<T> Ui<T>(UiDispatcher ui, Func<T> work)
    {
        var done = new TaskCompletionSource<T>();
        ui.BeginInvoke(() => { try { done.SetResult(work()); } catch (Exception e) { done.SetException(e); } });
        return done.Task;
    }
}
