using Mazesta.Core.Hardware; using Mazesta.Hardware.Cpu; using Xunit;
namespace Mazesta.Hardware.Tests;

public class WindowsCpuClocksTests
{
    private static readonly HardwareNode Cpu = new(new("cpu/0"), HardwareKind.Cpu, HardwareVendor.Intel, "Intel Core i5-12600K", null, true, []);

    [Fact] public void The_cores_of_a_hybrid_are_counted_apart_by_kind()
        => Assert.Equal(["P-Core #1 (Effective)", "P-Core #2 (Effective)", "E-Core #1 (Effective)"], WindowsCpuClocks.Sensors(Cpu, [(0, 0b11, 1), (0, 0b1100, 1), (0, 0b10000, 0)]).Select(c => c.Sensor.Name));
    [Fact] public void One_kind_of_core_has_plain_names() => Assert.Equal(["Core #1 (Effective)", "Core #2 (Effective)"], WindowsCpuClocks.Sensors(Cpu, [(0, 1, 0), (0, 2, 0)]).Select(c => c.Sensor.Name));
    [Fact] public void A_core_s_clock_is_the_mean_of_its_threads_and_missing_when_one_is()
    {
        var read = new Dictionary<(int, int), double> { [(0, 2)] = 4000, [(0, 3)] = 1000 };
        Assert.Equal(2500, WindowsCpuClocks.OfCore(read, 0, 0b1100)); Assert.Null(WindowsCpuClocks.OfCore(read, 0, 0b11100)); Assert.Null(WindowsCpuClocks.OfCore(read, 1, 0b1100));
    }
}
