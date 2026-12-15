using Xunit;
namespace Mazesta.Desktop.Tests;

public class SourceTests
{
    // A script that writes "\b" into a source file as the backspace character breaks a regex without any error.
    [Fact] public void No_backspace_character_hides_in_the_sources()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory); while (d is not null && !File.Exists(Path.Combine(d.FullName, "Mazesta.sln"))) d = d.Parent;
        Assert.NotNull(d);
        Assert.DoesNotContain(Directory.EnumerateFiles(Path.Combine(d.FullName, "src"), "*.cs", SearchOption.AllDirectories), f => File.ReadAllText(f).Contains('\b'));
    }
}
