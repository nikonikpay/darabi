using Mazesta.Core.Health; using Xunit;
namespace Mazesta.Core.Tests;

public class CableLedgerTests
{
    static readonly DateTimeOffset T0 = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
    [Fact] public void Errors_first_seen_warn_then_fade_after_two_weeks_without_new_ones() { var e = CableLedger.Observe(null, 5, T0); Assert.Equal(5, CableLedger.View(e, T0)!.New); Assert.Null(CableLedger.View(CableLedger.Observe(e, 5, T0.AddDays(15)), T0.AddDays(15))); }
    [Fact] public void A_rising_count_keeps_warning_and_dates_the_last_rise() { var e = CableLedger.Observe(CableLedger.Observe(null, 5, T0), 9, T0.AddDays(10)); var v = CableLedger.View(e, T0.AddDays(20))!; Assert.True(v.SeenRising); Assert.Equal(T0.AddDays(10), v.Since); }
    [Fact] public void After_the_cable_is_replaced_only_new_errors_warn() { var e = CableLedger.Replaced(CableLedger.Observe(null, 5, T0)); Assert.Null(CableLedger.View(e, T0)); var v = CableLedger.View(CableLedger.Observe(e, 6, T0.AddDays(1)), T0.AddDays(1))!; Assert.Equal(1, v.New); }
    [Fact] public void A_count_that_goes_back_starts_over() { var e = CableLedger.Observe(CableLedger.Observe(null, 50, T0), 0, T0.AddDays(1)); Assert.Null(CableLedger.View(e, T0.AddDays(1))); }
    [Fact] public void The_report_with_a_ledger_view_names_the_date_and_without_one_says_nothing() { var d = new Mazesta.Core.Providers.DriveHealth("d", "s", "Healthy", null, null, null, null, null, null); Assert.DoesNotContain(DriveReport.Of(d, null, true).Issues, i => i.Code.StartsWith("CableErrors")); Assert.Equal(T0, DriveReport.Of(d, new(3, T0, true), true).Issues.Single(i => i.Code == "CableErrors").Since); }
}
