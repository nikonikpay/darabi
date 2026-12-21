using Xunit;
using Mazesta.Core.Hardware; using Mazesta.Core.Health; using Mazesta.Core.Providers; using Mazesta.Diagnostics.Benchmarks; using Mazesta.Diagnostics.Memory; using Mazesta.Diagnostics.Tests.Fakes; using Mazesta.Monitoring; using Mazesta.Persistence; using Microsoft.Extensions.Logging.Abstractions;
namespace Mazesta.Diagnostics.Tests;

/// <summary>A part at its ceiling ends a session or a benchmark whatever the settings say, and the result says why.</summary>
public class ThermalWatchTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 22, 0, 0, 0, TimeSpan.Zero);
    private readonly string _dir = Directory.CreateTempSubdirectory("mazesta-thermal-tests-").FullName;
    public void Dispose() => Directory.Delete(_dir, true);

    private sealed class Sensors : ISensorProvider
    {
        public double Vram = 60, Drive = 40; public DateTimeOffset? DriveReadAt; public List<PollRequest> Requests { get; } = [];
        private readonly HardwareNode[] _nodes = [Node(HardwareKind.Gpu, "gpu/x", SensorRole.GpuVramTemp), Node(HardwareKind.Storage, "storage/x", SensorRole.StorageTemp)];
        public string Name => "fake"; public ProviderStatus Status => ProviderStatus.Ready(2); public IReadOnlyList<HardwareNode> Hardware => _nodes;
        public event Action<ProviderStatus>? StatusChanged { add { } remove { } }
        public void Start() { }
        public PollResult Poll(PollRequest r) { Requests.Add(r); return new([new(_nodes[0].Sensors[0].Id, Vram, r.Now, DataQuality.Ok, Name), new(_nodes[1].Sensors[0].Id, Drive, DriveReadAt ?? r.Now, DataQuality.Ok, Name)], _nodes.ToDictionary(n => n.Id, _ => NodeStatus.Healthy(r.Now))); }
        public void Dispose() { }
        private static HardwareNode Node(HardwareKind kind, string id, SensorRole role)
        { var hid = new HardwareId(id); return new(hid, kind, HardwareVendor.Unknown, id, null, true, [new(SensorId.Create(hid, "temperature/0"), hid, "t", SensorKind.Temperature, Unit.Celsius, role, 0)]); }
    }

    private static (PollingEngine Engine, Sensors Sensors, FakeClock Clock) Build()
    {
        var clock = new FakeClock(T0); var sensors = new Sensors(); var engine = new PollingEngine(sensors, clock, new MonitoringOptions(), new BoundedEventLog(clock, NullLogger.Instance));
        engine.PrepareForManualTicks(); return (engine, sensors, clock);
    }
    private static void Tick(PollingEngine engine, FakeClock clock, int times) { for (int i = 0; i < times; i++) { clock.Advance(TimeSpan.FromSeconds(2)); engine.TickOnce(); } }

    [Fact] public async Task A_session_without_limits_is_stopped_at_the_ceiling_and_the_test_is_not_a_pass()
    {
        var (live, sensors, clock) = Build(); var def = new TestDefinition(new TestId("gpu.fake"), "Test_Fake_A", 5); TestRunResult? got = null;
        var exec = new FakeTestExecutor(def, (r, ct) =>
        {
            sensors.Vram = 111; Tick(live, clock, 1); Assert.False(ct.IsCancellationRequested); Tick(live, clock, 1); Assert.True(ct.IsCancellationRequested);
            return Task.FromResult(new TestRunResult(def.Id, TestOutcome.Cancelled, T0, r.Clock.UtcNow, 0, null));
        });
        var engine = new TestEngine([exec], new JsonStore<TestSessionCheckpoint>(Path.Combine(_dir, "c.json"), new SchemaMigrator([]), TestSessionCheckpoint.CurrentSchemaVersion, NullLogger.Instance), clock, live);
        engine.TestCompleted += (_, r) => got = r;
        await engine.RunAsync([new QueuedTest(def, 5, RepeatMode.Once, 1)]);
        Assert.Equal(ThermalSensor.GpuVram, engine.LastTrip!.Sensor); Assert.Equal(TestOutcome.Cancelled, got!.Outcome); Assert.Contains("GpuVram reached 111 °C (ceiling 110 °C)", got.Detail);
    }

    private sealed class HotBenchmark(Action heat) : IBenchmark
    {
        public TestDefinition Definition { get; } = new(new TestId("bench.gpu.fake"), "Bench_Cpu_Single", 5); public HardwareKind Component => HardwareKind.Gpu;
        public Task<BenchmarkResult> RunAsync(TestExecutionRequest request, CancellationToken ct) { heat(); ct.ThrowIfCancellationRequested(); throw new InvalidOperationException("was not stopped"); }
    }

    [Fact] public async Task A_benchmark_is_stopped_at_the_ceiling_and_says_so()
    {
        var (live, sensors, clock) = Build(); var bench = new HotBenchmark(() => { sensors.Vram = 111; Tick(live, clock, 2); });
        BenchmarkResult? got = null; var runner = new BenchmarkRunner([bench], clock, live); runner.Finished += r => got = r.Result;
        await runner.RunAsync(bench, 5, new Dictionary<string, string>());
        Assert.Equal(BenchmarkStatus.Cancelled, got!.Status); Assert.Contains("ceiling 110 °C", got.Detail);
    }

    [Fact] public void One_bad_drive_reading_repeated_until_the_next_read_does_not_stop_the_run()
    {
        var (live, sensors, clock) = Build(); int stops = 0; sensors.Drive = 120; sensors.DriveReadAt = T0.AddSeconds(1);
        using var watch = new Evidence.ThermalWatch(live, null, readDrives: true, _ => stops++);
        Tick(live, clock, 10); Assert.Equal(0, stops);
        sensors.DriveReadAt = null; Tick(live, clock, 1); Assert.Equal(1, stops);   // read again and still as hot
    }

    [Fact] public void Drives_are_read_every_half_minute_while_tests_run_not_every_quarter_hour()
    {
        var (live, sensors, clock) = Build(); int Reads() => sensors.Requests.Count(r => r.NodesToUpdate.Any(n => n.Value == "storage/x"));
        using (new Evidence.ThermalWatch(live, null, readDrives: true, _ => { })) Tick(live, clock, 60);   // two minutes
        Assert.InRange(Reads(), 4, 6);
        int before = Reads(); Tick(live, clock, 60); Assert.InRange(Reads() - before, 0, 1);
    }

    [Fact] public void Bit_fade_counts_each_lost_byte_and_names_where_it_was()
    {
        var block = new byte[4096]; Array.Fill(block, (byte)0xFF); var seen = new List<long>();
        Assert.Equal(0, MemoryBitFadeExecutor.Faded(block, 0xFF, (_, _, _) => seen.Add(-1)));
        block[17] = 0xFE; block[4095] = 0x7F;
        Assert.Equal(2, MemoryBitFadeExecutor.Faded(block, 0xFF, (at, _, _) => seen.Add(at))); Assert.Equal([16L, 4088L], seen);
    }
}
