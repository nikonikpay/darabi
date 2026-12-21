using Microsoft.Extensions.Logging;
using System.Text.Json; using Mazesta.Core.Testing; using Mazesta.Desktop.Localization; using Mazesta.Desktop.ViewModels; using Mazesta.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
namespace Mazesta.App;

public sealed partial class WebBridge
{
    private void RegisterTests()
    {
        // One Test Center for the session (the engine is a singleton): the page is rebuilt on every visit, its state is not.
        var tests = _testVm = _sp.GetRequiredService<Func<TestCenterViewModel>>()();
        _cleanup.Add(tests.Dispose);
        tests.ThermalLimits = () => new(_config.TrayCpuAlertC, _config.TrayGpuAlertC, _config.TrayGpuHotSpotAlertC, _config.TrayVramAlertC, _config.TraySsdAlertC, TimeSpan.FromMinutes(Math.Max(1, _config.TrayHoldMinutes)));
        var engine = _sp.GetRequiredService<TestEngine>();
        // How a result is shown is one rule for every page and report (ShownRule); the saved outcome stays as it is.
        static ShownResult Shown(TestQueueRowViewModel r) => ShownRule.Of(r.Outcome == TestOutcome.Inconclusive, r.ErrorCount, r.Checks, r.Short);
        static string ShownOutcome(TestQueueRowViewModel r) => Shown(r) switch { ShownResult.Passed => nameof(TestOutcome.Passed), ShownResult.NotChecked => nameof(ShownResult.NotChecked), _ => r.Outcome.ToString() };
        static string ShownText(TestQueueRowViewModel r) => Shown(r) switch { ShownResult.Passed => Loc.Get("Test_Outcome_Passed"), ShownResult.NotChecked => Words.NotCheckedName, _ => r.OutcomeText };
        // "No error" is said apart from the recommendation, so only the recommendation is marked.
        static bool IsRam(TestQueueRowViewModel r) => r.Definition.Id.Value.StartsWith("memory.", StringComparison.Ordinal);
        static string? Lead(TestQueueRowViewModel r) => Shown(r) == ShownResult.Passed ? string.Join(" ", new[] { Words.NoError, Words.Checked(r.TestedBytes, IsRam(r)) }.OfType<string>()) : null;
        static string? Advice(TestQueueRowViewModel r) => Shown(r) switch
        {
            ShownResult.Passed => Words.MoreTime(r.Short, IsRam(r), r.RanSeconds, r.Definition.DefaultDurationSeconds),
            ShownResult.NotChecked => Words.NotCheckedNote, _ => r.Advice,
        };
        // The live monitor's "now": which test of the queue is running, how far it is, and since when.
        // Side by side, "now" is every test under way: their names together, and the progress of the one furthest behind.
        object? Current() => tests.RunningRows is { Count: > 1 } live ? new
        {
            id = live[0].Definition.Id.Value, name = string.Join(" + ", live.Select(x => x.Name)), index = tests.CurrentIndex + 1, total = tests.RunQueue.Count, percent = live.Min(x => x.PercentComplete),
            status = live[0].StatusText, outcome = ShownOutcome(live[0]), outcomeText = ShownText(live[0]), startedAt = tests.CurrentStartedAt?.ToUnixTimeMilliseconds(), parallel = (bool?)true,
        } : tests.CurrentRow is { } r ? new
        {
            id = r.Definition.Id.Value, name = r.Name, index = tests.CurrentIndex + 1, total = tests.RunQueue.Count, percent = r.PercentComplete, status = r.StatusText,
            outcome = ShownOutcome(r), outcomeText = ShownText(r), startedAt = tests.CurrentStartedAt?.ToUnixTimeMilliseconds(), parallel = (bool?)null,
        } : null;
        // A log line as key and arguments: the page words it in its language (numbers in its digits); '@' arguments are keys themselves (a
        // test's name, an outcome). The formula or command stays exactly as written.
        static object LogLine(TestLogEntry e) => new
        {
            at = e.At.ToLocalTime().ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture), test = e.Test?.Value, level = e.Level.ToString(),
            key = e.Key, args = e.Args, formula = e.Formula,
        };
        // The live log is kept in memory: the lines that say where a session is (a test begins or ends, a stage begins) also go to the
        // app's log file, which is still there after a reset.
        void OnLogged(TestLogEntry e)
        {
            Push("testlog", LogLine(e));
            if (e.Level != TestLogLevel.Step || e.Key.EndsWith("_Stage", StringComparison.Ordinal)) _log.LogInformation("Test log: {Test} {Key} [{Args}]", e.Test?.Value, e.Key, string.Join(", ", e.Args));
        }
        // A drive's read/write error met by a storage test is kept with its date (shown on the storage page until it fades or is set aside).
        void OnStorageDone(TestId id, TestRunResult r)
        {
            if (!id.Value.StartsWith("storage.", StringComparison.Ordinal) || r.Outcome != TestOutcome.Failed || r.Detail is null) return;
            var file = Mazesta.Persistence.IoFaultFile.FileIn(_paths); var all = Mazesta.Persistence.IoFaultFile.Read(file);
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(r.Detail, @"drive ([A-Za-z]:\\); I/O error"))
            { string k = m.Groups[1].Value.ToUpperInvariant(); all[k] = Mazesta.Core.Health.IoLedger.Record(all.GetValueOrDefault(k), DateTimeOffset.UtcNow); }
            Mazesta.Persistence.IoFaultFile.Write(file, all);
        }
        engine.TestCompleted += OnStorageDone; _cleanup.Add(() => engine.TestCompleted -= OnStorageDone);
        engine.Logged += OnLogged; _cleanup.Add(() => engine.Logged -= OnLogged);
        Method("tests.log", _ => engine.RecentLog().Select(LogLine));
        var checkupService = _sp.GetRequiredService<Desktop.Services.CheckupService>();
        var checks = new Dictionary<string, object[]>();
        void ReadChecks() { checks = checkupService.TestRuns().Where(c => c.Findings.Count > 0).ToDictionary(c => c.Id, c => c.Findings.Select(FindingJson).ToArray()); }
        ReadChecks();
        static Desktop.Services.TestDetailText.DetailView View(string? detail) => Desktop.Services.TestDetailText.View(detail);
        object State() => new
        {
            running = tests.IsRunning, together = tests.Together, thermalStop = tests.ThermalStop, thermalLimits = new { cpu = _config.TrayCpuAlertC, gpu = _config.TrayGpuAlertC, hotspot = _config.TrayGpuHotSpotAlertC, vram = _config.TrayVramAlertC, drive = _config.TraySsdAlertC, minutes = _config.TrayHoldMinutes }, current = Current(), profileNote = tests.ProfileNote,
            profiles = TestProfiles.All.Select(p => new { id = p.Id, name = Loc.Get(p.NameKey), minutes = (int)Math.Round(p.Seconds / 60.0) }), canStart = tests.StartCommand.CanExecute(null), incomplete = tests.IncompleteSessionMessage, blocked = tests.BlockedMessage,
            repeatModes = TestQueueRowViewModel.RepeatModes.Select(m => new { value = m.ToString(), label = Loc.Get($"Test_Repeat_{m}") }),
            rows = tests.Rows.Select(r => new
            {
                id = r.Definition.Id.Value, name = r.Name, selected = r.IsSelected, parallel = r.Parallel, duration = r.DurationText, repeat = r.Repeat.ToString(), count = r.RepeatCountText,
                options = r.Options.Select(Option), error = r.ValidationError, outcome = ShownOutcome(r), outcomeText = ShownText(r), cleanShort = Shown(r) == ShownResult.Passed, lead = Lead(r), coverage = Shown(r) == ShownResult.Passed ? Words.Coverage(r.Short, IsRam(r)) : null,
                percent = r.PercentComplete, status = r.StatusText, errors = r.HasErrors ? r.ErrorsText : null, detail = r.Detail, figures = View(r.Detail).Figures.Select(f => new { name = f.Name, value = f.Value, note = f.Note }), detailLines = View(r.Detail).Lines.Select(l => new { text = l.Text, lat = l.Latin }), advice = Advice(r), unavailable = r.UnavailableText,
                // What the monitor's record of this test's last run says about the part it loaded (the diagnosis' rules), once the session has ended.
                checkup = !tests.IsRunning && checks.TryGetValue(r.Definition.Id.Value, out var found) && r.Outcome is not (TestOutcome.NotRun or TestOutcome.Running) ? found : null,
            }),
        };
        Mirror("tests", tests, State, tests.Rows);
        void OnChecked() { ReadChecks(); PushSoon("tests", State); }
        checkupService.Changed += OnChecked; _cleanup.Add(() => checkupService.Changed -= OnChecked);
        void OnJudged(Desktop.Services.CheckupService.SessionJudgment j) => Push("testdone", SessionVerdict(j));
        checkupService.SessionJudged += OnJudged; _cleanup.Add(() => checkupService.SessionJudged -= OnJudged);
        foreach (var o in tests.Rows.SelectMany(r => r.Options)) o.PropertyChanged += (_, _) => PushSoon("tests", State);   // the rows' options are not in a collection the mirror sees

        Method("tests.state", _ => { if (!tests.IsRunning) foreach (var r in tests.Rows) r.RefreshAvailability(); return State(); });   // (asked again: a card back from a driver reset is runnable again)
        Method("tests.set", p =>
        {
            var row = tests.Rows.FirstOrDefault(r => r.Definition.Id.Value == Str(p, "id")) ?? throw new ArgumentException("unknown test");
            string value = Str(p, "value");
            switch (Str(p, "field"))
            {
                case "selected": row.IsSelected = Bool(p, "value"); break;
                case "duration": row.DurationText = value; break;
                case "repeat": row.Repeat = Enum.Parse<RepeatMode>(value); break;
                case "count": row.RepeatCountText = value; break;
                case "parallel": row.Parallel = Bool(p, "value"); break;
                case "option": SetOption(row.Options, Str(p, "key"), value); break;
                default: throw new ArgumentException("unknown field");
            }
            return null;
        });
        MethodAsync("tests.exec", async p =>
        {
            switch (Str(p, "cmd"))
            {
                case "start": if (tests.StartCommand.CanExecute(null)) await tests.StartCommand.ExecuteAsync(null); break;
                case "cancel": if (tests.CancelCommand.CanExecute(null)) tests.CancelCommand.Execute(null); break;
                case "selectAll": tests.SelectAllCommand.Execute(null); break;
                case "durationAll": if (!tests.IsRunning) tests.SetAllDurations(Str(p, "value")); break;
                case "clear": tests.ClearSelectionCommand.Execute(null); break;
                case "dismissIncomplete": tests.DismissIncompleteSessionCommand.Execute(null); break;
                case "together": if (!tests.IsRunning) tests.Together = Bool(p, "value"); break;
                case "thermal": if (!tests.IsRunning) tests.ThermalStop = Bool(p, "value"); break;
                case "profile": if (!tests.IsRunning) tests.ApplyProfile(Str(p, "id")); break;
                default: throw new ArgumentException("unknown command");
            }
            return null;
        });
    }

    private static object Option(TestOptionViewModel o) => new
    {
        key = o.Option.Key, label = o.Label, kind = o.Option.Kind.ToString(), value = o.IsChoice ? o.SelectedChoice?.Value : o.Text,
        choices = o.IsChoice ? o.Choices.Select(c => new { value = c.Value, label = c.Label }) : null, when = o.Option.When,
    };

    private static void SetOption(IReadOnlyList<TestOptionViewModel> options, string key, string value)
    {
        var o = options.FirstOrDefault(x => x.Option.Key == key) ?? throw new ArgumentException("unknown option");
        if (o.IsChoice) o.SelectedChoice = o.Choices.FirstOrDefault(c => c.Value == value); else o.Text = value;
    }

    /// <summary>What the page's end-of-session window says: per part (processor, memory, graphics card, drives, the rest) how many of its tests passed,
    /// what failed, its hottest reading and load where they were judged, and the diagnosis' findings, with a level the worst of them sets.</summary>
    /// <summary>The mean of the frame rates the scene tests measured ("... 196.1 FPS average" in their evidence), or null when none drew a scene.</summary>
    private static double? FramesPerSecond(IEnumerable<string?> details)
    {
        var rates = details.Select(d => d is null ? null : System.Text.RegularExpressions.Regex.Match(d, @"(\d+(?:[.,]\d+)?) FPS average"))
            .Where(m => m is { Success: true }).Select(m => double.Parse(m!.Groups[1].Value.Replace(',', '.'), System.Globalization.CultureInfo.InvariantCulture)).ToList();
        return rates.Count == 0 ? null : Math.Round(rates.Average());
    }

    /// <summary>The reports' own wording, in the app's language.</summary>
    private static Reporting.ReportText Words => Reporting.ReportText.For(Loc.IsRtl ? "fa" : "en");

    private object SessionVerdict(Desktop.Services.CheckupService.SessionJudgment j)
    {
        static string PartOf(string id) => id.Split('.')[0] switch { "cpu" => "Cpu", "memory" => "Memory", "gpu" => "Gpu", "storage" => "Storage", _ => "System" };
        string Name(TestId id) => j.Queue.FirstOrDefault(q => q.Definition.Id == id)?.Definition.NameKey is { } k ? Loc.Get(k) : id.Value;
        string[] order = ["Cpu", "Memory", "Gpu", "Storage", "System"];
        var groups = j.Results.GroupBy(r => PartOf(r.Id.Value)).Select(g => (g.Key, Runs: g.ToList())).ToList();
        // A part none of whose own tests ran is shown when it got hot beside the ones that did (a drive in a graphics test, the card in the power test).
        groups.AddRange(j.Parts.Where(p => p.Findings.Any(f => f.Level >= Mazesta.Core.Health.Checkup.FindingLevel.Attention)).Select(p => p.Part.ToString())
            .Concat(j.Trip is { } over ? [Mazesta.Core.Health.ThermalGuard.PartOf(over.Sensor).ToString()] : []).Distinct().Where(k => groups.All(g => g.Key != k)).ToList().Select(k => (k, new List<TestRunResult>())));
        var parts = groups.OrderBy(g => Array.IndexOf(order, g.Key)).Select(g =>
        {
            var judged = j.Parts.FirstOrDefault(p => p.Part.ToString() == g.Key);
            var findings = judged?.Findings ?? [];
            static ShownResult Shown(TestRunResult r) => ShownRule.Of(r.Outcome == TestOutcome.Inconclusive, r.ErrorCount, r.Checks, r.Short);
            var clean = g.Runs.Where(r => Shown(r) == ShownResult.Passed).ToList();
            int passed = g.Runs.Count(r => r.Outcome == TestOutcome.Passed) + clean.Count, failed = g.Runs.Count(r => r.Outcome is TestOutcome.Failed or TestOutcome.Error);
            bool unsure = g.Runs.Any(r => r.Outcome is TestOutcome.Inconclusive or TestOutcome.Cancelled or TestOutcome.Unsupported && Shown(r) != ShownResult.Passed);
            bool stopped = j.Trip is { } tr && Mazesta.Core.Health.ThermalGuard.PartOf(tr.Sensor).ToString() == g.Key;
            string level = failed > 0 || stopped || findings.Any(f => f.Level == Mazesta.Core.Health.Checkup.FindingLevel.Problem) ? "Problem"
                : unsure || findings.Any(f => f.Level == Mazesta.Core.Health.Checkup.FindingLevel.Attention) ? "Attention" : "Good";
            // The memory's and the drives' sentences speak of wrong data: a part that only got hot says that instead.
            bool heatOnly = level != "Good" && failed == 0 && (g.Runs.Count == 0 || g.Key is "Memory" or "Storage" && (stopped || findings.Any(f => f.Level >= Mazesta.Core.Health.Checkup.FindingLevel.Attention)));
            bool partial = level == "Good" && clean.Count > 0;
            var timeNotes = g.Runs.Where(r => Shown(r) != ShownResult.Raw).Select(r => Shown(r) == ShownResult.NotChecked
                ? new { name = Name(r.Id), ok = string.Join(" ", Words.NotCheckedName + ".", Words.NotCheckedNote), coverage = (string?)null, advice = (string?)null }
                : new
                {
                    name = Name(r.Id), ok = string.Join(" ", new[] { Words.NoError, Words.Checked(r.TestedBytes, g.Key == "Memory") }.OfType<string>()),
                    coverage = Words.Coverage(r.Short, g.Key == "Memory"),
                    advice = Words.MoreTime(r.Short, g.Key == "Memory", ((r.FinishedAt ?? r.StartedAt) - r.StartedAt).TotalSeconds, j.Queue.FirstOrDefault(q => q.Definition.Id == r.Id)?.Definition.DefaultDurationSeconds),
                }).ToList();
            return new
            {
                partial, timeNotes,
                // Something besides these notes is open (a test that failed, was stopped or ended without a known reason): the part's own sentence is kept.
                open = level != "Good",
                // The sentence about heat and clocks only when the monitor's record of them was judged (a run too short, or no sensors: only the tests' word).
                part = g.Key, level, name = judged?.Name, say = heatOnly ? "Done_Heat" : level == "Good" && g.Key is "Cpu" or "Gpu" && judged is null ? "Done_Passed_Good" : $"Done_{g.Key}_{level}", passed, failed, total = g.Runs.Count(),
                errors = g.Runs.Sum(r => r.ErrorCount),
                tempMax = judged?.TempMaxC, load = judged?.LoadPercent, fps = g.Key == "Gpu" ? FramesPerSecond(g.Runs.Select(r => r.Detail)) : null, temps = judged?.Temps?.Select(x => new { key = x.Key, value = x.C }),
                tests = g.Runs.Select(r => new { id = r.Id.Value, name = Name(r.Id), outcome = r.Outcome.ToString(), outcomeText = Loc.Get("Test_Outcome_" + r.Outcome), seconds = Math.Max(0, Math.Round(((r.FinishedAt ?? r.StartedAt) - r.StartedAt).TotalSeconds)) }),
                findings = findings.Select(FindingJson),
            };
        }).ToList();
        object? trip = j.Trip is { } t ? new
        {
            sensor = "Thermal_" + t.Sensor, value = Math.Round(t.ValueC), limit = Math.Round(t.LimitC), sustained = t.Sustained, minutes = Math.Max(1, _config.TrayHoldMinutes),
            tests = (j.TripTests ?? []).Select(Name),
        } : null;
        string overall = trip is not null || parts.Any(p => p.level == "Problem") ? "Problem" : parts.Any(p => p.level == "Attention") ? "Attention" : "Good";
        return new { trip, parts, level = overall, onlyPartial = overall == "Good" && parts.Any(p => p.partial) };
    }
}
