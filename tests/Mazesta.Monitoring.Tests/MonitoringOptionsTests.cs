using Xunit;
using Mazesta.Monitoring;
namespace Mazesta.Monitoring.Tests;
public class MonitoringOptionsTests
{
    [Theory, InlineData(0.05), InlineData(0.2), InlineData(0.5), InlineData(1), InlineData(5)]
    public void Overlay_choices_are_allowed_intervals(double s) { Assert.Contains(s, MonitoringOptions.OverlayRefreshSeconds); Assert.True(MonitoringOptions.IsAllowed(TimeSpan.FromSeconds(s))); }

    [Fact] public void Odd_sub_second_intervals_are_refused() => Assert.False(MonitoringOptions.IsAllowed(TimeSpan.FromSeconds(0.3)));
}
