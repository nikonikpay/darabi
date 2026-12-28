using Mazesta.Hardware.Details; using Xunit;
namespace Mazesta.Hardware.Tests;

public class PciPartsTests
{
    private static PciNode Device(string name, uint address, string? disk = null) => new(name, address, false, [], disk);
    private static PciNode Port(params PciNode[] behind) => new("PCI Express Root Port", 0x10003, true, behind);

    [Fact] public void A_device_is_itself() => Assert.Equal(["LAN"], PciParts.Parts(Device("LAN", 0)));
    [Fact] public void A_card_and_its_sound_function_are_one_part_through_its_own_switch()
        => Assert.Equal(["RX card"], PciParts.Parts(Port(Port(Port(Device("Card audio", 1), Device("RX card", 0))))));
    [Fact] public void Several_devices_behind_a_port_are_all_named_and_an_nvme_controller_by_its_drive()
        => Assert.Equal(["Patriot P300", "LAN"], PciParts.Parts(Port(Device("NVM Express Controller", 0, "Patriot P300"), Device("LAN", 0x10000))));
    [Fact] public void An_empty_port_names_nothing() => Assert.Empty(PciParts.Parts(Port()));
}
