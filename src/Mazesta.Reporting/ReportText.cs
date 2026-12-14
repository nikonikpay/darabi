using System.Globalization; using Mazesta.Core.Testing;
namespace Mazesta.Reporting;

/// <summary>The report's wording in one language, with its direction. Persian is the default; the app passes the language it runs in.
/// Component names and measured values stay in English/Latin in both (spec §7.1).</summary>
public sealed class ReportText
{
    public required string Language { get; init; }
    public bool IsRtl => Language == "fa";
    public string? StageOf(string? stage) => stage switch { ServiceStages.Before => StageBefore, ServiceStages.After => StageAfter, _ => null };
    public required string Title, BenchmarkTitle, Verdict, Results, Sensors, BenchmarkSensors, Benchmarks, Metric, MeasuredAt, Value, Machine,
        Name, Outcome, Duration, Errors, Detail, Options, Sensor, Min, Avg, Max, Samples, Total, Passed, Failed, NotDone,
        Started, Finished, ReportId, NoSensors, Cpu, Gpu, Ram, Board, Bios, Storage, Network, Os, Footer, MeasurementsOnly,
        VerdictPassed, VerdictFailed, VerdictIncomplete, OutcomePassed, OutcomeFailed, OutcomeCancelled, OutcomeUnsupported, OutcomeNotRun, OutcomeError, OutcomeInconclusive,
        CompareTitle, Before, After, Change, NotMeasured, ServiceNumber, StageBefore, StageAfter,
        Device, Laptop, WorkDone,
        Checkup, CheckupNote, LevelGood, LevelNote, LevelAttention, LevelProblem, MakerFigures,
        KindTemp, KindFps, KindLoad, KindClock, KindPower, KindFan, KindVolt, KindOther, PeakIn, KindScore, KindMem, AxisTime, ChartHint, Steady, IdleZero,
        EvSetup, EvWarn, EvResult, EvDrives, EvNvme, EvMethod, EvOwn, EvLife, EvTemp, EvHours, EvBad, EvCritical, EvMedia, EvSpare, EvUsed, EvUnsafe, EvLog, EvNone, EvVerified, EvPasses, Drive, Health, OutcomeAttention, VerdictAttention, DriveLife;

    public string LevelName(string level) => level switch { "Good" => LevelGood, "Attention" => LevelAttention, "Problem" => LevelProblem, _ => LevelNote };

    public string TitleOf(ReportKind kind) => kind == ReportKind.Benchmark ? BenchmarkTitle : Title;
    public string VerdictName(ReportVerdict v) => v switch { ReportVerdict.Passed => VerdictPassed, ReportVerdict.Failed => VerdictFailed, _ => VerdictIncomplete };
    public string NoError => IsRtl ? "خطایی دیده نشد." : "No error was seen.";
    public string NotCheckedName => IsRtl ? "بررسی انجام نشد" : "Not checked";
    public string NotCheckedNote => IsRtl ? "این اجرا حتی یک مقایسهٔ واقعی انجام نداد، پس چیزی دربارهٔ قطعه نمی‌گوید. با زمان بیشتر دوباره آزمون کنید."
        : "This run did not make a single real comparison, so it says nothing about the part. Test again for longer.";

    // A clean, short run is said in three parts, so only the last one is marked: what was checked (plain), what was not covered (plain, with the
    // details) and what a deeper check takes in time (the one highlighted line).

    /// <summary>The RAM the run really compared, or null when it is not a RAM test.</summary>
    public string? Checked(long testedBytes, bool memory)
    {
        if (!memory || testedBytes <= 0) return null;
        bool big = testedBytes >= 1L << 30;
        string size = big ? (testedBytes / (double)(1L << 30)).ToString("0.0", CultureInfo.InvariantCulture) : (testedBytes >> 20).ToString(CultureInfo.InvariantCulture);
        if (IsRtl) size = new string([.. size.Select(c => char.IsAsciiDigit(c) ? (char)('۰' + (c - '0')) : c == '.' ? '٫' : c)]);
        size += big ? IsRtl ? " گیگابایت" : " GB" : IsRtl ? " مگابایت" : " MB";
        return IsRtl ? $"حجم رمی که خود آزمون نوشت و بررسی کرد: {size}." : $"RAM the test itself wrote and checked: {size}.";
    }

    /// <summary>What was not covered and what would cover it; null when nothing is missing but time.</summary>
    public string? Coverage(ShortReason reason, bool memory)
    {
        var say = new List<string>();
        if (reason.HasFlag(ShortReason.Coverage))
            say.Add(memory ? IsRtl ? "بقیهٔ رم نصب‌شده در این اجرا بررسی نشد." : "The rest of the installed RAM was not checked in this run."
                : IsRtl ? "همهٔ قسمت‌ها آزموده نشدند." : "Not every part was tested.");
        if (reason.HasFlag(ShortReason.Lock))
            say.Add(IsRtl ? "ویندوز همهٔ بخش‌ها را در رم قفل نکرد؛ بخشی از آن‌ها ممکن است روی دیسک رفته باشد." : "Windows did not lock every block in RAM; some may have been paged to disk.");
        if (memory && say.Count > 0)
            say.Add(IsRtl ? "برای پوشش بیشتر برنامه‌های دیگر را ببندید و دوباره آزمون کنید." : "To cover more, close other programs and test again.");
        return say.Count == 0 ? null : string.Join(" ", say);
    }

    /// <summary>The one highlighted line: how much more time a deeper check takes; null when time is not what was short.</summary>
    public string? MoreTime(ShortReason reason, bool memory, double seconds, double? full)
        // RAM: a run under an hour is short for a deeper check even when every pattern got through once.
        => !reason.HasFlag(ShortReason.Time) && !(memory && seconds < 3600) ? null
         : memory ? IsRtl ? "برای بررسی دقیق‌تر زمان بیشتری لازم است (۶۰ تا ۱۲۰ دقیقه)." : "A deeper check needs more time (60 to 120 minutes)."
         : full is { } f && f > seconds + 1 ? ShortRun(ReportFormat.Duration(seconds), ReportFormat.Duration(f))
         : IsRtl ? "برای بررسی دقیق‌تر زمان بیشتری لازم است." : "A deeper check needs more time.";

    public string Plain(TestEntry t) => string.Join(" ", new[] { NoError, Checked(t.TestedBytes, t.IsMemory) }.OfType<string>());
    public string? Coverage(TestEntry t) => Coverage(t.Short, t.IsMemory);
    public string? MoreTime(TestEntry t) => MoreTime(t.Short, t.IsMemory, t.DurationSeconds, t.FullSeconds);
    public string ShortNote(TestEntry t) => string.Join(" ", new[] { Plain(t), Coverage(t), MoreTime(t) }.OfType<string>());
    public string OutcomeName(TestEntry t) => t.NothingChecked ? NotCheckedName : OutcomeName(t.ShownOutcome);
    public string ShortRun(string ran, string full) => IsRtl ? $"این اجرا ({ran}) برای کامل‌شدن آزمون کوتاه بود؛ برای نتیجهٔ کامل حدود {full} آزمون کنید." : $"This run ({ran}) was too short to finish the test; run about {full} for a full result.";
    public string HealthName(string? health) => health switch { "Healthy" => IsRtl ? "سالم" : "Healthy", "Warning" => IsRtl ? "هشدار" : "Warning", "Unhealthy" => IsRtl ? "معیوب" : "Failing", null => IsRtl ? "گزارش نشد" : "not reported", _ => IsRtl ? "نامشخص" : "Unknown" };
    public string OutcomeName(ReportOutcome o) => o switch
    {
        ReportOutcome.Passed => OutcomePassed, ReportOutcome.Failed => OutcomeFailed, ReportOutcome.Cancelled => OutcomeCancelled, ReportOutcome.Unsupported => OutcomeUnsupported,
        ReportOutcome.Error => OutcomeError, ReportOutcome.Inconclusive => OutcomeInconclusive, _ => OutcomeNotRun
    };

    public static ReportText For(string language) => language == "en" ? English : Persian;

    public static readonly ReportText Persian = new()
    {
        Language = "fa", Title = "گزارش آزمون و بررسی سیستم", BenchmarkTitle = "گزارش بنچمارک", Verdict = "نتیجه‌ی کلی", Results = "نتایج آزمون‌ها", Sensors = "اندازه‌گیری حین آزمون",
        BenchmarkSensors = "اندازه‌گیری حین بنچمارک", Benchmarks = "بنچمارک‌ها", Metric = "معیار", MeasuredAt = "زمان اندازه‌گیری", Value = "مقدار", Machine = "مشخصات سیستم",
        Name = "آزمون", Outcome = "وضعیت", Duration = "مدت", Errors = "خطاها", Detail = "شواهد اندازه‌گیری", Options = "تنظیمات",
        Sensor = "سنسور", Min = "کمینه", Avg = "میانگین", Max = "بیشینه", Samples = "نمونه", Total = "کل آزمون‌ها", Passed = "موفق", Failed = "ناموفق", NotDone = "انجام‌نشده",
        Started = "شروع", Finished = "پایان", ReportId = "شناسه‌ی گزارش", NoSensors = "در بازه‌ی آزمون هیچ سنسوری ثبت نشد.",
        Cpu = "پردازنده", Gpu = "کارت گرافیک", Ram = "حافظه‌ی RAM", Board = "مادربرد", Bios = "بایوس", Storage = "ذخیره‌سازی", Network = "شبکه", Os = "سیستم‌عامل", Device = "مدل دستگاه", Laptop = "لپ‌تاپ", WorkDone = "کارهای انجام‌شده روی سیستم",
        Footer = "همه‌ی مقادیر این گزارش از اندازه‌گیری واقعی همین دستگاه آمده‌اند؛ سنسور یا داده‌ای که در دسترس نبوده، نشان داده نشده است.",
        MeasurementsOnly = "فقط اندازه‌گیری سرعت؛ بنچمارک قبول یا رد ندارد و آزمون سلامت نیست",
        VerdictPassed = "همه‌ی آزمون‌های انجام‌شده موفق بودند", VerdictFailed = "دست‌کم یک آزمون ناموفق بود؛ سیستم نیاز به بررسی دارد", VerdictIncomplete = "آزمون‌ها کامل انجام نشد؛ نتیجه‌ی قطعی نیست",
        OutcomePassed = "موفق", OutcomeFailed = "ناموفق", OutcomeCancelled = "لغو شد", OutcomeUnsupported = "پشتیبانی نمی‌شود", OutcomeNotRun = "اجرا نشده", OutcomeError = "خطای اجرای آزمون (نه خرابی قطعه)", OutcomeInconclusive = "نامعین (پوشش ناقص)",
        CompareTitle = "مقایسه‌ی قبل و بعد از سرویس", Before = "قبل", After = "بعد", Change = "تغییر", NotMeasured = "اندازه‌گیری نشده", ServiceNumber = "شماره‌ی سرویس", StageBefore = "گزارش قبل از سرویس", StageAfter = "گزارش بعد از سرویس",
        Checkup = "عیب‌یابی هوشمند", CheckupNote = "از روی اندازه‌گیری‌های همین سیستم و آنچه خود قطعه‌ها اعلام می‌کنند؛ مواردی که بررسی نشدند نیامده‌اند.",
        LevelGood = "درست", LevelNote = "توضیح", LevelAttention = "نیاز به بررسی", LevelProblem = "مشکل", MakerFigures = "اعداد سازنده",
        KindTemp = "دما", KindFps = "نرخ فریم (FPS)", KindLoad = "بار پردازش", KindClock = "فرکانس", KindPower = "توان مصرفی", KindFan = "فن", KindVolt = "ولتاژ", KindOther = "سایر", PeakIn = "اوج مقدار در", AxisTime = "زمان از شروع (ثانیه)", ChartHint = "کلیک روی هر رنگ: نمایش/پنهان · دوبار کلیک: فقط همان", Steady = "ثابت", IdleZero = "صفر در تمام آزمون", KindScore = "نتیجه / امتیاز", KindMem = "حافظه و حجم",
        EvSetup = "تنظیمات اجرا", EvWarn = "نیاز به توجه", EvResult = "نتیجهٔ بررسی", EvDrives = "وضعیت درایوها", EvNvme = "دفتر خود SSD (NVMe)", EvMethod = "روش آزمون", EvOwn = "مصرف خود برنامه",
        EvLife = "عمر باقی‌مانده", EvTemp = "دما / بیشینه", EvHours = "ساعت کارکرد", EvBad = "سکتور خراب / خطا", EvCritical = "هشدار بحرانی", EvMedia = "خطای حافظه", EvSpare = "ذخیره (حد)", EvUsed = "مصرف‌شده", EvUnsafe = "خاموشی ناگهانی", EvLog = "ثبت خطا", EvNone = "ندارد",
        EvVerified = "داده‌ی تطبیق‌شده", EvPasses = "دور", Drive = "درایو", Health = "سلامت", OutcomeAttention = "نیاز به توجه", VerdictAttention = "خرابی دیده نشد، اما دست‌کم یک مورد نیاز به توجه دارد", DriveLife = "عمر باقی‌مانده"
    };

    public static readonly ReportText English = new()
    {
        Language = "en", Title = "System test and inspection report", BenchmarkTitle = "Benchmark report", Verdict = "Overall result", Results = "Test results", Sensors = "Measured during the tests",
        BenchmarkSensors = "Measured during the benchmark", Benchmarks = "Benchmarks", Metric = "Metric", MeasuredAt = "Measured at", Value = "Value", Machine = "System specification",
        Name = "Test", Outcome = "Result", Duration = "Duration", Errors = "Errors", Detail = "Measured evidence", Options = "Settings",
        Sensor = "Sensor", Min = "Min", Avg = "Avg", Max = "Max", Samples = "Samples", Total = "Tests", Passed = "Passed", Failed = "Failed", NotDone = "Not done",
        Started = "Started", Finished = "Finished", ReportId = "Report ID", NoSensors = "No sensor was recorded during the tests.",
        Cpu = "Processor", Gpu = "Graphics card", Ram = "Memory (RAM)", Board = "Motherboard", Bios = "BIOS", Storage = "Storage", Network = "Network", Os = "Operating system", Device = "Device model", Laptop = "Laptop", WorkDone = "Work done on the system",
        Footer = "Every value in this report was measured on this machine; a sensor or value that was not available is not shown.",
        MeasurementsOnly = "Speed measurements only: a benchmark has no pass or fail and is not a health test",
        VerdictPassed = "Every test that ran passed", VerdictFailed = "At least one test failed; the system needs attention", VerdictIncomplete = "The tests were not completed; there is no definite result",
        OutcomePassed = "Passed", OutcomeFailed = "Failed", OutcomeCancelled = "Cancelled", OutcomeUnsupported = "Not supported", OutcomeNotRun = "Not run", OutcomeError = "Test error (not a hardware fault)", OutcomeInconclusive = "Inconclusive (partial coverage)",
        CompareTitle = "Before and after service", Before = "Before", After = "After", Change = "Change", NotMeasured = "not measured", ServiceNumber = "Service number", StageBefore = "Before service", StageAfter = "After service",
        Checkup = "Checkup", CheckupNote = "From this machine's own measurements and what its parts report themselves; what was not checked is left out.",
        LevelGood = "Fine", LevelNote = "Note", LevelAttention = "Needs a look", LevelProblem = "Problem", MakerFigures = "Maker's figures",
        KindTemp = "Temperature", KindFps = "Frame rate (FPS)", KindLoad = "Load", KindClock = "Frequency", KindPower = "Power draw", KindFan = "Fan", KindVolt = "Voltage", KindOther = "Other", PeakIn = "Peaked in", AxisTime = "Time since start (s)", ChartHint = "Click a colour to show/hide it · double-click to isolate", Steady = "Steady", IdleZero = "Zero throughout", KindScore = "Result / score", KindMem = "Memory and size",
        EvSetup = "Run settings", EvWarn = "Needs attention", EvResult = "What was checked", EvDrives = "Drives", EvNvme = "The SSD's own log (NVMe)", EvMethod = "How it was tested", EvOwn = "The program's own use",
        EvLife = "Life left", EvTemp = "Temp / max", EvHours = "Power-on hours", EvBad = "Bad sectors / errors", EvCritical = "Critical warning", EvMedia = "Media errors", EvSpare = "Spare (limit)", EvUsed = "Used", EvUnsafe = "Unsafe shutdowns", EvLog = "Error entries", EvNone = "none",
        EvVerified = "Data verified", EvPasses = "Passes", Drive = "Drive", Health = "Health", OutcomeAttention = "Needs attention", VerdictAttention = "No fault was found, but at least one item needs attention", DriveLife = "Life left"
    };
}
