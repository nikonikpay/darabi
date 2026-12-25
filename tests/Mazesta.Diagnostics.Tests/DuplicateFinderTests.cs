using System.Runtime.InteropServices; using Mazesta.Diagnostics.Windows; using Xunit;
namespace Mazesta.Diagnostics.Tests;

public sealed class DuplicateFinderTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("mz-dup").FullName;
    public void Dispose() => Directory.Delete(_dir, true);
    private string Put(string name, byte fill, int size, byte last) { string p = Path.Combine(_dir, name); Directory.CreateDirectory(Path.GetDirectoryName(p)!); var b = new byte[size]; Array.Fill(b, fill); b[^1] = last; File.WriteAllBytes(p, b); return p; }
    private DuplicateScan Find() => DuplicateFinder.Find([_dir], 1, null, default);

    [Fact] public void Equal_content_is_found_under_any_name_and_a_late_difference_is_seen()
    {
        string a = Put("a.bin", 1, 200_000, 9), b = Put(@"sub\other name.dat", 1, 200_000, 9); Put("c.bin", 1, 200_000, 8); Put("small", 1, 10, 9);
        var g = Assert.Single(Find().Groups);
        Assert.Equal(new[] { a, b }.Order(), g.Files.Select(f => f.Path).Order()); Assert.Equal(200_000, g.Wasted);
    }

    [Fact] public void Two_names_of_one_file_are_not_two_files()
    {
        string a = Put("a.bin", 1, 5000, 1); Assert.True(CreateHardLink(Path.Combine(_dir, "link.bin"), a, 0));
        Assert.Empty(Find().Groups);
    }

    [Fact] public void One_copy_always_stays_and_a_changed_one_is_left_alone()
    {
        string a = Put("a", 1, 5000, 1), b = Put("b", 1, 5000, 1), c = Put("c", 1, 5000, 1); var groups = Find().Groups; File.AppendAllText(c, "new");
        var r = DuplicateFinder.Remove(groups, new HashSet<string> { a, b, c }, p => { File.Delete(p); return true; });
        Assert.Single(r.Removed); Assert.Equal(["changed", "last"], r.Left.Select(l => l.Why).Order()); Assert.True(File.Exists(c)); Assert.True(File.Exists(a) ^ File.Exists(b));
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "CreateHardLinkW")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool CreateHardLink(string link, string target, nint security);
}
