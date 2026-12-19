using Xunit;
using Mazesta.Diagnostics.Tests.Fakes; using Mazesta.Diagnostics.Whea; using Mazesta.Persistence; using Microsoft.Extensions.Logging.Abstractions;
namespace Mazesta.Diagnostics.Tests;

public class TestEngineTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 9, 18, 0, 0, 0, TimeSpan.Zero);
    private static readonly TestDefinition Def1 = new(new TestId("fake.a"), "Test_Fake_A", 5);
    private static readonly TestDefinition Def2 = new(new TestId("fake.b"), "Test_Fake_B", 5);
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "mazesta-diag-tests-" + Guid.NewGuid().ToString("N"));
    public TestEngineTests() => Directory.CreateDirectory(_dir);
    public void Dispose() => Directory.Delete(_dir, true);

    private JsonStore<TestSessionCheckpoint> Store() => new(Path.Combine(_dir, "checkpoint.json"), new SchemaMigrator([]), TestSessionCheckpoint.CurrentSchemaVersion, NullLogger.Instance);
    private static QueuedTest Once(TestDefinition d, int seconds) => new(d, seconds, RepeatMode.Once, 1);
    private static TestRunResult Passed(TestId id, TestExecutionRequest r, long errors = 0, string? detail = null) => new(id, TestOutcome.Passed, r.Clock.UtcNow, r.Clock.UtcNow, errors, detail);

    [Fact] public async Task Queue_runs_every_item_in_order_and_marks_the_checkpoint_completed()
    {
        var order = new List<string>();
        var e1 = new FakeTestExecutor(Def1, (r, ct) => { order.Add("a"); return Task.FromResult(Passed(Def1.Id, r)); });
        var e2 = new FakeTestExecutor(Def2, (r, ct) => { order.Add("b"); return Task.FromResult(Passed(Def2.Id, r)); });
        var store = Store();
        var engine = new TestEngine([e1, e2], store, new FakeClock(T0));
        var completed = new List<TestOutcome>();
        engine.TestCompleted += (_, r) => completed.Add(r.Outcome);

        await engine.RunAsync([Once(Def1, 5), Once(Def2, 5)], CancellationToken.None);

        Assert.Equal(["a", "b"], order);
        Assert.Equal([TestOutcome.Passed, TestOutcome.Passed], completed);
        Assert.Equal(TestEngineState.Stopped, engine.State);
        Assert.Null(engine.FindIncompleteSession());   // saved Completed = true, so nothing looks like a crash
    }

    [Fact] public async Task Tests_marked_parallel_run_at_the_same_time_and_before_the_rest()
    {
        var gate = new TaskCompletionSource(); var order = new List<string>(); int together = 0, most = 0;
        async Task<TestRunResult> Side(string name, TestId id, TestExecutionRequest r)
        {
            lock (order) { order.Add(name); most = Math.Max(most, ++together); if (together == 2) gate.TrySetResult(); }
            await gate.Task.WaitAsync(TimeSpan.FromSeconds(5));   // neither ends until both have started: only a concurrent run passes
            lock (order) together--;
            return Passed(id, r);
        }
        var def3 = new TestDefinition(new TestId("fake.c"), "Test_Fake_C", 5);
        var e1 = new FakeTestExecutor(Def1, (r, ct) => Side("a", Def1.Id, r)); var e2 = new FakeTestExecutor(Def2, (r, ct) => Side("b", Def2.Id, r));
        var e3 = new FakeTestExecutor(def3, (r, ct) => { lock (order) order.Add("c"); return Task.FromResult(Passed(def3.Id, r)); });
        var engine = new TestEngine([e1, e2, e3], Store(), new FakeClock(T0));

        await engine.RunAsync([Once(def3, 5), Once(Def1, 5) with { Parallel = true }, Once(Def2, 5) with { Parallel = true }], CancellationToken.None);

        Assert.Equal(2, most); Assert.Equal("c", order[^1]);
    }

    [Fact] public async Task A_flood_of_progress_reports_reaches_the_page_a_few_times_with_the_first_and_the_end_among_them()
    {
        var e1 = new FakeTestExecutor(Def1, (r, ct) => { for (int i = 0; i <= 100_000; i++) r.Progress?.Invoke(new TestProgress(i / 100_000.0, "Test_Status_Running")); return Task.FromResult(Passed(Def1.Id, r)); });
        var engine = new TestEngine([e1], Store(), new FakeClock(T0));
        var seen = new List<double>();
        engine.TestProgressChanged += (_, p) => seen.Add(p.PercentComplete);

        await engine.RunAsync([Once(Def1, 5)], CancellationToken.None);

        Assert.True(seen.Count is >= 2 and < 100, $"{seen.Count} updates");
        Assert.Equal(0, seen[0]); Assert.Equal(1, seen[^1]);
    }

    [Fact] public async Task Cancelling_before_an_item_starts_reports_it_Cancelled_without_calling_its_executor()
    {
        var cts = new CancellationTokenSource();
        var e1 = new FakeTestExecutor(Def1, (r, ct) => { cts.Cancel(); return Task.FromResult(Passed(Def1.Id, r)); });
        var e2 = new FakeTestExecutor(Def2, (r, ct) => Task.FromResult(Passed(Def2.Id, r)));
        var engine = new TestEngine([e1, e2], Store(), new FakeClock(T0));
        var results = new Dictionary<string, TestOutcome>();
        engine.TestCompleted += (id, r) => results[id.Value] = r.Outcome;

        await engine.RunAsync([Once(Def1, 5), Once(Def2, 5)], cts.Token);

        Assert.Equal(TestOutcome.Passed, results["fake.a"]);
        Assert.Equal(TestOutcome.Cancelled, results["fake.b"]);
        Assert.Equal(0, e2.CallCount);   // never invoked - cancellation was caught before the call, not inside it
    }

    [Fact] public async Task Queue_entry_with_no_registered_executor_is_Unsupported_not_an_exception()
    {
        var engine = new TestEngine([], Store(), new FakeClock(T0));
        TestRunResult? result = null; engine.TestCompleted += (_, r) => result = r;

        await engine.RunAsync([Once(Def1, 5)], CancellationToken.None);

        Assert.Equal(TestOutcome.Unsupported, result!.Outcome);
    }

    [Fact] public async Task Count_repeat_runs_the_executor_exactly_that_many_times_and_sums_errors()
    {
        var e1 = new FakeTestExecutor(Def1, (r, ct) => Task.FromResult(Passed(Def1.Id, r, errors: 1)));
        var engine = new TestEngine([e1], Store(), new FakeClock(T0));
        TestRunResult? result = null; engine.TestCompleted += (_, r) => result = r;

        await engine.RunAsync([new QueuedTest(Def1, 5, RepeatMode.Count, 3)], CancellationToken.None);

        Assert.Equal(3, e1.CallCount);
        Assert.Equal(TestOutcome.Passed, result!.Outcome);
        Assert.Equal(3, result.ErrorCount);   // 1 error reported per iteration, 3 iterations
    }

    [Fact] public async Task Unlimited_repeat_stops_at_cancellation_instead_of_looping_forever()
    {
        var cts = new CancellationTokenSource();
        // Cancel from inside the third call so the loop's own re-check (not an external timer) is what stops it.
        int calls = 0;
        var e2 = new FakeTestExecutor(Def2, (r, ct) => { calls++; if (calls == 3) cts.Cancel(); return Task.FromResult(Passed(Def2.Id, r)); });
        var engine = new TestEngine([e2], Store(), new FakeClock(T0));
        TestRunResult? result = null; engine.TestCompleted += (_, r) => result = r;

        await engine.RunAsync([new QueuedTest(Def2, 5, RepeatMode.Unlimited, 0)], cts.Token);

        Assert.Equal(3, calls);
        Assert.Equal(TestOutcome.Cancelled, result!.Outcome);   // the 3rd call itself passed, but the loop noticed the cancel before a 4th
    }

    [Fact] public async Task A_passed_result_still_carries_its_executor_s_detail_text()
    {
        // Regression test: RunQueuedAsync used to only copy TestRunResult.Detail across when an
        // iteration's outcome was NOT Passed, so a passing executor's own evidence (thread count,
        // iterations, measured load - CpuMatrixStressExecutor's real payload) was silently dropped
        // and the Test Center row showed nothing. Caught by actually running the published app, not
        // by any test that existed before this one.
        var e1 = new FakeTestExecutor(Def1, (r, ct) => Task.FromResult(Passed(Def1.Id, r, detail: "threads=4; iterations=9001")));
        var engine = new TestEngine([e1], Store(), new FakeClock(T0));
        TestRunResult? result = null; engine.TestCompleted += (_, r) => result = r;

        await engine.RunAsync([Once(Def1, 5)], CancellationToken.None);

        Assert.Equal(TestOutcome.Passed, result!.Outcome);
        Assert.Equal("threads=4; iterations=9001", result.Detail);
    }

    [Fact] public async Task A_failure_on_one_loop_is_not_hidden_by_later_clean_loops()
    {
        // Same class of bug as the Detail one: last-iteration-wins would let loop 3's clean Passed
        // overwrite loop 2's Failed outcome and its evidence.
        int calls = 0;
        var e1 = new FakeTestExecutor(Def1, (r, ct) => Task.FromResult(++calls == 2
            ? new TestRunResult(Def1.Id, TestOutcome.Failed, r.Clock.UtcNow, r.Clock.UtcNow, 1, "mismatch on loop 2")
            : Passed(Def1.Id, r, detail: $"clean loop {calls}")));
        var engine = new TestEngine([e1], Store(), new FakeClock(T0));
        TestRunResult? result = null; engine.TestCompleted += (_, r) => result = r;

        await engine.RunAsync([new QueuedTest(Def1, 5, RepeatMode.Count, 3)], CancellationToken.None);

        Assert.Equal(3, calls);
        Assert.Equal(TestOutcome.Failed, result!.Outcome);
        Assert.Equal(1, result.ErrorCount);
        Assert.Equal("mismatch on loop 2", result.Detail);
    }

    [Fact] public async Task Cancelling_after_a_failed_loop_still_reports_Failed()
    {
        var cts = new CancellationTokenSource();
        var e1 = new FakeTestExecutor(Def1, (r, ct) => { cts.Cancel(); return Task.FromResult(new TestRunResult(Def1.Id, TestOutcome.Failed, r.Clock.UtcNow, r.Clock.UtcNow, 2, "bad")); });
        var engine = new TestEngine([e1], Store(), new FakeClock(T0));
        TestRunResult? result = null; engine.TestCompleted += (_, r) => result = r;

        await engine.RunAsync([new QueuedTest(Def1, 5, RepeatMode.Unlimited, 0)], cts.Token);

        Assert.Equal(TestOutcome.Failed, result!.Outcome);
        Assert.Equal(2, result.ErrorCount);
    }

    [Fact] public void FindIncompleteSession_reports_a_checkpoint_left_over_from_a_crash()
    {
        var store = Store();
        store.Save(new TestSessionCheckpoint { SessionId = "s1", QueueTestIds = ["fake.a"], CurrentIndex = 0, StartedAt = T0, LastUpdatedAt = T0, Completed = false });
        var engine = new TestEngine([], store, new FakeClock(T0));

        var found = engine.FindIncompleteSession();
        Assert.NotNull(found); Assert.Equal("s1", found!.SessionId);

        engine.DismissIncompleteSession();
        Assert.Null(engine.FindIncompleteSession());
    }

    [Fact] public async Task An_executor_that_throws_is_an_Error_not_a_hardware_failure_and_the_queue_goes_on()
    {
        var e1 = new FakeTestExecutor(Def1, (r, ct) => throw new OutOfMemoryException("no room"));
        var e2 = new FakeTestExecutor(Def2, (r, ct) => Task.FromResult(Passed(Def2.Id, r)));
        var engine = new TestEngine([e1, e2], Store(), new FakeClock(T0));
        var results = new Dictionary<string, TestRunResult>(); engine.TestCompleted += (id, r) => results[id.Value] = r;

        await engine.RunAsync([new QueuedTest(Def1, 5, RepeatMode.Count, 3), Once(Def2, 5)], CancellationToken.None);

        Assert.Equal(TestOutcome.Error, results["fake.a"].Outcome);
        Assert.Equal(0, results["fake.a"].ErrorCount);   // the app broke; nothing is counted against the part
        Assert.Contains("OutOfMemoryException", results["fake.a"].Detail);
        Assert.Equal(1, e1.CallCount);                    // an Error stops the repeats: the next loop would break the same way
        Assert.Equal(TestOutcome.Passed, results["fake.b"].Outcome);
        Assert.Null(engine.FindIncompleteSession());
    }

    [Fact] public async Task A_fault_that_escapes_the_queue_leaves_the_checkpoint_incomplete_at_the_item_it_was_on()
    {
        var e1 = new FakeTestExecutor(Def1, (r, ct) => Task.FromResult(Passed(Def1.Id, r)));
        var e2 = new FakeTestExecutor(Def2, (r, ct) => Task.FromResult(Passed(Def2.Id, r)));
        var engine = new TestEngine([e1, e2], Store(), new FakeClock(T0));
        engine.TestStarted += id => { if (id == Def2.Id) throw new InvalidOperationException("listener broke"); };

        await Assert.ThrowsAsync<InvalidOperationException>(() => engine.RunAsync([Once(Def1, 5), Once(Def2, 5)], CancellationToken.None));

        var left = engine.FindIncompleteSession();
        Assert.NotNull(left);
        Assert.Equal(1, left!.CurrentIndex);   // not the end of the queue, not Completed
        Assert.Equal(TestEngineState.Stopped, engine.State);
    }

    [Fact] public void Combine_ranks_Failed_over_Error_over_Unsupported_over_Cancelled_over_Inconclusive_over_Passed()
    {
        TestRunResult R(TestOutcome o) => new(Def1.Id, o, T0, T0, 0, o.ToString());
        TestOutcome[] order = [TestOutcome.Passed, TestOutcome.Inconclusive, TestOutcome.Cancelled, TestOutcome.Unsupported, TestOutcome.Error, TestOutcome.Failed];
        for (int i = 1; i < order.Length; i++)
        {
            Assert.Equal(order[i], R(order[i - 1]).Combine(R(order[i])).Outcome);
            Assert.Equal(order[i], R(order[i]).Combine(R(order[i - 1])).Outcome);
        }
    }

    [Fact] public async Task A_queue_does_not_start_while_another_load_holds_the_gate()
    {
        var gate = new WorkloadGate();
        var e1 = new FakeTestExecutor(Def1, (r, ct) => Task.FromResult(Passed(Def1.Id, r)));
        var engine = new TestEngine([e1], Store(), new FakeClock(T0), gate: gate);
        using (gate.TryEnter(Workload.Benchmark))
        {
            var e = await Assert.ThrowsAsync<WorkloadBusyException>(() => engine.RunAsync([Once(Def1, 5)], CancellationToken.None));
            Assert.Equal(Workload.Benchmark, e.Holder);
            Assert.Equal(0, e1.CallCount);
            Assert.Equal(TestEngineState.Idle, engine.State);
        }
        await engine.RunAsync([Once(Def1, 5)], CancellationToken.None);   // released: it runs, and gives the gate back
        Assert.Equal(1, e1.CallCount);
        Assert.Null(gate.Holder);
    }

    [Fact] public void The_gate_admits_one_holder_and_a_lease_released_twice_frees_it_once()
    {
        var gate = new WorkloadGate();
        var lease = gate.TryEnter(Workload.Tuning);
        Assert.NotNull(lease);
        Assert.Null(gate.TryEnter(Workload.Tests));
        lease!.Dispose();
        var next = gate.TryEnter(Workload.Tests);
        lease.Dispose();                        // a stale lease must not free the new holder
        Assert.Equal(Workload.Tests, gate.Holder);
        next!.Dispose();
    }

    [Fact] public async Task The_log_says_which_test_runs_and_carries_the_test_s_own_lines_tagged_with_it()
    {
        var e1 = new FakeTestExecutor(Def1, (r, ct) => { r.Note("Log_Fake_Step", "x = y·z", 42, 1.5); return Task.FromResult(Passed(Def1.Id, r, detail: "evidence")); });
        var engine = new TestEngine([e1], Store(), new FakeClock(T0));
        var live = new List<TestLogEntry>(); engine.Logged += live.Add;

        await engine.RunAsync([Once(Def1, 5)], CancellationToken.None);

        Assert.Equal(["Log_Session_Start", "Log_Test_Start", "Log_Fake_Step", "Log_Test_End", "Log_Session_End"], live.Select(l => l.Key));
        var step = live.Single(l => l.Key == "Log_Fake_Step");
        Assert.Equal(Def1.Id, step.Test); Assert.Equal(["42", "1.5"], step.Args); Assert.Equal("x = y·z", step.Formula);
        Assert.Equal(["@Test_Fake_A", "@Test_Outcome_Passed", "0"], live.Single(l => l.Key == "Log_Test_End").Args);
        Assert.Equal(live, engine.RecentLog());   // a page opened later gets the same lines
    }

    private sealed class FixedStorageEvents(params Storage.StorageEvent[] events) : Storage.IStorageEventSource { public IReadOnlyList<Storage.StorageEvent> Since(DateTimeOffset start) => events; }

    [Fact] public async Task Storage_events_during_a_test_are_evidence_and_never_its_verdict()
    {
        var e1 = new FakeTestExecutor(Def1, (r, ct) => Task.FromResult(Passed(Def1.Id, r, detail: "ok")));
        var events = new FixedStorageEvents(new(T0, "disk", 153, "Warning", "Disk 3", "The IO operation at logical block address 0x15ac8 for Disk 3 was retried."),
            new(T0, "disk", 153, "Warning", "Disk 3", "retried again"), new(T0, "stornvme", 129, "Warning", "RaidPort1", @"Reset to device, \Device\RaidPort1, was issued."));
        var engine = new TestEngine([e1], Store(), new FakeClock(T0), storageEvents: events);
        TestRunResult? result = null; engine.TestCompleted += (_, r) => result = r;

        await engine.RunAsync([Once(Def1, 5)], CancellationToken.None);

        Assert.Equal(TestOutcome.Passed, result!.Outcome);
        Assert.Contains("disk 153 ×2 (Disk 3), stornvme 129 ×1 (RaidPort1)", result.Detail);
        Assert.Contains("not proof of a failing drive", result.Detail);
    }

    [Theory]
    [InlineData(@"An error was detected on device \Device\Harddisk3\DR8 during a paging operation.", @"\Device\Harddisk3\DR8")]
    [InlineData(@"The IO operation at logical block address 0x15ac8 for Disk 3 (PDO name: \Device\000000f8) was retried.", "Disk 3")]
    [InlineData("The default transaction resource manager on volume I: encountered an error", "volume I:")]
    public void The_device_an_event_names_is_found_in_its_text(string text, string device) => Assert.Equal(device, Storage.StorageEventSource.DeviceIn(text));

    [Fact] public async Task A_session_that_breaks_off_keeps_the_results_of_the_tests_that_had_ended()
    {
        var e1 = new FakeTestExecutor(Def1, (r, ct) => Task.FromResult(new TestRunResult(Def1.Id, TestOutcome.Failed, r.Clock.UtcNow, r.Clock.UtcNow, 3, "bad")));
        var e2 = new FakeTestExecutor(Def2, (r, ct) => Task.FromResult(Passed(Def2.Id, r)));
        var engine = new TestEngine([e1, e2], Store(), new FakeClock(T0));
        engine.TestStarted += id => { if (id == Def2.Id) throw new InvalidOperationException("the process died here"); };

        await Assert.ThrowsAsync<InvalidOperationException>(() => engine.RunAsync([Once(Def1, 5), Once(Def2, 5)], CancellationToken.None));

        var left = engine.FindIncompleteSession()!;
        var done = Assert.Single(left.Finished);
        Assert.Equal(("fake.a", "Failed", 3L), (done.TestId, done.Outcome, done.ErrorCount));
    }

    [Fact] public void A_version_1_checkpoint_reads_as_version_2_with_nothing_finished()
    {
        File.WriteAllText(Path.Combine(_dir, "checkpoint.json"), """{"schemaVersion":1,"sessionId":"old","queueTestIds":["fake.a"],"currentIndex":0,"completed":false}""");
        var store = new JsonStore<TestSessionCheckpoint>(Path.Combine(_dir, "checkpoint.json"), new SchemaMigrator([new CheckpointV1ToV2()]), TestSessionCheckpoint.CurrentSchemaVersion, NullLogger.Instance);
        var cp = new TestEngine([], store, new FakeClock(T0)).FindIncompleteSession()!;
        Assert.Equal("old", cp.SessionId); Assert.Empty(cp.Finished); Assert.Equal(2, cp.SchemaVersion);
    }

    [Fact] public async Task Errors_found_before_a_cancel_keep_the_test_Failed()
    {
        var e1 = new FakeTestExecutor(Def1, (r, ct) => Task.FromResult(new TestRunResult(Def1.Id, TestOutcome.Cancelled, r.Clock.UtcNow, r.Clock.UtcNow, 2, "2 wrong words")));
        var engine = new TestEngine([e1], Store(), new FakeClock(T0));
        TestRunResult? result = null; engine.TestCompleted += (_, r) => result = r;
        await engine.RunAsync([Once(Def1, 5)], CancellationToken.None);
        Assert.Equal(TestOutcome.Failed, result!.Outcome); Assert.Equal(2, result.ErrorCount); Assert.Contains("stopped before its time was up", result.Detail);
    }
}
