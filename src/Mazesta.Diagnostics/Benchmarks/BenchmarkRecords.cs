using System.Text.Json; using System.Text.Json.Serialization;
namespace Mazesta.Diagnostics.Benchmarks;

/// <summary>A kept benchmark result: when it was measured, its headline number, and every number it measured.</summary>
public sealed record BenchmarkRecord(DateTimeOffset At, string Key, double Value, string Unit, IReadOnlyList<BenchmarkMetric> Metrics);

/// <summary>What a new run is against the best kept one on this system. <see cref="Previous"/> is null the first time; <see cref="ChangePercent"/>
/// is signed so that positive is always better (a latency that fell is positive). <see cref="Saved"/> is true only when the run became the record.</summary>
public sealed record BenchmarkComparison(BenchmarkRecord Current, BenchmarkRecord? Previous, double? ChangePercent, bool Saved);

/// <summary>The part a benchmark's result belongs to when it is compared with other systems: a CPU benchmark is compared CPU model with CPU
/// model, a storage one drive model with drive model. <see cref="None"/> is never compared with others (an internet speed measures the line).</summary>
public enum PeerPart { None, Cpu, Memory, Gpu, Drive }

/// <summary>The one number a benchmark is ranked by, and which way is better. Everything else it measures is kept alongside but not ranked.
/// <see cref="Version"/> is the benchmark's workload version: results of different versions are never compared, so it is raised whenever a
/// benchmark's work changes (another matrix size, another scene) and the shared comparison lists start over for it.</summary>
public sealed record HeadlineMetric(string Key, bool HigherIsBetter, PeerPart Part = PeerPart.None, int Version = 1);

/// <summary>
/// The best result of each benchmark on each system, and nothing else: a run is kept only when it beats (or first sets) the record, so a slower
/// run never replaces a faster one, whether it happens now or after the app restarts. A benchmark is ranked by its headline number only; a run
/// that is not complete, or did not measure its headline, is never compared and never kept. Results of different options (another drive,
/// another GPU) are different records. Nothing leaves the machine: the file is <c>Data/benchmarks/records.json</c>.
/// </summary>
public sealed class BenchmarkRecords
{
    private static readonly Dictionary<string, HeadlineMetric> Headlines = new()
    {
        ["bench.cpu.single"] = new("Bench_Cpu_Gflops", true, PeerPart.Cpu), ["bench.cpu.multi"] = new("Bench_Cpu_Gflops", true, PeerPart.Cpu),
        ["bench.cpu.7zip"] = new("Bench_7z_Total", true, PeerPart.Cpu),
        ["bench.cpu.blast"] = new("Bench_Blast_Mcups", true, PeerPart.Cpu, 7), ["bench.cpu.water"] = new("Bench_Water_Pairs", true, PeerPart.Cpu, 6),   // explosion v7: the logo lower; explosion v6: a larger box, one charge, dust with weight taken up from the ground by the blast front and the wind, nothing fading; raise one's version when its scene (BlastScene, WaterScene) or kernel changes; v2: three-minute runs (the explosion also on a finer grid with more charges); explosion v3: a taller grid, the logo a solid body over the charge; explosion v4, water v3: a fixed work timed whole in place of three minutes; water v4: a bigger logo with more water; v5 both: threads that cost less to bring together (and a faster particle sort); the explosion on a taller grid with third-order paths, finer noise, denser charges and rocks that drag the gas; the water with a longer round and wider inlets; water v6: the logo rocks in place of sliding, water pours as sheets from the parts' upper left corners (none into the two dots), three times the gravity
        ["bench.cpu.render.single"] = new("Bench_Render_Rays", true, PeerPart.Cpu, 3), ["bench.cpu.render.multi"] = new("Bench_Render_Rays", true, PeerPart.Cpu, 3),   // the garden path-traced on the processor (CpuRenderBenchmark): raise both when the scene file, the renderer's work or the picture's size changes; kept at 3 when too-near lamp points stopped counting as rays (0.00015 % - owner: not worth a new list)
        ["bench.memory"] = new("Bench_Mem_Read", true, PeerPart.Memory, Version: 3), ["bench.storage"] = new("Bench_Storage_SeqRead", true, PeerPart.Drive, Version: 2),
        ["bench.gpu.rt"] = new("Bench_Gpu_Rt_Fps", true, PeerPart.Gpu), ["bench.gpu.ai"] = new("Bench_Gpu_Ai_Fp32", true, PeerPart.Gpu), ["bench.gpu.video"] = new("Bench_Gpu_Video_EncH264", true, PeerPart.Gpu, Version: 2),
        ["bench.gpu.scene.d3d"] = new("Bench_Scene_ScoreGpu", true, PeerPart.Gpu, 49),   // v49: ray-traced frame: the hall's and the courtyard's light in the air found with rays, in place of the maps; v48: ray-traced frame: its colour shaders hold no ray code (it held the pass back), the surroundings pictures' rays in compute; v47: ray-traced frame: its compute rays at the frame's full size, the glass's, weak lamps' and the pictures of the surroundings' rays back, level 3's settings and no map-based air; v46: ray-traced frame: its shadow and mirror rays go in compute passes at half the frame's size before the colour pass, with the air's light and the heaviest level's full-screen work (a higher score and more power with rays; the frame without rays is unchanged, and keeps this version only because the key is shared); v45: ray-traced frame: a pixel the shadow picture did not see asks one ray, not up to seven; a glint or a glass pane asks for its shadow only where its term is not nothing; the pictures of the surroundings leave out lamp rays (the same picture, drawn faster with rays); v44: the hall changed (two poufs gone, plates, cushions, books and butterflies textured, more fountain droplets). v43: the orsi's stained panes are lengthened to reach their frames (no gap above and below to see through; a few thousand triangles of the same count, slightly more of the glass drawn); the frames in flight (one or two) are part of the key, so one frame has a list of its own and the default (two) keeps the old one; v42: the garden's earth, pots, plasterwork and logo take their own colours again (v22 had put a white image under them), the fabrics' patterns repeat as in Blender, the coloured panes are more transparent, solid glass is refracted with rays; v41: the owner's V22 scene (changed furnishings, the hall's coloured window panes), the six broadleaf trees in the beds with 30 % fewer leaves, the rest 30 % larger; v40: the camera's passes draw far plants as coarser levels (GardenLod: leaf cards thinned and grown) and big meshes by the runs in view; v39 (with v38 below): the benchmark runs the visual test's own loop (frames shown one after another, nothing waited for between them; the card's time for a frame is read from GPU timestamps, not from a wait that overlapped the processor's recording); the garden can be run without its butterflies and fireflies; v37: the weather is off by default (the card alone is loaded) and, when on, is stepped on a thread beside the window's frames; the ray-traced instances are placed on every core; v36: the second piece of a shown frame sets its viewport (without it the light and the lens drew nothing and the window kept showing one picture; v35 numbers are void); v35: a frame is sent to the card in pieces and shown before the wait, so the card is no longer idle while the processor records; v34: NVIDIA Image Scaling is gone (the frame is the lens's picture, as before it); v33: the weather's air is a fluid simulated on every core (a stable-fluids grid of 0.67 million cells that the wind goes round the hall in, not a formula; the plants still lean as before), leaves and twigs collide as bodies (four points each, and with one another through a spatial hash), the mesh smoothing option is gone, NIS sharpens at the preview's 35 %, and the CPU score is 30 x the frames a second (it was 3 x, for a frame that took a tenth of the time); v32: the garden has weather - rain, gusts that carry leaves and twigs, simulated on every core of the processor and tested against a 29 MB grid of the garden's solids (20,000 more objects, the processor's time per frame about doubles, the card's unchanged), NVIDIA Image Scaling sharpens the frame by default, and the frame draws one geometry pass fewer (the ambient occlusion's depth is the MSAA prepass's, resolved) and culls the pool's mirror image to the part of the picture it shows; v31: the camera's passes (depth, the light, the mirror image) skip what is out of its view - the same picture, drawn faster; v30: the graphics score no longer multiplies by the pixel count (a 4K run scored more than a 720p one at the same rate); v29: ranked by the graphics score (points, not frames a second; the card's own time per frame, per Full HD of pixels), with a CPU, a RAM and an overall score beside it; v28: the hall lit by its two chandeliers alone (the lamp that hung from nothing between them is gone: one lamp and one shadow cube fewer); v27: the plants' wood as modelled (the trees' twigs gone, the shrubs drawn without stems: fewer triangles), the courtyard's shadow map looked up closer to the surface, the ray-traced key light on floors; v26: the hall's mirror, the roof's planters, smoothed ray-traced shadows, lamps of shorter reach; v25: one benchmark with a ray-tracing switch (the separate ray-traced garden, bench.gpu.scene.rt, is gone: with the switch on the same frame finds its shadows and mirror images with rays, and is kept as a record of its own); softer window light in the hall, a third less exposure there, the logo lit by its surroundings, a spout over the upper basin. v24 (RT v25): the sun is low while the walk is in the hall and the hall's lamps burn by day; larger leaves on the small-leaved trees and the shrubs; steam from the kettle alone; in the Direct3D test a pixel asks only the lamps in reach of it, a depth pass goes before the frame's light, and the key light's shadow maps are drawn every few frames. v23 (RT v24): a sharper lens (half the blur out of focus, a crisp edge in it), darker corners (ambient occlusion reaches 0.8 m and counts for the lamps too), and in the Direct3D test the key light's beams in the hall's air. v22 (RT v23): the garden's small life: 140 fireflies at night (16 of them lights), 24 butterflies by day, steam over the kettle and the samovar; the fountain throws 832 smaller droplets (388). v21 (RT v22): both tests go through a whole day in one walk (GardenDay): the sun crosses the sky, its light comes in at the hall's stained windows, the lamps are lit at dusk, the way back is by night; the Direct3D test draws its shadow maps every frame. v20 (RT v21): the garden's plants keep their leaves' outlines (the trees by the pool, the shrubs, the geraniums: 9.6 M triangles a frame, 7.0 before), the lanterns and the stained panes are whole, the pool's coping has a footing. v19 (RT v20): the owner's V12 scene (the hall's plasterwork, chandeliers, paintings and tea counter, pots round the pool, more trees, benches), the trees beyond the walls in leaf, and a longer walk (162 s) that visits them. v18 (RT v19): the building keeps its bevelled edges (1.28 M triangles). v17 (RT v18): the orsi, the door, the windcatchers and the furniture keep more of their carving (1.03 M triangles). v16 (RT v17): the ray tracer gathers light across the frames it shows (a temporal denoiser); its rays differ from moment to moment. v15 (RT v16): the fountain's jet and the streams over its rim are continuous water. v14 (RT v15): the plants lean and flutter in a wind. v13 (RT v14): Direct3D surfaces mirror the garden round them (two pictures drawn once), not the sky alone. v12 (RT v13): Direct3D lights the garden with the light bounced round it, from a volume the ray tracer worked out beforehand. v11 (RT v12): the hall's lamps and the lanterns cast shadows in Direct3D (a cube of depths each); the hall's lamps are brighter. v10 (RT v11): the frame drawn in light's own units and passed through a lens (glow, depth of field). v9 (RT v10): textures at twice the size each way (1024 and 512). v8 (RT v9): the owner's V10 scene whole (furnished hall, gate, fountain with its water, every plant), a longer walk that goes through the hall, metal-roughness shading; Direct3D with a sky map, ambient occlusion from a depth pass and reversed depth; ray traced with a new light rig, a moving moon and mirror sphere, light coloured by the stained panes. v7 (RT v8): the V8 building (carved windcatchers, detailed columns and orsi), normal-mapped stone, plaster and wood, the mountains round the horizon. v6 (RT v7): the camera walks at the visual test's pace by the clock, whole walks; the ray-traced one has one setting (4 rays). v2: the courtyard V4 scene; RT at 4 rays a pixel. v3: the same 128-view tour on every card, timed on the frames alone. v4: the V6 building, leaves as cut-outs on their own trees, the still scene's shadow drawn once. v5: a clouded sky, rooms behind the stained windows, foliage shading; RT denoised. RT v6: its glowing orbs and mirror sphere where their lights are; also (from the air/roughness change) the courtyard's air in the key light (sun shafts marched through the shadow map, 24 steps a pixel at quality 3), rough surfaces keep the light their microfacets throw onto one another, and the benchmark runs at 2560x1440 by default (it was 1920x1080); v37: the weather is off by default (the card alone is loaded) and, when on, is stepped on a thread beside the window's frames; the ray-traced instances are placed on every core; v36: the second piece of a shown frame sets its viewport (without it the light and the lens drew nothing and the window kept showing one picture; v35 numbers are void); v35: a frame is sent to the card in pieces and shown before the wait, so the card is no longer idle while the processor records; v34: NVIDIA Image Scaling is gone (the frame is the lens's picture, as before it); v33: the weather's air is a fluid simulated on every core (a stable-fluids grid of 0.67 million cells that the wind goes round the hall in, not a formula; the plants still lean as before), leaves and twigs collide as bodies (four points each, and with one another through a spatial hash), the mesh smoothing option is gone, NIS sharpens at the preview's 35 %, and the CPU score is 30 x the frames a second (it was 3 x, for a frame that took a tenth of the time); v32: the garden has weather - rain, gusts that carry leaves and twigs, simulated on every core of the processor and tested against a 29 MB grid of the garden's solids (20,000 more objects, the processor's time per frame about doubles, the card's unchanged), NVIDIA Image Scaling sharpens the frame by default, and the frame draws one geometry pass fewer (the ambient occlusion's depth is the MSAA prepass's, resolved) and culls the pool's mirror image to the part of the picture it shows; v31: the camera's passes (depth, the light, the mirror image) skip what is out of its view - the same picture, drawn faster; v30: the graphics score no longer multiplies by the pixel count (a 4K run scored more than a 720p one at the same rate); v29: ranked by the graphics score (points, not frames a second; the card's own time per frame, per Full HD of pixels), with a CPU, a RAM and an overall score beside it; v28: the hall lit by its two chandeliers alone (the lamp that hung from nothing between them is gone: one lamp and one shadow cube fewer); v27: the plants' wood as modelled (the trees' twigs gone, the shrubs drawn without stems: fewer triangles), the courtyard's shadow map looked up closer to the surface, the ray-traced key light on floors; v26: the hall's mirror, the roof's planters, smoothed ray-traced shadows, lamps of shorter reach; v25: one benchmark with a ray-tracing switch (the separate ray-traced garden, bench.gpu.scene.rt, is gone: with the switch on the same frame finds its shadows and mirror images with rays, and is kept as a record of its own); softer window light in the hall, a third less exposure there, the logo lit by its surroundings, a spout over the upper basin. v24 (RT v25): the sun is low while the walk is in the hall and the hall's lamps burn by day; larger leaves on the small-leaved trees and the shrubs; steam from the kettle alone; in the Direct3D test a pixel asks only the lamps in reach of it, a depth pass goes before the frame's light, and the key light's shadow maps are drawn every few frames. v23 (RT v24): a sharper lens (half the blur out of focus, a crisp edge in it), darker corners (ambient occlusion reaches 0.8 m and counts for the lamps too), and in the Direct3D test the key light's beams in the hall's air. v22 (RT v23): the garden's small life: 140 fireflies at night (16 of them lights), 24 butterflies by day, steam over the kettle and the samovar; the fountain throws 832 smaller droplets (388). v21 (RT v22): both tests go through a whole day in one walk (GardenDay): the sun crosses the sky, its light comes in at the hall's stained windows, the lamps are lit at dusk, the way back is by night; the Direct3D test draws its shadow maps every frame. v20 (RT v21): the garden's plants keep their leaves' outlines (the trees by the pool, the shrubs, the geraniums: 9.6 M triangles a frame, 7.0 before), the lanterns and the stained panes are whole, the pool's coping has a footing. v19 (RT v20): the owner's V12 scene (the hall's plasterwork, chandeliers, paintings and tea counter, pots round the pool, more trees, benches), the trees beyond the walls in leaf, and a longer walk (162 s) that visits them. v18 (RT v19): the building keeps its bevelled edges (1.28 M triangles). v17 (RT v18): the orsi, the door, the windcatchers and the furniture keep more of their carving (1.03 M triangles). v16 (RT v17): the ray tracer gathers light across the frames it shows (a temporal denoiser); its rays differ from moment to moment. v15 (RT v16): the fountain's jet and the streams over its rim are continuous water. v14 (RT v15): the plants lean and flutter in a wind. v13 (RT v14): Direct3D surfaces mirror the garden round them (two pictures drawn once), not the sky alone. v12 (RT v13): Direct3D lights the garden with the light bounced round it, from a volume the ray tracer worked out beforehand. v11 (RT v12): the hall's lamps and the lanterns cast shadows in Direct3D (a cube of depths each); the hall's lamps are brighter. v10 (RT v11): the frame drawn in light's own units and passed through a lens (glow, depth of field). v9 (RT v10): textures at twice the size each way (1024 and 512). v8 (RT v9): the owner's V10 scene whole (furnished hall, gate, fountain with its water, every plant), a longer walk that goes through the hall, metal-roughness shading; Direct3D with a sky map, ambient occlusion from a depth pass and reversed depth; ray traced with a new light rig, a moving moon and mirror sphere, light coloured by the stained panes. v7 (RT v8): the V8 building (carved windcatchers, detailed columns and orsi), normal-mapped stone, plaster and wood, the mountains round the horizon. v6 (RT v7): the camera walks at the visual test's pace by the clock, whole walks; the ray-traced one has one setting (4 rays). v2: the courtyard V4 scene; RT at 4 rays a pixel. v3: the same 128-view tour on every card, timed on the frames alone. v4: the V6 building, leaves as cut-outs on their own trees, the still scene's shadow drawn once. v5: a clouded sky, rooms behind the stained windows, foliage shading; RT denoised. RT v6: its glowing orbs and mirror sphere where their lights are
        ["bench.network.internet"] = new("Bench_Net_Download", true),
        ["bench.gpu.fur"] = new("Bench_Fur_Fps", true, PeerPart.Gpu, Version: 4),
    };
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    private readonly string _file; private readonly object _lock = new();
    private Dictionary<string, SystemRecords> _systems;

    public BenchmarkRecords(string dataRoot)
    {
        _file = Path.Combine(dataRoot, "benchmarks", "records.json");
        _systems = Load(_file);
        foreach (var s in _systems.Values)
            foreach (var (key, record) in s.Best.ToList())
            {
                string to = Normalized(key);
                if (to == key) continue;
                s.Best.Remove(key); bool higher = Headline(key.Split('|')[0])?.HigherIsBetter ?? true;
                if (!s.Best.TryGetValue(to, out var had) || (higher ? record.Value > had.Value : record.Value < had.Value)) s.Best[to] = record;
            }
    }

    public static HeadlineMetric? Headline(string benchmarkId) => Headlines.GetValueOrDefault(benchmarkId);

    /// <summary>The record key: the benchmark, the options it ran with in a fixed order, and its workload's version from the second on. A record of
    /// an earlier workload stays in the file under its old key but is never compared with the new one (the first version's keys had no version,
    /// so they are still its own).</summary>
    /// <remarks>An overclocked part has a record of its own (<c>|oc</c> at the end), so it neither replaces the stock one nor is measured against it.</remarks>
    public static string RecordKey(string benchmarkId, IReadOnlyDictionary<string, string>? options, bool overclocked = false)
    {
        options = Effective(benchmarkId, options);
        string key = Normalized( options is null || options.Count == 0 ? benchmarkId : benchmarkId + "|" + string.Join("|", options.OrderBy(o => o.Key, StringComparer.Ordinal).Select(o => $"{o.Key}={o.Value}")));
        if (Headline(benchmarkId)?.Version is > 1 and int v) key += "|v=" + v.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return overclocked ? key + "|oc" : key;
    }

    /// <summary>The parts a person can say are overclocked; a benchmark is marked by its own part's word alone.</summary>
    public static bool CanOverclock(PeerPart part) => part is PeerPart.Cpu or PeerPart.Gpu or PeerPart.Memory;

    /// <summary>The garden benchmarks gained a resolution and a quality option after their first records and comparison lists existed. At the
    /// settings they measured before (the defaults) the work is the same, so those options are left out of the keys: the old records and lists
    /// stay valid, and only a run at other settings starts a list of its own.</summary>
    private static readonly Dictionary<string, Dictionary<string, string>> Unchanged = new()
    {
        ["bench.gpu.scene.d3d"] = new() { ["resolution"] = "2560x1440", ["quality"] = "3", ["raytracing"] = "off", ["weather"] = "off", ["frames"] = "2" },
        // the render benchmark's own engine with AVX-512 as the processor has it is the workload every kept record and list was made with
        ["bench.cpu.render.single"] = new() { [RenderEngineOption] = "own" }, ["bench.cpu.render.multi"] = new() { [RenderEngineOption] = "own" },
        // the simulations' heavy size is the one their records were made with; the light one has lists of its own
        ["bench.cpu.blast"] = new() { ["size"] = "heavy" }, ["bench.cpu.water"] = new() { ["size"] = "heavy" },
    };
    /// <summary>The render benchmark's renderer: "all" runs the three engines one after another (the runner splits it), each kept and listed on its own.
    /// "own" (its own engine, AVX-512 as the processor has it) is the list that existed before the option and is out of the key; "own-off" (AVX-512 off) and
    /// "embree" (Intel's library, what Corona and Cycles use) have lists of their own.</summary>
    public const string RenderEngineOption = "engine", RenderEngineAll = "all";
    public static readonly IReadOnlyList<string> RenderEngines = ["own", "own-off", "embree"];
    public static bool IsRender(string benchmarkId) => benchmarkId is "bench.cpu.render.single" or "bench.cpu.render.multi";
    /// <summary>Options that do not change what is measured (the readout over the garden): they are in no key, so a run with it hidden is the same record and the same list.
    /// The frames in flight are in the key (one frame is its own list, two - the default - the old one), so a result says which it was run with.</summary>
    private static readonly HashSet<string> NotTheWork = new(StringComparer.Ordinal) { "overlay", "fullscreen", "sound" };
    /// <summary>The key's name for a run's length: present only when the run was not the benchmark's own length, so every list so far stays valid
    /// and a longer run starts a list of its own.</summary>
    public const string DurationOption = "duration";

    /// <summary>The lengths a benchmark can be run for, in whole cycles of its work: its own, then about three and ten minutes. The garden is
    /// counted in walks (1, 3, 5), the processor's simulations in rounds (1, 3, 5), and the encoder in 2 and 5 times its length, so no run ends in the middle of a cycle.</summary>
    public static IReadOnlyList<int> DurationChoices(string benchmarkId, int own) => benchmarkId switch
    {
        "bench.gpu.scene.d3d" => [own, own * 3, own * 5],
        "bench.gpu.video" => [own, own * 2, own * 5],
        "bench.cpu.blast" or "bench.cpu.water" => [own, own * 3, own * 5],
        _ => [.. new[] { own, 180, 600 }.Distinct()],
    };

    public static IReadOnlyDictionary<string, string>? Effective(string benchmarkId, IReadOnlyDictionary<string, string>? options)
    {
        if (options is null) return null;
        // "all" is three runs, never a key: the row's own figure is the engine that has always been measured.
        if (IsRender(benchmarkId) && options.GetValueOrDefault(RenderEngineOption) == RenderEngineAll) options = options.ToDictionary(o => o.Key, o => o.Key == RenderEngineOption ? "own" : o.Value);
        // The quality does not apply with ray tracing (it is not offered): whatever it was left at, a ray-traced run is the default quality's.
        if (benchmarkId == "bench.gpu.scene.d3d" && options.GetValueOrDefault("raytracing") == "on" && options.TryGetValue("quality", out var qv) && qv != "3")
            options = options.ToDictionary(o => o.Key, o => o.Key == "quality" ? "3" : o.Value);
        var legacy = Unchanged.GetValueOrDefault(benchmarkId);
        return legacy is null && !options.Keys.Any(NotTheWork.Contains) ? options : options.Where(o => !NotTheWork.Contains(o.Key) && !(legacy is not null && legacy.TryGetValue(o.Key, out var v) && v == o.Value)).ToDictionary(o => o.Key, o => o.Value);
    }

    /// <summary>A graphics card is chosen as "name|LUID", and Windows gives the adapter another LUID at every start: with it in the key a
    /// card's record was lost at the next restart. The key names the card alone; records kept under the old keys are moved at load.</summary>
    internal static string Normalized(string key) => System.Text.RegularExpressions.Regex.Replace(key, @"(\|gpu=[^|]*)\|\d+(?=\||$)", "$1");

    public BenchmarkRecord? Best(string system, string recordKey)
    {
        lock (_lock) return _systems.TryGetValue(system, out var s) ? s.Best.GetValueOrDefault(recordKey) : null;
    }

    /// <summary>Versions up to 0.6 named a system before its hardware was read, so their records sit under "<c>machine | </c>" with no CPU or GPU.
    /// They are moved to the machine's full key once it is known, where that key has no record of the same benchmark yet.</summary>
    public void AdoptUnnamed(string system, string machine)
    {
        string old = machine + " | ";
        lock (_lock)
        {
            if (old == system || !_systems.Remove(old, out var legacy)) return;
            var s = _systems.TryGetValue(system, out var found) ? found : _systems[system] = new SystemRecords(legacy.Name, []);
            foreach (var (key, record) in legacy.Best) s.Best.TryAdd(key, record);
            Save();
        }
    }

    /// <summary>Compares a finished run with the record and keeps it if it is better. Null when the run cannot be ranked.</summary>
    public BenchmarkComparison? Offer(string system, string systemName, string recordKey, BenchmarkResult result)
    {
        if (Rank(result) is not { } current) return null;
        var headline = Headlines[result.Id.Value];
        lock (_lock)
        {
            var previous = _systems.TryGetValue(system, out var s) ? s.Best.GetValueOrDefault(recordKey) : null;
            var comparison = Compare(current, previous, headline.HigherIsBetter);
            if (comparison.Saved)
            {
                s ??= _systems[system] = new SystemRecords(systemName, []);
                s.Best[recordKey] = current;
                Save();
            }
            return comparison;
        }
    }

    /// <summary>The run as a record, or null when it is not complete or lacks its headline number (unranked runs are never kept).</summary>
    internal static BenchmarkRecord? Rank(BenchmarkResult result)
    {
        if (result.Status != BenchmarkStatus.Completed || Headline(result.Id.Value) is not { } headline) return null;
        var m = result.Metrics.FirstOrDefault(x => x.Key == headline.Key);
        return m is null || double.IsNaN(m.Value) || double.IsInfinity(m.Value) || m.Value <= 0 ? null : new BenchmarkRecord(result.FinishedAt, m.Key, m.Value, m.Unit, result.Metrics);
    }

    /// <summary>Pure: the comparison of a ranked run with the kept record. An equal result does not replace the older record.</summary>
    internal static BenchmarkComparison Compare(BenchmarkRecord current, BenchmarkRecord? previous, bool higherIsBetter)
    {
        if (previous is null || previous.Key != current.Key || previous.Value <= 0) return new(current, null, null, true);
        double change = (current.Value - previous.Value) / previous.Value * 100 * (higherIsBetter ? 1 : -1);
        return new(current, previous, change, change > 0);
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            string tmp = _file + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(_systems, Json));
            File.Move(tmp, _file, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }   // a record that cannot be written is only lost, never half-written
    }

    private static Dictionary<string, SystemRecords> Load(string file)
    {
        try { return File.Exists(file) ? JsonSerializer.Deserialize<Dictionary<string, SystemRecords>>(File.ReadAllText(file), Json) ?? [] : []; }
        catch (JsonException)
        {
            // A damaged file is set aside, not overwritten by the next record, so the old records can still be recovered by hand.
            try { File.Move(file, file + $".damaged-{DateTime.Now:yyyyMMdd-HHmmss}"); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            return [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    private sealed record SystemRecords(string Name, Dictionary<string, BenchmarkRecord> Best);
}
