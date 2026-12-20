using Mazesta.Core.Tuning; using Xunit;
namespace Mazesta.Core.Tests;

public sealed class OverdriveNTests
{
    // Eight levels like a Polaris card: the top four at 1150 mV, the one under it lower. Clocks in 10 kHz.
    private static int[] Stock()
    {
        var t = new int[OdnTable.Header + OdnTable.LevelInts * 8]; int[] clocks = [30000, 60000, 90000, 110000, 120000, 130000, 140000, 150000], mv = [750, 800, 900, 1075, 1150, 1150, 1150, 1150];
        for (int i = 0; i < 8; i++) { t[OdnTable.Field(i, 0)] = clocks[i]; t[OdnTable.Field(i, 1)] = mv[i]; t[OdnTable.Field(i, 2)] = 1; }
        return t;
    }
    private static readonly OdnRange Clock = new(30000, 200000, 500, 150000), Vddc = new(750, 1200, 1, 1150);
    private static int Mv(int[] t, int level) => t[OdnTable.Field(level, 1)];
    private static int Clk(int[] t, int level) => t[OdnTable.Field(level, 0)];

    [Fact] public void The_top_level_is_the_highest_with_a_clock() => Assert.Equal(7, OdnTable.Top(Stock(), 8));
    [Fact] public void An_empty_table_has_no_top() => Assert.Equal(-1, OdnTable.Top(new int[OdnTable.Header + OdnTable.LevelInts * 8], 8));
    [Fact] public void A_lower_voltage_is_written_down_every_level_above_it() { var t = Stock(); Assert.Equal(4, OdnTable.ClampVoltagePlateau(t, 7, 1120)); Assert.Equal([1075, 1120, 1120, 1120, 1120], Enumerable.Range(3, 5).Select(i => Mv(t, i))); }
    [Fact] public void Writing_only_the_top_would_leave_the_levels_under_it_higher() { var t = Stock(); t[OdnTable.Field(7, 1)] = 1120; Assert.Equal(1150, Mv(t, 6)); }
    [Fact] public void A_voltage_above_the_top_touches_only_the_top() { var t = Stock(); Assert.Equal(1, OdnTable.ClampVoltagePlateau(t, 7, 1180)); Assert.Equal(1150, Mv(t, 6)); Assert.Equal(1180, Mv(t, 7)); }
    [Fact] public void A_voltage_offset_builds_from_stock_and_leaves_the_clocks() { var s = Stock(); var t = OdnTable.Engine(s, 7, Clock, Vddc, 0, -60); Assert.Equal(1090, Mv(t, 7)); Assert.Equal(1075, Mv(t, 3)); Assert.Equal(Clk(s, 7), Clk(t, 7)); Assert.Equal(1150, Mv(s, 7)); }
    [Fact] public void A_voltage_below_the_drivers_minimum_is_held_at_it() => Assert.Equal(750, Mv(OdnTable.Engine(Stock(), 7, Clock, Vddc, 0, -900), 7));
    [Fact] public void A_clock_offset_moves_the_top_level_on_the_drivers_grid() => Assert.Equal(155000, Clk(OdnTable.Engine(Stock(), 7, Clock, Vddc, 50, 0), 7));
    [Fact] public void A_clock_offset_off_the_grid_snaps_to_it() => Assert.Equal(151000, Clk(OdnTable.Engine(Stock(), 7, new(30000, 200000, 500, 0), Vddc, 11, 0), 7));
    [Fact] public void A_top_lowered_under_the_levels_below_it_brings_them_down() { var t = Stock(); t[OdnTable.Field(7, 0)] = 100000; Assert.Equal(4, OdnTable.ClampLadderToTop(t, 7)); Assert.Equal(100000, Clk(t, 6)); Assert.Equal(100000, Clk(t, 3)); Assert.Equal(90000, Clk(t, 2)); }
    [Fact] public void No_settings_gives_back_the_stock_table() => Assert.Equal(Stock(), OdnTable.Engine(Stock(), 7, Clock, Vddc, 0, 0));
    [Fact] public void The_limits_come_from_the_drivers_own_ranges() { var l = OdnTable.Limits(Stock(), 7, Stock(), 7, Clock, new(30000, 175000, 500, 0), Vddc); Assert.Equal(-400, l.VoltageOffsetMin); Assert.True(l.HasVoltage); Assert.Equal(500, l.CoreOffsetMax); Assert.Equal(250, l.MemoryOffsetMax); }
    [Fact] public void A_card_with_no_voltage_range_offers_no_voltage() => Assert.False(OdnTable.Limits(Stock(), 7, null, -1, Clock, Clock, new(1150, 1150, 1, 1150)).HasVoltage);

    [Theory]
    [InlineData("AMD Radeon RX 580 Series", @"PCI\VEN_1002&DEV_67DF&SUBSYS_E3661DA2", true)]
    [InlineData("Radeon RX 580 2048SP", @"PCI\VEN_1002&DEV_6FDF", true)]
    [InlineData("ASUS RADEON RX 580", null, true)]
    [InlineData("AMD Radeon RX 570 Series", @"PCI\VEN_1002&DEV_67DF", false)]
    [InlineData("AMD Radeon RX 5700 XT", @"PCI\VEN_1002&DEV_731F", false)]
    [InlineData("AMD Radeon RX 580", @"PCI\VEN_1002&DEV_731F", false)]
    [InlineData(null, null, false)]
    public void Only_the_verified_card_is_let_through(string? name, string? pnp, bool expected) => Assert.Equal(expected, OverdriveNCards.IsVerified(name, pnp));
}
