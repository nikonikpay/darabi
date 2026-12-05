using Mazesta.Desktop.Localization; using Mazesta.Desktop.Services; using Mazesta.Reporting; using Xunit;
namespace Mazesta.Desktop.Tests;

public sealed class ReportCountsLineTests
{
    [Fact] public void Every_test_is_named_in_the_summary()
    {
        // 10 tests: 5 passed, 1 failed, 2 not done, and 2 that ended in error or inconclusive (they used to be missing, so the parts did not add up)
        var line = ReportService.CountsLine(new ReportCounts(10, 5, 1, 1, 1, 0, 0));
        Assert.Contains(Loc.Format("Reports_RowCounts_Other", 2), line);
        Assert.StartsWith(Loc.Format("Reports_RowCounts", 10, 5, 1, 2), line);
    }
    [Fact] public void A_clean_summary_has_no_extra_part() => Assert.Equal(Loc.Format("Reports_RowCounts", 4, 3, 1, 0), ReportService.CountsLine(new ReportCounts(4, 3, 1, 0, 0, 0, 0)));
}
