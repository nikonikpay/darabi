using System.Diagnostics; using Mazesta.Core.Testing; using Mazesta.Diagnostics.Memory;
namespace Mazesta.Diagnostics.Storage;

/// <summary>
/// Shared shape of the two storage tests: pick a drive, make the scratch file, measure, verify every block
/// read back against what was written (a wrong block is a counted error), and always clean up. Real I/O
/// errors are a result too - a drive that throws while being exercised has failed the test.
/// </summary>
public abstract class StorageExecutor : ITestExecutor
{
    public const string DriveOption = "drive", FileMbOption = "fileMb";
    /// <param name="allDrives">Whether "All drives" is offered: a test goes through every drive one after the other; a benchmark is one drive's score and does not.</param>
    internal static TestOption[] CommonOptions(string fileMbDefault, bool allDrives = true) =>
    [
        new TestOption(DriveOption, "Test_Option_Drive", TestOptionKind.Choice, "", allDrives ? StorageFile.DriveChoicesWithAll : StorageFile.DriveChoices),
        new TestOption(FileMbOption, "Test_Option_FileMb", TestOptionKind.Integer, fileMbDefault)
    ];

    /// <summary>The folder a run with this drive option used (the first fixed drive when none was chosen), or null when there is none.</summary>
    public static string? TargetOf(string chosen) { try { return StorageFile.ResolveTarget(chosen); } catch (StorageUnavailableException) { return null; } }

    /// <summary>For a run the user did not set up by hand (the assistant's): the drive and file size that fit, or null when the chosen ones already do. The chosen drive
    /// stays when the file and the safety margin fit; else the fixed drive with the most room that fits it; else the file shrinks to the roomiest drive (never below 256 MB).</summary>
    public static (string Drive, int FileMb)? Fit(string chosen, int fileMb)
    {
        const long margin = 1L << 30; const int floor = 256;
        long need = StorageFile.LengthOf(fileMb) + margin;
        var drives = StorageFile.DriveChoices().Select(c => (c.Value, Free: new DriveInfo(c.Value).AvailableFreeSpace)).ToList();
        string target = chosen.Length > 0 ? chosen : drives.FirstOrDefault().Value ?? "";
        if (drives.Where(d => d.Value == target).Select(d => d.Free).DefaultIfEmpty(-1).First() >= need) return null;
        if (drives.Where(d => d.Free >= need).OrderByDescending(d => d.Free).FirstOrDefault() is { Value: not null } fits) return (fits.Value, fileMb);
        var roomiest = drives.OrderByDescending(d => d.Free).FirstOrDefault();
        long room = (roomiest.Free - margin) >> 20;
        return roomiest.Value is null || room < floor ? null : (roomiest.Value, (int)Math.Min(room - room % 64, fileMb));
    }

    public abstract TestDefinition Definition { get; }

    public Task<TestRunResult> RunAsync(TestExecutionRequest request, CancellationToken ct)
    {
        var started = request.Clock.UtcNow;
        if (request.DurationSeconds <= 0) return Task.FromResult(TestRunResult.Unsupported(Definition.Id, started, "Duration must be positive."));
        var options = request.Options ?? TestOptions.None(Definition);
        int fileMb = options.GetInt(FileMbOption);
        if (StorageFile.CheckSizeMb(fileMb) is { } invalid) return Task.FromResult(TestRunResult.Unsupported(Definition.Id, started, invalid));
        return Task.Run(() =>
        {
            long errors = 0, checks = 0; var shortOf = ShortReason.None; var details = new List<string>(); string[] targets; int tested = 0;
            try { targets = [.. StorageFile.Targets(options.Get(DriveOption))]; }
            catch (StorageUnavailableException ex) { return TestRunResult.Unsupported(Definition.Id, started, ex.Message); }
            bool many = targets.Length > 1;
            for (int i = 0; i < targets.Length; i++)
            {
                // "All drives": each gets an equal share of the time, and the bar runs across all of them.
                int at = i;
                var step = !many ? request : request with { DurationSeconds = Math.Max(1, request.DurationSeconds / targets.Length), Progress = request.Progress is null ? null : p => request.Progress(p with { PercentComplete = (at + p.PercentComplete) / targets.Length }) };
                string detail = "";
                try
                {
                    using var file = StorageFile.Create(targets[i], StorageFile.LengthOf(fileMb));
                    step.Note("Log_Storage_File", "CreateNew, FILE_FLAG_NO_BUFFERING | FILE_FLAG_WRITE_THROUGH | DELETE_ON_CLOSE", targets[i], file.Length >> 20);
                    detail = Exercise(file, step, ct, ref errors, ref checks, ref shortOf); tested++;
                }
                catch (OperationCanceledException) { return new TestRunResult(Definition.Id, TestOutcome.Cancelled, started, request.Clock.UtcNow, errors, string.Join("; ", details)); }
                catch (StorageUnavailableException ex)
                {
                    if (!many) return TestRunResult.Unsupported(Definition.Id, started, ex.Message);
                    details.Add($"{targets[i]} not tested: {ex.Message}"); continue;   // named in the result, so a skipped drive is never read as a passed one
                }
                catch (UnauthorizedAccessException ex)
                {
                    // Windows refused the test file (the program is not elevated, or a protected folder): that says nothing about the drive, so it is named as not tested, never a failure.
                    if (!many) return TestRunResult.Unsupported(Definition.Id, started, $"No access to {targets[i]}: {ex.Message} Run the program as administrator.");
                    details.Add($"{targets[i]} not tested: no access ({ex.Message}). Run the program as administrator."); continue;
                }
                catch (IOException ex)
                {
                    // Each drive's lines start with its letter, so a failure is never read as another drive's.
                    errors++; details.Add($"drive {targets[i]}"); details.Add($"I/O error while exercising the drive: {ex.Message}");
                    if (!many) return new TestRunResult(Definition.Id, TestOutcome.Failed, started, request.Clock.UtcNow, errors, string.Join("; ", details));
                    continue;
                }
                details.Add($"drive {targets[i]}"); details.Add(detail);
            }
            var joined = string.Join("; ", details);
            return tested == 0 && errors == 0 ? TestRunResult.Unsupported(Definition.Id, started, joined)
                : new TestRunResult(Definition.Id, errors > 0 ? TestOutcome.Failed : shortOf != ShortReason.None ? TestOutcome.Inconclusive : TestOutcome.Passed, started, request.Clock.UtcNow, errors, joined) { Checks = checks, Short = errors > 0 ? ShortReason.None : shortOf };
        }, CancellationToken.None);
    }

    /// <summary>Runs the measurement for the request's duration; returns the human-readable evidence and adds mismatches to <paramref name="errors"/>.
    /// A drive the time ran out on before everything was done says so in <paramref name="shortOf"/>: the run is then not a full pass.</summary>
    private protected abstract string Exercise(StorageFile file, TestExecutionRequest request, CancellationToken ct, ref long errors, ref long checks, ref ShortReason shortOf);

    protected static void Report(TestExecutionRequest request, Stopwatch clock) =>
        request.Progress?.Invoke(new TestProgress(Math.Clamp(clock.Elapsed.TotalSeconds / request.DurationSeconds, 0, 1), "Test_Status_Running"));
}

/// <summary>Whole-file sequential write then read-back, repeated for the duration. Uncached, so the speeds are the drive's.</summary>
public sealed class StorageSequentialExecutor : StorageExecutor
{
    public static readonly TestDefinition Spec = new(new TestId("storage.sequential"), "Test_Storage_Sequential", 30, CommonOptions("1024"));
    public override TestDefinition Definition => Spec;

    private protected override string Exercise(StorageFile file, TestExecutionRequest request, CancellationToken ct, ref long errors, ref long checks, ref ShortReason shortOf)
    {
        using var buffer = new NativeBlock(StorageFile.Block);
        var clock = Stopwatch.StartNew(); double writeSeconds = 0, readSeconds = 0; long bytes = 0, shortReads = 0, wrongBytes = 0; int passes = 0;
        do
        {
            var phase = Stopwatch.StartNew();
            for (long offset = 0, index = 0; offset < file.Length; offset += StorageFile.Block, index++)
            {
                ct.ThrowIfCancellationRequested();
                MemoryPatterns.Fill(buffer.Span, MemoryPatterns.RandomPass + passes * MemoryPatterns.Count, (int)index);   // the seeded random pattern, different every pass
                file.Write(buffer.Span, offset);
                Report(request, clock);
            }
            writeSeconds += phase.Elapsed.TotalSeconds; phase.Restart();
            for (long offset = 0, index = 0; offset < file.Length; offset += StorageFile.Block, index++)
            {
                ct.ThrowIfCancellationRequested();
                int read = file.Read(buffer.Span, offset);
                // A short read is counted as one error of its own kind, never as a whole block read; a full block is compared byte by byte.
                if (read < StorageFile.Block) { shortReads++; errors++; }
                else { long bad = MemoryPatterns.CountMismatches(buffer.Span, MemoryPatterns.RandomPass + passes * MemoryPatterns.Count, (int)index); wrongBytes += bad; errors += bad; }
                Report(request, clock);
            }
            readSeconds += phase.Elapsed.TotalSeconds; bytes += file.Length; passes++;
            request.Note("Log_Storage_SeqPass", "MB/s = bytes / seconds / 1e6;  every 1 MiB block read back == seeded random data", passes, file.Length / Math.Max(0.001, writeSeconds / passes) / 1e6, file.Length / Math.Max(0.001, readSeconds / passes) / 1e6);
        }
        while (clock.Elapsed.TotalSeconds < request.DurationSeconds);
        return $"sequential unbuffered write-through I/O; write {bytes / Math.Max(0.001, writeSeconds) / 1e6:F0} MB/s; read {bytes / Math.Max(0.001, readSeconds) / 1e6:F0} MB/s; verified {bytes >> 20} MiB in {passes} pass(es)"
             + (shortReads > 0 ? $"; {shortReads} short read(s)" : "") + (wrongBytes > 0 ? $"; {wrongBytes} byte(s) read back wrong" : "");
    }
}

/// <summary>Random 4 KiB write-then-read at queue depth 1, every block verified; reports IOPS and the latency percentiles of every read and
/// every write of the run (not 1/IOPS, and not only the last requests). Short reads and wrong bytes are counted apart.</summary>
public sealed class StorageRandom4kExecutor : StorageExecutor
{
    public static readonly TestDefinition Spec = new(new TestId("storage.random4k"), "Test_Storage_Random4k", 30, CommonOptions("256"));
    public override TestDefinition Definition => Spec;

    private protected override string Exercise(StorageFile file, TestExecutionRequest request, CancellationToken ct, ref long errors, ref long checks, ref ShortReason shortOf)
    {
        using var buffer = new NativeBlock(StorageFile.Block);
        // Materialise the whole file first: blocks that were never written are not tested and read back as zero without touching the media.
        for (long offset = 0, index = 0; offset < file.Length; offset += StorageFile.Block, index++) { ct.ThrowIfCancellationRequested(); MemoryPatterns.Fill(buffer.Span, MemoryPatterns.RandomPass, (int)index); file.Write(buffer.Span, offset); }
        request.Note("Log_Storage_RandStart", "offset = random(0 … size/4096) × 4096;  write 4 KiB;  read 4 KiB;  compare byte by byte;  latency of each request timed on its own");
        var random = new Random(7421); var reads = new LatencyHistogram(); var writes = new LatencyHistogram(); var pacer = new LogPacer();
        long slots = file.Length / StorageFile.Sector, operations = 0, shortReads = 0, wrongBytes = 0; double writeMs = 0, readMs = 0;
        var clock = Stopwatch.StartNew();
        do
        {
            ct.ThrowIfCancellationRequested();
            long offset = random.NextInt64(slots) * StorageFile.Sector;
            var block = buffer.Span[..StorageFile.Sector];
            MemoryPatterns.Fill(block, MemoryPatterns.RandomPass, (int)(offset / StorageFile.Sector));
            long stamp = Stopwatch.GetTimestamp(); file.Write(block, offset); double w = Stopwatch.GetElapsedTime(stamp).TotalMilliseconds;
            var back = buffer.Span.Slice(StorageFile.Block - StorageFile.Sector, StorageFile.Sector);
            stamp = Stopwatch.GetTimestamp(); int read = file.Read(back, offset); double r = Stopwatch.GetElapsedTime(stamp).TotalMilliseconds;
            if (read < StorageFile.Sector) { shortReads++; errors++; }
            else { int bad = StorageFile.Sector - CountEqual(block, back); wrongBytes += bad; errors += bad; }
            writeMs += w; readMs += r; operations++; writes.Add(w); reads.Add(r);
            if ((operations & 31) == 0) Report(request, clock);
            if ((operations & 255) == 0 && pacer.Due()) request.Note("Log_Storage_RandProgress", null, operations, writes.Percentile(0.99), reads.Percentile(0.99), errors);
        }
        while (clock.Elapsed.TotalSeconds < request.DurationSeconds);
        return $"random 4K QD1 unbuffered write-through; {operations} verified blocks; write {operations / Math.Max(0.000001, writeMs / 1000):F0} IOPS, latency {writes.Describe()}; "
             + $"read {operations / Math.Max(0.000001, readMs / 1000):F0} IOPS, latency {reads.Describe()}"
             + (shortReads > 0 ? $"; {shortReads} short read(s)" : "") + (wrongBytes > 0 ? $"; {wrongBytes} byte(s) read back wrong" : "");
    }

    private static int CountEqual(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b) { int equal = 0; for (int i = 0; i < a.Length; i++) if (a[i] == b[i]) equal++; return equal; }
}
