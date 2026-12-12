using Mazesta.Core.Rgb; using Xunit;
namespace Mazesta.Core.Tests;

public class RgbScanTests
{
    [Fact] public void A_full_find_misses_nothing() => Assert.Empty(RgbScan.Missing(["Motherboard", "Memory", "Graphics"], ["NVIDIA GeForce RTX 4070"]));
    [Fact] public void A_card_of_its_own_with_no_lights_found_is_listed() => Assert.Equal(["Graphics"], RgbScan.Missing(["Motherboard", "Memory"], ["NVIDIA GeForce RTX 4070"]));
    [Fact] public void Built_in_graphics_alone_is_not_expected_among_the_lights() => Assert.Empty(RgbScan.Missing(["Motherboard", "Memory"], ["AMD Radeon(TM) Graphics", "Intel(R) UHD Graphics 770"]));
    [Fact] public void Nothing_found_lists_the_board_and_the_memory() => Assert.Equal(["Motherboard", "Memory"], RgbScan.Missing([], []));
    [Fact] public void An_asus_neo_controller_is_found_only() => Assert.Equal([new RgbFoundOnly("Motherboard", "TUF GAMING X870-PRO WIFI7 W NEO", "ASUS Aura NEO, USB 0B05:1CD2")], RgbUnlisted.Find([@"USB\VID_0B05&PID_1CD2\9876543210"], "TUF GAMING X870-PRO WIFI7 W NEO ", []));
    [Fact] public void A_controller_the_server_lists_is_not_found_only() => Assert.Empty(RgbUnlisted.Find([@"USB\VID_0B05&PID_1CD2"], "Board", [@"HID: \?\HID#VID_0B05&PID_1CD2&MI_01#x"]));
    [Fact] public void A_controller_that_is_not_there_is_not_listed() => Assert.Empty(RgbUnlisted.Find([@"USB\VID_0B05&PID_19AF"], "Board", []));
    [Fact] public void The_board_without_a_name_is_named_by_its_kind() => Assert.Equal("Motherboard", RgbUnlisted.Find([@"USB\VID_0B05&PID_1CD2"], null, []).Single().Name);
}
