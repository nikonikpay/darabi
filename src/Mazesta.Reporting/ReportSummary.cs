using System.Globalization; using System.Text; using Mazesta.Core.Health;
namespace Mazesta.Reporting;

/// <summary>A part whose temperature a summary reports: CPU, GPU core, GPU hot spot, GPU memory, a drive, the board.</summary>
public enum HeatPart { Cpu, Gpu, GpuHotSpot, GpuMemory, Drive, Board }

/// <summary>A part's highest temperature over the whole report, the device it was read on, and the test or benchmark it was reached in (null when
/// the report has no run to name).</summary>
public sealed record PartPeak(HeatPart Part, string Device, double MaxC, string? During);

/// <summary>One test or benchmark of the report: its result (null for a benchmark, which neither passes nor fails), how long it ran, and each
/// part's highest temperature while it ran. A part with no reading in its window is absent, never 0.</summary>
public sealed record SummaryRow(string Name, ReportOutcome? Outcome, double DurationSeconds, IReadOnlyDictionary<HeatPart, double> Peaks)
{
    /// <summary>The benchmark's main figures (name, value, unit) - its result, not the conditions it ran in; empty for a test.</summary>
    public IReadOnlyList<SummaryFigure> Figures { get; init; } = [];
    /// <summary>The test's or benchmark's id, which a before/after comparison matches rows by.</summary>
    public string Id { get; init; } = "";
}

/// <summary>A clock's highest reading over the report (Role: CpuPCoreClock, CpuECoreClock, CpuFastCoreClock, CpuCoreClockAverage, GpuCoreClock, GpuMemoryClock) and the test it was reached in.</summary>
public sealed record PartClock(string Role, double MaxMhz, string? During);

/// <summary>What the power test drew: the CPU package and the GPU, each its highest reading while the test ran (null when the machine did not report it). The total is their sum, so
/// it is the draw of those two parts only - the board, drives and fans are not counted.</summary>
public sealed record PowerDraw(double? CpuW, double? GpuW)
{
    public double? Total => CpuW is null && GpuW is null ? null : (CpuW ?? 0) + (GpuW ?? 0);
}

/// <summary>One of a benchmark's main figures, as the summary prints it.</summary>
public sealed record SummaryFigure(string Name, double Value, string Unit);

/// <summary>
/// The one-page summary of one saved report, for the customer: its verdict, each test's result and the highest temperatures the parts reached
/// while it ran. Made from the report alone - what was measured then, never a reading taken now. For a report saved before exact per-test peaks
/// were recorded, a test's peak comes from the report's down-sampled trace (<see cref="FromTrace"/>): a measured value, but possibly under the
/// true peak.
/// </summary>
public sealed record ReportSummary(SessionReport Report, IReadOnlyList<PartPeak> Peaks, IReadOnlyList<SummaryRow> Rows, IReadOnlyList<HeatPart> Columns, bool FromTrace)
{
    public PowerDraw? Power { get; init; }
    /// <summary>The highest clocks (CPU performance/efficiency/fastest core, GPU core and memory) with the test each was reached in; a clock with no reading is absent.</summary>
    public IReadOnlyList<PartClock> Clocks { get; init; } = [];
    private static readonly string[] ClockRoles = ["CpuPCoreClock", "CpuECoreClock", "CpuFastCoreClock", "CpuCoreClockAverage", "GpuCoreClock", "GpuMemoryClock"];
    private static readonly Dictionary<string, HeatPart> Roles = new()
    {
        ["CpuPackageTemp"] = HeatPart.Cpu, ["CpuTctlTdie"] = HeatPart.Cpu, ["GpuCoreTemp"] = HeatPart.Gpu, ["GpuHotSpotTemp"] = HeatPart.GpuHotSpot,
        ["GpuVramTemp"] = HeatPart.GpuMemory, ["StorageTemp"] = HeatPart.Drive, ["BoardTemp"] = HeatPart.Board,
    };
    /// <summary>Reports saved before sensors carried their role: the names the monitor gives these sensors.</summary>
    private static readonly Dictionary<string, HeatPart> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        ["CPU Package"] = HeatPart.Cpu, ["Core (Tctl/Tdie)"] = HeatPart.Cpu, ["GPU Core"] = HeatPart.Gpu, ["GPU Hot Spot"] = HeatPart.GpuHotSpot, ["GPU Memory Junction"] = HeatPart.GpuMemory,
    };

    /// <summary>The metrics a summary prints for a benchmark: what it measured about the part (speed, latency, frame rate), none of the readings of
    /// the conditions (clocks, temperatures, power) that the full report keeps. In the order the benchmark lists them.</summary>
    internal static readonly HashSet<string> MainFigures = new(StringComparer.Ordinal)
    {
        "Bench_Cpu_Gflops", "Bench_Cpu_PerThread", "Bench_Render_Rays", "Bench_Render_Samples", "Bench_Mem_Write", "Bench_Mem_Read", "Bench_Mem_Latency",
        "Bench_Storage_SeqRead", "Bench_Storage_SeqWrite",
        "Bench_Gpu_Fps", "Bench_Gpu_Triangles", "Bench_Gpu_Rt_Fps", "Bench_Gpu_Rt_Rays", "Bench_Scene_Score", "Bench_Scene_ScoreGpu", "Bench_Scene_ScoreCpu", "Bench_Scene_ScoreRam", "Bench_Gpu_Scene_Fps", "Bench_Gpu_Scene_FpsPart", "Bench_Gpu_Scene_Low",
        "Bench_Gpu_Ai_Fp32", "Bench_Gpu_Ai_Fp16", "Bench_Gpu_Ai_Int8", "Bench_Gpu_Video_EncH264", "Bench_Gpu_Video_EncHevc", "Bench_Gpu_Video_EncAv1", "Bench_Gpu_Video_DecH264", "Bench_Gpu_Video_DecHevc", "Bench_Gpu_Video_DecAv1", "Bench_Net_Download", "Bench_Net_Upload", "Bench_Net_Ping",
        "Bench_Ai_Prompt", "Bench_Ai_Gen", "Bench_7z_Total", "Bench_7z_Compress", "Bench_7z_Decompress", "Bench_Blast_Mcups", "Bench_Water_Pairs", "Bench_Cfd_Seconds", "Bench_Fur_Fps", "Bench_Fur_FpsLow", "Bench_Fur_FpsHigh",
    };
    /// <summary>The most figures a summary line holds: one line a benchmark.</summary>
    public const int MaxFigures = 3;
    public static IReadOnlyList<SummaryFigure> FiguresOf(BenchmarkEntry b)
        => [.. (b.Metrics.Any(m => m.Key is not null) ? b.Metrics.Where(m => m.Key is not null && MainFigures.Contains(m.Key))
            : b.Metrics).Take(MaxFigures).Select(m => new SummaryFigure(m.Name, m.Value, m.Unit))];   // saved before metrics carried their key: the first ones are the results

    public static HeatPart? PartOf(SensorSummary s) => s.Kind != "Temperature" ? null
        : s.Role is { } role ? (Roles.TryGetValue(role, out var p) ? p : null) : Names.TryGetValue(s.Name, out var n) ? n : null;

    public static ReportSummary Of(SessionReport r)
    {
        // The CPU is its package sensor where it has one (Tctl/Tdie on AMD otherwise): one CPU number, not two that disagree by an offset.
        var byPart = r.Sensors.Select(s => (Sensor: s, Part: PartOf(s))).Where(x => x.Part is not null).GroupBy(x => x.Part!.Value)
            .ToDictionary(g => g.Key, g => g.Key == HeatPart.Cpu && g.Any(x => x.Sensor.Role == "CpuPackageTemp" || x.Sensor.Name == "CPU Package")
                ? g.Where(x => x.Sensor.Role == "CpuPackageTemp" || x.Sensor.Name == "CPU Package").Select(x => x.Sensor).ToList() : g.Select(x => x.Sensor).ToList());

        var runs = r.Tests.Where(t => t.Outcome != ReportOutcome.NotRun).Select(t => (t.Id, t.Name, (ReportOutcome?)t.ShownOutcome, From: t.StartedAt, To: t.FinishedAt, t.DurationSeconds, Figures: (IReadOnlyList<SummaryFigure>)[]))
            .Concat((r.Benchmarks ?? []).Select(b => (b.Id, b.Name, (ReportOutcome?)null, From: b.StartedAt ?? b.FinishedAt, To: b.FinishedAt, Math.Max(0, (b.FinishedAt - (b.StartedAt ?? b.FinishedAt)).TotalSeconds), Figures: FiguresOf(b))))
            .OrderBy(x => x.From).ToList();
        bool fromTrace = r.Peaks is null;

        double? PeakIn(SensorSummary s, DateTimeOffset from, DateTimeOffset to)
        {
            if (r.Peaks is { } peaks) return peaks.FirstOrDefault(p => p.SensorId == s.Id && p.From == from && p.To == to)?.Max;
            double a = (from - r.StartedAt).TotalSeconds - 1, b = (to - r.StartedAt).TotalSeconds + 1;
            var inside = s.Trace.Where(p => p.Seconds >= a && p.Seconds <= b).ToList();
            return inside.Count > 0 ? inside.Max(p => p.Value) : null;
        }

        var rows = runs.Select(x => new SummaryRow(x.Name, x.Item3, x.Item6, byPart.Select(kv => (kv.Key, Max: kv.Value.Select(s => PeakIn(s, x.From, x.To)).Where(v => v is not null).Max()))
            .Where(p => p.Max is not null).ToDictionary(p => p.Key, p => p.Max!.Value)) { Figures = x.Figures, Id = x.Id }).ToList();

        var thermal = r.Tests.FirstOrDefault(t => t.Id == "gpu.thermal" && t.Outcome != ReportOutcome.NotRun);
        var peaks = byPart.OrderBy(kv => kv.Key).Select(kv =>
        {
            // The card's core and hot spot peaks are the temperature test's when it ran: the other loads run hotter than a card does at the desk.
            if (thermal is not null && kv.Key is HeatPart.Gpu or HeatPart.GpuHotSpot
                && kv.Value.Select(s => (Sensor: s, Max: PeakIn(s, thermal.StartedAt, thermal.FinishedAt))).Where(x => x.Max is not null).OrderByDescending(x => x.Max).FirstOrDefault() is { Sensor: not null } t)
                return new PartPeak(kv.Key, t.Sensor.Hardware, t.Max!.Value, thermal.Name);
            var hottest = kv.Value.MaxBy(s => s.Max)!;
            string? during = rows.Where(x => x.Peaks.ContainsKey(kv.Key)).MaxBy(x => x.Peaks[kv.Key])?.Name;
            return new PartPeak(kv.Key, hottest.Hardware, hottest.Max, during);
        }).ToList();
        HeatPart[] shown = [HeatPart.Cpu, HeatPart.Gpu, HeatPart.GpuHotSpot, HeatPart.Drive];
        PowerDraw? power = null;
        if (r.Tests.FirstOrDefault(t => t.Id == "power.combined" && t.Outcome != ReportOutcome.NotRun) is { } pt)
        {
            double? Side(string role) => r.Sensors.Where(x => x.Role == role).Select(x => PeakIn(x, pt.StartedAt, pt.FinishedAt)).Max();
            power = new PowerDraw(Side("CpuPackagePower"), Side("GpuPower"));
            if (power.Total is null) power = null;
        }
        string? NameOf(string key) => r.Tests.FirstOrDefault(t => t.Id == key)?.Name ?? (r.Benchmarks ?? []).FirstOrDefault(x => ReportHtml.BenchKey(x) == key)?.Name;
        var clocks = new List<PartClock>();
        foreach (var role in ClockRoles)
        {
            double max = double.NaN; string? key = null;
            foreach (var ts in r.TestSensors ?? []) foreach (var x in ts.Sensors) if (x.Role == role && !(x.Max <= max)) { max = x.Max; key = ts.TestId; }
            if (key is null) foreach (var x in r.Sensors) if (x.Role == role && !(x.Max <= max)) max = x.Max;   // a report without per-test sensors: the session's peak, no test to name
            if (!double.IsNaN(max) && max > 0) clocks.Add(new(role, max, key is null ? null : NameOf(key)));
        }
        if (clocks.Any(c => c.Role is "CpuPCoreClock" or "CpuFastCoreClock")) clocks.RemoveAll(c => c.Role == "CpuCoreClockAverage");   // the fastest core is the figure; the average only stands in for old reports
        return new(r, peaks, rows, [.. shown.Where(byPart.ContainsKey)], fromTrace) { Power = power, Clocks = clocks };
    }
}

/// <summary>The summary's wording in one language. Component names and values stay Latin in both (spec §7.1).</summary>
public sealed class SummaryText
{
    public required string Language { get; init; }
    public bool IsRtl => Language == "fa";
    public required string Title, Date, Machine, Drives, Peaks, PeaksNote, TraceNote, During, Tests, Test, Result, Duration, Minutes, Seconds, NoRuns, Benchmark,
        Drive, Health, NotReported, HealthHealthy, HealthWarning, HealthUnhealthy, HealthUnknown, NoDrives, Footer, Technician, Customer, Ram, NoTemps,
        Cpu, Gpu, GpuHotSpot, GpuMemory, DriveTemp, Board, Installed;

    public static SummaryText For(string language) => language == "en" ? English : Persian;

    public string PsuTitle => IsRtl ? "توان مصرفی (پاور)" : "Power draw (PSU)";
    public string PsuTotal => IsRtl ? "بیشترین توان مصرفی" : "Peak power draw";
    public string PsuNote => IsRtl ? "جمع بیشترین توان پردازنده و کارت گرافیک در آزمون هم‌زمان؛ مادربرد، دیسک‌ها و فن‌ها حساب نشده‌اند." : "CPU and graphics card peaks added together during the combined test; board, drives and fans are not counted.";
    public string DriveMax => IsRtl ? "بیشترین دما" : "Peak";
    public string Subtitle => IsRtl ? "خلاصهٔ یک‌صفحه‌ای: نتیجه، دما و سلامت قطعه‌ها" : "One page: the result, the temperatures and the parts' health";
    public string Capacity => IsRtl ? "ظرفیت کل" : "Total capacity";
    public string PassedLabel => IsRtl ? "آزمون موفق" : "tests passed";
    public string NeedsMoreTime => IsRtl ? "برای نتیجهٔ کامل بعضی آزمون‌ها زمان بیشتری لازم است" : "Some tests need more time for a full result";
    public string ClockName(string role) => role switch
    {
        "CpuPCoreClock" => IsRtl ? "فرکانس هسته‌های P" : "P-core clock", "CpuECoreClock" => IsRtl ? "فرکانس هسته‌های E" : "E-core clock",
        "GpuCoreClock" => IsRtl ? "فرکانس گرافیک" : "GPU clock", "GpuMemoryClock" => IsRtl ? "فرکانس حافظهٔ گرافیک" : "GPU memory clock",
        _ => IsRtl ? "فرکانس پردازنده" : "CPU clock",
    };
    public string NeedsAttention => IsRtl ? "نیازمند بررسی یا تکمیل" : "Needs attention";
    public string InstalledTitle => IsRtl ? "گزارش کامل در نرم‌افزار" : "Full report in the app";
    public string NotTested => IsRtl ? "تست نشده" : "Not tested";
    public string NotDone => IsRtl ? "کامل‌نشده" : "not completed";
    public string CoresLabel => IsRtl ? "هسته و رشته" : "Cores / threads";
    public string GraphicsMemory => IsRtl ? "حافظه گرافیکی" : "Graphics memory";
    public string Driver => IsRtl ? "درایور" : "Driver";
    public string TimeNote => IsRtl ? "زمان به دقیقه و ثانیه" : "Time in minutes and seconds";
    public string BenchNote => IsRtl ? "خارج از شمارش آزمون‌ها" : "Not counted among the tests";
    public string GpuTile(HeatPart p) => p switch { HeatPart.GpuHotSpot => IsRtl ? "نقطه داغ" : "Hot spot", HeatPart.GpuMemory => IsRtl ? "حافظه" : "Memory", _ => IsRtl ? "هسته" : "Core" };
    /// <summary>What a temperature's colour says, in a word (the same limits as the colour: a reading aid, not a verdict).</summary>
    public string HeatWord(string level) => level switch { "bad" => IsRtl ? "خیلی گرم" : "Very hot", "warn" => IsRtl ? "گرم" : "Warm", _ => IsRtl ? "عادی" : "Normal" };
    public string HealthName(string? health) => health switch { "Healthy" => HealthHealthy, "Warning" => HealthWarning, "Unhealthy" => HealthUnhealthy, null => NotReported, _ => HealthUnknown };
    public string PartName(HeatPart p) => p switch { HeatPart.Cpu => Cpu, HeatPart.Gpu => Gpu, HeatPart.GpuHotSpot => GpuHotSpot, HeatPart.GpuMemory => GpuMemory, HeatPart.Drive => DriveTemp, _ => Board };

    public static readonly SummaryText Persian = new()
    {
        Language = "fa", Title = "گزارش سلامت سیستم", Date = "تاریخ گزارش", Machine = "مشخصات سیستم", Drives = "سلامت هارد و SSD", Peaks = "بیشترین دما در طول آزمون",
        PeaksNote = "بالاترین دمایی که هر قطعه در مدت این گزارش به آن رسید، و آزمونی که در آن ثبت شد.", TraceNote = "این گزارش پیش از ثبت دقیق اوج هر آزمون ساخته شده؛ اوج هر ردیف از نمونه‌های ذخیره‌شده‌ی گزارش است.",
        During = "در", Tests = "نتیجه‌ی آزمون‌ها", Test = "آزمون", Result = "نتیجه", Duration = "مدت", Minutes = "دقیقه", Seconds = "ثانیه",
        NoRuns = "در این گزارش آزمونی اجرا نشده است.", Benchmark = "بنچمارک",
        Drive = "دیسک", Health = "سلامت", NotReported = "گزارش نشد", HealthHealthy = "سالم", HealthWarning = "هشدار", HealthUnhealthy = "معیوب", HealthUnknown = "نامشخص",
        NoDrives = "هیچ دیسکی گزارش نشد.", NoTemps = "در مدت این گزارش دمایی ثبت نشد.",
        Footer = "همه‌ی مقادیر در زمان همین آزمون روی این دستگاه اندازه‌گیری شده‌اند؛ مقداری که در دسترس نبوده «گزارش نشد» نوشته شده است. جزئیات کامل در گزارش اصلی است.",
        Technician = "امضای تکنسین", Customer = "امضای مشتری", Ram = "حافظه‌ی RAM",
        Cpu = "پردازنده", Gpu = "کارت گرافیک", GpuHotSpot = "نقطه‌ی داغ گرافیک", GpuMemory = "حافظه‌ی گرافیک", DriveTemp = "دیسک", Board = "مادربرد",
        Installed = "نرم‌افزار تست مازستا روی سیستم شما نصب است و می‌توانید نتایج کامل را از داخل نرم‌افزار ببینید."
    };

    public static readonly SummaryText English = new()
    {
        Language = "en", Title = "System health report", Date = "Report date", Machine = "System", Drives = "Drive health (HDD / SSD)", Peaks = "Highest temperatures during the test",
        PeaksNote = "The highest temperature each part reached during this report, and the test it was reached in.", TraceNote = "This report predates exact per-test peaks; each row's peak comes from the report's stored samples.",
        During = "in", Tests = "Results", Test = "Test", Result = "Result", Duration = "Duration", Minutes = "min", Seconds = "s",
        NoRuns = "No test ran in this report.", Benchmark = "Benchmark",
        Drive = "Drive", Health = "Health", NotReported = "not reported", HealthHealthy = "Healthy", HealthWarning = "Warning", HealthUnhealthy = "Failing", HealthUnknown = "Unknown",
        NoDrives = "No drive was reported.", NoTemps = "No temperature was recorded during this report.",
        Footer = "Every value was measured on this machine during this test; a value that was not available reads “not reported”. The full report has the details.",
        Technician = "Technician", Customer = "Customer", Ram = "Memory (RAM)",
        Cpu = "CPU", Gpu = "Graphics card", GpuHotSpot = "GPU hot spot", GpuMemory = "GPU memory", DriveTemp = "Drive", Board = "Motherboard",
        Installed = "Mazesta Test is installed on your system; you can see the full results inside the app."
    };
}

/// <summary>The report summary as one self-contained offline HTML page (no scripts, no external requests): a verdict with its counts, a card for each part,
/// then the tests and benchmarks in two columns. It is laid out for one A4 sheet, set tighter when long (<see cref="Fit"/>); what still does not fit flows to the next sheet.</summary>
public static class SummaryHtml
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static string E(string? s) => (s ?? "").Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;").Replace("'", "&#39;");
    /// <summary>A figure as a short number and its unit: a hundred and more whole, ten and more with one decimal, else two.</summary>
    private static string Figure(SummaryFigure f)
    {
        double v = Math.Abs(f.Value);
        string number = f.Value.ToString(v >= 100 ? "F0" : v >= 10 ? "F1" : "F2", Inv);
        return f.Unit.Length == 0 ? number : $"{number} {f.Unit}";
    }
    /// <summary>The report date: Solar Hijri with the local time in Persian, ISO otherwise; the digits stay Latin (spec 7.1).</summary>
    internal static string Stamp(DateTimeOffset t, bool persian)
    {
        var local = t.ToLocalTime().DateTime;
        if (!persian) return local.ToString("yyyy-MM-dd HH:mm", Inv);
        var pc = new PersianCalendar();
        return string.Create(Inv, $"{pc.GetYear(local)}/{pc.GetMonth(local):00}/{pc.GetDayOfMonth(local):00}  {local:HH:mm}");
    }
    private static string Lt(string? s) => $"<bdi class=\"lt\">{E(s)}</bdi>";
    /// <summary>A name without its bracketed detail ("(FP64)", "(256×1440)"): the summary has one line for it, the full report the rest.</summary>
    internal static string Short(string name) => System.Text.RegularExpressions.Regex.Replace(name, @"\s*[\(（][^\)）]*[\)）]", "").Trim() is { Length: > 0 } t ? t : name;

    /// <summary>The temperature at which a part's figure turns amber, then red: a reading aid on the sheet, not a verdict (the tests decide that).</summary>
    private static (double Warn, double Bad) Limits(HeatPart p) => p switch
    {
        HeatPart.Cpu => (80, 90), HeatPart.Gpu => (75, 85), HeatPart.GpuHotSpot => (90, 105), HeatPart.GpuMemory => (90, 100), HeatPart.Drive => (60, 70), _ => (65, 80),
    };
    private static string Level(HeatPart p, double c) => c >= Limits(p).Bad ? "bad" : c >= Limits(p).Warn ? "warn" : "ok";
    private static string Cls(ReportOutcome o) => o switch { ReportOutcome.Passed => "ok", ReportOutcome.Failed => "bad", _ => "warn" };

    private static string Ico(string name) => ReportLook.Ico(name);
    /// <summary>The mark of a result, by its class: ok, bad, warn (unfinished) or unk (nothing was checked).</summary>
    private static string Mark(string cls) => Ico(cls switch { "ok" => "check", "bad" => "x", "warn" => "wait", _ => "dash" });

    public static string Write(ReportSummary s, ReportFont? font = null, SummaryText? wording = null, ReportText? reportWording = null)
    {
        var w = wording ?? SummaryText.Persian; var rw = reportWording ?? ReportText.For(w.Language); var r = s.Report; var m = r.Machine;
        string comma = w.IsRtl ? "، " : ", ";
        var b = new StringBuilder(32 * 1024);
        b.Append("<!DOCTYPE html><html lang=\"").Append(w.Language).Append("\" dir=\"").Append(w.IsRtl ? "rtl" : "ltr").Append("\"><head><meta charset=\"utf-8\">")
         .Append("<meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; style-src 'unsafe-inline'; font-src data:; img-src data:\">")
         .Append("<title>").Append(E(w.Title)).Append(" — ").Append(E(r.ShopName)).Append("</title><style>").Append(ReportLook.Face(font)).Append(Css).Append("</style></head><body><main class=\"").Append(Fit(s)).Append("\">");

        // The head: the logo and title, and at the other end the service number and date.
        b.Append("<header><span class=\"mark\">").Append(MazestaLogo.Svg("#1d1d1b", "logo")).Append("</span><div class=\"title\"><h1>").Append(E(w.Title)).Append("</h1><small>").Append(E(w.Subtitle)).Append("</small></div><div class=\"code\">");
        if (!string.IsNullOrWhiteSpace(r.ShopName)) b.Append("<small>").Append(E(r.ShopName)).Append("</small>");
        if (r.ServiceNumber is { } service) b.Append("<div>").Append(Ico("doc")).Append("<small>").Append(E(rw.ServiceNumber)).Append("</small> ").Append(Lt(service)).Append("</div>");
        b.Append("<div>").Append(Ico("time")).Append(Lt(Stamp(r.CreatedAt, w.IsRtl))).Append("</div>");
        if (rw.StageOf(r.ServiceStage) is { } stage) b.Append("<small>").Append(E(stage)).Append("</small>");
        b.Append("</div></header>");

        // The verdict, with the counts behind it and what is left open; a benchmark report has no verdict.
        if (r.ShownVerdict is { } verdict)
        {
            var open = s.Rows.Where(x => x.Outcome is { } o && o != ReportOutcome.Passed).Select(x => Short(x.Name)).ToList();
            var shortRuns = r.Tests.Where(t => t.CleanButShort).ToList();   // shown as passed, with the time a full result needs
            int total = r.Counts.Total, passed = r.ShownCounts.Passed, failed = s.Rows.Count(x => x.Outcome == ReportOutcome.Failed);
            (int N, string Color, string Key, string Label)[] counts = [(passed, "#0a7a5f", "ok", w.PassedLabel), (failed, "#b3361a", "bad", rw.OutcomeName(ReportOutcome.Failed)), (Math.Max(0, total - passed - failed), "#e0a500", "warn", w.NotDone)];
            var shown = r.ShownNeedsAttention ? ReportVerdict.Incomplete : verdict;
            b.Append("<div class=\"verdict ").Append(shown).Append("\"><span class=\"vi\">").Append(Ico(ReportHtml.VerdictIcon(shown, r.ShownNeedsAttention))).Append("</span>");
            b.Append("<div class=\"vt\"><h2>").Append(E(r.ShownNeedsAttention ? rw.VerdictAttention : rw.VerdictName(verdict))).Append("</h2>");
            if (open.Count > 0) b.Append("<p>").Append(E($"{w.NeedsAttention}: {string.Join(comma, open)}")).Append("</p>");
            else if (shortRuns.Any(t => rw.MoreTime(t) is not null)) b.Append("<p class=\"more\">").Append(E(w.NeedsMoreTime)).Append("</p>");
            b.Append("<div class=\"legend\">");
            foreach (var c in counts.Where(c => c.N > 0)) b.Append("<span class=\"").Append(c.Key).Append("\">").Append(Mark(c.Key)).Append(Lt(c.N.ToString(Inv))).Append(' ').Append(E(c.Label)).Append("</span>");
            b.Append("</div></div>");
            if (total > 0)
            {
                b.Append("<div class=\"ring\"><svg viewBox=\"0 0 90 90\">"); double offset = 0;
                foreach (var c in counts.Where(c => c.N > 0))
                {
                    double length = c.N * 100.0 / total;
                    b.Append(string.Create(Inv, $"<circle cx=\"45\" cy=\"45\" r=\"39\" fill=\"none\" stroke=\"{c.Color}\" stroke-width=\"8\" pathLength=\"100\" stroke-dasharray=\"{Math.Max(.1, length - (c.N < total ? .6 : 0)):0.##} 100\" stroke-dashoffset=\"{-offset:0.##}\"/>"));
                    offset += length;
                }
                b.Append("</svg><strong>").Append(Lt($"{passed} / {total}")).Append("</strong></div>");
            }
            b.Append("</div>");
        }
        else b.Append("<div class=\"verdict Benchmark\"><span class=\"vi\">").Append(Ico("score")).Append("</span><div class=\"vt\"><h2>").Append(E(w.Benchmark)).Append("</h2><p>").Append(E(rw.MeasurementsOnly)).Append("</p></div></div>");

        // The machine strip: its system, its BIOS and what it is.
        int machineAt = b.Length; b.Append("<section class=\"machine\">"); int machineRows = b.Length;
        void Strip(string icon, string label, string? value) { if (!string.IsNullOrWhiteSpace(value)) b.Append("<div>").Append(Ico(icon)).Append("<dt>").Append(E(label)).Append("</dt><dd>").Append(Lt(value)).Append("</dd></div>"); }
        if (m.Os is { } os) Strip("win", rw.Os, $"{os.Caption} {os.Version}".Replace("Microsoft ", "").Trim());
        if (m.Bios is { } bi) Strip("sliders", rw.Bios, $"{bi.Version}".Trim() + (bi.ReleaseDate is { } rd ? $" · {rd:yyyy-MM-dd}" : ""));
        if (ReportFormat.DeviceName(m) is { } device) Strip("apps", rw.Device, device + (m.Computer?.IsPortable == true ? $" · {rw.Laptop}" : ""));
        if (b.Length == machineRows) b.Length = machineAt; else b.Append("</section>");   // nothing known about the machine: no empty strip
        if (!string.IsNullOrWhiteSpace(r.ServiceNotes))
            b.Append("<section class=\"notes\"><b>").Append(Ico("wrench")).Append(E(rw.WorkDone)).Append("</b><div>").Append(E(r.ServiceNotes.Trim())).Append("</div></section>");

        // One card a part: what it is and the highest it reached.
        PartPeak? Peak(HeatPart p) => s.Peaks.FirstOrDefault(x => x.Part == p);
        string During(string? d) => d is null ? "" : $"<span class=\"td\">{E(w.During)} {E(Short(d))}</span>";
        string Temp(string label, PartPeak? p) => p is null ? ""
            : $"<div class=\"tile {Level(p.Part, p.MaxC)}\"><small>{Ico("temp")}{E(label)}</small>{Lt($"{p.MaxC.ToString("F0", Inv)} °C")}<b class=\"hw\">{E(w.HeatWord(Level(p.Part, p.MaxC)))}</b>{During(p.During)}</div>";
        string Clock(PartClock c) => $"<div class=\"tile clk\"><small>{Ico("clock")}{E(w.ClockName(c.Role))}</small>{Lt($"{c.MaxMhz.ToString("F0", Inv)} MHz")}{During(c.During)}</div>";
        string Tiles(string tiles) => tiles.Length == 0 ? "" : $"<div class=\"tiles\">{tiles}</div>";
        string Fact(string label, string? value) => string.IsNullOrWhiteSpace(value) ? "" : $"<div class=\"fact\"><span>{E(label)}</span>{Lt(value)}</div>";
        string Model(string? name) => string.IsNullOrWhiteSpace(name) ? "" : $"<div class=\"cn\">{Lt(name)}</div>";
        void Card(string title, string code, string part, string content)
        {
            if (content.Length > 0) b.Append("<article class=\"card\"><div class=\"ch\">").Append(ReportLook.PartTile(part)).Append("<h3>").Append(E(title)).Append("</h3><em class=\"lt\">").Append(code).Append("</em></div>").Append(content).Append("</article>");
        }
        b.Append("<div class=\"cards\">");
        var cpu = m.Cpu;
        Card(rw.Cpu, "CPU", "cpu", Model(cpu?.Name?.Trim())
            + (cpu is null ? "" : Fact(w.CoresLabel, string.Join(" / ", new[] { cpu.PhysicalCores is { } n ? $"{n} Cores" : null, cpu.LogicalProcessors is { } t ? $"{t} Threads" : null }.OfType<string>())))
            + Tiles(Temp(w.DriveMax, Peak(HeatPart.Cpu)) + string.Concat(s.Clocks.Where(c => c.Role.StartsWith("Cpu", StringComparison.Ordinal)).Select(Clock))));
        // The card's clocks are one plain line under the temperature boxes, not boxes of their own.
        var gpuClocks = s.Clocks.Where(c => c.Role.StartsWith("Gpu", StringComparison.Ordinal)).ToList();
        Card(w.Gpu, "GPU", "gpu", string.Concat(m.Gpus.Select(g => Model(g.Name) + Fact(w.GraphicsMemory, g.AdapterRamBytes is > 0 and var v ? v >= 1L << 30 ? $"{v / 1073741824.0:F0} GB" : $"{v / 1048576} MB" : null) + Fact(w.Driver, g.DriverVersion)))
            + Tiles(string.Concat(new[] { HeatPart.Gpu, HeatPart.GpuHotSpot, HeatPart.GpuMemory }.Select(p => Temp(w.GpuTile(p), Peak(p)))))
            + (gpuClocks.Count == 0 ? "" : "<div class=\"clkline\">" + string.Concat(gpuClocks.Select(c => $"<span>{Ico("clock")}{E(w.ClockName(c.Role))} <b>{Lt($"{c.MaxMhz.ToString("F0", Inv)} MHz")}</b></span>")) + "</div>"));
        Card(w.Ram, "RAM", "ram", Model(m.TotalPhysicalMemoryBytes is { } ramBytes ? $"{ramBytes / 1073741824.0:F0} GB" : null)
            + string.Concat(m.MemoryModules.Select(x => "<div class=\"drive mod\">" + Lt(string.Join(" ", new[] { x.Manufacturer, x.PartNumber }.Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v!.Trim())))
                + Lt(string.Join(" · ", new[] { x.Slot, x.CapacityBytes is { } cb ? $"{cb / 1073741824.0:F0} GB" : null, x.TypeName, (x.ConfiguredSpeedMts ?? x.SpeedMts) is { } sp ? $"{sp} MT/s" : null }.Where(v => !string.IsNullOrWhiteSpace(v)))) + "</div>")));
        var drives = new StringBuilder();
        foreach (var d in m.Storage)
        {
            string? health = DriveAttention.Verdict(d.HealthStatus, d.WearPercent);
            string cls = health switch { "Healthy" => "ok", "Warning" => "warn", "Unhealthy" => "bad", _ => "unk" };
            string words = w.HealthName(health) + (DriveAttention.HealthPercent(d.WearPercent) is { } pct ? $" ({pct}%)" : "");
            double? driveMax = r.Sensors.Where(x => x.Role == "StorageTemp" && d.FriendlyName is { Length: > 0 } fn && (x.Hardware.Contains(fn, StringComparison.OrdinalIgnoreCase) || fn.Contains(x.Hardware, StringComparison.OrdinalIgnoreCase))).Select(x => (double?)x.Max).Max();
            drives.Append("<div class=\"drive\">").Append(Lt(string.Join(" · ", new[] { d.FriendlyName ?? "?", d.SizeBytes is { } sz ? $"{sz / 1_000_000_000} GB" : null }.OfType<string>())))
                .Append(driveMax is { } dm ? $"<span class=\"dt {Level(HeatPart.Drive, dm)}\">{Lt($"{dm.ToString("F0", Inv)} °C")}</span>" : "<span></span>")
                .Append("<span class=\"dh ").Append(cls).Append("\">").Append(cls == "unk" ? "" : Ico(cls switch { "ok" => "check", "bad" => "x", _ => "alert" })).Append(E(words)).Append("</span></div>");
        }
        if (m.Storage.Count == 0) drives.Append("<p class=\"na\">").Append(E(w.NoDrives)).Append("</p>");
        Card(w.Drives, "STORAGE", "drive", drives.ToString());
        string? boardName = m.Motherboard is { } board ? $"{board.Manufacturer} {board.Product}".Trim() : null;
        Card(w.PartName(HeatPart.Board), "BOARD", "board", Model(boardName) + Tiles(Temp(w.DriveMax, Peak(HeatPart.Board))));
        if (s.Power is { } pw)
            Card(w.PsuTitle, "POWER", "power", $"<div class=\"power\">{Lt($"{pw.Total!.Value.ToString("F0", Inv)} W")}<small>{E(w.PsuTotal)}<br>"
                + string.Join(" + ", new[] { pw.CpuW is { } cw ? $"{E(rw.Cpu)} {Lt($"{cw:F0} W")}" : null, pw.GpuW is { } gw ? $"{E(w.Gpu)} {Lt($"{gw:F0} W")}" : null }.OfType<string>()) + "</small></div>"
                + (pw.CpuW is { } share && pw.GpuW is not null && pw.Total > 0 ? string.Create(Inv, $"<div class=\"energy\" style=\"--s:{share / pw.Total.Value * 100:0}%\"></div>") : "")
                + $"<div class=\"note\">{E(w.PsuNote)}</div>");
        b.Append("</div>");
        if (s.Peaks.Count == 0) b.Append("<p class=\"note\">").Append(E(w.NoTemps)).Append("</p>");
        if (s.FromTrace) b.Append("<p class=\"note\">").Append(E(w.TraceNote)).Append("</p>");

        void Section(string icon, string title, int count, string note)
            => b.Append("<div class=\"section\"><span class=\"key\">").Append(Ico(icon)).Append("</span>").Append(E(title)).Append(' ').Append(Lt($"({count})")).Append("<i></i><small>").Append(E(note)).Append("</small></div>");
        var tests = s.Rows.Where(x => x.Outcome is not null).ToList();
        if (tests.Count > 0)
        {
            Section("flask", w.Tests, tests.Count, w.TimeNote);
            b.Append("<div class=\"results\">");
            foreach (var row in tests)
            {
                var o = row.Outcome!.Value; var run = r.Tests.FirstOrDefault(t => t.Id == row.Id);
                bool uncheckedRun = run is { NothingChecked: true };
                string cls = uncheckedRun ? "unk" : Cls(o);
                var time = TimeSpan.FromSeconds(Math.Max(0, row.DurationSeconds));
                b.Append("<div class=\"line ").Append(cls).Append("\">").Append(ReportLook.PartTile(ReportLook.PartOf(row.Id))).Append("<span class=\"rn\">").Append(E(Short(row.Name))).Append("</span><time class=\"lt\">").Append(time.TotalSeconds >= 1 ? string.Create(Inv, $"{(int)time.TotalMinutes:00}:{time.Seconds:00}") : "—")
                    .Append("</time><span class=\"badge ").Append(cls).Append("\">").Append(Mark(cls)).Append(E(uncheckedRun ? rw.NotCheckedName : rw.OutcomeName(o))).Append("</span>");
                if (run is { CleanButShort: true })
                {
                    b.Append("<span class=\"srr\"><span class=\"ne\">").Append(E(string.Join(" ", new[] { rw.Plain(run), rw.Coverage(run) }.OfType<string>()))).Append("</span>");
                    if (rw.MoreTime(run) is { } more) b.Append("<span class=\"sr\">").Append(E(more)).Append("</span>");
                    b.Append("</span>");
                }
                b.Append("</div>");
            }
            b.Append("</div>");
        }
        var benches = s.Rows.Where(x => x.Outcome is null).ToList();
        if (benches.Count > 0)
        {
            Section("score", w.Benchmark, benches.Count, w.BenchNote);
            b.Append("<div class=\"results bench\">");
            foreach (var row in benches)
                b.Append("<div class=\"line\">").Append(ReportLook.PartTile(ReportLook.PartOf(row.Id))).Append("<span class=\"rn\">").Append(E(Short(row.Name))).Append("</span><span class=\"figs\">")
                 .Append(string.Concat(row.Figures.Select(f => $"<span class=\"fig\"><small>{E(Short(f.Name))}</small> {Lt(Figure(f))}</span>"))).Append("</span></div>");
            b.Append("</div>");
        }

        b.Append("<div class=\"end\"><div class=\"sign\"><div>").Append(E(w.Technician)).Append("</div><div>").Append(E(w.Customer)).Append("</div></div>")
         .Append("<footer><b>").Append(E(w.Installed)).Append("</b>").Append(Lt($"Mazesta Test {r.AppVersion}")).Append("</footer></div></main></body></html>");
        return b.ToString();
    }

    /// <summary>How tight the sheet is set: by the lines it will hold (a test, a drive and a graphics card each take one, the temperature row one).</summary>
    internal static string Fit(ReportSummary s)
    {
        var m = s.Report.Machine;
        int lines = s.Rows.Count + m.Storage.Count + m.Gpus.Count + m.MemoryModules.Count + (s.Power is null ? 0 : 2) + (s.Peaks.Count > 0 ? 1 : 0) + (s.Clocks.Count > 0 ? 1 : 0);
        return lines > 15 ? "tightest" : lines > 10 ? "tight" : "";
    }

    private const string Css = """

@page{size:A4 portrait;margin:9mm 11mm 8mm}body{font-size:12.5px;line-height:1.55}
main{width:210mm;min-height:297mm;margin:0 auto;padding:9mm 11mm 8mm;background:var(--sheet);display:flex;flex-direction:column}small{font-size:11px;color:var(--mute)}
header{display:flex;align-items:center;gap:14px;padding:12px 14px;border-radius:14px;background:var(--dark);color:#f2f0e9}header small{color:#c0bdb3}header .ico{color:var(--yellow);margin-inline-end:5px}.title{flex:1;min-width:0}h1{font-size:21px;line-height:1.45}.code{text-align:end;font-size:13.5px;line-height:1.6}.code>small{display:block}.code>div{white-space:nowrap}
.verdict{--v:var(--mute);--vb:var(--panel);display:flex;align-items:center;gap:14px;margin:10px 0 8px;padding:12px 14px;border-radius:14px;background:var(--vb);border:1px solid color-mix(in srgb,var(--v) 26%,var(--vb))}.verdict.Passed{--v:var(--ok);--vb:var(--ok-b)}.verdict.Failed{--v:var(--bad);--vb:var(--bad-b)}.verdict.Incomplete{--v:var(--warn);--vb:var(--warn-b)}.verdict.Benchmark{--v:var(--gold)}
.vi{display:grid;place-items:center;flex:none;width:52px;height:52px;border-radius:14px;background:var(--v);color:var(--sheet)}.vi .ico{width:30px;height:30px}.vt{flex:1;min-width:0}.vt h2{font-size:18px;color:var(--v)}.vt p{font-size:12px;color:var(--soft)}.vt p.more{color:var(--warn);font-weight:700}
.ring{width:80px;height:80px;position:relative;display:grid;place-items:center;flex:none;background:var(--sheet);border-radius:50%}.ring svg{position:absolute;inset:0;transform:rotate(-90deg)}.ring strong{font-size:16px}
.legend{display:flex;flex-wrap:wrap;gap:3px 18px;margin-top:4px;font-weight:700;font-size:12px}.legend span{display:flex;align-items:center;gap:4px}.legend .ico{stroke-width:2.6}.legend .ok .ico{color:var(--ok)}.legend .bad .ico{color:var(--bad)}.legend .warn .ico{color:var(--warn)}
.machine{display:flex;flex-wrap:wrap;justify-content:space-between;gap:4px 16px;padding:2px 4px}.machine div{display:flex;align-items:center;gap:6px;min-width:0}.machine .ico{color:var(--mute)}dt{color:var(--mute)}dd{margin:0;font-weight:700}
.notes{background:var(--panel);border:1px solid var(--line);border-radius:12px;padding:7px 12px;margin-top:8px}.notes .ico{margin-inline-end:6px}.notes div{white-space:pre-wrap}
.cards{display:grid;grid-template-columns:1fr 1fr;gap:9px;margin:8px 0 4px}.card{background:var(--panel);border:1px solid var(--line);border-radius:14px;padding:9px 12px;min-width:0;break-inside:avoid}.card:only-child,.card:last-child:nth-child(odd){grid-column:span 2}
.ch{display:flex;align-items:center;gap:9px}h3{font-size:14.5px;margin-inline-end:auto}.ch em{font-style:normal;font-size:11px;color:var(--mute)}.cn{font-size:13.5px;font-weight:700;margin:5px 0 1px}.cn bdi{display:inline-block}.fact{display:flex;justify-content:space-between;gap:8px;font-size:12px;margin-top:2px}.fact span{color:var(--mute)}
.tiles{display:flex;flex-wrap:wrap;gap:5px;margin-top:6px}.tile{flex:1 1 0;min-width:74px;display:flex;flex-direction:column;align-items:center;padding:5px 7px;background:var(--sheet);border:1px solid var(--line);border-radius:9px;text-align:center}.tile>small{display:flex;align-items:center;gap:4px}.tile>bdi{font-size:18px;font-weight:600;line-height:1.35}.hw{font-size:10.5px;line-height:1.5;border-radius:5px;padding:0 7px;color:var(--ok);background:var(--ok-b)}.td{font-size:9.5px;line-height:1.35;color:var(--mute);margin-top:1px}
.tile.warn>bdi,.tile.warn .ico{color:var(--warn)}.tile.warn .hw{color:var(--warn);background:var(--warn-b)}.tile.bad>bdi,.tile.bad .ico{color:var(--bad)}.tile.bad .hw{color:var(--bad);background:var(--bad-b)}.tile.ok>small .ico{color:var(--ok)}
.clkline{display:flex;flex-wrap:wrap;gap:2px 14px;margin-top:6px;font-size:11px;color:var(--mute)}.clkline span{display:flex;align-items:center;gap:4px}.clkline b{color:var(--ink)}
.drive{display:grid;grid-template-columns:1fr auto minmax(90px,auto);align-items:center;gap:8px;border-top:1px solid var(--line);padding:4px 0;font-size:11.5px}.ch+.drive{margin-top:6px}.drive>bdi:first-child{justify-self:start;overflow-wrap:anywhere}.drive.mod{grid-template-columns:1fr auto}.dh{display:flex;align-items:center;justify-content:end;gap:3px;font-weight:700;color:var(--mute)}.dh .ico{stroke-width:2.4}.dh.ok{color:var(--ok)}.dh.warn,.dt.warn{color:var(--warn)}.dh.bad,.dt.bad{color:var(--bad)}
.power{display:flex;justify-content:space-between;align-items:center;gap:12px;margin-top:6px}.power>bdi{font-size:24px;font-weight:600;white-space:nowrap}.power small{text-align:end;line-height:1.5}.energy{height:6px;border-radius:3px;margin-top:6px;background:linear-gradient(to left,#1f64c4 var(--s),#6d3fc4 var(--s))}[dir=ltr] .energy{background:linear-gradient(to right,#1f64c4 var(--s),#6d3fc4 var(--s))}.note{font-size:10px;color:var(--mute);margin:4px 0 0}.na{color:var(--mute)}
.section{display:flex;align-items:center;gap:8px;font-size:14.5px;font-weight:700;margin:9px 0 5px;break-after:avoid}.section .key{width:28px;height:28px;border-radius:9px}.section .key .ico{width:17px;height:17px}.section i{height:1px;flex:1;background:var(--line);margin:0 6px}.section small{font-weight:400}
.results{display:grid;grid-template-columns:1fr 1fr;gap:4px 9px}.results.bench{grid-template-columns:1fr}.line{display:flex;flex-wrap:wrap;align-items:center;gap:2px 8px;min-height:32px;padding:3px 8px;border:1px solid var(--line);border-radius:9px;background:var(--panel);break-inside:avoid}.line.bad{background:var(--bad-b);border-color:color-mix(in srgb,var(--bad) 30%,var(--bad-b))}.line>.rn{flex:1;min-width:0}.line time{font-size:12px;color:var(--mute)}.line .pt{width:24px;height:24px;border-radius:7px}.line .pt .ico{width:16px;height:16px}
.badge{justify-content:center;min-width:76px;font-size:11.5px}.badge.ok{background:var(--ok-b);color:var(--ok)}.badge.bad{background:var(--bad);color:#fff}.badge.warn{background:var(--warn-b);color:var(--warn)}
.srr{flex-basis:100%;font-size:10px;color:var(--mute);line-height:1.35}.sr{display:block;color:var(--warn)}.figs{display:flex;flex-wrap:wrap;justify-content:end;gap:2px 5px}.fig{background:var(--sheet);border:1px solid var(--line);border-radius:7px;padding:0 8px}.fig bdi{font-weight:600;font-size:12.5px;white-space:nowrap}.fig small{font-size:10px}
.end{margin-top:auto;padding-top:12px;break-inside:avoid}.sign{display:flex;justify-content:space-between;align-items:flex-end;height:52px;color:var(--mute)}.sign div{width:42%;border-top:1px solid #b5b1a2;padding-top:5px;height:26px}footer{display:flex;justify-content:space-between;gap:12px;border-top:1px solid var(--line);padding-top:6px;margin-top:6px;font-size:11px;color:var(--mute)}footer b{font-weight:400}footer bdi{flex:none}
.tight,.tightest{font-size:11.5px}:is(.tight,.tightest) header{padding:7px 12px}:is(.tight,.tightest) .mark{width:86px;padding:8px 11px;border-radius:10px}:is(.tight,.tightest) h1{font-size:18px}:is(.tight,.tightest) .code{font-size:12.5px;line-height:1.45}:is(.tight,.tightest) .verdict{padding:7px 12px;margin:7px 0 5px}:is(.tight,.tightest) .vi{width:42px;height:42px;border-radius:12px}:is(.tight,.tightest) .vi .ico{width:25px;height:25px}:is(.tight,.tightest) .vt h2{font-size:16px}:is(.tight,.tightest) .ring{width:64px;height:64px}:is(.tight,.tightest) .ring strong{font-size:13.5px}
:is(.tight,.tightest) .cards{gap:6px;margin:6px 0 2px}:is(.tight,.tightest) .card{padding:6px 10px;border-radius:12px}:is(.tight,.tightest) .ch .pt{width:27px;height:27px;border-radius:8px}:is(.tight,.tightest) .ch .pt .ico{width:17px;height:17px}:is(.tight,.tightest) .cn{margin:2px 0 0;font-size:12.5px}:is(.tight,.tightest) .tiles{margin-top:4px;gap:4px}:is(.tight,.tightest) .tile{padding:2px}:is(.tight,.tightest) .tile>bdi{font-size:15px;line-height:1.3}:is(.tight,.tightest) .drive{padding:2px 0}:is(.tight,.tightest) .ch+.drive{margin-top:3px}
:is(.tight,.tightest) .section{margin:5px 0 3px}:is(.tight,.tightest) .section .key{width:24px;height:24px;border-radius:7px}:is(.tight,.tightest) .results{gap:3px 8px}:is(.tight,.tightest) .line{min-height:24px;padding:1px 6px}:is(.tight,.tightest) .line .pt{width:20px;height:20px;border-radius:6px}:is(.tight,.tightest) .line .pt .ico{width:13px;height:13px}:is(.tight,.tightest) .sign{height:40px}.tightest .results{gap:2px 8px}.tightest .td,.tightest .hw{font-size:9px;line-height:1.3}
@media print{:root{--panel:#fff;--line:#c9c5b6}.verdict{background:#fff;border-color:color-mix(in srgb,var(--v) 55%,#fff)}main{width:auto;min-height:279mm;padding:0}}
""";
}
