using LibreHardwareMonitor.Hardware; using Xunit; using Mazesta.Hardware.Lhm; using Mazesta.Hardware.Tests.Fakes;
namespace Mazesta.Hardware.Tests;

public class AmdPmTableTests
{
    private static float[] Table()
    {
        var t = new float[505];
        foreach (var (i, v) in new (int, float)[] { (0, 142), (1, 71), (2, 95), (3, 38), (4, 95), (5, 57), (8, 140), (42, 48), (43, 64), (46, 15), (47, 16), (48, 1200), (50, 1067), (51, 1067), (64, 2), (65, 1), (129, 15), (130, 4.2f) }) t[i] = v;
        return t;
    }
    private static Dictionary<(SensorType, string), float?> Read(float[] table)
    {
        var pm = new AmdPmTable(new FakeHardware(HardwareType.Cpu, "/amdcpu/0", "AMD Ryzen 9 3950X"), 0x240803, () => table);
        pm.Update();
        return pm.Sensors.ToDictionary(s => (s.SensorType, s.Name), s => s.Value);
    }

    [Fact] public void Values_come_from_their_places_in_the_table()
    {
        var s = Read(Table());
        Assert.Equal(71, s[(SensorType.Power, "CPU PPT")]); Assert.Equal(50, s[(SensorType.Load, "PPT Limit Used")]!.Value, 1);
        Assert.Equal(48, s[(SensorType.Current, "Core (SVI2 TFN)")]); Assert.Equal(64, s[(SensorType.Power, "Core (SVI2 TFN)")]);
        Assert.Equal(80, s[(SensorType.Power, "Core + SoC (SVI2 TFN)")]); Assert.Equal(4200, s[(SensorType.Clock, "Core Frequency Limit")]!.Value, 0);
        Assert.Equal(2f * (1 << 30), s[(SensorType.Throughput, "DRAM Read")]);
    }
    [Fact] public void A_table_that_did_not_read_gives_no_values() { Assert.All(Read([]).Values, v => Assert.Null(v)); Assert.All(Read(new float[505]).Values, v => Assert.Null(v)); }
}
