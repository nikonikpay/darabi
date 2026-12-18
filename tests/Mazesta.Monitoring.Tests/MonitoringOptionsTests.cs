using Xunit;
using Mazesta.Monitoring;
namespace Mazesta.Monitoring.Tests;
public class MonitoringOptionsTests
{
    [Theory, InlineData(0.05), InlineData(0.2), InlineData(0.4), InlineData(0.75), InlineData(1), InlineData(2.5), InlineData(10)]
    public void Overlay_refresh_is_any_time_between_the_limits(double s) => Assert.True(MonitoringOptions.IsOverlayAllowed(TimeSpan.FromSeconds(s)));

    [Theory, InlineData(0.01), InlineData(0.04), InlineData(11), InlineData(15)]
    public void Times_outside_the_limits_are_refused(double s) => Assert.False(MonitoringOptions.IsOverlayAllowed(TimeSpan.FromSeconds(s)));

    [Fact] public void The_apps_own_whole_second_intervals_stay() { Assert.True(MonitoringOptions.IsAllowed(TimeSpan.FromSeconds(30))); Assert.False(MonitoringOptions.IsAllowed(TimeSpan.FromSeconds(29))); }
}
