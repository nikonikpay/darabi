using Mazesta.Diagnostics; using Xunit;
namespace Mazesta.Diagnostics.Tests;

[Collection("Simulations")]   // alone: the state is the whole process's, and another test's gate would change it
public class FullSpeedTests
{
    [Fact] public void Windows_may_slow_the_program_to_save_power_except_while_a_load_holds_the_gate()
    {
        if (FullSpeed.IsOn() is null) return;   // a Windows without the call
        var gate = new WorkloadGate(); Assert.False(FullSpeed.IsOn());
        using (gate.TryEnter(Workload.Benchmark)) Assert.True(FullSpeed.IsOn());
        Assert.False(FullSpeed.IsOn());
    }
}
