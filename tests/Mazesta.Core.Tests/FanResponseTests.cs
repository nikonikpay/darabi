using Mazesta.Core.Fans; using Xunit; using Mazesta.Core.Rgb;
namespace Mazesta.Core.Tests;

public class FanResponseTests
{
    private static void Run(FanResponse r, double written, double duty, double rpm, ref long now, int ticks) { for (int i = 0; i < ticks; i++) { r.Observe(written, duty, rpm, now); now += 2000; } }

    [Fact] public void A_duty_that_does_not_stay_is_written_again_and_then_named()
    {
        var r = new FanResponse();
        r.Observe(60, 30, 900, 0); Assert.True(r.Lost); Assert.Null(r.Problem);
        r.Observe(60, 30, 900, 2000); r.Observe(60, 30, 900, 4000); Assert.Equal(FanResponse.Overridden, r.Problem);
        r.Observe(60, 60, 900, 6000); Assert.False(r.Lost); Assert.Null(r.Problem);
    }

    [Fact] public void No_duty_read_after_a_write_is_a_write_that_did_not_take()
    {
        var r = new FanResponse(); r.Observe(60, null, 900, 0); Assert.True(r.Lost);
        r.Observe(60, null, 900, 2000); r.Observe(60, null, 900, 4000); Assert.Equal(FanResponse.Overridden, r.Problem);
    }

    [Fact] public void A_speed_that_does_not_move_with_a_big_step_is_named()
    {
        var r = new FanResponse(); long now = 0;
        Run(r, 40, 40, 1000, ref now, 6); Run(r, 80, 80, 1010, ref now, 6);
        Assert.Equal(FanResponse.Unmoved, r.Problem);
        Run(r, 100, 100, 1900, ref now, 6);
        Assert.Null(r.Problem);
    }

    [Fact] public void A_fan_that_follows_or_a_low_step_is_not_named()
    {
        var r = new FanResponse(); long now = 0;
        Run(r, 40, 40, 900, ref now, 6); Run(r, 80, 80, 1600, ref now, 6); Assert.Null(r.Problem);
        var low = new FanResponse(); now = 0;
        Run(low, 20, 20, 500, ref now, 6); Run(low, 45, 45, 500, ref now, 6); Assert.Null(low.Problem);
    }

    [Theory, InlineData(false, false, true), InlineData(false, true, true), InlineData(true, false, false), InlineData(true, true, true)]
    public void A_laptop_is_searched_by_itself_only_when_asked(bool laptop, bool ticked, bool allowed) =>
        Assert.Equal(allowed, new RgbScene { Enabled = true, LaptopAuto = ticked }.MayStartByItself(laptop));
}
