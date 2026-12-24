using Mazesta.Core.Hardware; using Mazesta.Core.Overlay; using Mazesta.Desktop.ViewModels; using Mazesta.Desktop.Views; using Mazesta.Monitoring; using Mazesta.Monitoring.Tests.Fakes; using Xunit;
namespace Mazesta.Desktop.Tests;

/// <summary>Every look, in both languages, with the longest frame texts a game can give (two upscalers and two frame-generators loaded): each draws without failing and keeps to a sane size.</summary>
[Collection("overlay drawing")]   // the shared fonts belong to one drawing thread, as in the app
public class OverlayLooksTests
{
    private sealed class Frames(FrameRateReading reading) : IFrameRateSource { public bool Start() => true; public void Stop() { } public FrameRateReading? Read() => reading; public string? Problem => null; }

    private static HardwareNode Node(HardwareKind kind, string id, string name, params (string Path, SensorRole Role, Unit Unit)[] sensors)
    {
        var hid = new HardwareId(id);
        return new(hid, kind, HardwareVendor.Unknown, name, null, true, [.. sensors.Select((s, i) => new SensorDefinition(SensorId.Create(hid, s.Path), hid, s.Path, SensorKind.Temperature, s.Unit, s.Role, i))]);
    }

    private static readonly string[] Styles = ["line", "bars", "ring"];
    private static OverlayViewModel Build(string layout, bool english, bool charts = false, bool one = false, string? wide = null, string[]? only = null)
    {
        var c = new FakeClock(DateTimeOffset.UnixEpoch); var p = new FakeSensorProvider();
        p.Nodes.Add(Node(HardwareKind.Gpu, "gpu/0", "NVIDIA GeForce RTX 3060", ("t", SensorRole.GpuCoreTemp, Unit.Celsius), ("l", SensorRole.GpuLoad3D, Unit.Percent), ("c", SensorRole.GpuCoreClock, Unit.MegaHertz),
            ("p", SensorRole.GpuPower, Unit.Watt), ("v", SensorRole.GpuVoltage, Unit.Volt), ("m", SensorRole.GpuVramUsed, Unit.Gigabyte)));
        p.Nodes.Add(Node(HardwareKind.Cpu, "cpu/0", "AMD Ryzen 5 7600X", ("t", SensorRole.CpuPackageTemp, Unit.Celsius), ("l", SensorRole.CpuTotalLoad, Unit.Percent), ("p", SensorRole.CpuPackagePower, Unit.Watt),
            ("c", SensorRole.CpuEffectiveClockAverage, Unit.MegaHertz)));
        p.Nodes.Add(Node(HardwareKind.Memory, "ram/0", "Memory", ("u", SensorRole.RamUsed, Unit.Gigabyte)));
        p.Nodes.Add(Node(HardwareKind.Network, "nic/0", "Ethernet", ("d", SensorRole.NetDownload, Unit.BytesPerSecond), ("u", SensorRole.NetUpload, Unit.BytesPerSecond)));
        var e = new PollingEngine(p, c, new MonitoringOptions(), new BoundedEventLog(c, Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance)); e.PrepareForManualTicks();
        string[] ids = ["fps", "low1", "low01", "frametime", "fps.avg", "fps.min", "fps.max", "fgx", "appfps", "appft", "inputlag", "res", "upscaler", "fgtech",
            "gpu.temp", "gpu.load", "gpu.clock", "gpu.power", "gpu.voltage", "gpu.vram", "cpu.temp", "cpu.load", "cpu.power", "cpu.clock", "ram.used", "net.down", "net.up"];
        var frames = new FrameRateReading(82, 22, 12.3, 1, "game", 15, 27.3, 3) { InputLagMs = 48, OutputResolution = "1920×1080", Upscaler = "DLSS / FSR", FrameGenTech = "DLSS FG / FSR FG" };
        ids = only ?? ids;
        var vm = new OverlayViewModel(e, a => { a(); return null!; }, [.. ids.Select((i, n) => new OverlayChoice(i, charts || i == wide, charts ? Styles[n % 3] : null, i == wide))], new Frames(frames), 0.9, 1, layout, null, english) { OneColumn = one };
        vm.SetActive(true); for (int i = 0; i < 6; i++) e.TickOnce();
        return vm;
    }

    public static TheoryData<string, bool> Looks() { var d = new TheoryData<string, bool>(); foreach (var l in OverlayViewModel.Layouts) { d.Add(l, true); d.Add(l, false); } return d; }

    [Theory] [MemberData(nameof(Looks))]
    public void Every_look_draws_with_the_longest_frame_texts(string layout, bool english)
    {
        var vm = Build(layout, english);
        using var bmp = OverlayRenderer.Render(vm, rtl: !english, 2f);
        Assert.InRange(bmp.Width, 150, 6000); Assert.InRange(bmp.Height, 60, 3200);
        if (Environment.GetEnvironmentVariable("MAZESTA_OVERLAY_PNG") is { Length: > 0 } dir) { Directory.CreateDirectory(dir); bmp.Save(Path.Combine(dir, $"{layout}-{(english ? "en" : "fa")}.png")); }
    }

    [Theory] [InlineData("case-dark", true)] [InlineData("case-dark", false)] [InlineData("case-light", true)] [InlineData("case-light", false)]
    public void The_app_s_own_looks_draw_every_kind_of_chart(string layout, bool english)
    {
        using var plain = OverlayRenderer.Render(Build(layout, english), !english, 1f); using var bmp = OverlayRenderer.Render(Build(layout, english, charts: true), !english, 1f);
        Assert.Equal(plain.Size, bmp.Size);   // a chart takes room from its own line, never from the panel
        if (Environment.GetEnvironmentVariable("MAZESTA_OVERLAY_PNG") is { Length: > 0 } dir) { Directory.CreateDirectory(dir); bmp.Save(Path.Combine(dir, $"{layout}-{(english ? "en" : "fa")}-charts.png")); }
    }

    private static void Keep(Bitmap bmp, string name) { if (Environment.GetEnvironmentVariable("MAZESTA_OVERLAY_PNG") is { Length: > 0 } dir) { Directory.CreateDirectory(dir); bmp.Save(Path.Combine(dir, name + ".png")); } }

    /// <summary>What the mouse takes hold of in the moving mode: every reading and every part, inside the picture.</summary>
    [Theory] [MemberData(nameof(Looks))]
    public void Every_reading_and_part_can_be_taken_hold_of(string layout, bool english)
    {
        var vm = Build(layout, english, charts: true); var spots = new List<OverlayRenderer.Spot>();
        using var bmp = OverlayRenderer.Render(vm, !english, 1.5f, spots);
        var missing = vm.Sections.SelectMany(s => s.Rows).Select(r => r.Id).Where(id => !spots.Any(p => p.Id == id && !p.IsPart)).ToList();
        // The drawn looks with a set of their own write some readings together in one text ("FG ×3 DLSS"): those are taken off in the menu, the rest here.
        if (OverlayViewModel.HasFixedSet(layout)) Assert.True(missing.Count < vm.Sections.Sum(s => s.Rows.Count)); else Assert.True(missing.Count == 0, layout + ": " + string.Join(' ', missing));
        Assert.All(vm.Sections, s => Assert.Contains(spots, p => p.IsPart && p.Id == s.Rows[0].Id));
        var room = new RectangleF(-6, -6, bmp.Width / 1.5f + 12, bmp.Height / 1.5f + 12);
        Assert.All(spots, p => Assert.True(room.Contains(p.Area) && p.Area is { Width: > 0, Height: > 0 }, $"{layout} {p}"));
    }

    [Theory] [InlineData("case-dark", true)] [InlineData("case-light", false)]
    public void One_column_is_narrower_and_taller(string layout, bool english)
    {
        using var two = OverlayRenderer.Render(Build(layout, english, charts: true), !english, 1f); using var one = OverlayRenderer.Render(Build(layout, english, charts: true, one: true), !english, 1f);
        Assert.True(one.Width < two.Width && one.Height > two.Height); Keep(one, $"{layout}-one-{(english ? "en" : "fa")}");
    }

    /// <summary>A reading given a line of its own has a chart several times as wide as in the grid.</summary>
    [Fact]
    public void A_wide_reading_takes_a_line_where_the_look_offers_it()
    {
        foreach (var layout in OverlayViewModel.Layouts.Where(l => l != "case" && OverlayViewModel.HasWide(l, OverlayPart.Gaming)))
        {
            var spots = new List<OverlayRenderer.Spot>(); using var bmp = OverlayRenderer.Render(Build(layout, true, wide: "low1"), false, 1f, spots); Keep(bmp, layout + "-wide");
            var low = spots.Single(p => p.Id == "low1" && !p.IsPart).Area; Assert.True(low.Width > (layout.StartsWith("case-line", StringComparison.Ordinal) ? 130 : 200), $"{layout} {low}");
        }
    }

    /// <summary>The strip in the app's look with the game set fits a full-HD screen at its normal size.</summary>
    [Theory] [InlineData(true)] [InlineData(false)]
    public void The_strip_fits_the_screen(bool english)
    {
        var set = OverlayCatalog.Presets[OverlayCatalog.DefaultPreset];
        using var bmp = OverlayRenderer.Render(Build("case-line-dark", english, only: [.. set.Select(c => c.Id)], wide: "frametime"), !english, 1f); Keep(bmp, "case-line-set-" + (english ? "en" : "fa"));
        Assert.True(bmp.Width <= 1890, bmp.Width.ToString());
    }
}
