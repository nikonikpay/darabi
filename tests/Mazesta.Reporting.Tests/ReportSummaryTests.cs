using Mazesta.Core.Inventory; using Mazesta.Core.Testing; using Mazesta.Reporting; using Xunit;
namespace Mazesta.Reporting.Tests;

public class ReportSummaryTests
{
    private static readonly DateTimeOffset T0 = new(2026, 9, 27, 10, 0, 0, TimeSpan.Zero);
    private static readonly StorageDeviceInfo Nvme = new("MSI M390 1TB", "S1", "SSD", "NVMe", 1_000_204_886_016, "EDFM00.1", "Healthy", 3);
    private static readonly StorageDeviceInfo Hdd = new("WDC WD20PURZ", "W2", "HDD", "SATA", 2_000_398_934_016, "01.01A01", "Healthy");
    private static TestEntry Test(string name, ReportOutcome o, int fromMin, int toMin) => new(name, name, o, T0.AddMinutes(fromMin), T0.AddMinutes(toMin), (toMin - fromMin) * 60, 0, null, new Dictionary<string, string>());
    // A trace sample every minute from T0: the CPU peaks in the first test, the GPU at 71 in the second.
    private static SensorSummary Sensor(string id, string hw, string name, string? role, params double[] perMinute)
        => new(id, hw, name, "Temperature", "°C", perMinute.Min(), perMinute.Average(), perMinute.Max(), perMinute.Length, [.. perMinute.Select((v, i) => new TracePoint(i * 60, v))], role);
    private static SessionReport Report(IReadOnlyList<WindowPeak>? peaks = null) => SessionReport.Create("مازستا", "1.0.0", T0.AddMinutes(20),
        [Test("CPU stress", ReportOutcome.Passed, 0, 5), Test("GPU 3-D scene", ReportOutcome.Failed, 6, 10), Test("Memory", ReportOutcome.NotRun, 10, 10)],
        [Sensor("cpu", "Ryzen 9 3950X", "Core (Tctl/Tdie)", "CpuTctlTdie", 60, 70, 88, 80, 74, 60, 55, 62, 64, 66, 60),
         Sensor("pkg", "Ryzen 9 3950X", "CPU Package", "CpuPackageTemp", 58, 68, 86, 78, 72, 58, 53, 60, 62, 64, 58),
         Sensor("gpu", "GTX 950", "GPU Core", null, 40, 41, 42, 43, 44, 45, 50, 60, 71, 65, 50),
         Sensor("load", "GTX 950", "GPU Core", null, 1, 2) with { Kind = "Load" }],
        HardwareInventory.Empty with { Storage = [Nvme, Hdd] }, serviceNumber: "S-1405-0042") with { Peaks = peaks };

    /// <summary>A long service job: sixteen tests, two graphics cards, five drives and every part's temperature.</summary>
    private static SessionReport Long()
    {
        var tests = Enumerable.Range(0, 16).Select(i => Test($"Test number {i} with a longer name", i % 5 == 4 ? ReportOutcome.Failed : ReportOutcome.Passed, i, i + 1)).ToArray();
        var drives = Enumerable.Range(0, 5).Select(i => Nvme with { FriendlyName = $"Samsung SSD 990 PRO 2TB #{i}", SerialNumber = $"S{i}" }).ToList();
        var machine = HardwareInventory.Empty with
        {
            Storage = drives, Cpu = new CpuInfo("AMD Ryzen 9 7950X3D 16-Core Processor", Mazesta.Core.Hardware.HardwareVendor.Amd, 16, 32, 4200, "AM5"),
            Gpus = [new GpuInfo("NVIDIA GeForce RTX 4090", "32.0.15.6094", 24L << 30, null), new GpuInfo("AMD Radeon(TM) Graphics", "31.0.24002.92", 512L << 20, null)],
        };
        return SessionReport.Create("مازستا", "1.0.0", T0.AddMinutes(20), tests,
            [Sensor("pkg", "Ryzen 9 7950X3D", "CPU Package", "CpuPackageTemp", 58, 68, 86), Sensor("gpu", "RTX 4090", "GPU Core", "GpuCoreTemp", 40, 71, 60),
             Sensor("hot", "RTX 4090", "GPU Hot Spot", "GpuHotSpotTemp", 50, 82, 70), Sensor("mem", "RTX 4090", "GPU Memory", "GpuVramTemp", 50, 76, 70),
             Sensor("ssd", "Samsung SSD 990 PRO 2TB", "Composite", "StorageTemp", 40, 52, 48), Sensor("mb", "X670E", "Motherboard", "BoardTemp", 30, 41, 38)],
            machine, serviceNumber: "S-1405-0042");
    }

    [Fact] public void The_cards_core_and_hot_spot_peaks_are_the_temperature_tests_when_it_ran()
    {
        var thermal = Test("GPU temperature", ReportOutcome.Passed, 7, 11) with { Id = "gpu.thermal" };
        var r = SessionReport.Create("x", "1", T0.AddMinutes(20), [Test("Scene", ReportOutcome.Passed, 0, 5), thermal],
            [Sensor("core", "RX", "GPU Core", "GpuCoreTemp", 90, 90, 90, 90, 90, 90, 60, 60, 62, 61, 60, 60), Sensor("hot", "RX", "GPU Hot Spot", "GpuHotSpotTemp", 100, 100, 100, 100, 100, 100, 80, 80, 84, 83, 81, 80)],
            HardwareInventory.Empty, "S-1");
        var peaks = ReportSummary.Of(r).Peaks;
        Assert.Equal(84, peaks.Single(p => p.Part == HeatPart.GpuHotSpot).MaxC); Assert.Equal(62, peaks.Single(p => p.Part == HeatPart.Gpu).MaxC);
        Assert.Equal("GPU temperature", peaks.Single(p => p.Part == HeatPart.GpuHotSpot).During);
    }
    [Fact] public void A_benchmark_shows_its_own_figures_and_none_of_the_conditions_it_ran_in()
    {
        var net = new BenchmarkEntry("bench.network.internet", "Internet", T0.AddMinutes(1), [new("Download", 480, "Mbps", "Bench_Net_Download"), new("Upload", 95.5, "Mbps", "Bench_Net_Upload"),
            new("Ping", 12.3, "ms", "Bench_Net_Ping"), new("GPU temperature", 53, "°C", "Bench_Gpu_TempMax")], null, T0);
        var r = SessionReport.CreateBenchmark("x", "1", T0.AddMinutes(2), [net], [Sensor("gpu", "RTX", "GPU Core", "GpuCoreTemp", 50, 53)], HardwareInventory.Empty, "S-1");
        var row = ReportSummary.Of(r).Rows.Single();
        Assert.Equal(["Download", "Upload", "Ping"], row.Figures.Select(f => f.Name));
        string html = SummaryHtml.Write(ReportSummary.Of(r));
        Assert.Contains("480 Mbps", html); Assert.Contains("95.5 Mbps", html); Assert.DoesNotContain("GPU temperature", html); Assert.Contains(SummaryText.Persian.Installed, html);
    }
    [Fact] public void A_benchmark_line_holds_three_figures_at_most_and_names_lose_their_brackets()
    {
        var mem = new BenchmarkEntry("bench.memory", "پهنای‌باند حافظه (نوشتن، خواندن)", T0.AddMinutes(1), [new("Write", 10.3, "GB/s", "Bench_Mem_Write"), new("Read", 13.1, "GB/s", "Bench_Mem_Read"),
            new("Copy", 13.2, "GB/s", "Bench_Mem_Copy"), new("Latency (RAM)", 119, "ns", "Bench_Mem_Latency")], null, T0);
        var r = SessionReport.CreateBenchmark("x", "1", T0.AddMinutes(2), [mem], [], HardwareInventory.Empty, "S-1");
        var row = ReportSummary.Of(r).Rows.Single();
        Assert.Equal(["Write", "Read", "Latency (RAM)"], row.Figures.Select(f => f.Name));
        Assert.Equal("پهنای‌باند حافظه", SummaryHtml.Short(row.Name)); Assert.Equal("Latency", SummaryHtml.Short("Latency (RAM)"));
        string html = SummaryHtml.Write(ReportSummary.Of(r));
        Assert.Single(html.Split("<tr>").Skip(1), x => x.Contains("class=\"rn\""));   // one table row for the one benchmark
    }
    [Fact] public void A_full_benchmark_report_renders_on_one_sheet()
    {
        BenchmarkEntry B(string name, params (string N, double V, string U, string K)[] m) => new("b." + name, name, T0.AddMinutes(1), [.. m.Select(x => new BenchmarkMetricEntry(x.N, x.V, x.U, x.K))], null, T0);
        var entries = new[]
        {
            B("پردازنده — تک‌رشته", ("توان محاسباتی اعشاری (ماتریس FP64)", 1.58, "GFLOPS", "Bench_Cpu_Gflops")),
            B("پردازنده — چندرشته (همه‌ی رشته‌ها)", ("توان محاسباتی اعشاری (ماتریس FP64)", 23.1, "GFLOPS", "Bench_Cpu_Gflops"), ("به‌ازای هر رشته", 0.72, "GFLOPS", "Bench_Cpu_PerThread")),
            B("پهنای‌باند حافظه", ("نوشتن (تک‌رشته)", 10.3, "GB/s", "Bench_Mem_Write"), ("خواندن (تک‌رشته)", 13.1, "GB/s", "Bench_Mem_Read"), ("کپی", 13.2, "GB/s", "Bench_Mem_Copy"), ("تأخیر دسترسی (۲۵۶ مگابایت، خود رم)", 119, "ns", "Bench_Mem_Latency")),
            B("گرافیک — رندر Direct3D 12", ("نرخ فریم صحنه (۲۵۶×۱۴۴۰)", 1964, "FPS", "Bench_Gpu_Fps"), ("توان پردازش مثلث", 10.3, "Gtri/s", "Bench_Gpu_Triangles")),
            B("گرافیک — ری‌تریسینگ (DXR)", ("نرخ فریم ری‌تریسینگ (۲۵۶×۱۴۴۰)", 1294, "FPS", "Bench_Gpu_Rt_Fps"), ("تعداد پرتو در ثانیه", 11.5, "Grays/s", "Bench_Gpu_Rt_Rays")),
            B("گرافیک — باغ ایرانی (ری‌تریسینگ)", ("میانگین نرخ فریم در باغ (۲۵۶×۱۴۴۰)", 14.1, "FPS", "Bench_Gpu_Scene_Fps"), ("نرخ فریم ۱٪ کندترین فریم‌ها", 10.7, "FPS", "Bench_Gpu_Scene_Low"), ("زمان فریم صدک ۹۹", 91.3, "ms", "Bench_Gpu_Scene_P99")),
            B("گرافیک — هوش مصنوعی (DirectML: FP32, FP16, INT8)", ("FP32 (دقت کامل)", 14.7, "TFLOPS", "Bench_Gpu_Ai_Fp32"), ("FP16 (نیم‌دقت)", 105, "TFLOPS", "Bench_Gpu_Ai_Fp16"), ("INT8 (کوانتیزه)", 12.1, "TOPS", "Bench_Gpu_Ai_Int8")),
            B("ذخیره‌سازی (ترتیبی و تصادفی، بدون کش)", ("خواندن پیوسته (SEQIM QAT1)", 2882, "MB/s", "Bench_Storage_SeqRead"), ("نوشتن پیوسته", 1277, "MB/s", "Bench_Storage_SeqWrite"), ("خواندن تصادفی 4K (QD32)", 173801, "IOPS", "Bench_Storage_Rand4kQ32Read"), ("تأخیر 4K", 116, "µs", "Bench_Storage_Rand4kLatency")),
            B("شبکه — سرعت اینترنت (speed.cloudflare.com)", ("دانلود", 120, "Mbps", "Bench_Net_Download"), ("آپلود", 77.2, "Mbps", "Bench_Net_Upload"), ("تأخیر (پینگ به 1.1.1.1)", 76.3, "ms", "Bench_Net_Ping"), ("نوسان تأخیر (Jitter)", 0.36, "ms", "Bench_Net_Jitter")),
        };
        var machine = HardwareInventory.Empty with
        {
            Cpu = new CpuInfo("AMD Ryzen 9 3950X 16-Core Processor", Mazesta.Core.Hardware.HardwareVendor.Amd, 16, 32, 3500, "AM4"), Gpus = [new GpuInfo("NVIDIA GeForce RTX 3090", "32.0.15.6094", 24L << 30, null)],
            Motherboard = new MotherboardInfo("ASUSTeK COMPUTER INC.", "PRIME B550M-A", null, null), Bios = new BiosInfo("ASUS", "3404", new DateTime(2023, 10, 7), null), TotalPhysicalMemoryBytes = 64L << 30, Storage = [Nvme, Hdd],
        };
        var r = SessionReport.CreateBenchmark("مازستا", "0.8.0", T0.AddMinutes(20), entries, [Sensor("pkg", "Ryzen", "CPU Package", "CpuPackageTemp", 58, 80), Sensor("gpu", "RTX", "GPU Core", "GpuCoreTemp", 40, 77),
            Sensor("hot", "RTX", "GPU Hot Spot", "GpuHotSpotTemp", 50, 89), Sensor("ssd", "WDC", "Composite", "StorageTemp", 40, 50)], machine, "3550");
        var s = ReportSummary.Of(r);
        Assert.Equal("tight", SummaryHtml.Fit(s));
        if (Environment.GetEnvironmentVariable("MAZESTA_RENDER_DIR") is { Length: > 0 } dir) File.WriteAllText(Path.Combine(dir, "summary-bench.html"), SummaryHtml.Write(s));
    }
    [Fact] public void The_machine_strip_carries_the_board_and_the_bios_and_the_memory_has_its_own_card()
    {
        var machine = HardwareInventory.Empty with
        {
            Motherboard = new MotherboardInfo("ASUSTeK", "PRIME B550M-A", null, null), Bios = new BiosInfo("ASUS", "3404", new DateTime(2023, 10, 7), null), TotalPhysicalMemoryBytes = 64L << 30,
        };
        string html = SummaryHtml.Write(ReportSummary.Of(Report() with { Machine = machine }), wording: SummaryText.English);
        int board = html.IndexOf("PRIME B550M-A"), bios = html.IndexOf("3404"), ram = html.IndexOf("64 GB");
        Assert.True(board > 0 && bios > board && ram > bios);
        int strip = html.IndexOf("<section class=\"machine\">"); Assert.True(strip > 0 && strip < board && html.IndexOf("</section>", strip) > bios);   // board and BIOS sit in the machine strip, the memory in its card
    }
    [Fact] public void A_long_report_is_set_tighter_so_the_sheet_stays_one_page()
    {
        Assert.Equal("", SummaryHtml.Fit(ReportSummary.Of(Report())));
        var s = ReportSummary.Of(Long());
        Assert.Equal("tightest", SummaryHtml.Fit(s));
        string html = SummaryHtml.Write(s);
        Assert.Contains("<main class=\"tightest\">", html);
        if (Environment.GetEnvironmentVariable("MAZESTA_RENDER_DIR") is { Length: > 0 } dir)
        {
            File.WriteAllText(Path.Combine(dir, "summary-long.html"), html);
            File.WriteAllText(Path.Combine(dir, "summary-short.html"), SummaryHtml.Write(ReportSummary.Of(Report())));
            var mid = Long() with { Tests = [.. Long().Tests.Take(9)], Machine = Long().Machine with { Storage = [.. Long().Machine.Storage.Take(3)] } };
            File.WriteAllText(Path.Combine(dir, "summary-mid.html"), SummaryHtml.Write(ReportSummary.Of(mid)));
        }
    }

    [Fact] public void Each_test_shows_the_highest_temperature_reached_while_it_ran_from_the_trace_of_an_older_report()
    {
        var s = ReportSummary.Of(Report());
        Assert.True(s.FromTrace);
        Assert.Equal(["CPU stress", "GPU 3-D scene"], s.Rows.Select(r => r.Name));   // a test that never ran has no temperatures to show
        Assert.Equal(86, s.Rows[0].Peaks[HeatPart.Cpu]);   // the package sensor, not Tctl/Tdie beside it
        Assert.Equal(71, s.Rows[1].Peaks[HeatPart.Gpu]); Assert.Equal(45, s.Rows[0].Peaks[HeatPart.Gpu]);
        var gpu = s.Peaks.Single(p => p.Part == HeatPart.Gpu);
        Assert.Equal((71.0, "GPU 3-D scene", "GTX 950"), (gpu.MaxC, gpu.During, gpu.Device));
        Assert.Equal([HeatPart.Cpu, HeatPart.Gpu], s.Columns);
    }

    [Fact] public void Recorded_peaks_are_used_over_the_trace_when_the_report_has_them()
    {
        var s = ReportSummary.Of(Report([new(T0, T0.AddMinutes(5), "pkg", 91.5)]));
        Assert.False(s.FromTrace); Assert.Equal(91.5, s.Rows[0].Peaks[HeatPart.Cpu]);
        Assert.False(s.Rows[1].Peaks.ContainsKey(HeatPart.Cpu));   // no recorded peak in that window: absent, never 0 or a guess
    }

    [Fact] public void The_sheet_is_a4_right_to_left_with_the_verdict_peaks_and_drive_health_percent()
    {
        string html = SummaryHtml.Write(ReportSummary.Of(Report()));
        Assert.Contains("dir=\"rtl\"", html); Assert.Contains("size:A4", html);
        Assert.Contains(ReportText.Persian.VerdictFailed, html); Assert.Contains("86 °C", html); Assert.Contains("71 °C", html);
        Assert.Contains("سالم (97%)", html); Assert.Contains(">سالم<", html);   // an HDD has no wear counter: no percentage invented
        Assert.Contains("S-1405-0042", html); Assert.Contains(SummaryText.Persian.TraceNote, html);
        Assert.DoesNotContain("<script", html); Assert.DoesNotContain("http", html.Replace("http-equiv", ""));
    }

    [Fact] public void A_report_without_temperatures_says_so() =>
        Assert.Contains(SummaryText.Persian.NoTemps, SummaryHtml.Write(ReportSummary.Of(SessionReport.Create("x", "1", T0, [], [], HardwareInventory.Empty))));

    [Fact] public void English_wording_is_left_to_right() => Assert.Contains("dir=\"ltr\"", SummaryHtml.Write(ReportSummary.Of(Report()), wording: SummaryText.English));

    [Fact] public void A_full_sheet_has_the_shamsi_date_the_power_draw_each_drive_peak_and_the_memory_card()
    {
        TestEntry T(string id, string name, ReportOutcome o, int a, int b) => new(id, name, o, T0.AddMinutes(a), T0.AddMinutes(b), (b - a) * 60, 0, null, new Dictionary<string, string>());
        SensorSummary S(string id, string hw, string name, string kind, string unit, string role, params double[] v)
            => new(id, hw, name, kind, unit, v.Min(), v.Average(), v.Max(), v.Length, [.. v.Select((x, i) => new TracePoint(i * 60, x))], role);
        var module = new MemoryModuleInfo("DIMM_A1", 16L << 30, "Kingston", "KF436C18BB/16", 3600, 3600, SmbiosType: 26);
        var machine = HardwareInventory.Empty with
        {
            Cpu = new CpuInfo("12th Gen Intel(R) Core(TM) i7-12700", Mazesta.Core.Hardware.HardwareVendor.Intel, 12, 20, 4900, "LGA1700"), Gpus = [new GpuInfo("NVIDIA GeForce RTX 4070 Ti", "32.0.15.6094", 12L << 30, null)],
            TotalPhysicalMemoryBytes = 32L << 30, MemoryModules = [module, module with { Slot = "DIMM_B1" }],
            Storage = [Nvme, Hdd, Nvme with { FriendlyName = "WD Blue SN570 1TB" }, Hdd with { FriendlyName = "WDC WD10EZRX-00A3KB0" }],
            Motherboard = new MotherboardInfo("ASUSTeK COMPUTER INC.", "PRIME B550M-A", null, null), Bios = new BiosInfo("ASUS", "3404", new DateTime(2023, 10, 7), null),
        };
        var r = SessionReport.Create("مازستا", "1.0.0", T0.AddMinutes(20),
            [T("cpu.stress", "CPU stress", ReportOutcome.Passed, 0, 3), T("memory.pattern", "Memory pattern", ReportOutcome.Passed, 3, 6), T("gpu.steady", "GPU steady", ReportOutcome.Passed, 6, 9),
             T("storage.smart", "Drive SMART", ReportOutcome.Passed, 9, 10), T("power.combined", "Power", ReportOutcome.Passed, 10, 14), T("cpu.avx", "CPU vector load", ReportOutcome.Passed, 14, 16), T("gpu.vram", "GPU VRAM check", ReportOutcome.Passed, 16, 18), T("gpu.window", "GPU in a window", ReportOutcome.Passed, 18, 19), T("memory.data", "Memory data check", ReportOutcome.Inconclusive, 19, 20)],
            [S("pkgp", "Core i7", "CPU Package", "Power", "W", "CpuPackagePower", 20, 20, 20, 20, 20, 20, 20, 20, 20, 20, 120, 130, 125, 120, 20), S("gpup", "RTX", "GPU Power", "Power", "W", "GpuPower", 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 270, 285, 280, 275, 30),
             S("pkg", "Core i7", "CPU Package", "Temperature", "°C", "CpuPackageTemp", 40, 60, 77), S("gpu", "RTX", "GPU Core", "Temperature", "°C", "GpuCoreTemp", 40, 45, 50), S("brd", "Board", "System", "Temperature", "°C", "BoardTemp", 40, 55, 60),
             S("ssd1", "MSI M390 1TB", "Composite", "Temperature", "°C", "StorageTemp", 30, 44, 52), S("ssd2", "WDC WD20PURZ", "Temperature", "Temperature", "°C", "StorageTemp", 29, 33, 38)],
            machine, serviceNumber: "S-1405-0042");
        var s = ReportSummary.Of(r);
        Assert.Equal(415, s.Power!.Total);
        string html = SummaryHtml.Write(s);
        Assert.Contains("415 W", html); Assert.Contains("52 °C", html); Assert.Contains("38 °C", html); Assert.Contains("KF436C18BB/16", html);
        Assert.Matches(@"14\d\d/\d\d/\d\d", html);   // Solar Hijri year, not 2026
        if (Environment.GetEnvironmentVariable("MAZESTA_RENDER_DIR") is { Length: > 0 } dir) File.WriteAllText(Path.Combine(dir, "summary-sample.html"), html);
    }

    [Fact] public void The_site_gets_each_tests_outcome_and_each_parts_peak_while_it_ran_never_a_test_that_did_not_run()
    {
        var bench = new BenchmarkEntry("bench.gpu.fur", "GPU temperature", T0.AddMinutes(12), [new("FPS", 186, "FPS", "Bench_Fur_Fps"), new("Peak", 72, "°C", "Bench_Fur_Read_TempMax")], null, T0.AddMinutes(11));
        var f = ServiceFigures.Of(Report() with { Benchmarks = [bench] }, id => id == "bench.gpu.fur" ? ("Bench_Fur_Fps", true) : null, SummaryText.English);
        Assert.Equal("Failed", f.Single(x => x.Key == "t:GPU 3-D scene").Outcome); Assert.DoesNotContain(f, x => x.Key == "t:Memory");
        var cpu = f.Single(x => x.Key == "p:CPU stress:Cpu"); Assert.Equal(86, cpu.Value); Assert.False(cpu.Higher);   // the package sensor, its peak in the test's minutes
        Assert.True(f.Single(x => x.Key == "b:bench.gpu.fur:Bench_Fur_Fps").Higher); Assert.DoesNotContain(f, x => x.Key.EndsWith("TempMax"));   // a reading of the conditions is not a result
    }
}

public class CleanButShortTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 18, 10, 0, 0, TimeSpan.Zero);
    private static SessionReport Report(long errors, double? full) =>
        SessionReport.Create("x", "1", T0, [new TestEntry("memory.bitfade", "Bit Fade", ReportOutcome.Inconclusive, T0, T0.AddSeconds(20), 20, errors, null, new Dictionary<string, string>(), null, full, 4, ShortReason.Time)], [], HardwareInventory.Empty);

    [Fact] public void A_clean_run_shorter_than_the_test_shows_passed_with_the_time_a_full_result_needs()
    {
        string html = ReportHtml.Write(Report(0, 300));
        Assert.Contains("badge Passed", html); Assert.DoesNotContain("badge Inconclusive", html); Assert.Contains("۶۰ تا ۱۲۰ دقیقه", html);
        Assert.Contains("class=\"sr\"", SummaryHtml.Write(ReportSummary.Of(Report(0, 300))));
    }

    private static TestEntry Ram(long checks, ShortReason why, long errors = 0) => new("memory.sequence", "RAM", ReportOutcome.Inconclusive, T0, T0.AddSeconds(60), 60, errors, null, new Dictionary<string, string>(), null, 900, checks, why, checks > 0 ? 13L << 30 : 0);
    private static SessionReport Of(params TestEntry[] tests) => SessionReport.Create("x", "1", T0, tests, [], HardwareInventory.Empty);

    [Fact] public void A_clean_ram_run_short_of_ram_is_green_and_says_how_much_was_checked_without_a_percentage()
    {
        var report = Of(Ram(72, ShortReason.Time | ShortReason.Coverage));
        Assert.Equal(ReportVerdict.Incomplete, report.Verdict); Assert.Equal(ReportVerdict.Passed, report.ShownVerdict); Assert.Equal(0, report.Counts.Passed); Assert.Equal(1, report.ShownCounts.Passed);
        string full = ReportHtml.Write(report), summary = SummaryHtml.Write(ReportSummary.Of(report));
        Assert.Contains("verdict Passed", full); Assert.Contains("verdict Passed", summary); Assert.Contains("۱۳٫۰ گیگابایت", full); Assert.DoesNotContain("٪ از رم", full + summary);
        // Only the time it would take is marked: the size and what was not covered are plain.
        var run = report.Tests[0];
        Assert.Contains("زمان بیشتری", ReportText.Persian.MoreTime(run)); Assert.DoesNotContain("گیگابایت", ReportText.Persian.MoreTime(run));
        Assert.Contains("گیگابایت", ReportText.Persian.Plain(run)); Assert.Contains("بررسی نشد", ReportText.Persian.Coverage(run));
        Assert.NotNull(ReportText.Persian.MoreTime(Ram(5, ShortReason.Coverage)));   // a minute of RAM testing is short, whatever else is missing
        Assert.Null(ReportText.Persian.MoreTime(Ram(5, ShortReason.Coverage) with { DurationSeconds = 3600 }));
        Assert.Contains("<div class=\"advice\">" + ReportText.Persian.MoreTime(run) + "</div>", full);
        Assert.Contains(ReportText.Persian.VerdictPassed, ReportPlainText.Write(report, ReportText.Persian));
    }

    [Fact] public void A_run_that_checked_nothing_is_neutral_and_not_counted_as_passed()
    {
        var report = Of(Ram(0, ShortReason.NothingChecked));
        Assert.Equal(ReportVerdict.Incomplete, report.ShownVerdict); Assert.Equal(0, report.ShownCounts.Passed);
        string full = ReportHtml.Write(report), summary = SummaryHtml.Write(ReportSummary.Of(report));
        Assert.Contains("badge NotRun", full); Assert.DoesNotContain("badge Passed", full); Assert.Contains("بررسی انجام نشد", full); Assert.Contains("بررسی انجام نشد", summary); Assert.Contains("0 / 1", summary);
    }

    [Fact] public void Errors_an_unknown_reason_or_a_report_saved_before_this_stay_as_they_are()
    {
        Assert.Contains("badge Inconclusive", ReportHtml.Write(Report(2, 300)));
        Assert.Equal(ShownResult.Raw, Ram(5, ShortReason.None).Shown);
        var node = System.Text.Json.Nodes.JsonNode.Parse(ReportJson.Write(Of(Ram(5, ShortReason.Time))))!; var entry = node["tests"]![0]!.AsObject();
        Assert.True(entry.Remove("checks") && entry.Remove("short") && entry.Remove("testedBytes")); var old = ReportJson.Read(node.ToJsonString())!;
        Assert.False(old.Tests[0].CleanButShort); Assert.Equal(ReportVerdict.Incomplete, old.ShownVerdict);
        Assert.Equal(ReportOutcome.Failed, (Ram(5, ShortReason.Time) with { Outcome = ReportOutcome.Failed, ErrorCount = 1 }).ShownOutcome);
        Assert.Equal(ReportVerdict.Incomplete, Of(Ram(5, ShortReason.Time), Ram(5, ShortReason.Time) with { Outcome = ReportOutcome.Cancelled }).ShownVerdict);
    }
}

public class SummaryClockTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 18, 10, 0, 0, TimeSpan.Zero);
    private static SensorSummary Clk(string role, double max) => new(role + "#1", "CPU", role, "Clock", "MHz", max - 100, max - 50, max, 5, [], role);

    [Fact] public void Clocks_name_the_test_they_were_reached_in_and_the_board_model_has_its_card()
    {
        var tests = new[] { new TestEntry("cpu.stress", "CPU stress", ReportOutcome.Passed, T0, T0.AddSeconds(30), 30, 0, null, new Dictionary<string, string>()), new TestEntry("gpu.thermal", "GPU thermal", ReportOutcome.Passed, T0.AddMinutes(1), T0.AddMinutes(2), 60, 0, null, new Dictionary<string, string>()) };
        var machine = HardwareInventory.Empty with { Motherboard = new MotherboardInfo("ASUSTeK", "PRIME B550M-A", null, null) };
        var r = SessionReport.Create("x", "1", T0, tests, [], machine) with { TestSensors = [new("cpu.stress", [Clk("CpuPCoreClock", 5200), Clk("CpuECoreClock", 4100)]), new("gpu.thermal", [Clk("GpuCoreClock", 2800)])] };
        var s = ReportSummary.Of(r);
        Assert.Equal(5200, s.Clocks.Single(c => c.Role == "CpuPCoreClock").MaxMhz); Assert.Equal("CPU stress", s.Clocks.Single(c => c.Role == "CpuECoreClock").During); Assert.Equal("GPU thermal", s.Clocks.Single(c => c.Role == "GpuCoreClock").During);
        string html = SummaryHtml.Write(s, wording: SummaryText.English);
        Assert.Contains("P-core clock", html); Assert.Contains("E-core clock", html); Assert.Contains("5200 MHz", html); Assert.Contains("<div class=\"cn\"><bdi class=\"lt\">ASUSTeK PRIME B550M-A", html);
    }

    [Fact] public void The_graphics_clocks_are_one_plain_line_not_boxes()
    {
        var tests = new[] { new TestEntry("gpu.thermal", "GPU thermal", ReportOutcome.Passed, T0, T0.AddSeconds(60), 60, 0, null, new Dictionary<string, string>()) };
        var r = SessionReport.Create("x", "1", T0, tests, [], HardwareInventory.Empty) with { TestSensors = [new("gpu.thermal", [Clk("GpuCoreClock", 1935), Clk("GpuMemoryClock", 9752), Clk("CpuPCoreClock", 4200)])] };
        string html = SummaryHtml.Write(ReportSummary.Of(r), wording: SummaryText.English);
        int line = html.IndexOf("class=\"clkline\"", StringComparison.Ordinal); Assert.True(line > 0);
        string text = html[line..html.IndexOf("</div>", line, StringComparison.Ordinal)];
        Assert.Contains("GPU clock", text); Assert.Contains("1935 MHz", text); Assert.Contains("GPU memory clock", text); Assert.Contains("9752 MHz", text); Assert.DoesNotContain("CPU clock", text);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(html, "tile clk"));   // only the CPU's clock keeps a box
        if (Environment.GetEnvironmentVariable("MAZESTA_RENDER_DIR") is { Length: > 0 } dir) File.WriteAllText(Path.Combine(dir, "summary-gpuclk.html"), html);
    }
}
