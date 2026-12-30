using Xunit;
using Mazesta.Persistence;
namespace Mazesta.Persistence.Tests;
public class AppPathsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "mazesta-paths-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

    [Fact] public void All_data_lives_in_the_Data_folder_next_to_the_exe()
    {
        var p = AppPaths.Create(@"E:\Tools\Mazesta");
        Assert.Equal(@"E:\Tools\Mazesta\Data", p.DataRoot); Assert.Equal(@"E:\Tools\Mazesta\Data\config\appconfig.json", p.ConfigFile);
        Assert.All(new[] { p.LogsDir, p.ReportsDir, p.SessionsDir, p.HistoryDir, p.CacheDir }, d => Assert.StartsWith(p.DataRoot + @"\", d));
    }
    [Fact] public void An_installed_copy_keeps_its_data_in_the_users_profile()
    {
        string app = Path.Combine(_dir, "ProgramFiles", "Mazesta Test"); Directory.CreateDirectory(app);
        Assert.Equal(Path.Combine(app, "Data"), AppPaths.Create(app).DataRoot);   // no marker: portable
        File.WriteAllText(Path.Combine(app, AppPaths.InstalledMarker), "");
        var p = AppPaths.Create(app);
        Assert.Equal(AppPaths.InstalledDataRoot(), p.DataRoot); Assert.EndsWith(Path.Combine("Mazesta Test", "Data"), p.DataRoot); Assert.DoesNotContain(app, p.LogsDir);
    }
    [Fact] public void The_portable_package_is_known_by_its_marker_and_keeps_its_data_beside_the_exe()
    {
        string app = Path.Combine(_dir, "stick"); Directory.CreateDirectory(app); Assert.False(AppPaths.Create(app).Portable);
        File.WriteAllText(Path.Combine(app, AppPaths.PortableMarker), "");
        var p = AppPaths.Create(app); Assert.True(p.Portable); Assert.Equal(Path.Combine(app, "Data"), p.DataRoot);
    }
    [Fact] public void An_earlier_installed_versions_data_is_copied_in_once_and_left_in_place()
    {
        string legacy = Path.Combine(_dir, "legacy"); Directory.CreateDirectory(Path.Combine(legacy, "reports", "r1")); File.WriteAllText(Path.Combine(legacy, "reports", "r1", "report.json"), "{}");
        var p = AppPaths.Create(Path.Combine(_dir, "app"));
        Assert.True(p.AdoptLegacyData(legacy)); Assert.True(File.Exists(Path.Combine(p.ReportsDir, "r1", "report.json"))); Assert.True(File.Exists(Path.Combine(legacy, "reports", "r1", "report.json")));
        Assert.False(p.AdoptLegacyData(legacy));   // Data exists now: never copied twice, never over the portable data
        Assert.False(AppPaths.Create(Path.Combine(_dir, "other")).AdoptLegacyData(Path.Combine(_dir, "missing")));
    }
    [Fact] public void Flash_copy_takes_the_installed_data_and_keeps_logs_and_caches_on_the_drive()
    {
        string drive = Path.Combine(Path.GetTempPath(), "flash"), data = Path.Combine(Path.GetTempPath(), "installed", "Data");
        var p = AppPaths.CreateFlash(drive, data);
        Assert.True(p.Flash); Assert.Equal(Path.Combine(data, "reports"), p.ReportsDir); Assert.Equal(Path.Combine(drive, "Local", "logs"), p.LogsDir); Assert.Equal(Path.Combine(drive, "Local", "cache"), p.CacheDir);
        Assert.Equal(Path.Combine(drive, "Data"), AppPaths.CreateFlash(drive, null).DataRoot);
    }
}
