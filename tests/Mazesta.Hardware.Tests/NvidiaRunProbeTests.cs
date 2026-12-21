using Xunit; using Mazesta.Hardware.Nvidia;
namespace Mazesta.Hardware.Tests;

public class NvidiaRunProbeTests
{
    [Fact] public void Each_reason_the_driver_gives_is_counted_by_its_own_bit()
    {
        var c = NvidiaRunProbe.Count([0x4, 0x4 | 0x20, 0x40 | 0x8, 0x80, 0], 98, 350);
        Assert.Equal((5, 2, 1, 1, 1, 1), (c.Samples, c.PowerCap, c.SwThermal, c.HwSlowdown, c.HwThermal, c.PowerBrake)); Assert.Equal(98, c.SlowdownTempC);
    }
}
