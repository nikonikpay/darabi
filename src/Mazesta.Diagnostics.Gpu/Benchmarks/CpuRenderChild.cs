using System.Globalization; using System.Runtime.Intrinsics.X86; using Mazesta.Diagnostics.Gpu.Render; using Mazesta.Diagnostics.Gpu.Scene;
namespace Mazesta.Diagnostics.Gpu.Benchmarks;

/// <summary>
/// The render benchmark's "own engine, AVX-512 off" run. The JIT reads DOTNET_EnableAVX512F when the program starts, so it can only be switched
/// off for a process of its own: the benchmark starts the app's exe again with this argument and that variable at 0, and reads what it prints.
/// The child says whether AVX-512 really was off; the benchmark fails the run when it was not. It shows the picture in a window of its own, like the other engines.
/// </summary>
public static class CpuRenderChild
{
    public const string Argument = "--cpu-render-child";

    /// <summary>What the child printed, parsed.</summary>
    internal sealed record Answer(bool Avx512, double Seconds, long Rays, long Samples, double Passes, ulong Check, bool CheckSame);

    /// <summary>Entry of the child process: <c>--cpu-render-child &lt;threads&gt; &lt;seconds&gt;</c>.</summary>
    public static int Run(string[] args)
    {
        if (args.Length != 3 || !int.TryParse(args[1], out int threads) || !double.TryParse(args[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds)) return 2;
        var scene = new RenderScene(GardenScene.Embedded);
        ulong before = ProgressiveRender.Check(scene, threads);
        var render = new ProgressiveRender(scene, CpuRenderBenchmark.Width, CpuRenderBenchmark.Height);
        // The picture is drawn here, in the child's own window (the parent only waits): closing it ends the run, exit code 3 for "cancelled".
        // ponytail: no readout beside the picture - it needs the parent's sensor engine; add one if the "off" run should look like the others.
        bool done = CpuRenderBenchmark.OwnThread(() => CpuRenderBenchmark.Watch(render, threads, TimeSpan.FromSeconds(seconds), _ => { }, CancellationToken.None)).GetAwaiter().GetResult();
        if (!done) return 3;
        ulong after = ProgressiveRender.Check(scene, threads);
        Console.Out.Write(string.Create(CultureInfo.InvariantCulture, $"avx512={Avx512F.IsSupported}\nseconds={render.Elapsed.TotalSeconds:R}\nrays={render.Rays}\nsamples={render.Samples}\npasses={render.Passes:R}\ncheck={before:X16}\nsame={after == before}\n"));
        Console.Out.Flush();
        return 0;
    }

    internal static Answer? Parse(string text)
    {
        var v = text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.Trim().Split('=', 2)).Where(p => p.Length == 2).GroupBy(p => p[0]).ToDictionary(g => g.Key, g => g.Last()[1]);
        var c = CultureInfo.InvariantCulture;
        try
        {
            return new(bool.Parse(v["avx512"]), double.Parse(v["seconds"], c), long.Parse(v["rays"], c), long.Parse(v["samples"], c), double.Parse(v["passes"], c),
                ulong.Parse(v["check"], NumberStyles.HexNumber, c), bool.Parse(v["same"]));
        }
        catch (Exception e) when (e is KeyNotFoundException or FormatException) { return null; }
    }
}
