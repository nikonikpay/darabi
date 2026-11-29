using Mazesta.Core.Search; using Xunit;
namespace Mazesta.Core.Tests;

public class FileIndexTests
{
    private static (FileIndex Index, int Users, int Report, int Photo) Sample()
    {
        var x = new FileIndex(@"C:\");
        int users = x.Add(0, "Users", true), me = x.Add(users, "Me", true);
        int report = x.Add(me, "Report 2024.PDF", false), photo = x.Add(me, "photo.jpg", false);
        x.Add(me, "report", true); x.Add(me, "old-report-copy.docx", false); x.Add(me, "movie.mp4", false);
        return (x, users, report, photo);
    }

    private static List<string> Find(FileIndex x, string q, int max = 100)
    {
        var best = new List<(long Key, int Entry)>(); x.Search(FileQuery.Parse(q)!, max, best);
        return [.. best.OrderBy(b => b.Key).ThenBy(b => b.Entry).Select(b => x.Name(b.Entry))];
    }

    [Fact] public void Files_only_folders_only_and_one_kind_of_file()
    {
        var (x, _, _, _) = Sample(); var best = new List<(long Key, int Entry)>();
        int Count(Action<FileQuery> set) { var q = FileQuery.Parse("report")!; set(q); best.Clear(); return x.Search(q, 100, best); }
        Assert.Equal(3, Count(_ => { }));
        Assert.Equal(2, Count(q => q.Dirs = false)); Assert.Equal(1, Count(q => q.Dirs = true));
        Assert.Equal(1, Count(q => q.Extensions = new(["PDF"], StringComparer.OrdinalIgnoreCase)));   // a folder never matches a kind of file
        Assert.Equal(0, Count(q => { q.Dirs = true; q.Extensions = new(["pdf"], StringComparer.OrdinalIgnoreCase); }));
    }

    [Fact] public void Paths_are_the_chain_of_parents()
    {
        var (x, users, report, _) = Sample();
        Assert.Equal(@"C:\Users\Me\Report 2024.PDF", x.PathOf(report)); Assert.Equal(@"C:\Users", x.PathOf(users)); Assert.Equal(@"C:\", x.PathOf(0));
        Assert.Equal(7, x.Count);
    }

    [Fact] public void Words_match_in_any_case_and_order_and_the_name_itself_ranks_first()
    {
        var (x, _, _, _) = Sample();
        Assert.Equal(["report", "Report 2024.PDF", "old-report-copy.docx"], Find(x, "REPORT"));
        Assert.Equal(["Report 2024.PDF"], Find(x, "2024 rep"));
        Assert.Empty(Find(x, "report xyz"));
    }

    [Fact] public void Persian_and_accented_names_are_found_with_or_without_the_pool_search()
    {
        var x = new FileIndex(@"E:\");
        int docs = x.Add(0, "اسناد", true); x.Add(docs, "گزارش مالی ۱۴۰۵.pdf", false); x.Add(docs, "Éclair recette.txt", false); x.Add(docs, "plain.txt", false);
        foreach (bool trimmed in new[] { false, true })
        {
            if (trimmed) x.Trim();
            Assert.Equal(["گزارش مالی ۱۴۰۵.pdf"], Find(x, "گزارش")); Assert.Equal(["گزارش مالی ۱۴۰۵.pdf"], Find(x, "مالی ۱۴۰۵"));
            Assert.Equal(["Éclair recette.txt"], Find(x, "éCLAIR")); Assert.Equal(["Éclair recette.txt"], Find(x, "RECETTE"));
            Assert.Equal(@"E:\اسناد\گزارش مالی ۱۴۰۵.pdf", x.PathOf(2));
        }
    }

    [Fact] public void Among_equal_names_the_shorter_path_comes_first()
    {
        var x = new FileIndex(@"C:\");
        int win = x.Add(0, "Windows", true), sxs = x.Add(win, "WinSxS", true), comp = x.Add(sxs, "amd64_microsoft-windows-commandprompt_31bf3856ad364e35_10.0.26100.1", true), r = x.Add(comp, "r", true);
        int deep = x.Add(r, "cmd.exe", false), sys = x.Add(x.Add(win, "System32", true), "cmd.exe", false); x.Trim();
        var best = new List<(long Key, int Entry)>(); x.Search(FileQuery.Parse("cmd.exe")!, 10, best);
        Assert.Equal([sys, deep], best.OrderBy(b => b.Key).Select(b => b.Entry));
    }

    [Fact] public void A_word_is_found_in_any_case_at_every_place_in_a_long_pool()
    {
        var x = new FileIndex(@"F:\");   // names around and across the 32-byte steps, with letters, digits, '_' and '-' around the word
        for (int i = 0; i < 300; i++) x.Add(0, new string('a', i % 70) + (i % 3 == 0 ? "_Re-Port_" : "repo") + i, false);
        x.Trim();
        Assert.Equal(100, x.Search(FileQuery.Parse("re-port")!, 1000, []));
        Assert.Equal(100, x.Search(FileQuery.Parse("_RE-PORT_")!, 1000, []));
        Assert.Equal(300, x.Search(FileQuery.Parse("rE")!, 1000, []));
        Assert.Equal(0, x.Search(FileQuery.Parse("re_port")!, 1000, []));
    }

    [Fact] public void Patterns_fit_the_whole_name()
    {
        var (x, _, _, _) = Sample();
        Assert.Equal(["movie.mp4"], Find(x, "*.MP4")); Assert.Equal(["photo.jpg"], Find(x, "ph?to.*")); Assert.Empty(Find(x, "*.mp"));
        Assert.Null(FileQuery.Parse("   "));
    }

    [Fact] public void Removed_and_renamed_entries_are_found_by_their_new_state()
    {
        var (x, users, report, photo) = Sample(); x.Trim();   // fixed, as after a drive is read: later names are searched apart
        x.Edit(i => i.Add(users, "Report final.txt", false));
        Assert.Equal(["report", "Report 2024.PDF", "Report final.txt", "old-report-copy.docx"], Find(x, "report"));
        x.Edit(i => { i.Remove(i.Entries - 1); return 0; });
        x.Edit(i => { i.Remove(report); i.Move(photo, users, "beach.jpg"); return 0; });
        Assert.Equal(["report", "old-report-copy.docx"], Find(x, "report"));
        Assert.Equal(@"C:\Users\beach.jpg", x.PathOf(photo)); Assert.Empty(Find(x, "photo")); Assert.Equal(6, x.Count);
    }

    [Theory]
    [InlineData(@"D:", @"D:\"), InlineData(@"d:\", @"d:\"), InlineData(@"  ""D:\Foo\""  ", @"D:\Foo"), InlineData(@"D:/Foo//Bar/", @"D:\Foo\Bar"), InlineData(@"D:\عکس‌های سفر\ سال ۱۴۰۵", @"D:\عکس‌های سفر\ سال ۱۴۰۵"),
     InlineData(@"D:\Foo\..\Bar", @"D:\Bar"), InlineData(@"\\server\share\x", @"\\server\share\x"), InlineData("Foo", null), InlineData(@"\Foo", null), InlineData(@"D:Foo", null), InlineData("\"\"", null), InlineData(null, null)]
    public void A_typed_place_is_read_as_a_full_path(string? typed, string? path) => Assert.Equal(path, SearchScope.Normalize(typed));

    [Fact] public void A_search_under_a_folder_takes_in_its_subfolders_and_nothing_beside_it()
    {
        var x = new FileIndex(@"D:\");
        int foo = x.Add(0, "Foo", true), bar = x.Add(0, "FooBar", true), sub = x.Add(foo, "پوشه من", true), deepFoo = x.Add(bar, "Foo", true);
        x.Add(foo, "note.txt", false); x.Add(sub, "note گزارش.txt", false); x.Add(bar, "note.txt", false); x.Add(deepFoo, "note.txt", false); x.Add(0, "note.txt", false);
        Assert.Equal(foo, x.FindFolder(@"d:\FOO")); Assert.Equal(sub, x.FindFolder(@"D:\foo\پوشه من")); Assert.Equal(deepFoo, x.FindFolder(@"D:\FooBar\Foo")); Assert.Equal(0, x.FindFolder(@"D:\"));
        Assert.Equal(-1, x.FindFolder(@"D:\Fo")); Assert.Equal(-1, x.FindFolder(@"D:\Foo\note.txt")); Assert.Equal(-1, x.FindFolder(@"D:\پوشه من")); Assert.Equal(-1, x.FindFolder(@"C:\Foo"));
        foreach (bool trimmed in new[] { false, true })
        {
            if (trimmed) x.Trim();
            foreach (var q in new[] { "note", "*.txt" })   // through the pool search and through every name in turn
            {
                var best = new List<(long Key, int Entry)>();
                Assert.Equal(2, x.Search(FileQuery.Parse(q)!, 100, best, under: foo));
                Assert.Equal([@"D:\Foo\note.txt", @"D:\Foo\پوشه من\note گزارش.txt"], best.Select(b => x.PathOf(b.Entry)).Order(StringComparer.Ordinal));
                Assert.Equal(5, x.Search(FileQuery.Parse(q)!, 100, []));
            }
        }
        Assert.Equal(0, x.Search(FileQuery.Parse("Foo")!, 100, [], under: foo));   // the folder itself is not in itself
        x.Edit(i => i.Add(sub, "late note.txt", false)); Assert.Equal(3, x.Search(FileQuery.Parse("note")!, 100, [], under: foo));
        x.Edit(i => { i.Move(sub, bar, "moved"); return 0; });   // a folder moved away takes its files with it
        Assert.Equal(1, x.Search(FileQuery.Parse("note")!, 100, [], under: foo)); Assert.Equal(-1, x.FindFolder(@"D:\Foo\پوشه من"));
    }

    [Fact] public void The_limit_on_results_hides_nothing_inside_the_chosen_folder()
    {
        var x = new FileIndex(@"D:\");
        int mine = x.Add(0, "mine", true);
        for (int i = 0; i < 1000; i++) x.Add(0, "report", false);   // better matches, all outside
        int wanted = x.Add(mine, "an old report of last year.docx", false); x.Trim();
        var best = new List<(long Key, int Entry)>();
        Assert.Equal(1, x.Search(FileQuery.Parse("report")!, 5, best, under: mine)); Assert.Equal(wanted, Assert.Single(best).Entry);
    }

    [Fact] public void All_matches_are_counted_and_the_best_are_kept()
    {
        var x = new FileIndex(@"D:\");
        for (int i = 0; i < 200_000; i++) x.Add(0, $"file{i:D6}.txt", false);
        x.Add(0, "file", false); x.Trim();
        var best = new List<(long Key, int Entry)>();
        Assert.Equal(200_001, x.Search(FileQuery.Parse("file")!, 50, best));
        Assert.InRange(best.Count, 50, 50 * 64);   // each worker keeps its own 50; the caller takes the best of them
        Assert.Equal("file", x.Name(best.MinBy(b => b.Key).Entry));
    }
}
