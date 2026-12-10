using Mazesta.Core.Hardware; using Mazesta.Core.Time; using Mazesta.Diagnostics.Benchmarks; using Xunit;
namespace Mazesta.Diagnostics.Tests;

/// <summary>The CPU render benchmark's three engines: what keeps the old list, what the default does, and that a split run files each engine apart.</summary>
public class RenderEngineTests
{
    private sealed class Fake(string id) : IBenchmark
    {
        public List<string> Engines { get; } = [];
        public TestDefinition Definition { get; } = new(new TestId(id), "Fake", 60);
        public HardwareKind Component => HardwareKind.Cpu;
        public Task<BenchmarkResult> RunAsync(TestExecutionRequest request, CancellationToken ct)
        { Engines.Add(request.Options?.Get("engine") ?? "(none)"); return Task.FromResult(BenchmarkResult.Cancelled(Definition.Id, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch)); }
    }

    [Theory, InlineData("bench.cpu.render.single"), InlineData("bench.cpu.render.multi")]
    public void The_own_engine_keeps_the_key_every_old_record_and_list_has(string id)
    {
        string old = BenchmarkRecords.RecordKey(id, null);
        Assert.EndsWith("|v=3", old); Assert.DoesNotContain("engine", old);
        Assert.Equal(old, BenchmarkRecords.RecordKey(id, new Dictionary<string, string> { ["engine"] = "own" }));
        Assert.Equal(old, BenchmarkRecords.RecordKey(id, new Dictionary<string, string> { ["engine"] = "all" }));   // the row's own figure while "all" is chosen
        Assert.Equal("", BenchmarkPeers.Settings(id, new Dictionary<string, string> { ["engine"] = "own" }));
    }

    [Theory, InlineData("bench.cpu.render.single"), InlineData("bench.cpu.render.multi")]
    public void The_other_two_engines_have_lists_of_their_own(string id)
    {
        string off = BenchmarkRecords.RecordKey(id, new Dictionary<string, string> { ["engine"] = "own-off" }), embree = BenchmarkRecords.RecordKey(id, new Dictionary<string, string> { ["engine"] = "embree" });
        Assert.Contains("engine=own-off", off); Assert.Contains("engine=embree", embree);
        Assert.NotEqual(off, embree); Assert.NotEqual(off, BenchmarkRecords.RecordKey(id, null));
        Assert.NotEqual(BenchmarkPeers.Settings(id, new Dictionary<string, string> { ["engine"] = "embree" }), BenchmarkPeers.Settings(id, new Dictionary<string, string> { ["engine"] = "own-off" }));
    }

    [Fact]
    public void The_default_is_three_runs_one_per_engine_and_a_chosen_engine_runs_alone()
    {
        var render = new Fake("bench.cpu.render.multi");
        Assert.Equal(["own", "own-off", "embree"], BenchmarkRunner.Split(new(render, 60, new Dictionary<string, string>())).Select(j => j.Options["engine"]));
        Assert.Equal(3, BenchmarkRunner.Split(new(render, 60, new Dictionary<string, string> { ["engine"] = "all" })).Count);
        var one = BenchmarkRunner.Split(new(render, 60, new Dictionary<string, string> { ["engine"] = "embree" }));
        Assert.Single(one); Assert.Equal("embree", one[0].Options["engine"]);
        Assert.Single(BenchmarkRunner.Split(new(new Fake("bench.cpu.7zip"), 60, new Dictionary<string, string>())));   // another benchmark is never split
    }

    [Fact]
    public async Task A_queue_with_the_default_runs_every_engine_once_and_files_each_under_its_own_options()
    {
        var render = new Fake("bench.cpu.render.multi"); var runner = new BenchmarkRunner([render], new SystemClock(), null); var finished = new List<string?>();
        runner.Finished += r => finished.Add(r.Options?.GetValueOrDefault("engine"));
        var runs = await runner.RunQueueAsync([new(render, 60, new Dictionary<string, string>())]);
        Assert.Equal(["own", "own-off", "embree"], render.Engines); Assert.Equal(3, runs.Count); Assert.Equal(["own", "own-off", "embree"], finished);
    }

    [Fact]
    public async Task A_single_run_with_the_default_is_also_all_three()
    {
        var render = new Fake("bench.cpu.render.single"); var runner = new BenchmarkRunner([render], new SystemClock(), null);
        Assert.NotNull(await runner.RunAsync(render, 60, new Dictionary<string, string>()));
        Assert.Equal(3, render.Engines.Count);
    }
}
