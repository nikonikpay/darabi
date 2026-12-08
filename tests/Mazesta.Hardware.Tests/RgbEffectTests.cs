using Mazesta.Core.Rgb; using Mazesta.Hardware.Rgb; using Xunit;
namespace Mazesta.Hardware.Tests;

public class RgbEffectTests
{
    [Fact] public void A_universal_effect_finds_the_name_each_maker_gives_it()
    {
        Assert.Equal("Rainbow Wave", RgbEffects.NativeName(["Direct", "Static", "Rainbow Wave"], RgbEffects.Rainbow));
        Assert.Equal("Pulse", RgbEffects.NativeName(["Direct", "pulse"], RgbEffects.Breathing) is "pulse" ? "Pulse" : null);
        Assert.Null(RgbEffects.NativeName(["Direct", "Static"], RgbEffects.Cycle)); Assert.Null(RgbEffects.NativeName(["Rainbow"], RgbEffects.Static));
        Assert.Equal(RgbEffects.Rainbow, RgbEffects.Universal("rainbow")); Assert.Null(RgbEffects.Universal("Comet"));
        Assert.True(RgbEffects.Covered("Spectrum Cycle")); Assert.False(RgbEffects.Covered("Comet"));
    }

    [Fact] public void A_rainbow_spreads_over_the_strip_and_moves_with_time()
    {
        var a = RgbFrames.Frame(RgbEffects.Rainbow, 0, 12, new RgbColor(255, 0, 0), null, 50, 100); var b = RgbFrames.Frame(RgbEffects.Rainbow, 1, 12, new RgbColor(255, 0, 0), null, 50, 100);
        Assert.Equal(12, a.Length); Assert.True(a.Distinct().Count() > 6); Assert.NotEqual(a, b);
        Assert.Equal(new RgbColor(255, 0, 0), a[0]);   // hue 0 is red
    }

    [Fact] public void Breathing_goes_dark_and_back_and_a_flash_is_on_or_off()
    {
        var c = new RgbColor(200, 100, 50);
        Assert.Equal(new RgbColor(0, 0, 0), RgbFrames.Frame(RgbEffects.Breathing, 0, 3, c, null, 50, 100)[0]);
        var peak = RgbFrames.Frame(RgbEffects.Breathing, 1 / (0.2 + 0.9) / 0.5 * 0.5, 3, c, null, 50, 100)[0]; Assert.True(peak.R > 190);
        Assert.Equal(c, RgbFrames.Frame(RgbEffects.Flash, 0, 2, c, null, 50, 100)[1]);
        Assert.Equal(new RgbColor(0, 0, 0), RgbFrames.Frame(RgbEffects.Flash, 0.6 / (0.2 + 0.9), 2, c, null, 50, 100)[1]);
    }

    [Fact] public void Random_gives_each_led_its_own_colour_and_is_repeatable()
    {
        var a = RgbFrames.Frame(RgbEffects.Random, 2.5, 30, new RgbColor(255, 0, 0), null, 50, 100);
        Assert.True(a.Distinct().Count() > 20); Assert.Equal(a, RgbFrames.Frame(RgbEffects.Random, 2.5, 30, new RgbColor(255, 0, 0), null, 50, 100));
        Assert.NotEqual(a, RgbFrames.Frame(RgbEffects.Random, 4, 30, new RgbColor(255, 0, 0), null, 50, 100));
        var pal = new[] { new RgbColor(255, 0, 0), new RgbColor(0, 0, 255) };
        Assert.All(RgbFrames.Frame(RgbEffects.Random, 7, 30, pal[0], pal, 50, 100), c => Assert.Equal(0, c.G));   // only the chosen colours and what lies between them
    }

    [Fact] public void Sound_fills_each_line_as_far_as_it_is_loud_and_the_screen_lies_across_it()
    {
        RgbColor red = new(200, 0, 0), blue = new(0, 0, 200), dark = new(0, 0, 0);
        Assert.Equal([red, red, dark, dark, red, red, dark, dark], RgbFrames.Meter(0.5, [4, 4], red, null, 100));
        Assert.Equal([dark, dark, red, red], RgbFrames.Meter(0.5, [4], red, null, 100, "rtl"));
        Assert.Equal([red, blue], RgbFrames.Across([red, red, blue, blue], [2], 100));
        Assert.Equal([blue, red], RgbFrames.Across([red, red, blue, blue], [2], 100, "rtl"));
        Assert.Equal([new RgbColor(100, 0, 100)], RgbFrames.Across([red, red, blue, blue], [1], 100));
        Assert.Equal([dark, dark], RgbFrames.Across([], [2], 100));
    }

    [Fact] public void Chase_is_a_lit_band_with_dark_ends_that_moves_along_the_strip()
    {
        var red = new RgbColor(255, 0, 0); var f0 = RgbFrames.Frame(RgbEffects.Chase, 0, 40, red, null, 50, 100);
        Assert.Contains(f0, c => c == default); Assert.Contains(f0, c => c.R > 200);
        Assert.NotEqual(f0, RgbFrames.Frame(RgbEffects.Chase, 1, 40, red, null, 50, 100));
        Assert.NotEqual(RgbFrames.Frame(RgbEffects.Chase, 1, 40, red, null, 50, 100, "ltr"), RgbFrames.Frame(RgbEffects.Chase, 1, 40, red, null, 50, 100, "rtl"));
    }

    [Fact] public void Brightness_dims_every_frame()
        => Assert.Equal(new RgbColor(100, 50, 25), RgbFrames.Frame(RgbEffects.Static, 0, 1, new RgbColor(200, 100, 50), null, 50, 50)[0]);

    [Fact] public void Rainbow_and_cycle_ignore_the_palette_and_only_flow_moves_it()
    {
        var pal = new[] { new RgbColor(255, 0, 0), new RgbColor(0, 0, 255) };
        var rb = RgbFrames.Frame(RgbEffects.Rainbow, 0, 6, pal[0], pal, 50, 100);
        Assert.Contains(rb, c => c.G > 200);   // the whole wheel, green included, though the palette has none
        Assert.Equal(RgbFrames.Frame(RgbEffects.Cycle, 3, 4, pal[0], null, 50, 100), RgbFrames.Frame(RgbEffects.Cycle, 3, 4, pal[0], pal, 50, 100));
        var fl = RgbFrames.Frame(RgbEffects.Flow, 0, 6, pal[0], pal, 50, 100); Assert.All(fl, c => Assert.Equal(0, c.G));
        Assert.NotEqual(fl, RgbFrames.Frame(RgbEffects.Flow, 1, 6, pal[0], pal, 50, 100));
    }

    [Fact] public void Flow_on_a_single_light_takes_the_colours_in_turn()
    {
        var pal = new[] { new RgbColor(255, 0, 0), new RgbColor(0, 0, 255) };
        Assert.NotEqual(RgbFrames.Frame(RgbEffects.Flow, 0, 1, pal[0], pal, 30, 100)[0], RgbFrames.Frame(RgbEffects.Flow, 1, 1, pal[0], pal, 30, 100)[0]);
    }

    [Fact] public void A_gradient_runs_from_the_first_colour_to_the_last_and_a_palette_replaces_the_colour_wheel()
    {
        var palette = RgbPalettes.Find("sunset")!.Colors.Select(RgbColor.Parse).OfType<RgbColor>().ToList();
        var g = RgbFrames.Gradient(palette, 9); Assert.Equal(palette[0], g[0]); Assert.Equal(palette[^1], g[^1]); Assert.Equal(palette[1], g[4]);
        var r = RgbFrames.Frame(RgbEffects.Flow, 0, 3, palette[0], palette, 50, 100); Assert.Equal(palette[0], r[0]);
        Assert.Single(RgbFrames.Gradient([new RgbColor(1, 2, 3)], 1)); Assert.Equal(3, RgbFrames.Gradient(palette, 3).Length);
    }

    [Fact] public void Each_line_of_a_device_shows_the_whole_gradient_and_the_whole_travelling_effect()
    {
        var pal = new[] { new RgbColor(255, 0, 0), new RgbColor(0, 0, 255) };
        var g = RgbFrames.Gradient(pal, [4, 3]); Assert.Equal(7, g.Length); Assert.Equal(pal[0], g[0]); Assert.Equal(pal[1], g[3]); Assert.Equal(pal[0], g[4]); Assert.Equal(pal[1], g[6]);
        var r = RgbFrames.Gradient(pal, [4, 3], "rtl"); Assert.Equal(pal[1], r[0]); Assert.Equal(pal[0], r[3]);
        var f = RgbFrames.Frame(RgbEffects.Flow, 0.3, [8, 8], pal[0], pal, 50, 100); Assert.Equal(f[..8], f[8..]);
        Assert.NotEqual(f, RgbFrames.Frame(RgbEffects.Flow, 0.3, [8, 8], pal[0], pal, 50, 100, "rtl"));
        Assert.Equal(16, RgbFrames.Frame(RgbEffects.Random, 1, [8, 8], pal[0], null, 50, 100).Distinct().Count());   // an effect that does not travel is not repeated
    }

    [Fact] public void A_mode_is_told_the_direction_only_in_a_way_it_takes()
    {
        Assert.Equal(1u, RgbSession.ModeDirection(RgbModeFlags.DirectionLr, "ltr")); Assert.Equal(0u, RgbSession.ModeDirection(RgbModeFlags.DirectionLr, "btt"));
        Assert.Equal(3u, RgbSession.ModeDirection(RgbModeFlags.DirectionLr | RgbModeFlags.DirectionUd, "ttb")); Assert.Equal(2u, RgbSession.ModeDirection(RgbModeFlags.DirectionUd, "rtl"));
        Assert.Null(RgbSession.ModeDirection(RgbModeFlags.Speed, "ltr"));
        Assert.Equal(["Rainbow", "Rainbow Wave"], RgbEffects.NativeNames(["Rainbow Wave", "Direct", "Rainbow"], RgbEffects.Rainbow));
    }

    [Fact] public void Every_palette_has_two_or_more_valid_colours()
    {
        foreach (var p in RgbPalettes.All) { Assert.True(p.Colors.Count >= 2, p.Id); Assert.All(p.Colors, c => Assert.NotNull(RgbColor.Parse(c))); }
        Assert.Equal(RgbPalettes.All.Count, RgbPalettes.All.Select(p => p.Id).Distinct().Count());
    }

    [Fact] public void A_spectrum_made_from_a_chosen_colour_is_taken_only_when_it_is_well_formed()
    {
        Assert.Equal(3, RgbPalettes.Find("custom:#ff0000,#00ff00,#0000ff")!.Colors.Count);
        Assert.Null(RgbPalettes.Find("custom:#ff0000")); Assert.Null(RgbPalettes.Find("custom:#ff0000,red")); Assert.Null(RgbPalettes.Find("custom:#111111,#222222,#333333,#444444,#555555,#666666,#777777"));
    }
}
