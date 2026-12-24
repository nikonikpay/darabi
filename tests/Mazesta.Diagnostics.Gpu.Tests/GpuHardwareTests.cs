using ComputeSharp; using Xunit; using Mazesta.Core.Time; using Mazesta.Diagnostics.Cpu; using Mazesta.Diagnostics.Gpu;
namespace Mazesta.Diagnostics.Gpu.Tests;

/// <summary>Runs the real shaders on the real GPU, so they are excluded from the default run
/// (<c>--filter "Category!=Hardware"</c>) like the other hardware tests; run them with <c>Category=Hardware</c>.
/// A machine with no DirectX 12 GPU has nothing to test and the tests return early.</summary>
[Trait("Category", "Hardware")] [Collection("one card")]   // one at a time, as the app runs them: several loads at once hung the card
public class GpuHardwareTests
{
    private static readonly IClock Clock = new SystemClock();
    private static bool NoGpu => GpuDevices.Resolve("") is null;
    private static TestExecutionRequest Request(TestDefinition def, int seconds, params (string, string)[] options)
        => new(seconds, Clock, null, null, new TestOptions(def, options.ToDictionary(o => o.Item1, o => o.Item2)));

    [Fact] public void The_gpu_computes_the_same_integers_the_cpu_reference_does()
    {
        if (NoGpu) return;
        var device = GpuDevices.Resolve("")!;
        const int rounds = 64; const uint seed = 12345;
        using var buffer = device.AllocateReadWriteBuffer<uint>(4096);
        device.For(4096, new HashStressShader(buffer, rounds, seed, 0));
        var host = buffer.ToArray();
        for (uint i = 0; i < host.Length; i++) Assert.Equal(GpuHash.Reference(i, rounds, seed), host[i]);
    }

    [Fact] public async Task The_vram_pattern_shader_writes_what_the_cpu_reference_expects_and_finds_no_errors()
    {
        if (NoGpu) return;
        var result = await new GpuVramExecutor().RunAsync(Request(GpuVramExecutor.Definition, 2, (GpuVramExecutor.SizeOption, "512")), CancellationToken.None);
        Assert.Equal(TestOutcome.Passed, result.Outcome); Assert.Equal(0, result.ErrorCount);
        Assert.Contains("tested=512 MiB", result.Detail);
    }
    [Fact] public void One_wrong_bit_in_the_vram_a_frame_or_a_batch_is_counted_on_the_card()
    {
        if (NoGpu) return;
        var device = GpuDevices.Resolve("")!; using var errors = device.AllocateReadWriteBuffer<int>(1); const int cells = 1 << 16;
        int Counted() { var n = new int[1]; errors.CopyTo(n); errors.CopyFrom(new int[1]); return n[0]; }
        using var vram = device.AllocateReadWriteBuffer<uint>(cells);
        for (uint pass = 0; pass < VramPattern.Kinds; pass++)
        {
            void Go(int verify) => device.For(4096, cells / 4096, new VramPatternShader(vram, errors, 0, 4096, pass, 0, verify, cells - 1));
            Go(0); Go(1); Assert.Equal(0, Counted());
            var held = vram.ToArray(); held[12345] ^= 1u << (int)(pass * 4); vram.CopyFrom(held);
            Go(1); Assert.Equal(1, Counted());
        }
        using var again = device.AllocateReadWriteBuffer(vram.ToArray()); var batch = vram.ToArray(); batch[7] ^= 1; vram.CopyFrom(batch);
        device.For(cells, new CompareShader(vram, again, errors)); Assert.Equal(1, Counted());
        var picture = Enumerable.Range(0, cells).Select(i => i / 7f).ToArray(); using var first = device.AllocateReadWriteBuffer(picture);
        picture[99] = MathF.BitIncrement(picture[99]); picture[100] = float.NaN; using var frame = device.AllocateReadWriteBuffer(picture);
        device.For(cells, new FrameCompareShader(frame, first, errors)); Assert.Equal(2, Counted());
    }
    [Fact] public async Task Steady_stress_passes_with_verified_batches()
    {
        if (NoGpu) return;
        var result = await new GpuStressExecutor(GpuStressProfile.Steady).RunAsync(Request(GpuStressExecutor.Steady, 3), CancellationToken.None);
        Assert.Equal(TestOutcome.Passed, result.Outcome); Assert.Equal(0, result.ErrorCount); Assert.Contains("Gop/s", result.Detail);
    }
    [Fact] public async Task Pulse_stress_passes()
    {
        if (NoGpu) return;
        var result = await new GpuStressExecutor(GpuStressProfile.Pulse).RunAsync(Request(GpuStressExecutor.Pulse, 3), CancellationToken.None);
        Assert.Equal(TestOutcome.Passed, result.Outcome);
    }
    [Fact] public async Task The_render_benchmark_produces_an_identical_image_every_frame()
    {
        if (NoGpu) return;
        var result = await new GpuRenderExecutor().RunAsync(Request(GpuRenderExecutor.Definition, 2), CancellationToken.None);
        Assert.Equal(TestOutcome.Passed, result.Outcome); Assert.Contains("frame/s", result.Detail);
    }
    [Fact] public async Task The_combined_power_test_runs_cpu_and_gpu_together_and_reports_both()
    {
        if (NoGpu) return;
        var result = await new PowerExecutor(new CpuMatrixStressExecutor(), new GpuStressExecutor(GpuStressProfile.Steady)).RunAsync(Request(PowerExecutor.Definition, 3), CancellationToken.None);
        Assert.Equal(TestOutcome.Passed, result.Outcome); Assert.Contains("CPU [Passed]", result.Detail); Assert.Contains("GPU [Passed]", result.Detail);
    }
    [Fact] public async Task Cancelling_a_gpu_test_reports_Cancelled_promptly()
    {
        if (NoGpu) return;
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(400));
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var result = await new GpuStressExecutor(GpuStressProfile.Steady).RunAsync(Request(GpuStressExecutor.Steady, 60), cts.Token);
        Assert.Equal(TestOutcome.Cancelled, result.Outcome); Assert.True(sw.Elapsed.TotalSeconds < 5);
    }

    [Fact] public async Task A_cancelled_gpu_test_leaves_the_card_available_for_the_next_one()
    {
        if (NoGpu) return;
        foreach (var (test, def) in new (ITestExecutor, TestDefinition)[] { (new GpuStressExecutor(GpuStressProfile.Steady), GpuStressExecutor.Steady), (new GpuVramExecutor(), GpuVramExecutor.Definition), (new GpuRenderExecutor(), GpuRenderExecutor.Definition) })
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(700));
            var result = await test.RunAsync(Request(def, 60), cts.Token);
            Assert.Equal(TestOutcome.Cancelled, result.Outcome);
            var options = new TestOptions(def, new Dictionary<string, string>());
            Assert.Null(GpuFeatures.GpuAvailability(options)); Assert.NotNull(GpuDevices.Resolve(""));
        }
    }

    [Fact] public void Windows_reports_a_resident_budget_for_the_card_that_is_not_more_than_its_memory()
    {
        var device = GpuDevices.Resolve("")!;
        var budget = GpuFeatures.ResidentBudgetBytes(device);
        Assert.NotNull(budget);
        Assert.InRange(budget!.Value, 1L << 20, (long)device.DedicatedMemorySize);
    }
}
