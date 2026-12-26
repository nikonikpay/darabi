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
    private static OverlayViewModel Build(string layout, bool english, bool charts = false, int split = 0, string? wide = null, string[]? only = null, bool hybrid = false)
    {
        var c = new FakeClock(DateTimeOffset.UnixEpoch); var p = new FakeSensorProvider();
        p.Nodes.Add(Node(HardwareKind.Gpu, "gpu/0", "NVIDIA GeForce RTX 3060", ("t", SensorRole.GpuCoreTemp, Unit.Celsius), ("l", SensorRole.GpuLoad3D, Unit.Percent), ("c", SensorRole.GpuCoreClock, Unit.MegaHertz),
            ("p", SensorRole.GpuPower, Unit.Watt), ("v", SensorRole.GpuVoltage, Unit.Volt), ("m", SensorRole.GpuVramUsed, Unit.Gigabyte)));
        (string, SensorRole, Unit)[] clocks = hybrid
            ? [("P-Core #1", SensorRole.CpuCoreClock, Unit.MegaHertz), ("E-Core #1", SensorRole.CpuCoreClock, Unit.MegaHertz), ("P-Core #1 (Effective)", SensorRole.CpuMeasuredEffectiveClock, Unit.MegaHertz), ("E-Core #1 (Effective)", SensorRole.CpuMeasuredEffectiveClock, Unit.MegaHertz)]
            : [("c", SensorRole.CpuCoreClockAverage, Unit.MegaHertz), ("e", SensorRole.CpuEffectiveClockAverage, Unit.MegaHertz)];
        p.Nodes.Add(Node(HardwareKind.Cpu, "cpu/0", hybrid ? "Intel Core i7-14700K" : "AMD Ryzen 5 7600X", [("t", SensorRole.CpuPackageTemp, Unit.Celsius), ("l", SensorRole.CpuTotalLoad, Unit.Percent), ("p", SensorRole.CpuPackagePower, Unit.Watt), .. clocks]));
        // Clocks as wide as real ones, each kind its own.
        p.OnPoll = r => new([.. p.Nodes.SelectMany(n => n.Sensors).Select(s => new SensorReading(s.Id, s.Name switch { "P-Core #1" => 5500, "E-Core #1" => 4300, "P-Core #1 (Effective)" => 5120, "E-Core #1 (Effective)" => 3980, _ => s.Unit == Unit.MegaHertz ? 4250 : 42 }, r.Now, DataQuality.Ok, "fake"))],
            p.Nodes.ToDictionary(n => n.Id, n => NodeStatus.Healthy(r.Now)));
        p.Nodes.Add(Node(HardwareKind.Memory, "ram/0", "Memory", ("u", SensorRole.RamUsed, Unit.Gigabyte)));
        p.Nodes.Add(Node(HardwareKind.Network, "nic/0", "Ethernet", ("d", SensorRole.NetDownload, Unit.BytesPerSecond), ("u", SensorRole.NetUpload, Unit.BytesPerSecond)));
        var e = new PollingEngine(p, c, new MonitoringOptions(), new BoundedEventLog(c, Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance)); e.PrepareForManualTicks();
        string[] ids = ["fps", "low1", "low01", "frametime", "fps.avg", "fps.min", "fps.max", "fgx", "appfps", "appft", "inputlag", "res", "upscaler", "fgtech",
            "gpu.temp", "gpu.load", "gpu.clock", "gpu.power", "gpu.voltage", "gpu.vram", "cpu.temp", "cpu.load", "cpu.power", .. OverlayCatalog.CpuClocks, "ram.used", "net.down", "net.up"];
        var frames = new FrameRateReading(82, 22, 12.3, 1, "game", 15, 27.3, 3) { InputLagMs = 48, OutputResolution = "1920×1080", Upscaler = "DLSS / FSR", FrameGenTech = "DLSS FG / FSR FG" };
        ids = only ?? ids;
        var vm = new OverlayViewModel(e, a => { a(); return null!; }, [.. ids.Select((i, n) => new OverlayChoice(i, charts || i == wide, charts ? Styles[n % 3] : null, i == wide))], new Frames(frames), 0.9, 1, layout, null, english, themeItems: only is null ? null : [.. only.Select(i => new OverlayChoice(i, false))]) { Split = split };
        vm.SetActive(true); for (int i = 0; i < 6; i++) e.TickOnce();
        return vm;
    }

    /// <summary>The moving mode by hand, on a window that is never shown: a box dragged on another part asks for that place, in rows and in columns.</summary>
    [Theory] [InlineData("case-line-dark", 2)] [InlineData("case-dark", 3)] [InlineData("strip-dark", 2)] [InlineData("columns", 3)]
    public void A_box_dragged_on_another_part_takes_its_place(string layout, int across)
    {
        const System.Reflection.BindingFlags Inner = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var vm = Build(layout, true, split: across);
        using var window = new OverlayWindow(vm, false); _ = window.Handle; window.SetEditing(true);
        object? Field(string n) => typeof(OverlayWindow).GetField(n, Inner)!.GetValue(window);
        void Mouse(string n, System.Drawing.Point p) => typeof(OverlayWindow).GetMethod(n, Inner)!.Invoke(window, [new System.Windows.Forms.MouseEventArgs(System.Windows.Forms.MouseButtons.Left, 1, p.X, p.Y, 0)]);
        var spots = (List<OverlayRenderer.Spot>)Field("_spots")!; float size = (float)Field("_size")!; int off = (int)Field("_panelOff")!;
        System.Drawing.Point At(OverlayPart part) { var r = spots.First(s => s.IsPart && OverlayCatalog.Find(s.Id)?.Part == part).Area; return new((int)((r.X + 4) * size), (int)((r.Y + 4) * size) + off); }
        (string From, string To)? moved = null; window.Moved += (a, b) => moved = (a, b);
        var to = At(OverlayPart.Memory);
        Mouse("OnMouseDown", At(OverlayPart.Cpu)); Mouse("OnMouseMove", to); Assert.True((bool)Field("_dragging")!);
        Mouse("OnMouseUp", to);
        Assert.Equal(OverlayPart.Cpu, OverlayCatalog.Find(moved!.Value.From)?.Part); Assert.Equal(OverlayPart.Memory, OverlayCatalog.Find(moved.Value.To)?.Part);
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

    /// <summary>Every look has the P-cores, the E-cores and the effective clocks of a hybrid processor, and the plain pair of another; none is wider than the picture.</summary>
    [Theory] [MemberData(nameof(Looks))]
    public void Every_look_shows_the_clocks_of_each_kind_of_core(string layout, bool english)
    {
        // A fixed look starts from its own set, any other from the game set.
        var set = OverlayViewModel.HasFixedSet(layout) ? OverlayViewModel.ThemeChoices(layout, null) : OverlayCatalog.Presets[OverlayCatalog.DefaultPreset];
        string[] Clocks(bool hybrid) => [.. Build(layout, english, only: [.. set.Select(c => c.Id)], hybrid: hybrid).Sections.Single(s => s.Part == OverlayPart.Cpu).Rows.Select(r => r.Id).Where(OverlayCatalog.CpuClocks.Contains)];
        Assert.Equal(["cpu.pclock", "cpu.eclock", "cpu.peffclock", "cpu.eeffclock"], Clocks(true)); Assert.Equal(["cpu.clock", "cpu.effclock"], Clocks(false));
        var vm = Build(layout, english, only: [.. set.Select(c => c.Id)], hybrid: true);
        using var bmp = OverlayRenderer.Render(vm, !english, 2f); Keep(bmp, $"hybrid-{layout}-{(english ? "en" : "fa")}");
        using var without = OverlayRenderer.Render(Build(layout, english, only: [.. set.Select(c => c.Id).Except(OverlayCatalog.CpuClocks)], hybrid: true), !english, 2f);
        Assert.True((long)bmp.Width * bmp.Height > (long)without.Width * without.Height, layout);   // drawn, not only listed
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
        using var two = OverlayRenderer.Render(Build(layout, english, charts: true), !english, 1f); using var one = OverlayRenderer.Render(Build(layout, english, charts: true, split: 1), !english, 1f);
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

    /// <summary>Two to four rows or columns: every reading and part of the plain look is still there, whole, inside the picture, and apart from the others.</summary>
    [Theory] [MemberData(nameof(Looks))]
    public void Every_look_goes_in_rows_or_columns(string layout, bool english)
    {
        bool rows = OverlayViewModel.InRows(layout); HashSet<(string, bool)>? all = null; Size before = default;
        for (int n = 1; n <= OverlayViewModel.MaxAcross; n++)
        {
            var spots = new List<OverlayRenderer.Spot>(); using var bmp = OverlayRenderer.Render(Build(layout, english, charts: true, split: n), !english, 1f, spots); Keep(bmp, $"across-{layout}-{(english ? "en" : "fa")}-{n}");
            var ids = spots.Select(p => (p.Id, p.IsPart)).ToHashSet(); all ??= ids; Assert.True(all.SetEquals(ids), $"{layout} {n}: " + string.Join(' ', all.Except(ids).Concat(ids.Except(all))));
            var room = new RectangleF(-6, -6, bmp.Width + 12, bmp.Height + 12); Assert.All(spots, p => Assert.True(room.Contains(p.Area), $"{layout} {n} {p}"));
            var parts = spots.Where(p => p.IsPart).ToList();
            // A table of a fixed look writes the parts through each other, one to a row.
            if (!OverlayViewModel.HasFixedSet(layout)) for (int i = 0; i < parts.Count; i++) for (int j = 0; j < i; j++) { var o = RectangleF.Intersect(parts[i].Area, parts[j].Area); Assert.False(o is { Width: > 8, Height: > 8 }, $"{layout} {n} {parts[i]} {parts[j]}"); }
            if (n == 2) Assert.True(rows ? bmp.Width < before.Width && bmp.Height > before.Height : bmp.Width > before.Width, $"{layout} {before} {bmp.Size}");
            before = bmp.Size;
        }
    }

    [Fact] public void Parts_are_cut_so_the_longest_group_is_shortest() { int[] s = [5, 1, 1, 6, 2]; List<int> Of(int n) => OverlayRenderer.Cut(s.Length, n, (from, c) => s.Skip(from).Take(c).Sum()); Assert.Equal([5], Of(1)); Assert.Equal([3, 2], Of(2)); Assert.Equal(5, Of(9).Count); }

    /// <summary>The strip in the app's look stays one line unless the user breaks it; in two rows the game set fits a full-HD screen at its normal size.</summary>
    [Theory] [InlineData(true)] [InlineData(false)]
    public void The_strip_fits_the_screen(bool english)
    {
        var set = OverlayCatalog.Presets[OverlayCatalog.DefaultPreset];
        using var one = OverlayRenderer.Render(Build("case-line-dark", english, only: [.. set.Select(c => c.Id)], wide: "frametime"), !english, 1f); Assert.True(one.Height < 70);
        using var bmp = OverlayRenderer.Render(Build("case-line-dark", english, only: [.. set.Select(c => c.Id)], wide: "frametime", split: 2), !english, 1f); Keep(bmp, "case-line-set-" + (english ? "en" : "fa"));
        Assert.True(bmp.Width <= 1890, bmp.Width.ToString());
    }

    /// <summary>The moving mode with the mouse's own window messages: a reading dropped on another of its part, a box dropped on another box, a reading's ×, the "+",
    /// and the frame rate's area, which moves the whole overlay instead of a reading.</summary>
    [Fact]
    public void The_mouse_edits_the_overlay_in_the_moving_mode()
    {
        Exception? failed = null;
        var thread = new Thread(() =>
        {
            try
            {
                using var front = new System.Windows.Forms.Form { ShowInTaskbar = false }; front.Show(); front.Activate(); System.Windows.Forms.Application.DoEvents();
                var vm = Build("case-dark", true); using var w = new OverlayWindow(vm, false); w.Show();
                Assert.NotEqual(w.Handle, GetActiveWindow());   // its first show leaves the keyboard with the window in front
                w.SetEditing(true);
                float size = w.DeviceDpi / 96f; var spots = new List<OverlayRenderer.Spot>(); OverlayRenderer.Render(vm, false, size, spots).Dispose();
                var log = new List<string>(); w.Moved += (a, b) => log.Add($"{a}>{b}"); w.Removed += id => log.Add("x" + id); w.AddRequested += () => log.Add("+"); w.Placed += (_, _) => log.Add("placed"); w.SaveRequested += () => log.Add("saved");
                Rectangle At(string id, bool part = false) { var r = spots.Single(p => p.Id == id && p.IsPart == part).Area; return Rectangle.Round(new RectangleF(r.X * size, r.Y * size, r.Width * size, r.Height * size)); }
                Point Mid(Rectangle r) => new(r.X + r.Width / 2, r.Y + r.Height / 2);
                void Send(int m, Point p) => SendMessage(w.Handle, m, m == 0x201 || w.Capture ? 1 : 0, p.Y << 16 | p.X & 0xFFFF);
                void Drag(Point from, Point to, string? shot = null) { Send(0x200, from); Send(0x201, from); Send(0x200, new(from.X + 8, from.Y + 8)); Send(0x200, to); if (shot is not null) Shoot(shot); Send(0x202, to); }
                void Shoot(string name)
                {
                    if (Environment.GetEnvironmentVariable("MAZESTA_OVERLAY_PNG") is not { Length: > 0 }) return;
                    Thread.Sleep(120); using var b = new Bitmap((int)(410 * size), (int)(740 * size)); using (var g = Graphics.FromImage(b)) g.CopyFromScreen(w.Left, w.Top, 0, 0, b.Size); Keep(b, name);
                }
                Drag(Mid(At("gpu.clock")), Mid(At("gpu.voltage")), "edit-row");
                Drag(Mid(At("gpu.clock")), Mid(At("cpu.temp")), "edit-box");
                var head = At("gpu.temp", true); Drag(new(head.X + head.Width / 2, head.Y + 6), Mid(At("ram.used")));
                Drag(Mid(At("low1")), Mid(At("fps.avg")), "edit-stat"); Drag(Mid(At("low1")), Mid(At("cpu.temp")));   // the frame-rate part keeps its place
                var row = At("cpu.power"); var cross = new Point(row.Right - 6, row.Y + 6); Send(0x200, cross); Shoot("edit-cross"); Send(0x201, cross); Send(0x202, cross);
                var fps = Mid(At("fps")); Send(0x200, fps); Send(0x201, fps); Send(0x202, fps);
                var bar = (Rectangle)typeof(OverlayWindow).GetField("_add", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(w)!; Send(0x201, Mid(bar)); Send(0x202, Mid(bar));
                Assert.Equal(["gpu.clock>gpu.voltage", "gpu.clock>cpu.temp", "gpu.temp>ram.used", "low1>fps.avg", "xcpu.power", "placed", "+"], log);
                w.SetEditing(false); Send(0x200, cross); Send(0x201, cross); Send(0x202, cross); Assert.Equal(7, log.Count);
            }
            catch (Exception e) { failed = e; }
        });
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); thread.Join(); if (failed is not null) throw new InvalidOperationException(failed.Message, failed);
    }
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SendMessageW")] private static extern nint SendMessage(nint hwnd, int msg, nint w, nint l);

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern nint GetActiveWindow();
}
