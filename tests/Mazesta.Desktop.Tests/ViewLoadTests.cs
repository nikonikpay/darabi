using System.IO; using Xunit;
using Mazesta.Desktop.ViewModels; using Mazesta.Desktop.Views;
namespace Mazesta.Desktop.Tests;

/// <summary>The one native window left (the web page draws everything else): its picture is drawn without a window or a screen.</summary>
[Collection("overlay drawing")]   // the shared fonts belong to one drawing thread, as in the app
public class ViewLoadTests
{
    /// <summary>The overlay drawn with live-looking values in each layout; with MAZESTA_RENDER_DIR set, saved there as pictures for a look by eye.</summary>
    [Theory, InlineData("list"), InlineData("columns"), InlineData("line"), InlineData("compact")]
    public void OverlayWindow_draws_the_frame_rate_box_and_a_box_per_part(string layout)
    {
        foreach (bool rtl in new[] { false, true })
        {
            var c = new Mazesta.Monitoring.Tests.Fakes.FakeClock(DateTimeOffset.UnixEpoch); var p = new Mazesta.Monitoring.Tests.Fakes.FakeSensorProvider();
            var gid = new Mazesta.Core.Hardware.HardwareId("gpu/nvidia-0");
            Mazesta.Core.Hardware.SensorDefinition S(string path, Mazesta.Core.Hardware.SensorRole role, Mazesta.Core.Hardware.Unit unit, int i)
                => new(Mazesta.Core.Hardware.SensorId.Create(gid, path), gid, path, Mazesta.Core.Hardware.SensorKind.Temperature, unit, role, i);
            p.Nodes.Add(new(gid, Mazesta.Core.Hardware.HardwareKind.Gpu, Mazesta.Core.Hardware.HardwareVendor.Nvidia, "NVIDIA GeForce RTX 5070 Ti", null, true,
                [S("t", Mazesta.Core.Hardware.SensorRole.GpuCoreTemp, Mazesta.Core.Hardware.Unit.Celsius, 0), S("l", Mazesta.Core.Hardware.SensorRole.GpuLoad3D, Mazesta.Core.Hardware.Unit.Percent, 1)]));
            var cid = new Mazesta.Core.Hardware.HardwareId("cpu/intel-0");
            p.Nodes.Add(new(cid, Mazesta.Core.Hardware.HardwareKind.Cpu, Mazesta.Core.Hardware.HardwareVendor.Intel, "Intel Core Ultra 7 265K", null, true,
                [new(Mazesta.Core.Hardware.SensorId.Create(cid, "t"), cid, "t", Mazesta.Core.Hardware.SensorKind.Temperature, Mazesta.Core.Hardware.Unit.Celsius, Mazesta.Core.Hardware.SensorRole.CpuPackageTemp, 0),
                 new(Mazesta.Core.Hardware.SensorId.Create(cid, "l"), cid, "l", Mazesta.Core.Hardware.SensorKind.Load, Mazesta.Core.Hardware.Unit.Percent, Mazesta.Core.Hardware.SensorRole.CpuTotalLoad, 1)]));
            var e = new Mazesta.Monitoring.PollingEngine(p, c, new Mazesta.Monitoring.MonitoringOptions(), new Mazesta.Monitoring.BoundedEventLog(c, Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance)); e.PrepareForManualTicks();
            var frames = new Frames();
            var vm = new OverlayViewModel(e, a => { a(); return null!; }, [new("fps", false), new("low1", false), new("fps.avg", false), new("fps.min", false), new("fps.max", false), new("frametime", false), new("appfps", false), new("fgx", false), new("appft", false), new("inputlag", false), new("gpu.temp", false), new("gpu.load", false), new("cpu.temp", false), new("cpu.load", true)], frames, layout: layout);
            vm.SetActive(true); for (int i = 0; i < 30; i++) { frames.Fps = 120 + 20 * Math.Sin(i / 3.0); e.TickOnce(); }
            Assert.Equal(4, vm.HeroExtra.Count);   // chosen frame figures are drawn, not only measured
            using var bmp = OverlayRenderer.Render(vm, rtl, 2);
            // Twice the size: the stacked layouts are their panel's width plus the plate; the strip is as long as what it shows.
            Assert.True(bmp.Width / 2 > (layout is "list" or "compact" ? 150 : 300), $"{layout} {bmp.Width}");
            Assert.True(bmp.Height / 2 > (layout == "line" ? 30 : layout == "compact" ? 100 : 200), $"{layout} {bmp.Height}");
            if (Environment.GetEnvironmentVariable("MAZESTA_RENDER_DIR") is { Length: > 0 } dir) bmp.Save(Path.Combine(dir, $"overlay-{layout}{(rtl ? "-rtl" : "")}.png"));
            // At a 100 % screen too, where small text is hardest to draw well.
            if (Environment.GetEnvironmentVariable("MAZESTA_RENDER_DIR") is { Length: > 0 } dir1) { using var one = OverlayRenderer.Render(vm, rtl, 1); one.Save(Path.Combine(dir1, $"overlay-{layout}{(rtl ? "-rtl" : "")}-1x.png")); }
        }
    }
    /// <summary>Every designed look, on a machine that has the sensors its places need; with MAZESTA_RENDER_DIR set, saved as pictures.</summary>
    [Fact]
    public void Every_designed_look_draws()
    {
        var c = new Mazesta.Monitoring.Tests.Fakes.FakeClock(DateTimeOffset.UnixEpoch); var p = new Mazesta.Monitoring.Tests.Fakes.FakeSensorProvider();
        void Node(string id, Mazesta.Core.Hardware.HardwareKind kind, string name, params (Mazesta.Core.Hardware.SensorRole Role, Mazesta.Core.Hardware.Unit Unit)[] sensors)
        {
            var h = new Mazesta.Core.Hardware.HardwareId(id);
            p.Nodes.Add(new(h, kind, Mazesta.Core.Hardware.HardwareVendor.Nvidia, name, null, true,
                [.. sensors.Select((s, i) => new Mazesta.Core.Hardware.SensorDefinition(Mazesta.Core.Hardware.SensorId.Create(h, "s" + i), h, "s" + i, Mazesta.Core.Hardware.SensorKind.Temperature, s.Unit, s.Role, i))]));
        }
        Mazesta.Core.Hardware.Unit C = Mazesta.Core.Hardware.Unit.Celsius, P = Mazesta.Core.Hardware.Unit.Percent, M = Mazesta.Core.Hardware.Unit.MegaHertz, W = Mazesta.Core.Hardware.Unit.Watt, G = Mazesta.Core.Hardware.Unit.Gigabyte, V = Mazesta.Core.Hardware.Unit.Volt;
        Node("gpu/nvidia-0", Mazesta.Core.Hardware.HardwareKind.Gpu, "NVIDIA GeForce RTX 3090", (Mazesta.Core.Hardware.SensorRole.GpuCoreTemp, C), (Mazesta.Core.Hardware.SensorRole.GpuHotSpotTemp, C), (Mazesta.Core.Hardware.SensorRole.GpuVramTemp, C),
            (Mazesta.Core.Hardware.SensorRole.GpuLoad3D, P), (Mazesta.Core.Hardware.SensorRole.GpuCoreClock, M), (Mazesta.Core.Hardware.SensorRole.GpuPower, W), (Mazesta.Core.Hardware.SensorRole.GpuVoltage, V), (Mazesta.Core.Hardware.SensorRole.GpuVramUsed, G), (Mazesta.Core.Hardware.SensorRole.GpuVramTotal, G), (Mazesta.Core.Hardware.SensorRole.GpuFanRpm, Mazesta.Core.Hardware.Unit.Rpm));
        Node("cpu/amd-0", Mazesta.Core.Hardware.HardwareKind.Cpu, "AMD Ryzen 9 3950X 16-Core Processor", (Mazesta.Core.Hardware.SensorRole.CpuPackageTemp, C), (Mazesta.Core.Hardware.SensorRole.CpuTotalLoad, P), (Mazesta.Core.Hardware.SensorRole.CpuCoreClock, M), (Mazesta.Core.Hardware.SensorRole.CpuPackagePower, W), (Mazesta.Core.Hardware.SensorRole.CpuVcore, V), (Mazesta.Core.Hardware.SensorRole.CpuCoreTemp, C), (Mazesta.Core.Hardware.SensorRole.CpuTctlTdie, C));
        Node("memory/0", Mazesta.Core.Hardware.HardwareKind.Memory, "Memory", (Mazesta.Core.Hardware.SensorRole.RamUsed, G), (Mazesta.Core.Hardware.SensorRole.RamTotal, G), (Mazesta.Core.Hardware.SensorRole.RamLoad, P));
        Node("storage/0", Mazesta.Core.Hardware.HardwareKind.Storage, "Drive", (Mazesta.Core.Hardware.SensorRole.StorageTemp, C), (Mazesta.Core.Hardware.SensorRole.StorageReadRate, Mazesta.Core.Hardware.Unit.BytesPerSecond), (Mazesta.Core.Hardware.SensorRole.StorageWriteRate, Mazesta.Core.Hardware.Unit.BytesPerSecond));
        var e = new Mazesta.Monitoring.PollingEngine(p, c, new Mazesta.Monitoring.MonitoringOptions(), new Mazesta.Monitoring.BoundedEventLog(c, Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance)); e.PrepareForManualTicks();
        Mazesta.Core.Overlay.OverlayChoice[] items = [.. Mazesta.Core.Overlay.OverlayCatalog.Presets["game"]];
        foreach (var (look, english) in OverlayViewModel.Themes.SelectMany(t => new[] { (t, true), (t, false) }))
        {
            var frames = new Frames();
            var vm = new OverlayViewModel(e, a => { a(); return null!; }, items, frames, layout: look, english: english);
            vm.SetActive(true); for (int i = 0; i < 60; i++) { frames.Fps = 120 + 20 * Math.Sin(i / 3.0); e.TickOnce(); }
            using var bmp = OverlayRenderer.Render(vm, true, 2);
            Assert.True(bmp.Width / 2 > 250 && bmp.Height / 2 > 30, $"{look} {bmp.Width}x{bmp.Height}");
            if (Environment.GetEnvironmentVariable("MAZESTA_RENDER_DIR") is { Length: > 0 } dir) bmp.Save(Path.Combine(dir, $"look-{look}{(english ? "" : "-fa")}.png"));
        }
    }
    /// <summary>The overlay's own menu draws; with MAZESTA_RENDER_DIR set, saved as a picture.</summary>
    [Fact]
    public void Overlay_menu_draws()
    {
        var c = new Mazesta.Monitoring.Tests.Fakes.FakeClock(DateTimeOffset.UnixEpoch); var p = new Mazesta.Monitoring.Tests.Fakes.FakeSensorProvider();
        var e = new Mazesta.Monitoring.PollingEngine(p, c, new Mazesta.Monitoring.MonitoringOptions(), new Mazesta.Monitoring.BoundedEventLog(c, Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance)); e.PrepareForManualTicks();
        using var overlay = new Mazesta.Desktop.Services.OverlayService(e, new Mazesta.Persistence.AppConfig(), new Frames());
        Assert.Equal("en", overlay.Language);   // whatever the app's language is
        // A set of the user's own brings back the look it was saved with.
        overlay.SetLayout("vector"); Assert.True(overlay.SavePreset("mine")); overlay.SetLayout("orbit"); overlay.UsePreset("user:mine"); Assert.Equal("vector", overlay.Layout);
        foreach (var lang in new[] { "fa", "en" })
        {
            Mazesta.Desktop.Localization.Loc.SetLanguage(lang); overlay.SetLanguage(lang);
            using var menu = new OverlayMenu(overlay) { Location = new System.Drawing.Point(-4000, 0) };
            menu.Show();
            using var bmp = new System.Drawing.Bitmap(menu.Width, menu.Height);
            menu.DrawToBitmap(bmp, new System.Drawing.Rectangle(0, 0, menu.Width, menu.Height));
            Assert.True(menu.Controls.Count == 2 && bmp.Height > 300);
            if (Environment.GetEnvironmentVariable("MAZESTA_RENDER_DIR") is { Length: > 0 } dir) bmp.Save(Path.Combine(dir, $"menu-{lang}.png"));
        }
        Mazesta.Desktop.Localization.Loc.SetLanguage("en");
    }
    private sealed class Frames : Mazesta.Monitoring.IFrameRateSource
    {
        public double Fps = 120;
        public bool Start() => true; public void Stop() { } public string? Problem => null;
        public Mazesta.Core.Overlay.FrameRateReading? Read() => new(Fps, Fps * 0.8, 1000 / Fps, 42, "Cyberpunk2077.exe", AppFps: Fps / 2, Multiplier: 2) { InputLagMs = 48.3 };
    }
}
