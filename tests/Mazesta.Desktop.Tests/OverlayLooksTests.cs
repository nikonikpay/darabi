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
    private static OverlayViewModel Build(string layout, bool english, bool charts = false)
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
        var vm = new OverlayViewModel(e, a => { a(); return null!; }, [.. ids.Select((i, n) => new OverlayChoice(i, charts, charts ? Styles[n % 3] : null))], new Frames(frames), 0.9, 1, layout, null, english);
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
}
