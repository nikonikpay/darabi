using System.Numerics; using Xunit;
using Mazesta.Diagnostics.Gpu.Benchmarks; using Mazesta.Diagnostics.Gpu.Render; using Mazesta.Diagnostics.Gpu.Scene;
namespace Mazesta.Diagnostics.Gpu.Tests;

public class CpuRenderTests
{
    private static readonly Lazy<RenderScene> Scene = new(() => new RenderScene(GardenScene.Embedded));

    [Fact] public void The_tree_holds_every_box_once_inside_its_leaf()
    {
        var rng = new Random(7); int n = 500; var min = new Vector3[n]; var max = new Vector3[n];
        for (int i = 0; i < n; i++) { min[i] = new(rng.NextSingle() * 10, rng.NextSingle() * 10, rng.NextSingle() * 10); max[i] = min[i] + new Vector3(rng.NextSingle()); }
        var (nodes, order) = Bvh.Build(min, max, 4);
        Assert.Equal(Enumerable.Range(0, n), order.Order());
        int held = 0;
        foreach (var node in nodes.Where(x => x.Count > 0))
            for (int i = node.First; i < node.First + node.Count; i++, held++)
            { Assert.True(Vector3.Min(node.Min, min[order[i]]) == node.Min); Assert.True(Vector3.Max(node.Max, max[order[i]]) == node.Max); }
        Assert.Equal(n, held);
    }

    [Fact] public void The_camera_sees_the_garden_and_the_same_picture_twice()
    {
        var s = Scene.Value;
        Assert.True(s.Triangles > 1_000_000); Assert.True(s.UniqueTriangles <= s.Triangles);
        Assert.Equal(ProgressiveRender.Check(s, 4), ProgressiveRender.Check(s, 1));   // whichever threads drew it
        long rays = 0; uint seed = RenderScene.Seed(0, 0);
        var light = s.Sample(48, 40, 96, 54, ref seed, ref rays);
        Assert.True(rays >= 1); Assert.True(float.IsFinite(light.X) && light.X >= 0);
    }

    [Fact] public void Embree_draws_the_same_garden_as_the_own_trees()
    {
        Assert.True(Embree.TryLoad(out var why), why);
        using var other = new RenderScene(GardenScene.Embedded, embree: true);
        Assert.True(other.UsesEmbree);
        double[] Mean(RenderScene s)
        {
            var r = new ProgressiveRender(s, 160, 80) { Limit = 4L * 8 }; r.Run(Environment.ProcessorCount, TimeSpan.FromMinutes(5), CancellationToken.None);
            var px = new uint[160 * 80]; r.Show(px);
            return [px.Average(p => (double)(p >> 16 & 255)), px.Average(p => (double)(p >> 8 & 255)), px.Average(p => (double)(p & 255))];
        }
        var a = Mean(Scene.Value); var b = Mean(other);
        for (int c = 0; c < 3; c++) Assert.InRange(b[c] / a[c], 0.97, 1.03);   // the same light on the same surfaces, up to the chance each path took
    }

    [Fact] public void The_process_with_AVX512_off_is_read_back_and_its_own_word_on_AVX512_is_kept()
    {
        var a = CpuRenderChild.Parse("avx512=False\nseconds=60.5\nrays=101882516\nsamples=18432000\npasses=80.5\ncheck=0E92CEBFA5335670\nsame=True\n");
        Assert.NotNull(a); Assert.False(a.Avx512); Assert.Equal(101882516, a.Rays); Assert.Equal(0x0E92CEBFA5335670UL, a.Check); Assert.True(a.CheckSame);
        Assert.True(CpuRenderChild.Parse("avx512=True\nseconds=1\nrays=1\nsamples=1\npasses=1\ncheck=0\nsame=True")!.Avx512);
        Assert.Null(CpuRenderChild.Parse("")); Assert.Null(CpuRenderChild.Parse("avx512=nope"));
    }

    [Fact] public void A_run_counts_whole_tiles_and_ends_by_the_clock()
    {
        var r = new ProgressiveRender(Scene.Value, 160, 80);
        r.Run(2, TimeSpan.FromSeconds(1), CancellationToken.None);
        Assert.True(r.Samples > 0); Assert.Equal(0, r.Samples % (ProgressiveRender.Tile * ProgressiveRender.Tile));
        Assert.True(r.Rays >= r.Samples); Assert.InRange(r.Elapsed.TotalSeconds, 1, 20);
        var pixels = new uint[160 * 80]; r.Show(pixels);
        Assert.Contains(pixels, p => (p & 0xFFFFFF) != 0);
    }

    [Fact] public void A_lamp_point_too_near_to_be_asked_is_not_counted_as_a_ray()
    {
        var s = Scene.Value; var from = new Vector3(0, 50, 0); long rays = 0;
        Assert.False(s.LampSeen(from, new(0, 0.05f, 0), ref rays, out _)); Assert.Equal(0, rays);
        Assert.True(s.LampSeen(from, new(0, 1, 0), ref rays, out _)); Assert.Equal(1, rays);   // open sky: sent once, nothing in its way
    }

    [Fact] public void Every_sample_drawn_is_counted_once_with_the_rays_it_sent()
    {
        var s = Scene.Value; var r = new ProgressiveRender(s, 80, 80) { Limit = 6 };   // four tiles a pass: one pass and half of the next
        r.Run(3, TimeSpan.FromMinutes(5), CancellationToken.None);
        long rays = 0, samples = 0; const int tile = ProgressiveRender.Tile;
        for (int n = 0; n < 6; n++)
            for (int y = n % 4 / 2 * tile; y < n % 4 / 2 * tile + tile; y++)
                for (int x = n % 4 % 2 * tile; x < n % 4 % 2 * tile + tile; x++, samples++) { uint seed = RenderScene.Seed(y * 80 + x, n / 4); s.Sample(x, y, 80, 80, ref seed, ref rays); }
        Assert.Equal(samples, r.Samples); Assert.Equal(rays, r.Rays);
    }

    [Fact] public void As_a_test_every_tile_is_drawn_twice_and_a_wrong_one_is_caught()
    {
        var sound = new ProgressiveRender(Scene.Value, 80, 80, twice: true);
        sound.Run(2, TimeSpan.FromSeconds(1), CancellationToken.None);
        Assert.True(sound.Checked > 0); Assert.Equal(0, sound.Wrong);
        var spoiled = new ProgressiveRender(Scene.Value, 80, 80, twice: true) { SpoiledTurn = 1 };   // one bit of the second drawing of the first pass
        spoiled.Run(2, TimeSpan.FromSeconds(1), CancellationToken.None);
        Assert.InRange(spoiled.Wrong, 1, 4);
    }
}
