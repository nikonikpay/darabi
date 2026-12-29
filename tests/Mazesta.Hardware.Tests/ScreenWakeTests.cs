using Mazesta.Hardware.Rgb; using Xunit;
namespace Mazesta.Hardware.Tests;

public class ScreenWakeTests
{
    [Fact] public void The_screen_coming_back_is_a_wake() { Assert.True(ScreenWakeSignal.CameBack(0, 1)); Assert.True(ScreenWakeSignal.CameBack(0, 2)); }
    [Fact] public void The_first_state_heard_and_a_screen_that_only_dims_are_not() { Assert.False(ScreenWakeSignal.CameBack(-1, 1)); Assert.False(ScreenWakeSignal.CameBack(1, 2)); Assert.False(ScreenWakeSignal.CameBack(2, 1)); Assert.False(ScreenWakeSignal.CameBack(1, 0)); }
}
