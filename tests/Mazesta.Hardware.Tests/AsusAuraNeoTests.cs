using Mazesta.Hardware.Rgb; using Xunit;
namespace Mazesta.Hardware.Tests;

public class AsusAuraNeoTests
{
    private static RgbColor[] Reds(int n) => [.. Enumerable.Repeat(new RgbColor(255, 0, 0), n)];

    [Fact] public void A_report_is_64_bytes_with_the_header_the_offset_and_the_count()
    {
        var r = AsusAuraNeo.Reports(2, Reds(20));
        Assert.Equal(2, r.Count); Assert.All(r, x => Assert.Equal(64, x.Length));
        Assert.Equal([0x41, 0x05, 2, 0, 15], [r[0][0], r[0][1], r[0][4], r[0][14], r[0][16]]);
        Assert.Equal([0x41, 0x05, 2, 15, 5], [r[1][0], r[1][1], r[1][4], r[1][14], r[1][16]]);
    }

    [Fact] public void Colours_go_out_green_red_blue_from_byte_18() { var r = AsusAuraNeo.Reports(0, [new RgbColor(1, 2, 3), new RgbColor(4, 5, 6)])[0]; Assert.Equal([2, 1, 3, 5, 4, 6], r[18..24]); }
    [Fact] public void A_header_with_no_leds_gets_no_report() => Assert.Empty(AsusAuraNeo.Reports(1, []));
    [Fact] public void A_header_takes_at_most_255_leds() => Assert.Equal(255, AsusAuraNeo.Reports(0, Reds(300)).Sum(x => x[16]));
    [Theory] [InlineData(-1)] [InlineData(3)] public void Only_the_three_headers_are_written(int header) => Assert.Throws<ArgumentOutOfRangeException>(() => AsusAuraNeo.Reports(header, Reds(1)));

    [Fact] public void The_device_has_three_resizable_header_zones_and_names_its_controller()
    {
        var d = AsusAuraNeo.Device(@"\\?\HID#VID_0B05&PID_1CD2&MI_01#x#{y}", "TUF GAMING X870-PRO WIFI7 W NEO ", [60, 0, 30], [[], [], []]);
        Assert.Equal(AsusAuraNeo.Base, d.Index); Assert.Equal(RgbKind.Motherboard, d.Kind); Assert.Equal(90, d.LedCount); Assert.Equal(90, d.Colors.Count);
        Assert.Equal(["ADD_GEN2_1", "ADD_GEN2_2", "ADD_GEN2_3"], d.Zones.Select(z => z.Name)); Assert.All(d.Zones, z => Assert.True(z.Resizable));
        Assert.Equal("TUF GAMING X870-PRO WIFI7 W NEO (ARGB headers)", d.Name); Assert.Contains(AsusAuraNeo.Id, d.Location);
        Assert.True(Assert.Single(d.Modes).PerLed);
    }

    [Fact] public void The_last_colours_written_show_in_the_device() => Assert.Equal(new RgbColor(9, 8, 7), AsusAuraNeo.Device("p", null, [2, 0, 0], [[new RgbColor(9, 8, 7)], [], []]).Colors[0]);
}
