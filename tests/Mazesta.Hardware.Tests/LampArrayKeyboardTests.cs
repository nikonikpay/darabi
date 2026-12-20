using Xunit; using Mazesta.Hardware.Rgb;
namespace Mazesta.Hardware.Tests;

public class LampArrayKeyboardTests
{
    // Runs the whole hand-made WinRT path (activation factories, GetDeviceSelector, FindAllAsync, the wait, the list) against this Windows: null would mean a call failed.
    [Fact] public void Windows_answers_the_device_search() => Assert.NotNull(LampArrayKeyboard.Listed());
    [Fact] public void No_maker_and_no_match_find_nothing() { Assert.Null(LampArrayKeyboard.Find("", "ROG")); Assert.Null(LampArrayKeyboard.Find("Contoso", "Legion")); }
    [Fact] public void A_device_is_made_for_the_list_with_its_lamps() { var d = LampArrayKeyboard.Device(new("x", Mazesta.Core.Rgb.LampFamily.Asus, 0x0B05, 0x19B6), 3, [new(1, 2, 3)]); Assert.Equal(LampArrayKeyboard.Base, d.Index); Assert.Equal(3, d.Colors.Count); Assert.Equal(3u, d.Zones[0].LedsCount); Assert.True(d.Modes[0].PerLed); Assert.Contains("not yet tested", d.Description); }
}
