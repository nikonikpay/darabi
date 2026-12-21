using Mazesta.Core.Inventory; using Mazesta.Core.Testing;
namespace Mazesta.Reporting;

/// <summary>Error: the test itself broke (never a hardware fault). Inconclusive: no error was seen but the test could not cover what it was
/// asked to. Both make the report Incomplete; appended so older reports read the same.</summary>
public enum ReportOutcome { Passed, Failed, Cancelled, Unsupported, NotRun, Error, Inconclusive }

/// <summary>Passed only when every test that was asked for ran and passed. A cancelled, unsupported or never-run test makes the
/// report Incomplete - a skipped test is never presented as a pass (spec §8).</summary>
public enum ReportVerdict { Passed, Failed, Incomplete }

/// <summary>A test session (tests, with a verdict), or a benchmark run on its own: measurements with no verdict at all, since a speed
/// number is neither a pass nor a fail.</summary>
public enum ReportKind { TestSession, Benchmark }

public sealed record TestEntry(string Id, string Name, ReportOutcome Outcome, DateTimeOffset StartedAt, DateTimeOffset FinishedAt, double DurationSeconds,
    long ErrorCount, string? Detail, IReadOnlyDictionary<string, string> Options,
    string? Advice = null, double? FullSeconds = null,   // Advice: what to make of a failed or inconclusive result, in the report's language; FullSeconds: how long the test takes in full (both absent in older reports)
    long Checks = 0, ShortReason Short = ShortReason.None, long TestedBytes = 0)   // what the run really checked and why it is short (absent in older reports, which then show as saved)
{
    /// <summary>How the result is shown (<see cref="ShownRule"/>); the saved outcome stays as it is.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public ShownResult Shown => ShownRule.Of(Outcome == ReportOutcome.Inconclusive, ErrorCount, Checks, Short);

    /// <summary>No error, something really was checked, only short of a full result: shown as passed with the warning.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool CleanButShort => Shown == ShownResult.Passed;

    [System.Text.Json.Serialization.JsonIgnore]
    public bool NothingChecked => Shown == ShownResult.NotChecked;

    [System.Text.Json.Serialization.JsonIgnore]
    public ReportOutcome ShownOutcome => CleanButShort ? ReportOutcome.Passed : Outcome;

    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsMemory => Id.StartsWith("memory.", StringComparison.Ordinal);

    /// <summary>The drive check reads what the drives already say, in no time: when it is inconclusive a drive is wearing out, which more time would not change.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Attention => Outcome == ReportOutcome.Inconclusive && Id == "storage.smart";
}

public sealed record TracePoint(double Seconds, double Value);

/// <summary>One measured sensor over the session window. Everything comes from the readings the monitor recorded; a sensor without samples is not listed.</summary>
public sealed record SensorSummary(string Id, string Hardware, string Name, string Kind, string Unit, double Min, double Average, double Max, int Samples, IReadOnlyList<TracePoint> Trace,
    string? Role = null);   // the sensor's role (CpuPackageTemp, GpuHotSpotTemp…); absent in reports saved before it was recorded

/// <summary>The highest reading of one sensor between <see cref="From"/> and <see cref="To"/> - one test's or benchmark's own run - from every
/// recorded sample, not the down-sampled trace.</summary>
public sealed record WindowPeak(DateTimeOffset From, DateTimeOffset To, string SensorId, double Max);

/// <summary>One measured benchmark number as it was shown to the technician (Name already localised, like a test name).</summary>
public sealed record BenchmarkMetricEntry(string Name, double Value, string Unit, string? Key = null);   // Key: the metric's own id, which the summary picks its main figures by; absent in older reports

/// <summary>A finished benchmark run. Benchmarks measure, they do not pass or fail, so they never change the report verdict.</summary>
public sealed record BenchmarkEntry(string Id, string Name, DateTimeOffset FinishedAt, IReadOnlyList<BenchmarkMetricEntry> Metrics, string? Detail, DateTimeOffset? StartedAt = null);

/// <summary>One checkup finding as it was worded for the technician (Level is Good, Note, Attention or Problem; Subject names the device or benchmark it
/// is about). A finding does not change the verdict: tests pass or fail on their own evidence, a finding explains what the measurements show.</summary>
public sealed record FindingEntry(string Level, string Title, string Text, string? Hint, string? Subject, IReadOnlyList<FindingMeasure> Measures, string? Source = null);
public sealed record FindingMeasure(string Name, string Value);

/// <summary>What the sensors read during one test's own run (min, average, max and a trace measured from the test's start), so every figure and chart belongs to a named test.</summary>
public sealed record TestSensorSet(string TestId, IReadOnlyList<SensorSummary> Sensors);

public sealed record ReportCounts(int Total, int Passed, int Failed, int Cancelled, int Unsupported, int NotRun, long Errors);

public sealed record SessionReport(int SchemaVersion, string Id, DateTimeOffset CreatedAt, DateTimeOffset StartedAt, DateTimeOffset FinishedAt, string ShopName, string AppVersion,
    ReportVerdict? Verdict, ReportCounts Counts, IReadOnlyList<TestEntry> Tests, IReadOnlyList<SensorSummary> Sensors, HardwareInventory Machine, IReadOnlyList<BenchmarkEntry>? Benchmarks = null,
    ReportKind Kind = ReportKind.TestSession,   // absent (TestSession) in reports saved before benchmark reports existed
    string? ServiceNumber = null,               // the shop's job number the technician entered (spec 7.1); absent when none was
    IReadOnlyList<WindowPeak>? Peaks = null,   // each test's and benchmark's own peak readings; absent in older reports
    IReadOnlyList<FindingEntry>? Findings = null,
    string? ServiceNotes = null,
    string? ServiceStage = null,
    IReadOnlyList<TestSensorSet>? TestSensors = null)   // each test's own sensor figures and traces; absent in older reports. "Before" or "After" the service, as the technician marked the report; absent when not marked.  // what the technician did on the customer's system, written before the report goes to the site; absent when none   // the checkup's findings; absent in older reports and where nothing was judged
{
    public const int CurrentSchemaVersion = 1;

    /// <summary>The verdict as shown: a session whose only shortfalls are clean runs that really checked something reads as passed. The saved
    /// <see cref="Verdict"/> stays.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public ReportVerdict? ShownVerdict => Verdict == ReportVerdict.Incomplete && Tests.Count > 0 && Tests.All(t => t.ShownOutcome == ReportOutcome.Passed) ? ReportVerdict.Passed : Verdict;

    /// <summary>A verdict raised to passed beside a finding that asks to be looked at, or a full pass beside a problem (a part that ran too hot): it says so instead of a plain pass.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool ShownNeedsAttention => ShownVerdict == ReportVerdict.Passed && (Findings ?? []).Any(f => f.Level is "Problem" || f.Level is "Attention" && Verdict != ShownVerdict);

    [System.Text.Json.Serialization.JsonIgnore]
    public ReportCounts ShownCounts => Counts with { Passed = Counts.Passed + Tests.Count(t => t.CleanButShort), NotRun = Counts.NotRun + Tests.Count(t => t.NothingChecked) };   // a run that checked nothing is "not done"
    public double DurationSeconds => Math.Max(0, (FinishedAt - StartedAt).TotalSeconds);

    public static SessionReport Create(string shopName, string appVersion, DateTimeOffset createdAt, IReadOnlyList<TestEntry> tests, IReadOnlyList<SensorSummary> sensors, HardwareInventory machine, string? id = null, IReadOnlyList<BenchmarkEntry>? benchmarks = null, string? serviceNumber = null)
    {
        var counts = new ReportCounts(tests.Count, tests.Count(t => t.Outcome == ReportOutcome.Passed), tests.Count(t => t.Outcome == ReportOutcome.Failed), tests.Count(t => t.Outcome == ReportOutcome.Cancelled),
            tests.Count(t => t.Outcome == ReportOutcome.Unsupported), tests.Count(t => t.Outcome == ReportOutcome.NotRun), tests.Sum(t => t.ErrorCount));
        var verdict = counts.Failed > 0 ? ReportVerdict.Failed : counts.Total > 0 && counts.Passed == counts.Total ? ReportVerdict.Passed : ReportVerdict.Incomplete;
        var started = tests.Count > 0 ? tests.Min(t => t.StartedAt) : createdAt; var finished = tests.Count > 0 ? tests.Max(t => t.FinishedAt) : createdAt;
        return new(CurrentSchemaVersion, id ?? Guid.NewGuid().ToString("N"), createdAt, started, finished, shopName, appVersion, verdict, counts, tests, sensors, machine, benchmarks is { Count: > 0 } ? benchmarks : null, ReportKind.TestSession, Service(serviceNumber));
    }

    /// <summary>A report of one or more benchmark runs on their own, spanning the runs.</summary>
    public static SessionReport CreateBenchmark(string shopName, string appVersion, DateTimeOffset createdAt, IReadOnlyList<BenchmarkEntry> benchmarks, IReadOnlyList<SensorSummary> sensors, HardwareInventory machine, string? serviceNumber = null)
        => new(CurrentSchemaVersion, Guid.NewGuid().ToString("N"), createdAt, benchmarks.Min(b => b.StartedAt ?? b.FinishedAt), benchmarks.Max(b => b.FinishedAt), shopName, appVersion,
            null, new(0, 0, 0, 0, 0, 0, 0), [], sensors, machine, benchmarks, ReportKind.Benchmark, Service(serviceNumber));

    private static string? Service(string? number) => string.IsNullOrWhiteSpace(number) ? null : number.Trim();
}
