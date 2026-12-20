using Xunit; using Mazesta.Core.Rgb; using Mazesta.Hardware.Rgb; using Xunit.Abstractions;
namespace Mazesta.Hardware.Tests;

public class LaptopKeyboardsTests(ITestOutputHelper output)
{
    // This desktop has no \\.\ATKACPI (open fails with error 2), so the query goes unanswered here and the framing is NOT verified by this test; where the driver does answer, a desktop must say the device is absent.
    [Fact] public void A_pc_without_the_asus_acpi_driver_is_left_alone_and_a_desktop_that_has_it_has_no_tuf_colour_device()
    {
        foreach (uint device in new[] { AsusTufAcpi.DeviceMode, AsusTufAcpi.DeviceMode2 })
        {
            bool answered = AsusTufKeyboard.TryQuery(device, out uint answer); output.WriteLine($"device 0x{device:X8}: answered={answered} answer=0x{answer:X8}");
            if (answered) Assert.False(AsusTufAcpi.Present(answer));
        }
    }
    [Fact] public void A_desktop_opens_no_laptop_keyboard() { Assert.Null(AsusTufKeyboard.Open("ASUSTeK COMPUTER INC.")); Assert.Null(LegionFourZoneKeyboard.Open("LENOVO", "Legion 5")); }
    [Fact] public void The_throttle_sends_the_first_at_once_and_folds_the_rest_into_the_newest()
    {
        var sent = new List<RgbColor[]>(); using var t = new PaintThrottle(80, c => { lock (sent) sent.Add(c); return true; });
        t.Submit([new(1, 0, 0)]); t.Submit([new(2, 0, 0)]); t.Submit([new(3, 0, 0)]);
        lock (sent) { Assert.Single(sent); Assert.Equal(1, sent[0][0].R); }
        Thread.Sleep(300); lock (sent) { Assert.Equal(2, sent.Count); Assert.Equal(3, sent[1][0].R); }
    }
}
