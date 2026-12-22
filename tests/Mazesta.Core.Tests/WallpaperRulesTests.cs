using Mazesta.Core.Wallpaper; using Xunit;
namespace Mazesta.Core.Tests;

public class WallpaperRulesTests
{
    private static readonly Box Screen = new(0, 0, 1920, 1080);
    private static readonly WallpaperPause.Machine Idle = new(false, false, false, false, false);
    private static string? Why(WallpaperSettings s, WallpaperPause.Machine m, params WallpaperPause.Window[] w) => WallpaperPause.Reason(s, m, Screen, new(0, 0, 1920, 1040), w);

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
        var p = WallpaperLayout.Place("fill", "center", 1000, 1000, 1920, 1080);
        Assert.Equal((0, 1), (p.X, p.Width)); Assert.Equal(1080 / 1920.0, p.Height, 6); Assert.Equal((1 - p.Height) / 2, p.Y, 6);
    }
    [Fact] public void Fit_shows_all_of_it_centred() => Assert.Equal(new Box(420, 0, 1500, 1080), WallpaperLayout.Place("fit", "center", 500, 500, 1920, 1080).Target);
    [Fact] public void Center_keeps_a_small_picture_its_size() => Assert.Equal(new Box(710, 290, 1210, 790), WallpaperLayout.Place("center", "center", 500, 500, 1920, 1080).Target);

    [Fact] public void Settings_read_from_a_file_are_put_in_range()
    {
        var s = new WallpaperSettings { Mode = "x", Fit = "y", Volume = 500, SpeedPercent = 0, Library = ["a.mp4", "A.MP4", "b.exe"] }.Normalize();
        Assert.Equal(("same", "fill", 100, 25), (s.Mode, s.Fit, s.Volume, s.SpeedPercent)); Assert.Equal(["a.mp4"], s.Library);
    }
    [Fact] public void Rotation_walks_the_library_from_the_chosen_file()
    {
        var s = new WallpaperSettings { Source = "b.mp4", RotateMinutes = 5, Library = ["a.mp4", "b.mp4", "c.png"] };
        Assert.Equal(["b.mp4", "c.png", "a.mp4"], new[] { 0, 1, 2 }.Select(i => s.SourceFor("m", i, 0, _ => true)));
    }

    // ---- several screens: the primary in the middle, a portrait one to its left (negative coordinates), a third to the right and lower
    private static readonly WallpaperMonitor Left = new("L", new(-1080, -200, 0, 1720), false), Main = new("M", new(0, 0, 2560, 1440), true), Right = new("R", new(2560, 300, 4480, 1380), false);
    private static List<WallpaperPlace> Plan(WallpaperSettings s, int step = 0, params string[] gone) => WallpaperPlan.For(s.Normalize(), [Left, Main, Right], step, 7, p => !gone.Contains(p));

    [Fact] public void The_same_file_goes_to_every_screen_and_is_heard_once()
    {
        var p = Plan(new() { Source = "a.mp4", Volume = 40 });
        Assert.Equal([Left.Bounds, Main.Bounds, Right.Bounds], p.Select(x => x.Bounds)); Assert.Equal([0, 40, 0], p.Select(x => x.Volume));
    }
    [Fact] public void Spanning_covers_from_the_leftmost_to_the_rightmost_screen()
    {
        var p = Assert.Single(Plan(new() { Mode = "span", Source = "a.mp4", Volume = 40 }));
        Assert.Equal((new Box(-1080, -200, 4480, 1720), 40), (p.Bounds, p.Volume));
    }
    [Fact] public void Each_screen_has_its_own_file_and_look_and_the_rest_the_common_one()
    {
        var p = Plan(new() { Mode = "each", Source = "a.mp4", Brightness = 80, PerMonitor = { ["L"] = "b.png" }, Looks = { ["L"] = new("fit", "top", 100, 50) } });
        Assert.Equal(["b.png", "a.mp4", "a.mp4"], p.Select(x => x.Source)); Assert.Equal(new("fit", "top", 100, 50), p[0].Look); Assert.Equal(80, p[1].Look.Brightness);
    }
    [Fact] public void A_screens_own_look_waits_while_all_show_the_same() => Assert.Equal("fill", Plan(new() { Source = "a.mp4", Looks = { ["L"] = new("fit") } })[0].Look.Fit);
    [Fact] public void Sound_comes_from_the_chosen_screen_or_from_one_that_has_a_video()
    {
        Assert.Equal([0, 0, 40], Plan(new() { Source = "a.mp4", Volume = 40, SoundMonitor = "R" }).Select(x => x.Volume));
        Assert.Equal([40, 0, 0], Plan(new() { Mode = "each", Source = "a.png", Volume = 40, PerMonitor = { ["L"] = "b.mp4" } }).Select(x => x.Volume));
        Assert.Equal([0, 40, 0], Plan(new() { Source = "a.mp4", Volume = 40, SoundMonitor = "unplugged" }).Select(x => x.Volume));
    }
    [Fact] public void Changing_passes_over_a_file_that_is_gone() => Assert.Equal("c.png", Plan(new() { Source = "a.mp4", Library = ["a.mp4", "b.mp4", "c.png"] }, 1, "b.mp4")[0].Source);
    [Fact] public void Shuffled_every_file_comes_once_before_any_again()
    {
        string[] files = ["a.png", "b.png", "c.png", "d.png", "e.png"];
        Assert.Equal(files, Enumerable.Range(0, 5).Select(i => Plan(new() { Source = "c.png", Shuffle = true, Library = [.. files] }, i)[0].Source).Order());
        Assert.Equal("c.png", Plan(new() { Source = "c.png", Shuffle = true, Library = [.. files] })[0].Source);
    }

    [Fact] public void A_maximised_window_on_a_screen_without_a_taskbar_is_not_a_full_screen_one()
    {
        var w = new WallpaperPause.Window(new(-8, -8, 1928, 1088), true);
        Assert.Equal("covered", Why(new(), Idle, w)); Assert.Null(Why(new() { PauseOnMaximized = false }, Idle, w));
    }
    [Fact] public void A_program_with_its_own_frame_over_the_working_area_covers() => Assert.Equal("covered", Why(new(), Idle, new WallpaperPause.Window(new(0, 0, 1920, 1040), false)));
    [Fact] public void Half_a_screen_does_not_cover() => Assert.Null(Why(new(), Idle, new WallpaperPause.Window(new(0, 0, 960, 1040), false)));
    [Fact] public void The_side_to_keep_is_kept()
    {
        Assert.Equal(0, WallpaperLayout.Place("fill", "top", 1000, 1000, 1920, 1080).Y); var p = WallpaperLayout.Place("fill", "bottom", 1000, 1000, 1920, 1080); Assert.Equal(1, p.Y + p.Height, 6);
        Assert.Equal(new Box(840, 0, 1920, 1080), WallpaperLayout.Place("fit", "right", 500, 500, 1920, 1080).Target);
    }
    [Fact] public void A_fast_gif_leaves_frames_out_and_keeps_its_time()
    {
        var f = WallpaperGif.Schedule([3, 3, 3, 3], 100);   // 33 frames a second
        Assert.Equal([(0, 60), (2, 60)], f); Assert.Equal([(0, 100), (1, 100)], WallpaperGif.Schedule([0, 0], 100)); Assert.Equal([(0, 50), (1, 50)], WallpaperGif.Schedule([10, 10], 200));
    }
    [Fact] public void An_earlier_settings_file_keeps_its_look()
    {
        var s = System.Text.Json.JsonSerializer.Deserialize<WallpaperSettings>("""{"Enabled":true,"Source":"a.mp4","Fit":"fit","SpeedPercent":50}""")!.Normalize();
        Assert.Equal(new WallpaperLook("fit", "center", 50, 100), s.LookFor("x"));
    }
    [Fact] public void Picking_the_first_file_again_after_next_is_a_new_choice()
    {
        WallpaperSettings a = new() { Source = "a.mp4" }, look = new() { Source = "a.mp4", Brightness = 40 }, again = new() { Source = "a.mp4", Picks = 1 };
        Assert.True(look.SameChoice(a)); Assert.False(again.SameChoice(a));
    }
    [Fact] public void A_game_on_one_screen_stops_and_closes_the_wallpaper_on_all_of_them()
    {
        WallpaperPause.Window game = new(new(0, 0, 1920, 1080), false), work = new(new(0, 0, 1920, 1080), true);
        Assert.True(WallpaperPause.FullScreen(Screen, [game])); Assert.False(WallpaperPause.FullScreen(Screen, [work]));
        var other = new Box(1920, 0, 3840, 1080);
        Assert.Equal("fullscreen", WallpaperPause.Reason(new(), new(false, false, false, false, false, true), other, other, [game]));
        Assert.True(new WallpaperPause.Machine(false, false, false, false, false, true).Yield); Assert.True(new WallpaperPause.Machine(false, false, false, false, true).Yield);
        Assert.False(new WallpaperPause.Machine(true, true, true, true, false).Yield);
    }
}
