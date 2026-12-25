using System.IO.Compression; using System.Text; using Mazesta.Diagnostics.Drivers; using Xunit;
namespace Mazesta.Diagnostics.Tests;

public class DriverBackupTests
{
    private static string Zip(params (string Name, string Text)[] entries)
    {
        string file = Path.Combine(Path.GetTempPath(), $"mz-{Guid.NewGuid():N}.zip"); using var zip = ZipFile.Open(file, ZipArchiveMode.Create);
        foreach (var (name, text) in entries) { using var s = zip.CreateEntry(name).Open(); s.Write(Encoding.UTF8.GetBytes(text)); }
        return file;
    }

    [Fact] public void Only_a_file_this_app_made_is_taken_for_a_backup()
    {
        string own = Zip((DriverBackup.InfoName, """{"Computer":"PC","Board":"X570","Windows":"10.0","MadeAt":"2026-12-25T10:00:00+03:30","Packages":["a","b"]}""")), other = Zip(("readme.txt", "x")), broken = Zip((DriverBackup.InfoName, "{}")), text = Path.GetTempFileName();
        try
        {
            Assert.Equal(("PC", "X570", 2), DriverBackup.Read(own) is { } i ? (i.Computer, i.Board, i.Packages.Count) : default);
            Assert.Null(DriverBackup.Read(other)); Assert.Null(DriverBackup.Read(broken)); Assert.Null(DriverBackup.Read(text));
        }
        finally { foreach (var f in new[] { own, other, broken, text }) File.Delete(f); }
    }
}
