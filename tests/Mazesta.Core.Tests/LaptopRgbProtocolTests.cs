using Xunit; using Mazesta.Core.Rgb;
namespace Mazesta.Core.Tests;

public class LaptopRgbProtocolTests
{
    [Fact] public void Tuf_query_is_dsts_with_the_device_id() => Assert.Equal(Convert.FromHexString("4453545308000000" + "56001000" + "00000000"), AsusTufAcpi.Query(AsusTufAcpi.DeviceMode));
    // kernel: arg0 = 0xb3 | mode << 8 | r << 16 | g << 24, arg1 = b | speed << 8
    [Fact] public void Tuf_colour_is_devs_with_the_kernels_argument_layout() => Assert.Equal(Convert.FromHexString("444556530C000000" + "5A001000" + "B3001122" + "33EB0000"), AsusTufAcpi.SetColor(AsusTufAcpi.DeviceMode2, 0x11, 0x22, 0x33));
    [Fact] public void Tuf_never_saves_to_the_bios() => Assert.All(new[] { AsusTufAcpi.SetColor(AsusTufAcpi.DeviceMode, 255, 0, 0), AsusTufAcpi.SetColor(AsusTufAcpi.DeviceMode2, 0, 255, 0) }, f => Assert.Equal(0xB3, f[12]));
    [Fact] public void Tuf_presence_is_the_kernels_bit() { Assert.True(AsusTufAcpi.Present(0x00010000)); Assert.True(AsusTufAcpi.Present(0x00030001)); Assert.False(AsusTufAcpi.Present(0)); Assert.False(AsusTufAcpi.Present(0xFFFFFFFE)); Assert.True(AsusTufAcpi.Took(1)); Assert.False(AsusTufAcpi.Took(0)); }

    // The answer read on a ROG Strix G713RW: type 2 (four zones) at byte 9, light bar (bit 1) at byte 13.
    private const string G713Reply = "5D052031002003010002220501024603150000";
    [Fact] public void Rog_reply_says_four_zones_and_a_light_bar() => Assert.True(AsusFourZone.FourZoneReply(Convert.FromHexString(G713Reply)));
    [Fact] public void Rog_reply_of_a_per_key_keyboard_or_of_nothing_is_not_driven()
    {
        var perKey = Convert.FromHexString(G713Reply); perKey[9] = 0x03;
        Assert.Null(AsusFourZone.FourZoneReply(perKey)); Assert.Null(AsusFourZone.FourZoneReply(new byte[64])); Assert.Null(AsusFourZone.FourZoneReply([0x5D, 0x05]));
    }
    [Fact] public void Rog_frame_has_four_zones_then_the_light_bar_right_to_left()
    {
        var r = AsusFourZone.Frame([1, 1, 1, 2, 2, 2, 3, 3, 3, 4, 4, 4], [10, 10, 10, 11, 11, 11, 12, 12, 12, 13, 13, 13, 14, 14, 14, 15, 15, 15]);
        Assert.Equal(64, r.Length); Assert.Equal(new byte[] { 0x5D, 0xBC, 0x00, 0x01, 0x04, 0, 0, 0, 0 }, r[..9]);
        Assert.Equal(new byte[] { 1, 1, 1, 2, 2, 2, 3, 3, 3, 4, 4, 4, 0, 0, 0, 0, 0, 0, 15, 15, 15, 14, 14, 14, 13, 13, 13, 12, 12, 12, 11, 11, 11, 10, 10, 10 }, r[9..45]); Assert.All(r[45..], b => Assert.Equal(0, b));
    }
    [Fact] public void Rog_mode_report_carries_colour_and_speed() => Assert.Equal(new byte[] { 0x5D, 0xB3, 0, 0x01, 9, 8, 7, 0xEB, 0 }, AsusFourZone.Mode(AsusFourZone.Breathing, 9, 8, 7, AsusFourZone.SpeedNormal)[..9]);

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
