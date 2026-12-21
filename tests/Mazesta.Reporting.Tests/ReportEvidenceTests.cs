using Mazesta.Core.Inventory; using Mazesta.Reporting; using Xunit;
namespace Mazesta.Reporting.Tests;

public class ReportEvidenceTests
{
    private static readonly DateTimeOffset At = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private const string Smart = "health declining: ADATA X (NVMe SSD, 256 GB, C:); ADATA X (NVMe SSD, 256 GB, C:) S/N 1: Healthy, wear 23%, 40 °C";
    private static SessionReport Report(params FindingEntry[] findings)
    {
        var smart = new TestEntry("storage.smart", "SMART", ReportOutcome.Inconclusive, At, At.AddSeconds(1), 1, 0, Smart, new Dictionary<string, string>(), null, 5);
        var machine = HardwareInventory.Empty with { Storage = [new StorageDeviceInfo("ADATA X", null, "SSD", "NVMe", 256_000_000_000, null, "Healthy")] };
        return SessionReport.Create("shop", "1", At, [smart], [], machine) with { Findings = findings };
    }

    [Fact] public void A_wearing_drive_is_never_shown_as_a_passed_short_run()
    {
        Assert.False(Report().Tests[0].CleanButShort);
        string html = ReportHtml.Write(Report());
        Assert.Contains(ReportText.Persian.OutcomeAttention, html); Assert.Contains(ReportText.Persian.VerdictAttention, html);
    }

    [Fact] public void A_full_pass_beside_a_part_that_ran_too_hot_is_not_headlined_as_a_plain_pass()
    {
        SessionReport Passed(string level) => SessionReport.Create("shop", "1", At, [new TestEntry("gpu.thermal", "T", ReportOutcome.Passed, At, At.AddSeconds(60), 1, 0, "", new Dictionary<string, string>(), null, 60)], [], HardwareInventory.Empty) with { Findings = [new(level, "hot", "", null, null, [])] };
        Assert.True(Passed("Problem").ShownNeedsAttention); Assert.False(Passed("Attention").ShownNeedsAttention); Assert.False(Passed("Good").ShownNeedsAttention);
    }

    [Fact] public void The_specs_table_says_what_the_checkup_judged_not_windows_healthy()
    {
        var finding = new FindingEntry("Attention", "رو به فرسودگی", "", null, "ADATA X (NVMe SSD, 256 GB, C:)", [new("عمر", "77 %")]);
        var row = ReportFormat.MachineRows(Report().Machine, ReportText.Persian, [finding]).Single(r => r.Value.StartsWith("ADATA"));
        Assert.Equal(("Attention", "رو به فرسودگی · عمر باقی‌مانده: 77 %"), (row.Level, row.Health));
    }

    [Fact] public void A_drive_line_becomes_a_row_with_its_life_left()
    {
        string html = ReportHtml.Write(Report());
        Assert.Contains("class=\"ev-r drive\"", html); Assert.Contains("77 %", html); Assert.Contains(ReportText.Persian.HealthName("Warning"), html);
    }

    [Fact] public void A_benchmarks_settings_and_long_english_are_one_fact_to_a_line()
    {
        string detail = "مدت اجرا: 1 round(s) · نسخهٔ بار کاری: 6\nweakly compressible SPH water in the hollow logo (5 parts, 45 % full), the logo rocking 10 degrees each way, 625,077 particles if every part were full";
        var bench = new BenchmarkEntry("bench.cpu.water", "Water", At, [], detail);
        string html = ReportHtml.Write(SessionReport.Create("shop", "1", At, [], [], HardwareInventory.Empty) with { Benchmarks = [bench] });
        Assert.Contains("<div class=\"kv\"><span><i>مدت اجرا</i>", html);
        Assert.Contains("<li dir=\"ltr\"><bdi class=\"lt\">625,077 particles if every part were full</bdi></li>", html);
        Assert.Contains("(5 parts, 45 % full)", html);
    }
}
