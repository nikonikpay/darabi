using System.Globalization; using System.IO; using System.Text.Json; using System.Text.Json.Nodes;
using Mazesta.Core.Ai; using Mazesta.Core.Hardware; using Mazesta.Core.Software; using Mazesta.Desktop.Composition; using Mazesta.Desktop.Localization; using Mazesta.Desktop.ViewModels; using Mazesta.Diagnostics; using Mazesta.Diagnostics.Ai; using Mazesta.Diagnostics.Benchmarks; using Mazesta.Monitoring; using Mazesta.Reporting;
using Microsoft.Extensions.DependencyInjection;
namespace Mazesta.App;

public sealed partial class WebBridge
{
    /// <summary>The tests the assistant may start for each area it names: short ones at their default lengths. Nothing that changes Windows is in it.
    /// The graphics card's are run with the model unloaded (it would hold the card's memory and share its time).</summary>
    private static readonly IReadOnlyDictionary<string, string[]> AssistantTestAreas = new Dictionary<string, string[]>
    {
        ["cpu"] = ["cpu.stress", "cpu.fft"], ["memory"] = ["memory.pattern"],
        ["storage"] = ["storage.smart", "storage.sequential"], ["network"] = ["network.latency", "network.speed"],
        ["gpu"] = ["gpu.render", "gpu.steady", "gpu.vram", "gpu.thermal", "gpu.scene.d3d"],
    };
    /// <summary>Asked for all of an area, the assistant offers every test of it but this one: it needs a second computer set up as its peer.</summary>
    private static readonly string[] AssistantNeverTests = ["network.lan"];

    /// <summary>The benchmarks the assistant may start, with the model unloaded like the GPU tests. The AI model's own benchmark is not one: it needs a model chosen on its page.</summary>
    private static readonly IReadOnlyDictionary<string, string> AssistantBenchmarks = new Dictionary<string, string>
    {
        ["cpu_single"] = "bench.cpu.single", ["cpu_multi"] = "bench.cpu.multi", ["cpu_render"] = "bench.cpu.render.multi", ["cpu_render_single"] = "bench.cpu.render.single", ["cpu_blast"] = "bench.cpu.blast", ["cpu_water"] = "bench.cpu.water", ["memory"] = "bench.memory", ["storage"] = "bench.storage",
        ["gpu_rt"] = "bench.gpu.rt", ["gpu_scene"] = "bench.gpu.scene.d3d", ["gpu_ai"] = "bench.gpu.ai", ["gpu_video"] = "bench.gpu.video", ["network"] = "bench.network.internet",
    };

    /// <summary>The pages the assistant may open (the page's own ids, from <see cref="AppGuide"/>) and the controls it may point at on them.</summary>
    private static readonly string[] AssistantPageIds = [.. AppGuide.Places.Where(p => p.Target is null).Select(p => p.Page)];
    private static readonly string[] AssistantTargets = [.. AppGuide.Places.Where(p => p.Target is not null).Select(p => p.Page + "/" + p.Target)];

    /// <summary>
    /// What the assistant may call. The first four only read. <c>open_page</c> and <c>set_overlay</c> do what the user could do with one click and can
    /// undo with one. <c>run_tests</c> and <c>run_benchmark</c> start a real run, but only after the user said yes on the page (<paramref name="ask"/>),
    /// for the items left ticked; what they return is what the engine reported, outcome names unchanged, so a test that did not run is never told as
    /// a pass. A value that is not available is left out, never written as 0. The page shows which tools ran beside the answer, and a run's outcomes
    /// from its result.
    /// </summary>
    private IReadOnlyList<AiTool> AssistantTools(Func<SensorSnapshot?> latest, Func<string, IReadOnlyList<(string, string)>, CancellationToken, Task<bool[]?>> ask,
        Func<Activity, Func<Task<string>>, Task<string>> running, Func<Func<Task<string>>, Task<string>> ui, Func<Func<Task<string>>, CancellationToken, Task<string>> withoutModel,
        Action<string, string?> navigate, Func<Task<SoftMachine>> softMachine, Action<string> offerFile)
    {
        var engine = _sp.GetRequiredService<PollingEngine>(); var inventory = _sp.GetRequiredService<InventoryCache>(); var runner = _sp.GetRequiredService<BenchmarkRunner>();
        static string Json(object o) => JsonSerializer.Serialize(o, Json_);
        static string? Text(JsonElement a, string name) => a.ValueKind == JsonValueKind.Object && a.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        static int Int(JsonElement a, string name, int fallback, int max) => a.ValueKind == JsonValueKind.Object && a.TryGetProperty(name, out var v) && v.TryGetInt32(out var n) ? Math.Clamp(n, 1, max) : fallback;
        static string[] Texts(JsonElement a, string name) => a.ValueKind == JsonValueKind.Object && a.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array
            ? [.. v.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!)] : [];
        static string Cut(string? s, int n) => s is null ? "" : s.Length <= n ? s : s[..n] + "…";
        static int Index(JsonElement a) => a.ValueKind == JsonValueKind.Object && a.TryGetProperty("index", out var v) && v.TryGetInt32(out var n) ? n : 0;
        Task<string> OnUi(Func<string> work) => ui(() => Task.FromResult(work()));

        async Task<string> RunBenchmarks(List<string> ids, bool diagnose, CancellationToken ct)
        {
            if (_benchVm is not { } bench || _benchCompared is not { } compared) return Json(new { error = "the benchmarks are not available yet" });
            // The list is fixed here, before the user is asked: the benchmarks this machine can run, in the page's order, all asked about at once.
            List<(string Id, string Name, string Seconds)>? plan = null;
            await OnUi(() => { plan = bench.IsRunning || runner.IsBusy ? null : bench.Rows.Where(r => ids.Contains(r.Benchmark.Definition.Id.Value) && r.IsAvailable)
                .Select(r => (r.Benchmark.Definition.Id.Value, r.Name, r.DurationText)).ToList(); return ""; }).ConfigureAwait(false);
            if (plan is null) return Json(new { error = "a test or a benchmark is already running; nothing was started" });
            if (plan.Count == 0) return Json(new { error = "this computer can not run those benchmarks" });
            if (await ask("benchmark", [.. plan.Select(r => (r.Name, r.Seconds))], ct).ConfigureAwait(false) is not { } kept)
                return Json(new { started = false, reason = "the user declined; nothing was run" });
            var chosen = plan.Where((_, i) => kept[i]).ToList();

            return await running(new("benchmark", () => bench.Rows.FirstOrDefault(r => r.IsActive) is { } r ? (r.Name, r.PercentComplete) : null), () => withoutModel(RunAll, ct));
            async Task<string> RunAll()
            {
                using var stop = ct.Register(() => _window.Dispatcher.BeginInvoke(() => { if (bench.CancelCommand.CanExecute(null)) bench.CancelCommand.Execute(null); }));
                var results = new List<object>();
                foreach (var (id, name, _) in chosen)
                    results.Add(ct.IsCancellationRequested ? new { benchmark = name, completed = false, note = "cancelled; not run" } : await RunOne(id, name).ConfigureAwait(false));
                return Json(new { started = true, results, checkup = diagnose ? await Diagnosis().ConfigureAwait(false) : null });
            }
            async Task<object> RunOne(string id, string name)
            {
                string ran = await ui(async () =>
                {
                    var row = bench.Rows.First(r => r.Benchmark.Definition.Id.Value == id);
                    compared.Remove(id);   // what is found under it afterwards is this run's
                    if (!bench.RunCommand.CanExecute(row)) return "refused";
                    await bench.RunCommand.ExecuteAsync(row);
                    return "";
                }).ConfigureAwait(false);
                if (ran.Length > 0) return new { benchmark = name, completed = false, note = "the benchmark could not start; do not report a number" };
                // The comparison with the best kept result is filed when the run's own event reaches the page; give it a few seconds.
                for (int i = 0; i < 40; i++)
                {
                    int n = i; object? result = null;
                    await OnUi(() => { result = Read(n); return ""; }).ConfigureAwait(false);
                    if (result is not null) return result;
                    await Task.Delay(250, CancellationToken.None).ConfigureAwait(false);
                }
                return new { benchmark = name, completed = false, note = "no result was recorded; do not report a number" };
                object? Read(int i)
                {
                    var row = bench.Rows.First(r => r.Benchmark.Definition.Id.Value == id);
                    if (compared.GetValueOrDefault(id) is not { } c)
                        return row.IsActive || i < 39 ? null : new { benchmark = name, completed = false, status = row.StatusText, note = "no result was recorded; do not report a number" };
                    return new
                    {
                        benchmark = row.Name, completed = true, value = Math.Round(c.Current.Value, 2), unit = c.Current.Unit,
                        previousBest = c.Previous is { } p ? new { value = Math.Round(p.Value, 2), at = p.At.ToLocalTime().ToString("yyyy-MM-dd HH:mm") } : null,
                        changePercent = c.ChangePercent is { } ch ? Math.Round(ch, 1) : (double?)null, newRecord = c.Saved,
                        note = c.Previous is null ? "the first recorded result of this computer; there is nothing to compare with" : null,
                    };
                }
            }
        }

        // The checkup's own findings once its benchmarks have run: the setup as it is now (memory, power plan, drive links) and each run judged.
        async Task<object> Diagnosis()
        {
            var service = _sp.GetRequiredService<Desktop.Services.CheckupService>();
            var setup = (await service.SetupAsync().ConfigureAwait(false)).Select(FindingJson).ToList();
            return new { setup, runs = service.Runs().Select(r => new { name = Loc.Get(r.NameKey), findings = r.All.Select(FindingJson) }).ToList() };
        }

        return
        [
            new("get_machine_summary", "This computer's specification as the app read it: processor (cores, threads), graphics cards with their memory (VRAM), " +
                "RAM size and modules, operating system, motherboard, BIOS and the drives with size and health. Optional part: cpu, gpu, vram, ram, storage, board, os.",
                """{"type":"object","properties":{"part":{"type":"string","enum":["cpu","gpu","vram","ram","storage","board","os","all"]}}}""",
                async (a, _) =>
                {
                    var inv = await inventory.GetAsync().ConfigureAwait(false); var pc = await softMachine().ConfigureAwait(false);
                    string part = Text(a, "part") ?? "all"; bool All(params string[] p) => part == "all" || p.Contains(part);
                    static double? Gb(long? b) => b is { } x ? Math.Round(x / 1073741824.0, 1) : null;
                    return Json(new
                    {
                        cpu = All("cpu") ? new { name = inv.Cpu?.Name?.Trim(), cores = inv.Cpu?.PhysicalCores, threads = inv.Cpu?.LogicalProcessors, maxClockMhz = inv.Cpu?.MaxClockMhz, socket = inv.Cpu?.Socket } : null,
                        gpus = All("gpu", "vram") ? inv.Gpus.Select(g => new
                        {
                            name = g.Name?.Trim(), driver = g.DriverVersion,
                            // The card's own memory comes from its sensors (WMI's figure stops at 4 GB); it is the one the AI page and the programs check use.
                            vramGb = pc.GpuName is not null && g.Name is not null && Diagnostics.Benchmarks.BenchmarkPeers.PartName(g.Name) == Diagnostics.Benchmarks.BenchmarkPeers.PartName(pc.GpuName) ? Gb(pc.VramBytes) : null,
                        }) : null,
                        ramGb = All("ram") ? Gb(inv.TotalPhysicalMemoryBytes) : null,
                        ramModules = part == "ram" ? inv.MemoryModules.Select(m => new { slot = m.Slot, gb = Gb(m.CapacityBytes), speedMts = m.ConfiguredSpeedMts ?? m.SpeedMts, maker = m.Manufacturer?.Trim(), part = m.PartNumber?.Trim() }) : null,
                        os = All("os") ? $"{inv.Os?.Caption} {inv.Os?.Version} ({inv.Os?.Architecture})".Trim() : null,
                        board = All("board") ? (inv.Motherboard is { } m ? $"{m.Manufacturer} {m.Product}".Trim() : null) : null, bios = All("board") ? inv.Bios?.Version : null,
                        drives = All("storage") ? inv.Storage.Select(d => new { name = d.FriendlyName, sizeGb = Gb(d.SizeBytes), type = d.MediaType, health = SystemInfoViewModel.DriveHealth(d.HealthStatus, d.WearPercent) }) : null,
                    });
                }),
            new("find_in_app", "Where in this app something is done: the page and the control for it, by the names the app shows, and what is there. For questions of how or where.",
                """{"type":"object","properties":{"query":{"type":"string"}},"required":["query"]}""",
                (a, _) =>
                {
                    string q = AppGuide.Normalize(Text(a, "query") ?? "");
                    var place = AppGuide.FindPlace(q);
                    var page = place is null ? null : AppGuide.Page(place.Page);
                    if (place is null) return Task.FromResult(Json(new { found = false, pages = AppGuide.PageList(Loc.Get) }));
                    return Task.FromResult(Json(new { found = true, page = place.Page, pageName = Loc.Get(page?.TitleKey ?? place.TitleKey), control = place.Target is null ? null : Loc.Get(place.TitleKey), what = place.What }));
                }),
            new("get_sensors", "The live sensor readings now (temperatures, loads, clocks, power, fans), grouped by device. Optional kind: Temperature, Load, Clock, Power or Fan. " +
                "For the whole computer's power use systemPower (already summed without double counting), never add the devices' power readings yourself.",
                """{"type":"object","properties":{"kind":{"type":"string","enum":["Temperature","Load","Clock","Power","Fan"]}}}""",
                (a, _) =>
                {
                    var snap = latest(); if (snap is null) return Task.FromResult(Json(new { error = "no sensor reading has arrived yet" }));
                    string? kind = Text(a, "kind"); var values = snap.Readings.Where(r => r.Quality == DataQuality.Ok && r.Value is not null).ToDictionary(r => r.Id, r => r.Value!.Value);
                    var devices = engine.Hardware.Select(n => new
                    {
                        device = n.Name, part = n.Kind.ToString(),
                        // A drive's "Critical" or "Warning Temperature" and a DIMM's sensor resolution are limits and settings, not readings.
                        sensors = n.Sensors.Where(s => !s.Hidden && values.ContainsKey(s.Id) && (kind is null || s.Kind.ToString() == kind) && s.Kind.ToString() is "Temperature" or "Load" or "Clock" or "Power" or "Fan"
                                && !NotAReading.IsMatch(s.Name))
                            .Take(kind is null ? 12 : 40).Select(s => new { name = s.Name, kind = s.Kind.ToString(), value = Math.Round(values[s.Id], 1), unit = s.Unit.ToString() }),
                    }).Where(d => d.sensors.Any()).Take(8);
                    // The whole system's power, counted once: the CPU by its package (its cores are inside it), a card by its one reading.
                    var total = kind is null or "Power" ? PowerTotals.Sum(engine.Hardware.Select(n => (n.Name, n.Kind,
                        (IReadOnlyList<(SensorDefinition, double)>)[.. n.Sensors.Where(x => values.ContainsKey(x.Id)).Select(x => (x, values[x.Id]))]))) : null;
                    var systemPower = total is null ? null : new
                    {
                        measuredWatts = total.Measured is { } w ? Math.Round(w, 1) : (double?)null, wholeSystemFromPowerSupply = total.FromPsu ? true : (bool?)null,
                        parts = total.Parts.Select(p => new { device = p.Device, part = p.Kind.ToString(), sensor = p.Sensor, watts = Math.Round(p.Watts, 1) }),
                        notMeasured = total.Unmeasured.Select(k => k.ToString()),
                        note = total.FromPsu ? "the power supply's own output reading: the whole computer, on the supply's DC side"
                            : "the sum of the parts that report their power; per-core power is inside the CPU package and is not added again. The parts in notMeasured " +
                              "have no power sensor and are not in the sum, so the whole computer draws more; a wall meter measures it all. Never estimate them.",
                    };
                    // A reading older than a few polls is not "now" (the polling was paused or stuck): it is said with its age.
                    double age = Math.Round((DateTimeOffset.UtcNow - snap.Timestamp).TotalSeconds);
                    return Task.FromResult(Json(new { secondsAgo = age, stale = age > Math.Max(StaleSeconds, 3 * engine.FastInterval.TotalSeconds) ? true : (bool?)null, systemPower, devices }));
                }),
            new("get_pcie_errors", "The graphics card's PCI Express error counters, as its NVIDIA driver keeps them since the computer started (receiver, bad TLP/DLLP, " +
                "LCRC, fatal; and the link's own retries: replays, NAKs, recoveries, errors summed over all lanes), with the verdict the diagnosis gives them. " +
                "A few dozen errors are normal (the link counts some while it starts up); give the verdict, do not alarm the user over a small count. Cards " +
                "other than NVIDIA's, or a driver that does not keep them, have none: say so, never guess.",
                """{"type":"object","properties":{}}""",
                (_, _) =>
                {
                    var snap = latest(); var values = snap?.Readings.Where(r => r.Quality == DataQuality.Ok && r.Value is not null).ToDictionary(r => r.Id, r => r.Value!.Value) ?? [];
                    var cards = engine.Hardware.Where(n => n.Kind == HardwareKind.Gpu && n.Sensors.Any(x => x.Kind == SensorKind.Count)).Select(n =>
                    {
                        double? V(SensorDefinition x) => values.TryGetValue(x.Id, out var v) ? v : null;
                        var total = n.Sensors.FirstOrDefault(x => x.Role == SensorRole.GpuPcieErrorTotal);
                        var fatal = n.Sensors.FirstOrDefault(x => x.Role == SensorRole.GpuPcieErrorCounter && x.Name.Contains("Fatal", StringComparison.Ordinal) && !x.Name.Contains("Non-Fatal", StringComparison.Ordinal));
                        var verdict = Mazesta.Core.Health.Checkup.GpuCheck.PcieErrors(new(total is null ? null : V(total), fatal is null ? null : V(fatal)), n.Name).FirstOrDefault();
                        return new
                        {
                            device = n.Name,
                            counters = n.Sensors.Where(x => x.Kind == SensorKind.Count).Select(x => new { name = x.Name, value = V(x) }),
                            verdict = verdict is null ? null : new { level = verdict.Level.ToString(), title = Mazesta.Desktop.Services.CheckupText.Title(verdict), text = Mazesta.Desktop.Services.CheckupText.Text(verdict) },
                        };
                    }).ToList();
                    return Task.FromResult(Json(cards.Count == 0 ? new { cards, note = "no card reports PCIe error counters (not an NVIDIA card, or its driver does not keep them)" } : (object)new { cards }));
                }),
            new("get_crashes", "The blue screens (stop errors, BSOD) Windows kept a record of on this computer, newest first: when, the stop code and Microsoft's name for it, " +
                "its four parameters and what they mean, what the parameters of this crash say (notes), and the usual causes of that code, most likely first, each with what to check. " +
                "Also the restarts with no stop code (power lost, reset pressed, or a hard hang). The causes are the usual ones for the code, not proof: say likely, give them in the " +
                "order returned, and name the checks. A crash of one kind many times points more firmly than one. When the list is empty say what was looked at (dumps, the log since " +
                "logSince), never that the computer has never crashed. Optional limit (default 5, at most 15).",
                """{"type":"object","properties":{"limit":{"type":"integer"}}}""",
                async (a, _) =>
                {
                    var history = await Task.Run(Diagnostics.Crashes.CrashReader.Read).ConfigureAwait(false);
                    navigate("tools", "crashes");
                    return Json(CrashRows(history, Int(a, "limit", 5, 15)));
                }),
            new("list_reports", "The saved test and benchmark reports, newest first: index (0 is the newest), when, kind, verdict and how many tests passed, failed or did not run. Optional limit (default 5, at most 10).",
                """{"type":"object","properties":{"limit":{"type":"integer"}}}""",
                (a, _) =>
                {
                    var list = new ReportStore(_paths.ReportsDir).List();
                    return Task.FromResult(Json(new
                    {
                        total = list.Count,
                        reports = list.Take(Int(a, "limit", 5, 10)).Select((r, i) => new { index = i, createdAt = r.CreatedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm"), kind = r.Kind.ToString(), verdict = r.Verdict?.ToString(), r.Counts, benchmarks = r.Benchmarks }),
                    }));
                }),
            new("get_report", "One saved report in full: its tests and outcomes, its benchmarks' numbers, the highest temperatures while it ran (per part) and the diagnosis findings. " +
                "Optional index (0 = newest, as list_reports numbers them). Use it to summarise a report or to answer what the highest temperature was (kind says the part: cpu, gpu, " +
                "motherboard, storage, memory). Say only what it holds: " +
                "do not call temperatures safe or high, nor the computer good, unless a finding says so.",
                """{"type":"object","properties":{"index":{"type":"integer"}}}""",
                (a, _) =>
                {
                    var store = new ReportStore(_paths.ReportsDir); var list = store.List();
                    int i = Index(a);
                    if (list.Count == 0) return Task.FromResult(Json(new { error = "there are no saved reports yet; run tests or benchmarks to make one" }));
                    if (i < 0 || i >= list.Count) return Task.FromResult(Json(new { error = $"there are {list.Count} reports; index must be 0 to {list.Count - 1}" }));
                    if (store.Load(list[i]) is not { } r) return Task.FromResult(Json(new { error = "the report could not be read" }));
                    return Task.FromResult(Json(new
                    {
                        index = i, total = list.Count, createdAt = r.CreatedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm"), kind = r.Kind.ToString(),
                        verdict = r.ShownVerdict?.ToString() ?? "none: a benchmark report measures speed, nothing in it passed or failed",
                        minutes = Math.Round(r.DurationSeconds / 60, 1), computer = new { cpu = r.Machine.Cpu?.Name?.Trim(), gpu = r.Machine.Gpus.FirstOrDefault()?.Name?.Trim() },
                        tests = r.Tests.Select(t => new { name = t.Name, outcome = t.Outcome.ToString(), errors = t.ErrorCount > 0 ? t.ErrorCount : (long?)null, detail = Cut(t.Detail, 100) is { Length: > 0 } d ? d : null }),
                        benchmarks = (r.Benchmarks ?? []).Select(b => new { name = b.Name, results = b.Metrics.Take(3).Select(m => $"{Math.Round(m.Value, 2)} {m.Unit} ({m.Name})") }),
                        // The hottest reading of each part while the report ran, from every recorded sample.
                        highestTemperatures = r.Sensors.Where(x => x.Kind == "Temperature" && x.Samples > 0).GroupBy(x => x.Hardware)
                            .Select(g => g.OrderByDescending(x => x.Max).First()).OrderByDescending(x => x.Max).Take(10)
                            .Select(x => new { part = x.Hardware, kind = x.Id.Split('/')[0], sensor = x.Name, maxC = Math.Round(x.Max, 1) }),
                        // The problems first, so a short list never drops one behind the notes; how many were left out is said.
                        findings = (r.Findings ?? []).OrderBy(f => f.Level switch { "Problem" => 0, "Attention" => 1, _ => 2 }).Take(8).Select(f => new { level = f.Level, title = f.Title }),
                        findingsOmitted = (r.Findings?.Count ?? 0) > 8 ? r.Findings!.Count - 8 : (int?)null,
                    }));
                }),
            new("get_part_tests", "What the saved reports recorded about one part of the computer: the newest report's tests (with their outcomes) and benchmarks (their main figures) of it, the highest " +
                "temperature the part reached while they ran, and the report's date. Part: cpu, ram, gpu, vram, storage or network. When the user asks about a part, give its specification " +
                "(get_machine_summary) and, when this finds a test, its summary too. tested=false means no saved report has a test of that part: say so, never guess a result.",
                """{"type":"object","properties":{"part":{"type":"string","enum":["cpu","ram","gpu","vram","storage","network"]}},"required":["part"]}""",
                async (a, _) =>
                {
                    string part = Text(a, "part") ?? "";
                    if (!PartHistory.Knows(part)) return Json(new { error = "part must be cpu, ram, gpu, vram, storage or network" });
                    var found = await Task.Run(() =>
                    {
                        var store = new ReportStore(_paths.ReportsDir);
                        return PartHistory.Latest(part, store.List().Take(20).Select(store.Load).OfType<SessionReport>());
                    }).ConfigureAwait(false);
                    if (found is null) return Json(new { part, tested = false, note = "no saved report has a test or benchmark of this part" });
                    return Json(new
                    {
                        part, tested = true, at = found.At.ToLocalTime().ToString("yyyy-MM-dd HH:mm"), kind = found.Kind.ToString(), maxTempC = found.MaxTempC is { } t ? Math.Round(t, 1) : (double?)null,
                        lines = found.Lines.Select(l => new { name = l.Name, outcome = l.Outcome?.ToString(), figures = l.Figures.Select(f => new { name = f.Name, value = Math.Round(f.Value, 2), unit = f.Unit }) }).ToList(),
                    });
                }),
            new("export_report", "Makes a file of a saved report and offers it in the chat with an Open button: pdf (the full report), html (the full report as a web page) or summary " +
                "(a one-page PDF summary). Optional index (0 = newest). Returns the file's name; the user opens it from the chat.",
                """{"type":"object","properties":{"format":{"type":"string","enum":["pdf","html","summary"]},"index":{"type":"integer"}},"required":["format"]}""",
                async (a, _) =>
                {
                    var service = _sp.GetRequiredService<Desktop.Services.ReportService>(); var list = service.Store.List();
                    int i = Index(a);
                    if (list.Count == 0) return Json(new { error = "there are no saved reports yet" });
                    if (i < 0 || i >= list.Count) return Json(new { error = $"index must be 0 to {list.Count - 1}" });
                    var stored = list[i]; string format = Text(a, "format") ?? "pdf";
                    string path = await ui(async () =>
                    {
                        switch (format)
                        {
                            case "html": return service.Page(stored);
                            case "summary":
                                {
                                    string html = service.CreateSummary(stored), pdf = Path.ChangeExtension(html, ".pdf");
                                    await Desktop.Services.PdfExporter.ExportAsync(html, pdf, Desktop.Localization.Loc.Get("Reports_SummaryBusy"), _window, service.BrowserDataDir);
                                    return pdf;
                                }
                            default:
                                string page = service.Page(stored);
                                if (!File.Exists(stored.PdfPath)) await Desktop.Services.PdfExporter.ExportAsync(page, stored.PdfPath, Desktop.Localization.Loc.Get("Reports_PdfBusy"), _window, service.BrowserDataDir);
                                return stored.PdfPath;
                        }
                    }).ConfigureAwait(false);
                    if (!File.Exists(path)) return Json(new { error = "the file was not made" });
                    offerFile(path);
                    return Json(new { made = true, format, file = Path.GetFileName(path), path, report = stored.CreatedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm") });
                }),
            new("check_software", "Whether this computer runs a professional program (rendering, architecture, civil, mechanical, animation, video editing, graphics) or a game, and at which of its " +
                "publisher's tiers (Minimum, Recommended, HighEnd), what work that tier suits, and what is missing for the next tier. Give app (its name or id) for one " +
                "program or game, or category (Visualization, Rendering, Architecture, Civil, Mechanical, Animation, Video, Graphics, Game) for a group, or neither for all. " +
                "A game's tier may carry its publisher's target (resolution, preset, frame rate): say it as the publisher's target, never as a promise for this computer.",
                """{"type":"object","properties":{"app":{"type":"string"},"category":{"type":"string","enum":["Visualization","Rendering","Architecture","Civil","Mechanical","Animation","Video","Graphics","Game"]}}}""",
                async (a, _) =>
                {
                    var pc = await softMachine().ConfigureAwait(false);
                    string? name = Text(a, "app"); string? cat = Text(a, "category");
                    var app = name is null ? null : SoftwareCatalog.Find(name.ToLowerInvariant()) ?? AppGuide.FindApp(AppGuide.Normalize(name));
                    if (name is not null && app is null) return Json(new { error = "that program is not in the app's list", known = SoftwareCatalog.Apps.Select(x => x.Name) });
                    var apps = app is not null ? [app] : SoftwareCatalog.Apps.Where(x => cat is null || x.Category.ToString() == cat).ToList();
                    return Json(new
                    {
                        computer = new { cpu = pc.CpuName, cores = pc.Cores, ramGb = pc.RamBytes is { } r ? Math.Round(r / 1073741824.0, 1) : (double?)null, gpu = pc.GpuName, vramGb = pc.VramBytes is { } v ? Math.Round(v / 1073741824.0, 1) : (double?)null },
                        programs = apps.Select(x => SoftwareRow(x, pc, detail: app is not null)),
                        note = "levels compare memory, graphics memory, cores and graphics card features with the publisher's tiers; the card's and processor's speed against the publisher's example parts is not measured",
                    });
                }),
            new("get_benchmark_history", "This computer's newest benchmark results, newest first, to see whether it got slower or faster. Optional benchmark (part of its id) and limit (default 6, at most 15).",
                """{"type":"object","properties":{"benchmark":{"type":"string"},"limit":{"type":"integer"}}}""",
                (a, _) =>
                {
                    if (_benchRunLog is null || _benchSystemHash?.Invoke() is not { } hash) return Task.FromResult(Json(new { error = "the benchmark history is not available yet" }));
                    string? name = Text(a, "benchmark");
                    var runs = _benchRunLog.Recent(hash, 300).Where(r => name is null || r.Benchmark.Contains(name, StringComparison.OrdinalIgnoreCase)).Take(Int(a, "limit", 6, 15))
                        .Select(r => new { at = r.At.ToLocalTime().ToString("yyyy-MM-dd HH:mm"), benchmark = r.Benchmark, settings = r.Settings, value = Math.Round(r.Value, 2), unit = r.Unit, overclocked = r.Overclocked,
                            // A run of an earlier workload measured something else: it is listed, but is not compared with the current one.
                            earlierWorkload = Diagnostics.Benchmarks.BenchmarkRecords.Headline(r.Benchmark)?.Version is { } v && r.Version != v ? true : (bool?)null });
                    return Task.FromResult(Json(new { runs }));
                }),
            new("company_info", "The company behind the app (Mazesta, DFM Rendering): its website, phones, email, hours, address, what it sells and its services. Call it for any question about Mazesta or how to reach or buy from it.",
                """{"type":"object","properties":{}}""", (_, _) => Task.FromResult(Json(MazestaCompany.Info))),
            new("ready_systems", "The company's ready-made systems (name and page link; no prices exist on the site). Optional use: a word of the name, such as gaming, rendering, video, trading.",
                """{"type":"object","properties":{"use":{"type":"string"}}}""", (a, _) => Task.FromResult(Json(MazestaCompany.SystemsAnswer(Text(a, "use"))))),
            new("open_page", "Opens a page of the app on the screen, beside the chat, and can point at one control on it (target). Use the page ids of the list in your instructions.",
                "{\"type\":\"object\",\"properties\":{\"page\":{\"type\":\"string\",\"enum\":[" + string.Join(",", AssistantPageIds.Select(x => $"\"{x}\"")) + "]},\"target\":{\"type\":\"string\",\"description\":\"optional control: " + string.Join(", ", AssistantTargets) + "\"}},\"required\":[\"page\"]}",
                (a, _) =>
                {
                    if (Text(a, "page") is not { } page || !AssistantPageIds.Contains(page)) return Task.FromResult(Json(new { error = "unknown page" }));
                    string? target = Text(a, "target") is { } x && AssistantTargets.Contains(page + "/" + x) ? x : null;
                    navigate(page, target);
                    var place = AppGuide.Places.FirstOrDefault(p => p.Page == page && p.Target == target) ?? AppGuide.Page(page);
                    return Task.FromResult(Json(new { opened = page, name = place is null ? null : Loc.Get(AppGuide.Page(page)!.TitleKey), control = target is null || place is null ? null : Loc.Get(place.TitleKey) }));
                }),
            new("set_tests_advanced", "Turns the Tests page's Advanced view on or off. Off (the default): each test is one line with its tick and whether it passed. On: each test's length, repeat, " +
                "options and the full account of its result with the diagnosis of that run are shown. Opens the Tests page.",
                """{"type":"object","properties":{"on":{"type":"boolean"}},"required":["on"]}""",
                (a, _) =>
                {
                    if (a.ValueKind != JsonValueKind.Object || !a.TryGetProperty("on", out var v) || v.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return Task.FromResult(Json(new { error = "on must be true or false" }));
                    Push("testsAdvanced", new { on = v.GetBoolean() }); navigate("tests", "tests-advanced");
                    return Task.FromResult(Json(new { advanced = v.GetBoolean(), opened = "tests" }));
                }),
            new("set_overlay", "Shows or hides the on-screen overlay (the small always-on-top readout of temperatures, loads and frame rate over games). Returns whether it is shown now.",
                """{"type":"object","properties":{"on":{"type":"boolean"}},"required":["on"]}""",
                (a, _) => OnUi(() =>
                {
                    if (a.ValueKind != JsonValueKind.Object || !a.TryGetProperty("on", out var v) || v.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return Json(new { error = "on must be true or false" });
                    var overlay = _sp.GetRequiredService<Desktop.Services.OverlayService>(); overlay.SetVisible(v.GetBoolean());
                    return Json(new { shown = overlay.IsVisible });
                })),
            new("test_dns", "Times every DNS resolver the app knows (and the one in use) on this connection, as DNS Jumper does, and names the fastest that answered " +
                "every lookup. It changes nothing: the user switches on the Windows tools page (it is opened for them).", """{"type":"object","properties":{}}""",
                async (_, ct) =>
                {
                    var current = Diagnostics.Windows.DnsChoice.Current().SelectMany(a => a.Servers).Distinct().Where(x => Diagnostics.Windows.DnsChoice.Identify([x]) == "auto").Take(1).Select(x => ("current", x));
                    var scores = await Diagnostics.Windows.DnsBench.RunAsync(Diagnostics.Windows.DnsChoice.Providers.Select(p => (p.Key, p.Value[0])).Concat(current), ct).ConfigureAwait(false);
                    var best = Diagnostics.Windows.DnsBench.Best(scores);
                    string Name(string id) => id == "current" ? Loc.Get("Dns_Modem") : Loc.Get("Dns_" + id);
                    navigate("tools", "dns");
                    return Json(new
                    {
                        fastest = best is null ? null : Name(best.Provider), fastestMs = best?.MedianMs is { } ms ? Math.Round(ms, 1) : (double?)null,
                        inUse = Diagnostics.Windows.DnsChoice.Current().Select(a => Name(Diagnostics.Windows.DnsChoice.Identify(a.Servers) is "auto" ? "current" : Diagnostics.Windows.DnsChoice.Identify(a.Servers))).Distinct(),
                        results = scores.Where(x => x.MedianMs is not null).OrderBy(x => x.Reliable ? 0 : 1).ThenBy(x => x.MedianMs).Take(6)
                            .Select(x => new { name = Name(x.Provider), ms = Math.Round(x.MedianMs!.Value, 1), answered = $"{x.Answered}/{x.Asked}" }),
                        note = "nothing was changed; the Windows tools page is open at the DNS box, where «فعال کن» switches to one",
                    });
                }),
            new("set_tray", "Turns the tray monitor on or off: the icon by the Windows clock that, in the background, checks the temperatures (every few minutes) and the " +
                "drives' health and warns with a Windows notification. It is not the overlay over games. Optional cpuAlertC and gpuAlertC (60 to 105) set the temperature it warns at.",
                """{"type":"object","properties":{"on":{"type":"boolean"},"cpuAlertC":{"type":"integer"},"gpuAlertC":{"type":"integer"}},"required":["on"]}""",
                async (a, _) =>
                {
                    if (a.ValueKind != JsonValueKind.Object || !a.TryGetProperty("on", out var o) || o.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return Json(new { error = "on must be true or false" });
                    int? Limit(string name) => a.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int n) ? n : null;
                    int? cpu = Limit("cpuAlertC"), gpu = Limit("gpuAlertC");
                    if (cpu is < 60 or > 105 || gpu is < 60 or > 105) return Json(new { error = "a warning temperature must be 60 to 105 °C" });
                    var tray = _sp.GetRequiredService<Desktop.Services.ITrayController>();
                    bool changed = (cpu ?? _config.TrayCpuAlertC) != _config.TrayCpuAlertC || (gpu ?? _config.TrayGpuAlertC) != _config.TrayGpuAlertC;
                    if (changed)
                        await OnUi(() =>
                        {
                            _config.TrayCpuAlertC = cpu ?? _config.TrayCpuAlertC; _config.TrayGpuAlertC = gpu ?? _config.TrayGpuAlertC;
                            if (_settingsVm is { } vm) { vm.TrayCpuAlertText = _config.TrayCpuAlertC.ToString(CultureInfo.InvariantCulture); vm.TrayGpuAlertText = _config.TrayGpuAlertC.ToString(CultureInfo.InvariantCulture); }
                            _sp.GetRequiredService<Persistence.JsonStore<Persistence.AppConfig>>().Save(_config); return "";
                        }).ConfigureAwait(false);
                    bool on = o.GetBoolean(); var before = await Task.Run(tray.Query).ConfigureAwait(false);
                    // Enabling a running tray does not restart it; it reads its thresholds at start, so a change restarts it.
                    string? failure = await Task.Run(() => on ? tray.Enable() ?? (changed && before.Running ? tray.Restart() : null) : tray.Disable()).ConfigureAwait(false);
                    var now = await Task.Run(tray.Query).ConfigureAwait(false);
                    if (_settingsVm is { } svm) await ui(async () => { await svm.RefreshTrayCommand.ExecuteAsync(null).ConfigureAwait(true); return ""; }).ConfigureAwait(false);
                    return Json(new
                    {
                        running = now.Running, startsWithWindows = now.Registered, error = failure ?? now.Error, cpuAlertC = _config.TrayCpuAlertC, gpuAlertC = _config.TrayGpuAlertC,
                        checksEveryMinutes = _config.TrayIdleIntervalMinutes, whileWarmingSeconds = _config.TrayWatchIntervalSeconds,
                    });
                }),
            new("open_windows", "Opens a window of Windows itself (not a page of this app) for the user: " + string.Join(", ", WindowsActions.Places.Select(x => $"{x.Id} = {Loc.Get(x.TitleKey)}")) + ". Nothing else can be opened.",
                "{\"type\":\"object\",\"properties\":{\"window\":{\"type\":\"string\",\"enum\":[" + string.Join(",", WindowsActions.Places.Select(x => $"\"{x.Id}\"")) + "]}},\"required\":[\"window\"]}",
                (a, _) =>
                {
                    if (WindowsActions.Place(Text(a, "window") ?? "") is not { } w) return Task.FromResult(Json(new { error = "that window is not in the app's list" }));
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(w.File, w.Arguments ?? "") { UseShellExecute = true })?.Dispose();
                    return Task.FromResult(Json(new { opened = w.Id, name = Loc.Get(w.TitleKey) }));
                }),
            new("windows_command", "Windows commands the app has checked, for a task (BitLocker and a drive's lock, DNS cache, IP and MAC, network reset, SFC, DISM, chkdsk, battery report, " +
                "hibernation, drivers, Windows information, activation, restart to BIOS, Microsoft Store, temporary files): the exact command, what it does, its warning, and whether the " +
                "app can run it. Give the user only commands this returns, as written; when it finds none, say the app has no checked command for that.",
                """{"type":"object","properties":{"topic":{"type":"string"}},"required":["topic"]}""",
                (a, _) =>
                {
                    string topic = Text(a, "topic") ?? "";
                    IReadOnlyList<WinCommand> found = WindowsActions.Command(topic) is { } one ? [one] : WindowsActions.FindCommands(AppGuide.Normalize(topic));
                    return Task.FromResult(found.Count == 0 ? Json(new { found = false, note = "the app has no checked command for this; do not make one up" })
                        : Json(new { found = true, commands = found.Select(CommandRow) }));
                }),
            new("run_windows_command", "Runs one of the commands that only read (" + string.Join(", ", WindowsActions.Commands.Where(x => x.Run is not null).Select(x => $"{x.Id} = {x.Command}")) +
                "), after the user confirmed on the page, and returns what Windows printed. Nothing else can be run.",
                "{\"type\":\"object\",\"properties\":{\"id\":{\"type\":\"string\",\"enum\":[" + string.Join(",", WindowsActions.Commands.Where(x => x.Run is not null).Select(x => $"\"{x.Id}\"")) + "]}},\"required\":[\"id\"]}",
                async (a, ct) =>
                {
                    if (WindowsActions.Command(Text(a, "id") ?? "") is not { Run: { } run } c) return Json(new { error = "the app does not run that command" });
                    var kept = await ask("command", [(Loc.Get("WinCmd_" + c.Id) + " · " + c.Command, "")], ct).ConfigureAwait(false);
                    if (kept is not [true]) return Json(new { declined = true, command = c.Command });
                    var (code, output) = await RunCommand(run.File, Environment.ExpandEnvironmentVariables(run.Args), ct).ConfigureAwait(false);
                    string? file = c.Id == "battery" ? Environment.ExpandEnvironmentVariables("%TEMP%\\battery-report.html") : null;
                    if (file is not null && File.Exists(file)) offerFile(file); else file = null;
                    var drives = c.Id == "bitlockerstatus" ? WindowsActions.BitLockerDrives(output).Select(d => new { drive = d.Volume, bitlocker = d.Protected ? "on" : "off", d.Conversion }).ToList() : null;
                    return Json(new { command = c.Command, exitCode = code, drives, output = Cut(output.Trim(), drives is { Count: > 0 } ? 800 : 6000), path = file });
                }),
            new("check_drivers", "The graphics card's installed driver against its maker's newest (for NVIDIA both Game Ready and Studio, and which one the installed " +
                "programs suit), and the devices Windows has no working driver for. Installing is done by the user on the Drivers page, which open_page opens.",
                """{"type":"object","properties":{}}""",
                async (_, ct) => _driversCheck is { } check ? Json(await check(ct).ConfigureAwait(false)) : Json(new { error = "the drivers page is not ready" })),
            new("list_tests", "Everything the Tests page and the Benchmarks page offer on this computer, as they are set now: each test and benchmark with its id, name, length in seconds, " +
                "its options and their choices, and why this computer can not run it when it can not; the ready-made test profiles; and whether tests run together. It runs nothing.",
                """{"type":"object","properties":{"what":{"type":"string","enum":["tests","benchmarks","all"]}}}""",
                (a, _) => OnUi(() =>
                {
                    string what = Text(a, "what") ?? "all";
                    static object Options(IEnumerable<TestOptionViewModel> options) => options.Select(o => new { key = o.Option.Key, name = o.Label, value = o.IsChoice ? o.SelectedChoice?.Value : o.Text, choices = o.IsChoice && o.Choices.Count <= 12 ? o.Choices.Select(c => new { value = c.Value, name = c.Label }) : null, onlyWhen = o.Option.When });
                    return Json(new
                    {
                        tests = what != "benchmarks" ? _testVm?.Rows.Select(r => new { id = r.Definition.Id.Value, name = r.Name, seconds = r.DurationText, options = r.HasOptions ? Options(r.Options) : null, canNotRun = r.UnavailableText }) : null,
                        profiles = what != "benchmarks" ? TestProfiles.All.Select(p => new { name = Loc.Get(p.NameKey), tests = p.Tests.Count, minutes = Math.Round(p.Seconds / 60.0) }) : null,
                        runTogether = what != "benchmarks" ? _testVm?.Together : null,
                        benchmarks = what != "tests" ? _benchVm?.Rows.Select(r => new { id = r.Benchmark.Definition.Id.Value, name = r.Name, seconds = r.DurationText, options = r.HasOptions ? Options(r.Options) : null, canNotRun = r.UnavailableText }) : null,
                        note = "run_tests takes areas (all=true for every test of an area) or these test ids, and options as {key: value} with the keys and values listed here (an option with onlyWhen matters only with that other choice); run_benchmark takes its own names. Run together loads the processor, memory and graphics card at once.",
                    });
                })),
            new("run_tests", "Runs real hardware tests, after the user confirmed on the page, and returns each test's outcome and, for the processor and the graphics card, a judgment: the highest " +
                "temperature, the median load, whether the part was fully used, and the diagnosis' findings. Areas: cpu, memory (RAM), storage, network, gpu (graphics card); " +
                "all=true takes every test of those areas (for the graphics card also the variable and pulsed loads), else a usual set (the card's includes the 3D scene and the ray-traced scene). " +
                "tests names single tests by id (see list_tests). seconds (or minutes) sets the length of each load test of the processor, memory and graphics card (default: 15 minutes each); " +
                "total_seconds instead gives the whole length of the load tests, shared equally between them (one after another; with together=true each part gets all of it) - use it when the user says " +
                "\"both in 5 minutes\". Storage and network tests keep their own length. together=true loads processor, memory and graphics card at the same time, with ONE load test per part (all=true is ignored then: everything at once would hang the computer), else the tests run one after another. Name only what the user asked for. " +
                "options sets the tests' own settings as {key: value}, applied to every chosen test that has that key: cpu.stress (the full-load test: matrix, integer and hash stages in turn) takes stageSeconds, " +
                "pattern (steady or variable) and, for variable, high and low (percent of load) with highSeconds and lowSeconds; cpu.singlecore takes cores (how many at a time, 1 to the thread count), secondsPerCore and load (variable or steady); " +
                "cpu.linpack takes memory (physical = fill the RAM, virtual = RAM and page file, single = one matrix); other keys are in list_tests. " +
                "An outcome other than Passed (Failed, Cancelled, Unsupported, NotRun, Error, Inconclusive) is never to be told as a pass. Call a temperature fine only when a finding says so.",
                """{"type":"object","properties":{"areas":{"type":"array","items":{"type":"string","enum":["cpu","memory","storage","network","gpu"]}},"all":{"type":"boolean"},"tests":{"type":"array","items":{"type":"string"}},"seconds":{"type":"integer"},"minutes":{"type":"integer"},"total_seconds":{"type":"integer"},"together":{"type":"boolean"},"options":{"type":"object","additionalProperties":{"type":"string"}}}}""",
                async (a, ct) =>
                {
                    if (_testVm is not { } tests) return Json(new { error = "the tests are not available yet" });
                    static bool Flag(JsonElement a, string name) => a.ValueKind == JsonValueKind.Object && a.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
                    bool every = Flag(a, "all"), together = Flag(a, "together");
                    static int? Num(JsonElement a, string name, int scale) => a.ValueKind == JsonValueKind.Object && a.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int n) && n > 0 ? Math.Clamp(n * scale, 5, 10800) : null;
                    int? each = Num(a, "seconds", 1) ?? Num(a, "minutes", 60), whole = Num(a, "total_seconds", 1);
                    var known = tests.Rows.Select(r => r.Definition.Id.Value).ToList();
                    var ids = Texts(a, "areas").Distinct().SelectMany(x => every && AssistantTestAreas.ContainsKey(x) ? known.Where(id => id.StartsWith(x + ".", StringComparison.Ordinal) && !AssistantNeverTests.Contains(id))
                        : AssistantTestAreas.GetValueOrDefault(x) ?? []).Concat(Texts(a, "tests").Where(known.Contains)).ToHashSet();
                    // Side by side only one load test of each part: the whole set at once would hang the machine. Tests the user named by id stay.
                    if (together)
                    {
                        var named = Texts(a, "tests").ToHashSet();
                        foreach (var x in Texts(a, "areas").Distinct())
                            if (AssistantTestAreas.TryGetValue(x, out var usual) && TestEngine.LaneOf(new TestId(usual[0])) is not null && usual.FirstOrDefault(known.Contains) is { } keep)
                                ids.RemoveWhere(id => id.StartsWith(x + ".", StringComparison.Ordinal) && id != keep && !named.Contains(id));
                    }
                    if (ids.Count == 0) return Json(new { error = "name at least one area (cpu, memory, storage, network, gpu) or one test id of list_tests" });
                    // The request is fixed here, before the user is asked: the rows this machine can run, each once, at its default length, with the
                    // options (graphics card, drive) the page has now. The run uses exactly this, whatever the page is changed to meanwhile.
                    // The settings asked for in the chat, by option key; a value a choice does not have is not taken (the page's own stays).
                    var set = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    if (a.ValueKind == JsonValueKind.Object && a.TryGetProperty("options", out var given) && given.ValueKind == JsonValueKind.Object)
                        foreach (var p in given.EnumerateObject()) set[p.Name] = p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString()! : p.Value.GetRawText();
                    // `fit` is a storage test's drive and file size moved to what has room (the page's drive may be nearly full; the test would end Unsupported).
                    string ValueOf(TestOptionViewModel o, Dictionary<string, string>? fit = null) => fit is not null && fit.TryGetValue(o.Option.Key, out var f) ? f
                        : set.TryGetValue(o.Option.Key, out var v) && (!o.IsChoice || o.Choices.Any(c => c.Value == v)) && (o.Option.Kind != TestOptionKind.Integer || int.TryParse(v, out _)) ? v : o.Value;
                    string LabelOf(TestOptionViewModel o, Dictionary<string, string>? fit) { string v = ValueOf(o, fit); return o.IsChoice ? o.Choices.FirstOrDefault(c => c.Value == v)?.Label ?? v : v; }
                    Dictionary<string, string>? Fit(TestQueueRowViewModel r)
                    {
                        var drive = r.Options.FirstOrDefault(o => o.Option.Key == Diagnostics.Storage.StorageExecutor.DriveOption); var size = r.Options.FirstOrDefault(o => o.Option.Key == Diagnostics.Storage.StorageExecutor.FileMbOption);
                        if (drive is null || size is null || !int.TryParse(ValueOf(size), out int mb) || Diagnostics.Storage.StorageExecutor.Fit(ValueOf(drive), mb) is not var (d, m)) return null;
                        return new() { [Diagnostics.Storage.StorageExecutor.DriveOption] = d, [Diagnostics.Storage.StorageExecutor.FileMbOption] = m.ToString(CultureInfo.InvariantCulture) };
                    }
                    List<ChatTest>? plan = null;
                    await OnUi(() => { plan = tests.IsRunning || runner.IsBusy ? null : tests.Rows.Where(r => ids.Contains(r.Definition.Id.Value) && r.IsAvailable)
                        .Select(r => { var fit = Fit(r); return new ChatTest(r.Definition.Id.Value, r.Name, r.Definition.DefaultDurationSeconds, r.Options.Select(o => (o.Option.Key, ValueOf(o, fit))).ToList(),
                            // (shown to the user before they confirm: only the settings that matter with the choices made)
                            string.Join("، ", r.Options.Where(o => ValueOf(o, fit).Length > 0 && o.Option.Applies(k => r.Options.FirstOrDefault(x => x.Option.Key == k) is { } other ? ValueOf(other, fit) : null)).Select(o => o.Label + ": " + LabelOf(o, fit)))); })
                        .ToList(); return ""; }).ConfigureAwait(false);
                    // The load tests' length: each one's, or the whole run's shared by them (by part when side by side, since the parts then run at once).
                    if (plan is { Count: > 0 } && (each ?? whole) is { } asked)
                    {
                        var load = plan.Where(r => TestEngine.LaneOf(new TestId(r.Id)) is not null).ToList();
                        int share(ChatTest r) => whole is { } w ? Math.Max(5, w / Math.Max(1, together ? load.Count(x => TestEngine.LaneOf(new TestId(x.Id)) == TestEngine.LaneOf(new TestId(r.Id))) : load.Count)) : asked;
                        plan = [.. plan.Select(r => load.Contains(r) ? r with { Seconds = share(r) } : r)];
                    }
                    if (plan is null) return Json(new { error = "a test or a benchmark is already running; nothing was started" });
                    if (plan.Count == 0) return Json(new { error = "this computer can not run those tests" });
                    var items = plan.Select(r => (r.Shown.Length > 0 ? $"{r.Name} ({r.Shown})" : r.Name, r.Seconds.ToString(CultureInfo.InvariantCulture))).ToList();
                    if (await ask("tests", items, ct).ConfigureAwait(false) is not { } kept) return Json(new { started = false, reason = "the user declined; nothing was run" });

                    var chosen = plan.Where((_, i) => kept[i]).ToDictionary(r => r.Id);
                    return await running(new("tests", () => tests.CurrentRow is { } cur ? (cur.Name, Math.Round((tests.CurrentIndex + cur.PercentComplete) / Math.Max(1, tests.RunQueue.Count) * 100)) : null), () => withoutModel(Run, ct));
                    async Task<string> Run()
                    {
                        using var stop = ct.Register(() => _window.Dispatcher.BeginInvoke(() => { if (tests.CancelCommand.CanExecute(null)) tests.CancelCommand.Execute(null); }));
                        // The page's own settings are put back afterwards, however the run ends; the assistant only borrows the Tests page's queue.
                        List<RowState>? before = null; bool wasTogether = false;
                        // The run is watched for the judgment: each test's own span, and on an NVIDIA card what the driver says holds its clock.
                        var testEngine = _sp.GetRequiredService<TestEngine>(); var finished = new List<TestRunResult>();
                        void OnDone(TestId id, TestRunResult r) { lock (finished) if (chosen.ContainsKey(id.Value)) finished.Add(r); }
                        string? gpuName = chosen.Values.FirstOrDefault(r => r.Id.StartsWith("gpu.", StringComparison.Ordinal)) is { } g
                            ? Desktop.Services.CheckupService.GpuName(g.Options.ToDictionary(o => o.Key, o => o.Value)) : null;
                        using var watch = _sp.GetRequiredService<Desktop.Services.CheckupService>().WatchTests(gpuName);
                        testEngine.TestCompleted += OnDone;
                        try
                        {
                            string started = await ui(async () =>
                            {
                                before = [.. tests.Rows.Select(RowState.Of)]; wasTogether = tests.Together; tests.Together = together;
                                foreach (var r in tests.Rows)
                                {
                                    r.IsSelected = chosen.TryGetValue(r.Definition.Id.Value, out var want);
                                    if (want is null) continue;
                                    r.DurationText = want.Seconds.ToString(CultureInfo.InvariantCulture); r.Repeat = Diagnostics.RepeatMode.Once; r.RepeatCountText = "1";
                                    foreach ((string key, string value) in want.Options) if (r.Options.FirstOrDefault(o => o.Option.Key == key) is { } o) RowState.Set(o, value);
                                }
                                if (!tests.StartCommand.CanExecute(null)) return "refused";
                                await tests.StartCommand.ExecuteAsync(null);
                                return tests.BlockedMessage is { } why ? why : "";
                            }).ConfigureAwait(false);
                            if (started.Length > 0) return Json(new { started = false, reason = started == "refused" ? "the test queue could not start" : started });
                            List<TestRunResult> done; lock (finished) done = [.. finished];
                            var judged = watch.Judge(done);
                            return await OnUi(() => Json(new
                            {
                                started = true, together = together ? true : (bool?)null, results = tests.Rows.Where(r => chosen.ContainsKey(r.Definition.Id.Value))
                                    .Select(r => new { id = r.Definition.Id.Value, name = r.Name, outcome = r.Outcome.ToString(), errors = r.ErrorCount > 0 ? r.ErrorCount : (long?)null, detail = r.HasDetail ? Cut(r.Detail, 160) : null }),
                                judgment = judged.Select(p => new
                                {
                                    part = p.Part.ToString().ToLowerInvariant(), device = p.Name, highestTempC = p.TempMaxC is { } t ? Math.Round(t, 1) : (double?)null,
                                    medianLoadPercent = p.LoadPercent is { } l ? Math.Round(l) : (double?)null, usedFullPower = p.FullyLoaded,
                                    // Whether any finding speaks of heat: without one the temperature is a number only, never "fine".
                                    heatJudged = p.Findings.Any(f => HeatCodes.IsMatch(f.Code.ToString())),
                                    findings = p.Findings.Select(f => new { level = f.Level.ToString(), levelName = Desktop.Services.CheckupText.Level(f.Level), title = Desktop.Services.CheckupText.Title(f) }),
                                }),
                                note = judged.Count == 0 ? null : "usedFullPower is the median load over the full-load tests against 85 %; null means it was not measured. Without a finding on heat (heatJudged false) give the highest temperature as a number, with no verdict.",
                            })).ConfigureAwait(false);
                        }
                        finally
                        {
                            testEngine.TestCompleted -= OnDone;
                            if (before is { } saved)
                                await ui(() =>
                                {
                                    tests.Together = wasTogether;
                                    foreach (var s in saved) if (tests.Rows.FirstOrDefault(r => r.Definition.Id.Value == s.Id) is { } r) s.Restore(r);
                                    return Task.FromResult("");
                                }).ConfigureAwait(false);
                        }
                    }
                }),
            new("run_benchmark", "Runs real benchmarks, after the user confirmed all of them at once on the page, one after another, and returns each one's number, the best " +
                "earlier result of this computer and the change against it (positive change is better, negative is slower than the best kept). About a minute each. " +
                "Benchmarks: cpu_single, cpu_multi, cpu_render (the processor as a renderer: path tracing on all threads; cpu_render_single on one), cpu_blast (explosion), cpu_water (water filling the logo), memory, storage, gpu_rt (ray tracing), gpu_scene (3D scene; its ray-tracing switch is set on the page), gpu_ai (AI compute), gpu_video (video decode and encode, about two minutes), " +
                "network (internet speed), or all. Name them all in one call. For a trend over time use get_benchmark_history.",
                """{"type":"object","properties":{"benchmarks":{"type":"array","items":{"type":"string","enum":["all","cpu_single","cpu_multi","cpu_render","cpu_render_single","cpu_blast","cpu_water","memory","storage","gpu_rt","gpu_scene","gpu_ai","gpu_video","network"]}}},"required":["benchmarks"]}""",
                async (a, ct) =>
                {
                    var keys = Texts(a, "benchmarks").Append(Text(a, "benchmark") ?? "").Where(k => k.Length > 0).Distinct().ToList();
                    var ids = (keys.Contains("all") ? AssistantBenchmarks.Values : keys.Select(k => AssistantBenchmarks.GetValueOrDefault(k)).OfType<string>()).Distinct().ToList();
                    if (ids.Count == 0) return Json(new { error = "name at least one benchmark: " + string.Join(", ", AssistantBenchmarks.Keys) + " or all" });
                    return await RunBenchmarks(ids, false, ct).ConfigureAwait(false);
                }),
            new("run_checkup", "The app's smart diagnosis (the Diagnosis page), done here for the user: after the user confirmed on the page it runs a short sample of the Tests page's own tests " +
                "(the processor under full load in its three stages and core by core, the memory, the graphics card at full load and its memory, the system drive, the drives' health record; " +
                "one to two minutes each, about eight minutes in all), then judges the computer from how each test ended, from what the sensors read meanwhile, and from its setup " +
                "(memory, power plan, drive links and health). It does not run benchmarks. Call it whenever the user asks to diagnose, check up or troubleshoot the computer or the system as a whole. " +
                "Returns each test's outcome and the findings (level, title, text). Tell the failed tests, the problems and the things that need attention first; an outcome other than Passed is never a pass; " +
                "say only what the outcomes and findings hold, never call the computer healthy unless every test passed and no finding says otherwise.",
                """{"type":"object","properties":{}}""",
                async (_, ct) =>
                {
                    if (_testVm is not { } tests) return Json(new { error = "the tests are not available yet" });
                    List<(string Id, string Name, int Seconds)>? plan = null;
                    await OnUi(() => { plan = tests.IsRunning || runner.IsBusy ? null : [.. CheckupTests.Select(x => (x, Row: tests.Rows.FirstOrDefault(r => r.Definition.Id.Value == x.Id)))
                        .Where(p => p.Row is { IsAvailable: true }).Select(p => (p.x.Id, p.Row!.Name, p.x.Seconds))]; return ""; }).ConfigureAwait(false);
                    if (plan is null) return Json(new { error = "a test or a benchmark is already running; nothing was started" });
                    if (plan.Count == 0) return Json(new { error = "this computer can not run the diagnosis' tests" });
                    if (await ask("tests", [.. plan.Select(r => (r.Name, r.Seconds.ToString(CultureInfo.InvariantCulture)))], ct).ConfigureAwait(false) is not { } kept)
                        return Json(new { started = false, reason = "the user declined; nothing was run" });
                    var chosen = plan.Where((_, i) => kept[i]).Select(r => r.Id).ToHashSet();
                    return await running(new("tests", () => tests.CurrentRow is { } cur ? (cur.Name, Math.Round((tests.CurrentIndex + cur.PercentComplete) / Math.Max(1, tests.RunQueue.Count) * 100)) : null), () => withoutModel(Run, ct));
                    async Task<string> Run()
                    {
                        using var stop = ct.Register(() => _window.Dispatcher.BeginInvoke(() => { if (tests.CancelCommand.CanExecute(null)) tests.CancelCommand.Execute(null); }));
                        string started = await ui(async () => await RunCheckupTests(chosen.Contains) ? "" : "refused").ConfigureAwait(false);
                        if (started.Length > 0) return Json(new { started = false, reason = "the test queue could not start" });
                        // The session was judged as it ended (CheckupService); the setup is read now.
                        var service = _sp.GetRequiredService<Desktop.Services.CheckupService>();
                        var setup = (await service.SetupAsync().ConfigureAwait(false)).Select(FindingJson).ToList();
                        var ran = service.TestRuns().Where(c => chosen.Contains(c.Id)).ToList();
                        return Json(new
                        {
                            started = true,
                            results = plan.Where(p => chosen.Contains(p.Id)).Select(p => (p, Check: ran.FirstOrDefault(c => c.Id == p.Id))).Select(x => new
                            {
                                test = x.p.Name, outcome = (x.Check?.Outcome ?? Diagnostics.TestOutcome.NotRun).ToString(), outcomeText = Loc.Get($"Test_Outcome_{x.Check?.Outcome ?? Diagnostics.TestOutcome.NotRun}"),
                            }),
                            checkup = new { setup, runs = ran.Select(c => new { name = Loc.Get(c.NameKey), findings = c.Findings.Select(FindingJson) }).ToList() },
                            note = "outcome is each test's own verdict; only Passed is a pass. The findings are what the sensors showed during the tests and what the setup is.",
                        });
                    }
                }),
            new("read_feature", "Reads what one of the app's own boxes shows now: battery, usb (devices on the ports), drive_age (new or used drive), fans and gpu_fan (speeds, active profile, profile names), game_mode, power_plan, " +
                "driver_latency (the last trace), internet (tests the connection step by step), hibernate_and_page_file, wake (what wakes the computer from sleep), startup (programs and services), trend (health month by month), " +
                "windows_update, app_update, driver_backup, lights, windows_tweaks.",
                FeatureSchema, async (a, _) => await ReadFeature(Text(a, "what") ?? "", ui).ConfigureAwait(false)),
            new("set_feature", "Sets one thing the user can undo with one click, after the user confirmed on the page: fans or gpu_fan to a profile (auto, silent, standard, performance, full or a saved name), game_mode on or off, " +
                "power_plan to a plan's name from read_feature; or driver_latency start: listens for one minute for the driver that causes hitches and returns what it found. Tell only what the result says.",
                """{"type":"object","properties":{"what":{"type":"string","enum":["fans","gpu_fan","game_mode","power_plan","driver_latency"]},"value":{"type":"string"}},"required":["what","value"]}""",
                (a, ct) => SetFeature(Text(a, "what") ?? "", Text(a, "value") ?? "", ask, running, ui, ct)),
        ];
    }

    /// <summary>One program's verdict as the assistant and the page read it, in the user's language: its level, what that level suits, what the
    /// next level lacks. With <paramref name="detail"/> the tiers' own figures too.</summary>
    private static object SoftwareRow(SoftApp x, SoftMachine pc, bool detail)
    {
        var v = SoftwareCatalog.Judge(x, pc);
        var tier = v.Reached;
        return new
        {
            id = x.Id, name = x.Name, level = SoftwareCatalog.LevelName(x, v), levelName = Desktop.Localization.Loc.Get("Soft_Level_" + SoftwareCatalog.LevelName(x, v)),
            suits = tier is null ? null : Suits(x, tier),
            missingForNext = v.Missing.Select(m => ShortText(m)),
            notChecked = (v.Unchecked ?? []).Select(x => Desktop.Localization.Loc.Get("Soft_Unchecked_" + x)),
            nextLevel = v.NextTier is { } n ? TierName(n) : null,
            tiers = detail ? x.Tiers.Select(t => new { level = TierName(t), ramGb = t.RamGb, vramGb = t.VramGb, cores = t.Cores, gpu = t.Gpu, cpu = t.Cpu, publisherTarget = t.Target }) : null,
            source = detail ? x.Source : null, note = detail && x.NoteKey is { } nk ? Desktop.Localization.Loc.Get(nk) : null,
        };
    }

    /// <summary>What a tier suits, in the publisher's terms: a game's own target where it gives one (else that it names none), the tier's own
    /// wording, or its category's.</summary>
    private static string Suits(SoftApp a, SoftTier t) => a.Category == SoftCategory.Game
        ? t.Target is { } aim ? Desktop.Localization.Loc.Format("Game_Target", aim) : Desktop.Localization.Loc.Get("Game_NoTarget")
        : Desktop.Localization.Loc.Get(a.Tiers.Count == 1 ? "Soft_Scale_Single" : t.ScaleKey ?? $"Soft_Scale_{a.Category}_{t.Kind}");

    /// <summary>A tier's name: the publisher's own for one of several of a kind (Archicad's building sizes), else its kind's.</summary>
    private static string TierName(SoftTier t) => Desktop.Localization.Loc.Get(t.LabelKey ?? "Soft_Level_" + t.Kind);

    /// <summary>What a tier lacks, in words: "RAM: 32 GB needed, 16 here".</summary>
    private static string ShortText(SoftShort m) => m.Need is { } need
        ? Desktop.Localization.Loc.Format("Soft_Short_" + m.What, need.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture), m.Have?.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) ?? "—")
        : Desktop.Localization.Loc.Get("Soft_Short_" + m.What);

    /// <summary>A test as the user confirmed it from the chat: once, at this length, with these options.</summary>
    private sealed record ChatTest(string Id, string Name, int Seconds, IReadOnlyList<(string Key, string Value)> Options, string Shown);

    /// <summary>What the Tests page had on a row before the assistant borrowed it, put back afterwards.</summary>
    private sealed record RowState(string Id, bool On, string Seconds, Diagnostics.RepeatMode Repeat, string Count, IReadOnlyList<(string Key, string Value)> Options)
    {
        public static RowState Of(Desktop.ViewModels.TestQueueRowViewModel r)
            => new(r.Definition.Id.Value, r.IsSelected, r.DurationText, r.Repeat, r.RepeatCountText, [.. r.Options.Select(o => (o.Option.Key, o.IsChoice ? o.Value : o.Text))]);
        public void Restore(Desktop.ViewModels.TestQueueRowViewModel r)
        {
            r.DurationText = Seconds; r.Repeat = Repeat; r.RepeatCountText = Count;
            foreach (var (key, value) in Options) if (r.Options.FirstOrDefault(o => o.Option.Key == key) is { } o) Set(o, value);
            r.IsSelected = On;
        }
        public static void Set(Desktop.ViewModels.TestOptionViewModel o, string value)
        {
            if (o.IsChoice) { if (o.Choices.FirstOrDefault(c => c.Value == value) is { } c) o.SelectedChoice = c; } else o.Text = value;
        }
    }

    private const double StaleSeconds = 10;
    /// <summary>The checkup's findings that speak of heat, by their code.</summary>
    private static readonly System.Text.RegularExpressions.Regex HeatCodes = new("Heat|TjMax|Thermal|Hot|Ceiling");
    private static readonly System.Text.RegularExpressions.Regex NotAReading = new(@"Resolution|Critical|Warning|Limit|Threshold|\bLow\b|\bHigh\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    private static readonly JsonSerializerOptions Json_ = new() {
        // Persian goes to the model as letters: escaped (پ…) the model can not read it and makes words up in its place.
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping, PropertyNamingPolicy = JsonNamingPolicy.CamelCase, Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }, DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };
    /// <summary>A command's entry as the model and the chat get it: what it does and its warning in the user's language.</summary>
    private static object CommandRow(WinCommand c) => new
    {
        id = c.Id, title = Loc.Get("WinCmd_" + c.Id), command = c.Command, what = Loc.Get("WinCmd_" + c.Id + "_What"), warning = c.Warn ? Loc.Get("WinCmd_" + c.Id + "_Warn") : null,
        needsAdmin = c.Admin ? true : (bool?)null, appCanRun = c.Run is not null ? true : (bool?)null,
    };

    /// <summary>Runs a command of the fixed list hidden and returns what it printed. The console is switched to UTF-8 first (chcp 65001), as the
    /// programs print in the console's code page, which would garble the Persian of a Persian Windows. Stopped after a minute.</summary>
    private static async Task<(int Code, string Output)> RunCommand(string file, string args, CancellationToken ct)
    {
        var psi = new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/d /c chcp 65001 >nul & \"{file}\" {args}")
        {
            RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8, StandardErrorEncoding = System.Text.Encoding.UTF8,
        };
        using var p = System.Diagnostics.Process.Start(psi) ?? throw new InvalidOperationException("the command did not start");
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct); limit.CancelAfter(TimeSpan.FromMinutes(1));
        var output = p.StandardOutput.ReadToEndAsync(limit.Token); var error = p.StandardError.ReadToEndAsync(limit.Token);
        try { await p.WaitForExitAsync(limit.Token).ConfigureAwait(false); }
        catch (OperationCanceledException) { try { p.Kill(entireProcessTree: true); } catch (InvalidOperationException) { } throw; }
        return (p.ExitCode, await output.ConfigureAwait(false) + await error.ConfigureAwait(false));
    }
}
