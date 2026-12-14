using Xunit; using Mazesta.Diagnostics.Memory; using Mazesta.Diagnostics.Tests.Fakes;
namespace Mazesta.Diagnostics.Tests;

public class MemoryCycleAndExitTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 14, 0, 0, 0, TimeSpan.Zero);
    private const long GiB = 1L << 30;
    private sealed class FixedProbe(long total, long available) : IMemoryProbe { public MemoryStatus Read() => new(total, available); }
    private sealed class Host(Func<int, long, bool, Action<string>, int> run) : IMemoryWorkerHost
    {
        public Task<int> RunAsync(int seconds, long bytes, bool witness, Action<string> line, CancellationToken ct) => Task.Run(() => run(seconds, bytes, witness, line));
    }
    private static Task<TestRunResult> Run(IMemoryWorkerHost host, int seconds, int sizeMb) => new MemoryCycleExecutor(new FixedProbe(64 * GiB, 60 * GiB), host)
        .RunAsync(new(seconds, new FakeClock(T0), null, null, new TestOptions(MemoryCycleExecutor.Definition, new Dictionary<string, string> { [MemoryPatternExecutor.SizeOption] = sizeMb.ToString() })), CancellationToken.None);

    [Theory] [InlineData(true)] [InlineData(false)]
    public void A_real_cycle_lets_go_takes_again_reads_clean_and_ends_normally(bool witness)
    {
        var said = new List<string>();
        Assert.Equal(0, MemoryCycleWorker.Run(2, 256L << 20, witness, l => { lock (said) said.Add(l); }, CancellationToken.None));
        Assert.Contains(said, l => l.StartsWith("result errors=0 blocks=4 ")); Assert.Equal("phase exit", said[^1]);
        Assert.Contains(witness ? "phase witness kept, the rest freed" : "phase all freed", said);
    }

    [Fact] public async Task A_worker_that_ends_on_its_own_is_a_process_failure_not_a_data_error()
    {
        var r = await Run(new Host((_, _, _, line) => { line("phase free"); return unchecked((int)0xC0000005); }), 60, 128);
        Assert.Equal(TestOutcome.Error, r.Outcome); Assert.Equal(0, r.ErrorCount); Assert.Contains("process failure (not a data error)", r.Detail); Assert.Contains("in phase 'free'", r.Detail);
    }

    [Fact] public async Task A_wrong_word_in_a_cycle_fails_and_sizes_and_the_witness_alternate()
    {
        var asked = new List<(long, bool)>(); int n = 0;
        var r = await Run(new Host((_, bytes, witness, line) =>
        {
            asked.Add((bytes >> 20, witness));
            if (n++ == 1) line("fault first wrong word at 10:00:00 during 'load'");
            line($"result errors={(n == 2 ? 1 : 0)} blocks={bytes >> 26} locked={bytes >> 26} checks=3"); return 0;
        }), 60, 640);
        Assert.Equal(TestOutcome.Failed, r.Outcome); Assert.Equal(1, r.ErrorCount); Assert.Contains("first wrong word", r.Detail);
        Assert.Equal([(640L, true), (384L, false), (512L, true)], asked);
    }

    private static ExitObservation Pending(DateTimeOffset? closed) => new() { RunId = "a", StartedAt = T0, UpdatedAt = T0.AddMinutes(1), ClosedAt = closed, BootTime = T0.AddHours(-1) };
    private static BreakEvent Event(string provider, int id, string? text = null) => new(T0.AddMinutes(2), provider, id, text);

    [Fact] public void A_pending_exit_record_is_judged_from_what_windows_logged_and_event_41_alone_is_no_blue_screen()
    {
        var boot = T0.AddMinutes(3);
        var power = ExitWatch.Reconcile(Pending(T0.AddSeconds(30)), boot, [Event("Microsoft-Windows-Kernel-Power", 41)], false);
        Assert.Equal(ExitStatus.Interrupted, power.Status); Assert.Contains("after the program had ended", power.Note);
        var bsod = ExitWatch.Reconcile(Pending(null), boot, [Event("Microsoft-Windows-Kernel-Power", 41), Event("Microsoft-Windows-WER-SystemErrorReporting", 1001, "bugcheck was 0x0000001a")], false);
        Assert.Equal((ExitStatus.SystemCrash, "0x0000001a"), (bsod.Status, bsod.StopCode)); Assert.Contains("before the program had ended", bsod.Note);
        Assert.Equal(ExitStatus.Inconclusive, ExitWatch.Reconcile(Pending(null), T0.AddHours(-1), [], false).Status);
        Assert.Equal(ExitStatus.Pending, ExitWatch.Reconcile(Pending(null), boot, [], true).Status);   // still being watched
    }

    [Fact] public void The_record_survives_a_round_trip_and_a_watch_with_no_program_left_says_not_tested()
    {
        string file = Path.Combine(Path.GetTempPath(), "mazesta-exit-" + Guid.NewGuid().ToString("N"), "exit-watch.json");
        try
        {
            ExitWatch.Save(file, Pending(null) with { AppPid = int.MaxValue - 1 });
            Assert.Equal("a", ExitWatch.Load(file)!.RunId);
            Assert.Equal(0, ExitWatch.Watch(file));
            Assert.Equal(ExitStatus.NotTested, ExitWatch.Load(file)!.Status);
        }
        finally { Directory.Delete(Path.GetDirectoryName(file)!, true); }
    }
}
