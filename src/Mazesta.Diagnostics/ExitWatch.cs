using System.Diagnostics; using System.Text.Json; using System.Text.Json.Serialization;
namespace Mazesta.Diagnostics;

[JsonConverter(typeof(JsonStringEnumConverter<ExitStatus>))]
public enum ExitStatus { Pending, Survived, AppCrashed, SystemCrash, Interrupted, Inconclusive, NotTested }

/// <summary>One observation of this program's own exit. Pending until the whole window has passed: a machine that dies meanwhile leaves it so.</summary>
public sealed record ExitObservation
{
    public string RunId { get; init; } = "";
    public ExitStatus Status { get; init; } = ExitStatus.Pending;
    public string Phase { get; init; } = "";
    public DateTimeOffset StartedAt { get; init; }
    public DateTimeOffset UpdatedAt { get; init; }
    public DateTimeOffset? ClosedAt { get; init; }
    public DateTimeOffset BootTime { get; init; }
    public long UptimeMs { get; init; }
    public int AppPid { get; init; }
    public long AppStartTicks { get; init; }
    public int WatcherPid { get; init; }
    public int? ExitCode { get; init; }
    public int ObserveSeconds { get; init; }
    public string? StopCode { get; init; }
    public string? Note { get; init; }
}

/// <summary>
/// Watches the program's natural exit from a small process of its own that opens no sensor, driver or service, keeps a record on disk, and
/// ends when the window has passed. It never ends a process, closes another program or restarts Windows. What a record left Pending means is
/// worked out at the next start from Windows' own logs (<see cref="SessionBreak"/>): an unexpected restart with no bug check is
/// "interrupted", never a blue screen.
/// </summary>
public static class ExitWatch
{
    public const string Argument = "--exit-watch";
    public const int DefaultObserveSeconds = 300;
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static ExitObservation? Load(string file)
    {
        try { return File.Exists(file) ? JsonSerializer.Deserialize<ExitObservation>(File.ReadAllText(file), Options) : null; }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Written beside, flushed to the disk, then put in place: a reset leaves the old record or the new one, never half of one.</summary>
    public static void Save(string file, ExitObservation o)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        string temp = file + ".tmp";
        using (var s = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None)) { JsonSerializer.Serialize(s, o, Options); s.Flush(flushToDisk: true); }
        File.Move(temp, file, overwrite: true);
    }

    public static ExitObservation New(int observeSeconds, DateTimeOffset now, DateTimeOffset bootTime)
    {
        using var me = Process.GetCurrentProcess();
        return new() { RunId = Guid.NewGuid().ToString("N"), StartedAt = now, UpdatedAt = now, BootTime = bootTime, UptimeMs = Environment.TickCount64, AppPid = me.Id, AppStartTicks = me.StartTime.ToUniversalTime().Ticks, ObserveSeconds = observeSeconds, Phase = "asked" };
    }

    /// <summary>The watcher process's body.</summary>
    public static int Watch(string file, Func<DateTimeOffset, int>? hardwareErrors = null, TimeSpan? exitWait = null)
    {
        if (Load(file) is not { Status: ExitStatus.Pending } o) return 2;
        string run = o.RunId;
        bool Put(ExitObservation next)
        {
            if (Load(file)?.RunId != run) return false;   // another observation has started: this one's answer must not be written over it
            o = next with { UpdatedAt = DateTimeOffset.UtcNow };
            Save(file, o); return true;
        }
        Process? app = null;
        try
        {
            try
            {
                app = Process.GetProcessById(o.AppPid);
                if (app.StartTime.ToUniversalTime().Ticks != o.AppStartTicks) { app.Dispose(); app = null; }
                else _ = app.SafeHandle;   // held before it ends, or the exit code cannot be read
            }
            catch (ArgumentException) { app = null; }
            if (app is null) { Put(o with { Status = ExitStatus.NotTested, Note = "the program had already ended when the watch began, so its exit code and moment are unknown" }); return 0; }
            if (!Put(o with { Phase = "waiting for the program to end", WatcherPid = Environment.ProcessId })) return 0;
            if (!app.WaitForExit(exitWait ?? TimeSpan.FromMinutes(3))) { Put(o with { Status = ExitStatus.NotTested, Note = "the program did not end; the full exit was not tested" }); return 0; }
            int code = app.ExitCode;
            if (!Put(o with { Phase = "watching after the exit", ExitCode = code, ClosedAt = DateTimeOffset.UtcNow })) return 0;
            var window = TimeSpan.FromSeconds(o.ObserveSeconds); var waited = Stopwatch.StartNew();
            while (waited.Elapsed < window)
            {
                Thread.Sleep((int)Math.Clamp((window - waited.Elapsed).TotalMilliseconds, 1, 5000));
                if (!Put(o)) return 0;
            }
            int events = 0;
            try { events = hardwareErrors?.Invoke(o.StartedAt) ?? 0; } catch (Exception e) when (e is System.Diagnostics.Eventing.Reader.EventLogException or UnauthorizedAccessException) { }
            Put(o with
            {
                Phase = "done", Status = code == 0 ? ExitStatus.Survived : ExitStatus.AppCrashed,
                Note = events > 0 ? $"Windows logged {events} hardware error record(s) (WHEA) in the window" : null,
            });
            return 0;
        }
        finally { app?.Dispose(); }
    }

    /// <summary>What a record still Pending means, when its watcher is gone.</summary>
    public static ExitObservation Reconcile(ExitObservation o, DateTimeOffset bootTime, IReadOnlyList<BreakEvent> events, bool watcherAlive)
    {
        if (o.Status != ExitStatus.Pending || watcherAlive) return o;
        var why = SessionBreak.Classify(o.UpdatedAt, bootTime, events);
        string where = o.ClosedAt is null ? "before the program had ended" : "after the program had ended";
        return why.Cause switch
        {
            BreakCause.BlueScreen => o with { Status = ExitStatus.SystemCrash, StopCode = why.Code, Note = $"Windows logged a bug check {where}; this does not say which part caused it" },
            BreakCause.PowerLoss or BreakCause.Restarted => o with { Status = ExitStatus.Interrupted, Note = $"the machine restarted {where} with no bug check on record; this is not evidence of a blue screen or of bad RAM" },
            _ => o with { Status = ExitStatus.Inconclusive, Note = $"the watch ended {where} without finishing, while Windows kept running" },
        };
    }

    public static bool Alive(int pid)
    {
        if (pid <= 0) return false;
        try { using var p = Process.GetProcessById(pid); return !p.HasExited; }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return false; }
    }
}
