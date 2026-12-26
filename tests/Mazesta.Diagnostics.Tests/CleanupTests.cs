using System.Diagnostics; using Mazesta.Core.Gaming; using Mazesta.Diagnostics.Windows; using Xunit;
namespace Mazesta.Diagnostics.Tests;

public sealed class CleanupTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "mazesta-cleanup-" + Guid.NewGuid().ToString("N"));
    public CleanupTests() => Directory.CreateDirectory(_root);
    public void Dispose() => Directory.Delete(_root, true);

    private string File_(string relative, int bytes = 10)
    {
        var path = Path.Combine(_root, relative); Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        System.IO.File.WriteAllBytes(path, new byte[bytes]); return path;
    }

    [Fact] public void Empties_a_folder_keeps_what_is_in_use_and_never_follows_a_junction()
    {
        var outside = File_(@"outside\keep.txt");
        File_(@"temp\a.tmp", 100); var readOnly = File_(@"temp\sub\b.tmp", 50); System.IO.File.SetAttributes(readOnly, FileAttributes.ReadOnly);
        var held = File_(@"temp\held.tmp", 7); File_(@"temp\.net\app\lib.dll");
        var temp = Path.Combine(_root, "temp");
        Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{Path.Combine(temp, "link")}\" \"{Path.Combine(_root, "outside")}\"") { CreateNoWindow = true })!.WaitForExit();
        Assert.True(Directory.Exists(Path.Combine(temp, "link")));
        using (System.IO.File.Open(held, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.Equal(new CleanResult(157, 3, 0), Cleanup.Empty(temp, ".net", measure: true));
            Assert.Equal(new CleanResult(150, 2, 1), Cleanup.Empty(temp, ".net"));
        }
        Assert.True(System.IO.File.Exists(outside)); Assert.True(System.IO.File.Exists(held)); Assert.True(System.IO.File.Exists(Path.Combine(temp, ".net", "app", "lib.dll")));
        Assert.False(Directory.Exists(Path.Combine(temp, "link"))); Assert.False(Directory.Exists(Path.Combine(temp, "sub")));
    }

    [Theory]
    [InlineData(Environment.SpecialFolder.Windows)]
    [InlineData(Environment.SpecialFolder.UserProfile)]
    [InlineData(Environment.SpecialFolder.LocalApplicationData)]
    public void Refuses_a_folder_that_holds_windows_or_a_persons_files(Environment.SpecialFolder folder) => Assert.False(Cleanup.MayEmpty(Environment.GetFolderPath(folder)));

    [Fact] public void Refuses_a_drive_root() => Assert.False(Cleanup.MayEmpty(Path.GetPathRoot(_root)!));

    private sealed class Services(params string[] running) : IServiceControl
    {
        public HashSet<string> Running { get; } = [.. running];
        public string? Stuck;
        public ServiceInfo? Query(string name) => new(name, name, 3, Running.Contains(name));
        public string? SetStartType(string name, int startType) => null;
        public string? Stop(string name) { if (name == Stuck) return "did not answer"; Running.Remove(name); return null; }
        public string? Start(string name) { Running.Add(name); return null; }
    }

    private Task<IReadOnlyList<ResetStep>> Reset(Services services) => UpdateCacheReset.RunAsync(services, new WindowsToolsTests.FakeRunner(),
        Path.Combine(_root, "sys"), Path.Combine(_root, "win"), Path.Combine(_root, "data"), "new", CancellationToken.None);

    [Fact] public async Task The_update_stores_are_renamed_older_backups_go_and_only_running_services_start_again()
    {
        File_(@"win\SoftwareDistribution\x"); File_(@"win\SoftwareDistribution.old\y"); File_(@"sys\catroot2\z"); File_(@"data\Microsoft\Network\Downloader\qmgr.db");
        var services = new Services("wuauserv", "bits", "cryptsvc");
        var steps = await Reset(services);
        Assert.All(steps, s => Assert.Null(s.Error));
        Assert.True(Directory.Exists(Path.Combine(_root, "win", "SoftwareDistribution.old-new"))); Assert.True(Directory.Exists(Path.Combine(_root, "sys", "catroot2.old-new")));
        Assert.False(Directory.Exists(Path.Combine(_root, "win", "SoftwareDistribution.old")));
        Assert.False(System.IO.File.Exists(Path.Combine(_root, "data", "Microsoft", "Network", "Downloader", "qmgr.db")));
        Assert.Equal(["bits", "cryptsvc", "wuauserv"], services.Running.Order());
    }

    [Fact] public async Task Nothing_is_renamed_when_a_service_holding_the_store_does_not_stop()
    {
        File_(@"win\SoftwareDistribution\x"); var services = new Services("wuauserv", "bits") { Stuck = "bits" };
        var steps = await Reset(services);
        Assert.Contains(steps, s => s is { Id: "stop", Name: "bits", Error: not null }); Assert.DoesNotContain(steps, s => s.Id == "rename");
        Assert.True(Directory.Exists(Path.Combine(_root, "win", "SoftwareDistribution"))); Assert.Contains("wuauserv", services.Running);
    }
}
