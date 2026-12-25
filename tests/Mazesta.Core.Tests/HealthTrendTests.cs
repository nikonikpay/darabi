using Mazesta.Core.Hardware; using Mazesta.Core.Health; using Xunit;
namespace Mazesta.Core.Tests;

public class HealthTrendTests
{
    private static string Month(DateOnly d) => d.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);

    [Fact] public void A_hotter_part_at_the_same_load_is_told_after_two_months_and_not_before()
    {
        var t = new HealthTrend();
        for (int i = 1; i <= 5; i++) t.Add(new(2026, 9, i), "cpu-load|X", 70, 10);
        Assert.Equal(TrendState.TooLittle, HealthTrend.Judge("cpu-load", t.Months(Month)["cpu-load|X"]).State);
        for (int i = 1; i <= 5; i++) t.Add(new(2026, 12, i), "cpu-load|X", 79, 10);
        var v = HealthTrend.Judge("cpu-load", t.Months(Month)["cpu-load|X"]);
        Assert.Equal((TrendState.Worse, 9d, "2026-09", "2026-12"), (v.State, v.Change!.Value, v.From, v.To));
    }

    [Fact] public void A_month_with_a_few_readings_is_shown_but_not_judged()
    {
        var t = new HealthTrend(); t.Add(new(2026, 9, 1), "gpu-load|X", 60, 30); t.Add(new(2026, 10, 1), "gpu-load|X", 90, 2);
        var months = t.Months(Month)["gpu-load|X"];
        Assert.Equal(2, months.Count); Assert.Equal(TrendState.TooLittle, HealthTrend.Judge("gpu-load", months).State);
    }

    [Theory, InlineData("life", 98, 90, TrendState.Worse), InlineData("life", 98, 97, TrendState.Steady), InlineData("fan-cpu", 1500, 1100, TrendState.Worse), InlineData("fan-cpu", 1500, 1900, TrendState.Better), InlineData("cpu-idle", 45, 49, TrendState.Steady), InlineData("drive", 50, 40, TrendState.Better)]
    public void Each_kind_has_its_own_direction(string kind, double before, double after, TrendState expected)
        => Assert.Equal(expected, HealthTrend.Judge(kind, [new("1", before, 20, 3), new("2", after, 20, 3)]).State);

    [Fact] public void The_sampler_takes_a_load_only_once_it_has_lasted_and_keeps_idle_apart()
    {
        var cpu = new HardwareId("cpu"); SensorId Id(string n) => SensorId.Create(cpu, n);
        var node = new HardwareNode(cpu, HardwareKind.Cpu, HardwareVendor.Unknown, "X", null, true,
            [new(Id("t"), cpu, "t", SensorKind.Temperature, Unit.Celsius, SensorRole.CpuPackageTemp, 0), new(Id("l"), cpu, "l", SensorKind.Load, Unit.Percent, SensorRole.CpuTotalLoad, 1)]);
        var s = new TrendSampler(); var now = DateTimeOffset.UnixEpoch.AddYears(50);
        IReadOnlyList<(string Series, double Value)> At(int seconds, double temp, double load) => s.Take(now.AddSeconds(seconds), [node],
            [new(Id("t"), temp, now, DataQuality.Ok, ""), new(Id("l"), load, now, DataQuality.Ok, "")]);
        Assert.Equal([("cpu-idle|X", 40d)], At(0, 40, 5));
        Assert.Empty(At(20, 40, 5));                          // one reading a minute
        Assert.Empty(At(61, 55, 95));                         // the load has just begun
        Assert.Equal([("cpu-load|X", 80d)], At(122, 80, 95));
        Assert.Empty(At(183, 70, 5));                         // still hot from the load
        Assert.Equal([("cpu-idle|X", 45d)], At(244, 45, 5));
        Assert.Equal([("cpu-idle|X", 44d)], At(3900, 44, 5)); // the resting copy's hourly reading
    }

    /// <summary>Seen on a real PC: 71 degrees on three readings, one cool month, then 70 again is not a computer that got 13 degrees hotter.</summary>
    [Theory, InlineData(70.6, TrendState.TooLittle), InlineData(55, TrendState.Worse)]
    public void A_thin_month_already_as_hot_speaks_against_the_change(double thin, TrendState expected)
        => Assert.Equal(expected, HealthTrend.Judge("cpu-load", [new("1", thin, 3, 2), new("2", 56.8, 523, 2), new("3", 69.5, 77, 7)]).State);
}
