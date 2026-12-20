using Xunit; using Mazesta.Core.Rgb;
namespace Mazesta.Core.Tests;

public class LaptopRgbProtocolTests
{
    [Fact] public void Tuf_query_is_dsts_with_the_device_id() => Assert.Equal(Convert.FromHexString("4453545308000000" + "56001000" + "00000000"), AsusTufAcpi.Query(AsusTufAcpi.DeviceMode));
    // kernel: arg0 = 0xb3 | mode << 8 | r << 16 | g << 24, arg1 = b | speed << 8
    [Fact] public void Tuf_colour_is_devs_with_the_kernels_argument_layout() => Assert.Equal(Convert.FromHexString("444556530C000000" + "5A001000" + "B3001122" + "33EB0000"), AsusTufAcpi.SetColor(AsusTufAcpi.DeviceMode2, 0x11, 0x22, 0x33));
    [Fact] public void Tuf_never_saves_to_the_bios() => Assert.All(new[] { AsusTufAcpi.SetColor(AsusTufAcpi.DeviceMode, 255, 0, 0), AsusTufAcpi.SetColor(AsusTufAcpi.DeviceMode2, 0, 255, 0) }, f => Assert.Equal(0xB3, f[12]));
    [Fact] public void Tuf_presence_is_the_kernels_bit() { Assert.True(AsusTufAcpi.Present(0x00010000)); Assert.True(AsusTufAcpi.Present(0x00030001)); Assert.False(AsusTufAcpi.Present(0)); Assert.False(AsusTufAcpi.Present(0xFFFFFFFE)); Assert.True(AsusTufAcpi.Took(1)); Assert.False(AsusTufAcpi.Took(0)); }

    [Fact] public void Legion_report_has_the_documented_header_and_zone_offsets()
    {
        var r = LegionFourZone.Report([1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12]);
        Assert.Equal(33, r.Length); Assert.Equal(new byte[] { 0xCC, 0x16, 1, 1, 2 }, r[..5]);
        Assert.Equal(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12 }, r[5..17]); Assert.All(r[17..], b => Assert.Equal(0, b));
    }
    [Fact] public void Legion_report_ignores_colours_past_four_zones() => Assert.All(LegionFourZone.Report(Enumerable.Repeat((byte)9, 20).ToArray())[17..], b => Assert.Equal(0, b));
    [Fact] public void Legion_ids_and_collection() { Assert.True(LegionFourZone.Matches(0x048D, 0xC995)); Assert.False(LegionFourZone.Matches(0x048D, 0xC195)); Assert.False(LegionFourZone.Matches(0x1234, 0xC995)); Assert.True(LegionFourZone.IsCollection(0xFF89, 0xCC, 33)); Assert.False(LegionFourZone.IsCollection(0xFF89, 0x07, 192)); Assert.False(LegionFourZone.IsCollection(0xFF89, 0xCC, 32)); }
    [Fact] public void Legion_needs_a_lenovo_legion_or_loq() { Assert.True(LegionFourZone.IsLegion("LENOVO", "82JU Legion 5")); Assert.True(LegionFourZone.IsLegion("LENOVO", "LOQ 15")); Assert.False(LegionFourZone.IsLegion("LENOVO", "ThinkPad")); Assert.False(LegionFourZone.IsLegion("ASUS", "Legion")); }
}
