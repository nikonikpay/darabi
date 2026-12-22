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
}
