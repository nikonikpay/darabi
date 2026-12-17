using System.Globalization; using System.Runtime.InteropServices; using System.Runtime.Intrinsics.X86; using Mazesta.Core.Hardware; using Mazesta.Core.Inventory; using Mazesta.Monitoring; using Mazesta.Diagnostics.Benchmarks; using Mazesta.Diagnostics.Gpu.Render; using Mazesta.Diagnostics.Gpu.Scene;
namespace Mazesta.Diagnostics.Gpu.Benchmarks;

/// <summary>
/// The processor as a renderer: the Persian garden path-traced on the CPU (<see cref="RenderScene"/>), progressively, in a window that shows
/// the picture clearing - the kind of work V-Ray, Corona and Cinebench give a processor, not a bare numeric kernel. On one thread or on every
/// logical processor: two separate benchmarks, as everywhere else. The run lasts the time asked for; what it is ranked by is the rays it sent
/// a second (Corona's measure), with the paths a second and the passes it got through beside it. Building the scene's trees is done before
/// the clock starts and is not in the number. A small check picture drawn before and after must be the same bits, or the run failed: the
/// processor computed wrongly. Mazesta's own renderer and scene - not comparable with other programs' scores. It lives with the GPU tests
/// only because the garden does. Closing the window cancels the run.
/// </summary>
public sealed class CpuRenderBenchmark(bool allThreads, MemoryFactsSource? facts = null) : IBenchmark
{
    /// <summary>Which renderer measures: "all" (the default) runs the three below one after another, each its own record and list (the runner
    /// splits it, see <see cref="BenchmarkRecords.RenderEngines"/>); "own" is the list that has always been (AVX-512 as the processor has it).</summary>
    public const string EngineOption = BenchmarkRecords.RenderEngineOption;
    internal static TestOption Engine() => new(EngineOption, "Bench_Render_Engine", TestOptionKind.Choice, BenchmarkRecords.RenderEngineAll, () =>
    [
        new(BenchmarkRecords.RenderEngineAll, "Bench_Render_Engine_All", true, "own engine with AVX-512 on and off, and Embree"),
        new("own", "Bench_Render_Engine_Own", true, "own engine, AVX-512 as the processor has it"),
        new("own-off", "Bench_Render_Engine_OwnOff", true, "own engine, AVX-512 off"),
        new("embree", "Bench_Render_Engine_Embree", true, "Embree 4.5.0"),
    ]);
    public static readonly TestDefinition Single = new(new TestId("bench.cpu.render.single"), "Bench_Render_Single", 60, [Engine()]);
    public static readonly TestDefinition Multi = new(new TestId("bench.cpu.render.multi"), "Bench_Render_Multi", 60, [Engine()]);
    public TestDefinition Definition => allThreads ? Multi : Single;
    public HardwareKind Component => HardwareKind.Cpu;
    public const int Width = 1280, Height = 720;

    public async Task<BenchmarkResult> RunAsync(TestExecutionRequest request, CancellationToken ct)
    {
        var started = request.Clock.UtcNow;
        if (request.DurationSeconds <= 0) return BenchmarkResult.Unsupported(Definition.Id, started, "Duration must be positive.");
        try { return await OwnThread(() => Run(request, started, ct)).ConfigureAwait(false); }
        catch (OperationCanceledException) { return BenchmarkResult.Cancelled(Definition.Id, started, request.Clock.UtcNow); }
        catch (Exception e) { return BenchmarkResult.Error(Definition.Id, started, request.Clock.UtcNow, e); }
    }

    /// <summary>A thread of its own for a run: its window is made, pumped and closed on the one thread.</summary>
    internal static Task<T> OwnThread<T>(Func<T> run)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        new Thread(() => { try { done.SetResult(run()); } catch (Exception e) { done.SetException(e); } }) { IsBackground = true, Name = "Mazesta CPU window" }.Start();
        return done.Task;
    }

    /// <summary>Renders for <paramref name="length"/> in a window that shows the picture as it clears (twice a second, when <paramref name="tick"/>
    /// is called too); false when it was cancelled - by <paramref name="ct"/> or by closing the window. For the benchmark and the test alike.</summary>
    internal static bool Watch(ProgressiveRender render, int threads, TimeSpan length, Action<double> progress, CancellationToken ct, Action? tick = null, RenderReadout? about = null)
    {
        var pixels = new uint[Width * Height];
        using var readout = about is null ? null : new CpuReadout(Height, about.Engine, about.Memory);
        int column = readout?.Column ?? 0; bool hidden = false; long lastRays = 0; double lastAt = 0; double? now = null;
        using var window = new TestWindow($"Mazesta — CPU render — {threads} thread(s)", column + Width, Height, false);
        // All threads: one a logical processor, so how many are on each kind of core is the processor's own split; one thread goes where Windows puts it.
        var figures = CpuReadout.Threads(threads, threads == Environment.ProcessorCount ? Cpu.Cfd.PinnedCrew.AllProcessors() : null, Cpu.CpuTopology.Cores);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var work = Task.Factory.StartNew(() => render.Run(threads, length, cts.Token), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        var watch = System.Diagnostics.Stopwatch.StartNew(); long shown = -500;
        while (!work.IsCompleted)
        {
            if (!window.Pump()) cts.Cancel();
            bool key = window.OverlayKey(); if (key) hidden = !hidden;
            if (watch.ElapsedMilliseconds - shown >= 500)
            {
                shown = watch.ElapsedMilliseconds; double at = watch.Elapsed.TotalSeconds; long rays = render.Rays;
                now = at > lastAt ? (rays - lastRays) / (at - lastAt) / 1e6 : now; lastRays = rays; lastAt = at;
                render.Show(pixels); Present(); progress(watch.Elapsed / length); tick?.Invoke();
            }
            else if (key) Present();
            Thread.Sleep(30);
        }
        work.GetAwaiter().GetResult();
        if (cts.IsCancellationRequested) return false;
        render.Show(pixels); Present(); window.Pump();
        return true;

        void Present()
        {
            if (readout is null) { Blit(window, pixels, Width, Height); return; }
            Blit(window, readout.Beside(pixels, Width, Height, Content, figures, hidden), column + Width, Height);
        }
        CpuReadoutContent Content()
        {
            double at = watch.Elapsed.TotalSeconds;
            List<SceneOverlay.Row> rows =
            [
                new("IMAGE", SceneOverlay.Game, [new($"{Width}x{Height}", ""), new(render.Passes.ToString("F1", CultureInfo.InvariantCulture), "PASSES")]),
                new("SCENE", SceneOverlay.Game, [new((about!.Scene.Triangles / 1e6).ToString("F1", CultureInfo.InvariantCulture), "M TRIANGLES"), new(about.Scene.Lamps.ToString(CultureInfo.InvariantCulture), "LAMPS + SUN")]),
                new("RAYS", SceneOverlay.Game, [new((render.Rays / 1e9).ToString("F2", CultureInfo.InvariantCulture), "G SENT"), new((render.Samples / 1e6).ToString("F1", CultureInfo.InvariantCulture), "M PATHS")]),
            ];
            if (render.Checked > 0) rows.Add(new("CHECK", SceneOverlay.Game, [new(render.Checked.ToString("N0", CultureInfo.InvariantCulture), "TILES COMPARED"), new(render.Wrong.ToString(CultureInfo.InvariantCulture), "DIFFERED")]));
            return new($"MAZESTA · CPU RENDER · {about.Name}", $"Path tracing the Persian garden: up to {RenderScene.MaxDepth} surfaces a path, sun and lamps", now, "Mrays/s",
                at > 0 ? render.Rays / at / 1e6 : null, watch.Elapsed / length, $"{Math.Min(at, length.TotalSeconds).ToString("F0", CultureInfo.InvariantCulture)} of {length.TotalSeconds.ToString("F0", CultureInfo.InvariantCulture)} s", rows, []);
        }
    }

    /// <summary>What the readout beside the picture says of a run; none, and the window is the picture alone (tools/CpuRenderMeasure).</summary>
    internal sealed record RenderReadout(RenderScene Scene, string Name, PollingEngine? Engine, MemoryFactsSource? Memory);

    /// <summary>The renderer's name in the readout.</summary>
    internal static string EngineName(string engine) => engine == "embree" ? "EMBREE" : Avx512F.IsSupported ? "OWN ENGINE · AVX-512" : "OWN ENGINE";

    private BenchmarkResult Run(TestExecutionRequest request, DateTimeOffset started, CancellationToken ct)
    {
        int threads = allThreads ? Environment.ProcessorCount : 1;
        string engine = (request.Options ?? TestOptions.None(Definition)).Get(EngineOption);   // "all" only reaches here when the runner was bypassed: the plain run
        if (engine == "embree" && !Embree.TryLoad(out string why)) return BenchmarkResult.Unsupported(Definition.Id, started, "Embree is not available on this machine: " + why);
        // AVX-512 can only be switched off for a process of its own. A processor without it already runs the code AVX-512 off would, so there the run is the plain one.
        if (engine == "own-off" && Avx512F.IsSupported) return RunWithoutAvx512(request, started, threads, ct);
        var scene = new RenderScene(GardenScene.Embedded, embree: engine == "embree");
        ct.ThrowIfCancellationRequested();
        ulong before = ProgressiveRender.Check(scene, threads);
        var render = new ProgressiveRender(scene, Width, Height);
        var from = request.Clock.UtcNow;
        bool done = Watch(render, threads, TimeSpan.FromSeconds(request.DurationSeconds), request.Report, ct, about: new(scene, EngineName(engine), request.Engine, facts));
        var to = request.Clock.UtcNow;
        if (!done) return BenchmarkResult.Cancelled(Definition.Id, started, to);
        ulong after = ProgressiveRender.Check(scene, threads);
        if (after != before) return BenchmarkResult.Failed(Definition.Id, started, request.Clock.UtcNow, "The check picture drawn after the run is not the one drawn before it: the processor computed wrongly during the run.");
        string detail = string.Create(CultureInfo.InvariantCulture, $"path tracing, {Width}x{Height} progressive, sun and {scene.Lamps} lamps asked directly, up to {RenderScene.MaxDepth} surfaces a path, {scene.Triangles / 1e6:F1} M triangles ({scene.UniqueTriangles / 1e6:F1} M held once) on {threads} thread(s) for {request.DurationSeconds} s; ")
            + (engine == "embree" ? "rays sent through Embree 4.5.0; " : engine == "own-off" ? "this processor has no AVX-512, so the code is the one AVX-512 off would run; " : "") + string.Create(CultureInfo.InvariantCulture, $"check picture {before:X16}");
        return Finish(request, started, from, to, threads, render.Elapsed.TotalSeconds, render.Rays, render.Samples, render.Passes, detail);
    }

    private BenchmarkResult Finish(TestExecutionRequest request, DateTimeOffset started, DateTimeOffset from, DateTimeOffset to, int threads, double elapsed, long rays, long samples, double passes, string detail)
    {
        double seconds = Math.Max(0.001, elapsed), mrays = rays / seconds / 1e6;
        List<BenchmarkMetric> metrics = [new("Bench_Render_Rays", mrays, "Mrays/s"), new("Bench_Render_Samples", samples / seconds / 1e3, "kS/s"), new("Bench_Render_Passes", passes, "")];
        if (allThreads) metrics.AddRange([new("Bench_Cpu_PerThread", mrays / threads, "Mrays/s"), new("Bench_Threads", threads, "")]);
        CpuBenchmark.AddConditions(metrics, request, allThreads, from, to);
        return new(Definition.Id, BenchmarkStatus.Completed, started, to, metrics, detail);
    }

    /// <summary>The own engine in a copy of this program started with AVX-512 off in the JIT (DOTNET_EnableAVX512F=0). Its answer says whether AVX-512 was
    /// really off: a run in which it was not is a failure, never a result of the "off" list.</summary>
    private BenchmarkResult RunWithoutAvx512(TestExecutionRequest request, DateTimeOffset started, int threads, CancellationToken ct)
    {
        var from = request.Clock.UtcNow;
        var (answer, error, cancelled) = RunChild(request, threads, request.DurationSeconds, ct, request.Report);
        var to = request.Clock.UtcNow;
        if (cancelled) return BenchmarkResult.Cancelled(Definition.Id, started, to);
        if (answer is null) return BenchmarkResult.Failed(Definition.Id, started, to, error!);
        string detail = string.Create(CultureInfo.InvariantCulture, $"path tracing, {Width}x{Height} progressive, on {threads} thread(s) for {request.DurationSeconds} s, in a process started with AVX-512 off (its own report: AVX-512 {(answer.Avx512 ? "on" : "off")}); check picture {answer.Check:X16}");
        return Finish(request, started, from, to, threads, answer.Seconds, answer.Rays, answer.Samples, answer.Passes, detail);
    }

    /// <summary>The "AVX-512 off" run itself, for the benchmark and the test alike: the child's answer, or why there is none (a failure, never a result
    /// of the "off" list), or that it was cancelled.</summary>
    internal static (CpuRenderChild.Answer? Answer, string? Error, bool Cancelled) RunChild(TestExecutionRequest request, int threads, double seconds, CancellationToken ct, Action<double> report)
    {
        var info = new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
        info.ArgumentList.Add(CpuRenderChild.Argument); info.ArgumentList.Add(threads.ToString(CultureInfo.InvariantCulture)); info.ArgumentList.Add(seconds.ToString("R", CultureInfo.InvariantCulture));
        info.Environment["DOTNET_EnableAVX512F"] = "0"; info.Environment["DOTNET_EnableAVX512"] = "0";   // .NET 10's name and the older one
        var watch = System.Diagnostics.Stopwatch.StartNew();
        using var child = System.Diagnostics.Process.Start(info) ?? throw new InvalidOperationException("The render process did not start.");
        var text = child.StandardOutput.ReadToEndAsync();
        // The scene is built before the clock of the run starts (a few seconds), so the wait allows for it and for the check pictures.
        var limit = TimeSpan.FromSeconds(seconds + 120);
        while (!child.WaitForExit(500))
        {
            report(Math.Min(0.99, watch.Elapsed.TotalSeconds / seconds));
            if (ct.IsCancellationRequested || watch.Elapsed > limit)
            {
                try { child.Kill(entireProcessTree: true); child.WaitForExit(10000); } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
                if (ct.IsCancellationRequested) return (null, null, true);
                return (null, "The render process with AVX-512 off gave no answer in time and was ended.", false);
            }
        }
        if (child.ExitCode == 3) return (null, null, true);   // the user closed the picture window
        var answer = CpuRenderChild.Parse(text.GetAwaiter().GetResult());
        if (answer is null) return (null, $"The render process with AVX-512 off gave no usable answer (exit code {child.ExitCode}).", false);
        if (answer.Avx512) return (null, "AVX-512 was still on in the render process that was meant to run without it: the run is not counted in the AVX-512 off list.", false);
        if (!answer.CheckSame) return (null, "The check picture drawn after the run is not the one drawn before it: the processor computed wrongly during the run.", false);
        return (answer, null, false);
    }

    /// <summary>A picture of <paramref name="width"/> x <paramref name="height"/> (top row first) stretched over the window.</summary>
    internal static void Blit(TestWindow window, uint[] pixels, int width, int height)
    {
        var info = new BitmapInfoHeader { Size = 40, Width = width, Height = -height, Planes = 1, BitCount = 32 };   // a negative height: the top row first
        IntPtr dc = GetDC(window.Handle); if (dc == IntPtr.Zero) return;
        try { SetStretchBltMode(dc, 4 /* HALFTONE */); _ = StretchDIBits(dc, 0, 0, window.Width, window.Height, 0, 0, width, height, pixels, ref info, 0, 0x00CC0020 /* SRCCOPY */); }
        finally { _ = ReleaseDC(window.Handle, dc); }
    }

    [StructLayout(LayoutKind.Sequential)] private struct BitmapInfoHeader { public uint Size; public int Width, Height; public ushort Planes, BitCount; public uint Compression, SizeImage; public int XPerMeter, YPerMeter; public uint Used, Important; }
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("gdi32.dll")] private static extern int SetStretchBltMode(IntPtr dc, int mode);
    [DllImport("gdi32.dll")] private static extern int StretchDIBits(IntPtr dc, int x, int y, int w, int h, int sx, int sy, int sw, int sh, uint[] bits, ref BitmapInfoHeader info, uint usage, uint rop);
}
