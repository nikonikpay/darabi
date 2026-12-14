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
}
