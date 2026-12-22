using Xunit;
using Mazesta.Core.Tray;
namespace Mazesta.Core.Tests;

public class WheelTests
{
    [Theory, InlineData(0, -100, 0), InlineData(100, -100, 1), InlineData(100, 0, 2), InlineData(0, 100, 4), InlineData(-100, 0, 6), InlineData(-100, -100, 7), InlineData(-5, -100, 0), InlineData(-3000, 20, 6)]
    public void Options_go_clockwise_from_the_top(double x, double y, int option) => Assert.Equal(option, Wheel.At(x, y, 40, 8));
    [Fact] public void The_middle_is_no_option() { Assert.Null(Wheel.At(10, -20, 40, 8)); Assert.Null(Wheel.At(0, 0, 0.1, 8)); }
    [Fact] public void Letting_go_runs_closes_or_stays() { Assert.Equal(WheelEnd.Run, Wheel.LetGo(3, 50)); Assert.Equal(WheelEnd.Stay, Wheel.LetGo(null, 120)); Assert.Equal(WheelEnd.Close, Wheel.LetGo(null, 900)); }
}
