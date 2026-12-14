using Mazesta.Core.Wallpaper; using Xunit;
namespace Mazesta.Core.Tests;

public class WallpaperRulesTests
{
    private static readonly Box Screen = new(0, 0, 1920, 1080);
    private static readonly WallpaperPause.Machine Idle = new(false, false, false, false, false);
    private static string? Why(WallpaperSettings s, WallpaperPause.Machine m, params WallpaperPause.Window[] w) => WallpaperPause.Reason(s, m, Screen, w);

    [Fact] public void Nothing_on_screen_plays() => Assert.Null(Why(new(), Idle));
    [Fact] public void A_running_test_pauses() => Assert.Equal("busy", Why(new(), Idle with { Busy = true }));
    [Fact] public void Battery_pauses_only_when_asked() => Assert.Null(Why(new() { PauseOnBattery = false }, Idle with { OnBattery = true }));
    [Fact] public void A_full_screen_window_pauses_even_with_maximised_allowed() => Assert.Equal("fullscreen", Why(new() { PauseOnMaximized = false }, Idle, new WallpaperPause.Window(Screen, false)));
    [Fact] public void A_maximised_window_covers_only_its_own_screen()
    {
        var onSecond = new WallpaperPause.Window(new(1912, -8, 3848, 1040), true);
        Assert.Null(Why(new(), Idle, onSecond));
        Assert.Equal("covered", Why(new(), Idle, new WallpaperPause.Window(new(-8, -8, 1928, 1040), true)));
    }

    [Fact] public void Fill_cuts_the_overflow_evenly()
    {
        var p = WallpaperLayout.Place("fill", 1000, 1000, 1920, 1080);
        Assert.Equal((0, 1), (p.X, p.Width)); Assert.Equal(1080 / 1920.0, p.Height, 6); Assert.Equal((1 - p.Height) / 2, p.Y, 6);
    }
    [Fact] public void Fit_shows_all_of_it_centred() => Assert.Equal(new Box(420, 0, 1500, 1080), WallpaperLayout.Place("fit", 500, 500, 1920, 1080).Target);
    [Fact] public void Center_keeps_a_small_picture_its_size() => Assert.Equal(new Box(710, 290, 1210, 790), WallpaperLayout.Place("center", 500, 500, 1920, 1080).Target);

    [Fact] public void Settings_read_from_a_file_are_put_in_range()
    {
        var s = new WallpaperSettings { Mode = "x", Fit = "y", Volume = 500, SpeedPercent = 0, Library = ["a.mp4", "A.MP4", "b.exe"] }.Normalize();
        Assert.Equal(("same", "fill", 100, 25), (s.Mode, s.Fit, s.Volume, s.SpeedPercent)); Assert.Equal(["a.mp4"], s.Library);
    }
    [Fact] public void Rotation_walks_the_library_from_the_chosen_file()
    {
        var s = new WallpaperSettings { Source = "b.mp4", RotateMinutes = 5, Library = ["a.mp4", "b.mp4", "c.png"] };
        Assert.Equal(["b.mp4", "c.png", "a.mp4"], new[] { 0, 1, 2 }.Select(i => s.SourceFor("m", i)));
    }
}
