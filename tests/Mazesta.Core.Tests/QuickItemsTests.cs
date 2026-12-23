using Mazesta.Core.Search; using Xunit;
namespace Mazesta.Core.Tests;

public class QuickItemsTests
{
    private static string? First(string text, bool fa = true) => QuickMatch.Find(QuickPages.Items(fa), text).Select(x => x.Item.Target).FirstOrDefault();

    [Theory]
    [InlineData("صد", "ms-settings:sound")] [InlineData("sound", "ms-settings:sound")] [InlineData("وایفای", "ms-settings:network-wifi")] [InlineData("wifi", "ms-settings:network-wifi")]
    [InlineData("بلوت", "ms-settings:bluetooth")] [InlineData("والپیپر", "ms-settings:personalization-background")] [InlineData("device man", "devmgmt.msc")] [InlineData("دارک", "ms-settings:personalization-colors")]
    [InlineData("آپدیت", "ms-settings:windowsupdate")] [InlineData("تسک منیجر", "taskmgr.exe")]
    public void A_page_of_windows_is_found_by_the_start_of_its_names_in_either_language(string text, string target) => Assert.Equal(target, First(text));

    [Fact] public void The_same_page_is_found_with_the_interface_in_english() => Assert.Equal("ms-settings:sound", First("صدا", fa: false));
    [Fact] public void No_page_is_listed_twice() => Assert.Equal(QuickPages.Items(true).Count, QuickPages.Items(true).Select(i => (i.Target, i.Args)).Distinct().Count());

    [Theory]
    [InlineData("visual studio code", 0)] [InlineData("visu", 1)] [InlineData("code vis", 2)] [InlineData("ide", 3)] [InlineData("udio", 4)] [InlineData("ud", -1)] [InlineData("visual photoshop", -1)] [InlineData("  ", -1)]
    public void A_match_is_ranked_by_how_close_the_title_is(string text, int rank) => Assert.Equal(rank, QuickMatch.Rank(new(QuickKind.App, "Visual Studio Code", "ide editor", "x"), text));

    [Fact] public void What_is_used_more_comes_first_but_never_before_the_title_itself()
    {
        QuickItem App(string t) => new(QuickKind.App, t, "", t); QuickItem[] items = [App("Paint"), App("Paint Shop"), App("Painter X"), App("My Spaint")];
        var now = new DateTime(2026, 12, 23); var uses = new QuickUses(); for (int i = 0; i < 3; i++) uses.Add(QuickUses.KeyOf(items[2]), now); for (int i = 0; i < 9; i++) uses.Add(QuickUses.KeyOf(items[3]), now);
        string[] Found(string text) => [.. QuickMatch.Find(items, text, i => uses.Score(QuickUses.KeyOf(i), now)).Select(x => x.Item.Title)];
        Assert.Equal(["Painter X", "Paint", "Paint Shop", "My Spaint"], Found("pain")); Assert.Equal(["Paint", "Painter X", "Paint Shop", "My Spaint"], Found("paint"));
    }

    [Fact] public void Uses_fade_are_kept_and_survive_a_damaged_file()
    {
        var now = new DateTime(2026, 12, 23); var uses = new QuickUses { Preview = false }; string old = @"D:\old.txt", late = @"D:\new.txt";
        uses.Add(old, now.AddDays(-90)); uses.Add(old, now.AddDays(-90)); uses.Add(late, now);
        Assert.Equal([late, old], uses.Ranked(now)); Assert.Equal(0.25, uses.Score(old, now), 3); Assert.True(QuickUses.IsFile(old)); Assert.False(QuickUses.IsFile("App:x"));
        var read = QuickUses.Parse(uses.ToJson()); Assert.False(read.Preview); Assert.True(QuickUses.Parse(null).Preview); Assert.Equal([late, old], read.Ranked(now));
        read.Forget(late); Assert.Equal([old], read.Ranked(now)); Assert.Empty(QuickUses.Parse("{broken").Ranked(now)); Assert.Empty(QuickUses.Parse(null).Ranked(now));
        for (int i = 0; i < QuickUses.Most + 20; i++) read.Add($"App:{i}", now); Assert.Equal(QuickUses.Most, read.Ranked(now).Count()); Assert.DoesNotContain(old, read.Ranked(now));
    }
}
