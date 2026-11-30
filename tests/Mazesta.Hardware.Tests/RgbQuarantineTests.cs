using Xunit; using Mazesta.Hardware.Rgb;
namespace Mazesta.Hardware.Tests;

public sealed class RgbQuarantineTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("rgbq").FullName;
    private string Settings => Path.Combine(_dir, "OpenRGB.json");
    private string Exe => Path.Combine(_dir, "server.exe");
    public RgbQuarantineTests() { File.WriteAllText(Settings, """{"Detectors":{"detectors":{"A":true,"B":true}},"Server":{"x":1}}"""); File.WriteAllText(Exe, "1"); }
    public void Dispose() => Directory.Delete(_dir, true);

    [Fact]
    public void A_skipped_search_is_off_until_the_server_changes()
    {
        var q = new RgbQuarantine(_dir, Exe);
        Assert.True(q.Skip("A")); Assert.Equal(["A"], q.Skipped); Assert.Contains("\"A\": false", File.ReadAllText(Settings));
        q.Restore(onlyIfBuildChanged: true); Assert.Equal(["A"], q.Skipped);
        File.WriteAllText(Exe, "22"); q.Restore(onlyIfBuildChanged: true);
        Assert.Empty(q.Skipped); var text = File.ReadAllText(Settings); Assert.Contains("\"A\": true", text); Assert.Contains("\"x\": 1", text);
    }

    [Fact] public void A_name_the_settings_do_not_list_is_not_written() { var q = new RgbQuarantine(_dir, Exe); Assert.False(q.Skip("Nobody")); Assert.Empty(q.Skipped); Assert.DoesNotContain("Nobody", File.ReadAllText(Settings)); }
}
