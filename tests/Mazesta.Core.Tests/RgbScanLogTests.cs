using Xunit; using Mazesta.Core.Rgb;
namespace Mazesta.Core.Tests;

public class RgbScanLogTests
{
    private static string Enabled(string n) => $"[215       ][Debug  ][DetectionManager] {n} is enabled";
    private static string End(string n) => $"[262       ][Trace  ][DetectionManager] {n} detection end";
    private const string Noise = "[215       ][Trace  ][DetectionManager] Update signalled: 5.", Section = "[612       ][Info   ]|           Detecting USB Serial devices             |", Done = "[1303      ][Info   ]|                Detection completed                 |";

    [Fact] public void The_search_with_no_end_when_the_log_stops_is_the_culprit() => Assert.Equal("Board B", RgbScanLog.Culprit([Enabled("Card A"), End("Card A"), Enabled("Board B"), Noise]));
    [Fact] public void A_search_that_ended_is_not_blamed() => Assert.Null(RgbScanLog.Culprit([Enabled("Card A"), Noise, End("Card A"), Noise]));
    [Fact] public void Another_searchs_end_does_not_clear_it() => Assert.Equal("Card A OC", RgbScanLog.Culprit([Enabled("Card A OC"), End("Card A")]));
    [Fact] public void A_search_without_an_end_line_is_cleared_by_the_next_section() => Assert.Null(RgbScanLog.Culprit([Enabled("USB board"), Section, Noise]));
    [Fact] public void Nothing_is_blamed_after_the_scan_completed() { string[] log = [Enabled("USB board"), Done]; Assert.Null(RgbScanLog.Culprit(log)); Assert.True(RgbScanLog.Completed(log)); }
    [Fact] public void A_driver_that_would_not_open_is_noticed() => Assert.NotNull(RgbScanLog.DriverRefused([Noise, "[77        ][Error  ]Could not open PawnIO, PawnIO initialization aborted"]));
    [Fact] public void A_bus_module_that_does_not_fit_is_not_a_refused_driver() => Assert.Null(RgbScanLog.DriverRefused(["[153       ][Error  ]PawnIO module initialization aborted (code=-2147023728)"]));
}
