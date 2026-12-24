using Mazesta.Core.Rgb; using Mazesta.Hardware.Rgb; using Xunit;
namespace Mazesta.Hardware.Tests;

public class RgbShownTests
{
    private static RgbMode Mode(string name, uint colorMode) => new(name, 0, RgbModeFlags.None, 0, 0, 0, 0, 0, 0, 0, 0, 0, colorMode, []);
    private static RgbDevice Device(int leds, params RgbMode[] modes) => new(0, RgbKind.Memory, "Stick", "V", "", "bus", modes, 0, leds, [.. Enumerable.Repeat(new RgbColor(1, 2, 3), leds)], []);
    private static readonly RgbDevice PerLed = Device(8, Mode("Direct", 1), Mode("Rainbow Wave", 0)), Plain = Device(8, Mode("Static", 2), Mode("Breathing", 2));

    [Fact] public void The_devices_own_look_comes_before_the_one_for_all_and_dark_before_both()
    {
        var s = new RgbScene { All = new("#ff0000", "Rainbow", 80, 60, Direction: "rtl") };
        var all = RgbShown.Of(PerLed, s)!; Assert.Equal(("Rainbow", 80, 60, true), (all.Fx, all.Speed, all.Bright, all.Back));
        s.Devices["V|Stick|bus"] = new("#00ff00"); Assert.Equal(["#00ff00"], RgbShown.Of(PerLed, s)!.Colors);
        s.Dark = true; Assert.Equal(["#000000"], RgbShown.Of(PerLed, s)!.Colors);
    }

    [Fact] public void An_effect_the_device_cannot_do_is_not_drawn_on_it()
    {
        Assert.Null(RgbShown.Of(Plain, new() { All = new("#ff0000", "Rainbow") }));
        Assert.Equal("Breathing", RgbShown.Of(Plain, new() { All = new("#ff0000", "Breathing") })!.Fx);
        Assert.Null(RgbShown.Of(PerLed, new())); Assert.Null(RgbShown.Of(PerLed, new() { All = new(Mode: "Comet") })); Assert.Null(RgbShown.Of(PerLed, new() { All = new(Leds: ["#ff0000"]) }));
    }

    [Fact] public void Several_still_colours_lie_side_by_side_or_take_turns_on_one_light()
    {
        var s = new RgbScene { All = new(Palette: "fire") };
        Assert.Equal(("Static", 3), (RgbShown.Of(PerLed, s)!.Fx, RgbShown.Of(PerLed, s)!.Colors.Count));
        Assert.Equal("Flow", RgbShown.Of(Device(1, Mode("Direct", 1)), s)!.Fx);
        Assert.Equal(["#ff0000"], RgbShown.Of(Plain, s)!.Colors);
        Assert.Equal("Static", RgbShown.Of(PerLed, new() { All = new("#0000ff", "Flow") })!.Fx);
    }
}
