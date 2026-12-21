using Mazesta.Core.Health.Checkup; using Xunit;
namespace Mazesta.Core.Tests;

public class DriveHeatTests
{
    [Fact] public void Hot_memory_is_flagged_and_memory_without_a_sensor_is_not()
    {
        Assert.Null(MemoryCheck.Heat(null)); Assert.Null(MemoryCheck.Heat(69));
        Assert.Equal(FindingLevel.Attention, MemoryCheck.Heat(70)!.Level); Assert.Equal(FindingLevel.Problem, MemoryCheck.Heat(80)!.Level);
    }
    [Theory, InlineData(60), InlineData(70)] public void A_drive_at_or_under_70_is_not_flagged(double c) => Assert.Null(DriveCheck.Heat("X", c));
    [Fact] public void Over_70_is_a_warning_and_from_80_a_problem()
    {
        Assert.Equal(FindingLevel.Attention, DriveCheck.Heat("X", 71)!.Level);
        var hot = DriveCheck.Heat("X", 80)!; Assert.Equal(FindingLevel.Problem, hot.Level); Assert.Equal(FindingCode.DriveHot, hot.Code); Assert.Equal(80, hot.Measures[0].Value);
    }
}
