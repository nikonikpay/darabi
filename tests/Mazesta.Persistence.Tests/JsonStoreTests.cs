using Xunit;
using Mazesta.Persistence; using Microsoft.Extensions.Logging.Abstractions;
namespace Mazesta.Persistence.Tests;
public class JsonStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "mazesta-tests-" + Guid.NewGuid().ToString("N"));
    public JsonStoreTests() => Directory.CreateDirectory(_dir);
    public void Dispose() => Directory.Delete(_dir, true);
    private JsonStore<AppConfig> Store() => new(Path.Combine(_dir, "appconfig.json"), new SchemaMigrator(AppConfig.Migrations), AppConfig.CurrentSchemaVersion, NullLogger.Instance);
    [Fact] public void The_service_number_is_saved_and_a_settings_file_from_before_it_existed_loads_with_none()
    {
        var store = Store(); var cfg = store.Load().Value; Assert.Equal("", cfg.ServiceNumber);
        cfg.ServiceNumber = "S-1405-0042"; Assert.True(store.Save(cfg)); Assert.Equal("S-1405-0042", Store().Load().Value.ServiceNumber);
        File.WriteAllText(Path.Combine(_dir, "appconfig.json"), "{\"schemaVersion\":3,\"language\":\"fa\",\"shopName\":\"x\"}");
        Assert.Equal("", Store().Load().Value.ServiceNumber);
    }
    [Fact] public void Missing_file_returns_defaults()
    { var r = Store().Load(); Assert.Equal(LoadOutcome.Defaulted, r.Outcome); Assert.Equal(2, r.Value.FastIntervalSeconds); Assert.Equal("fa", r.Value.Language); }
    [Fact] public void Save_then_load_round_trips_and_leaves_no_temp_file()
    {
        var s = Store(); s.Save(new AppConfig { Language = "fa", DisplayName = "فروشگاه", ExpandedGroups = ["cpu/intelcpu-0"] });
        var r = s.Load(); Assert.Equal((LoadOutcome.Loaded, "fa", "فروشگاه"), (r.Outcome, r.Value.Language, r.Value.DisplayName)); Assert.Equal(["cpu/intelcpu-0"], r.Value.ExpandedGroups);
        Assert.Empty(Directory.GetFiles(_dir, "*.tmp"));
    }
    [Fact] public void Corrupt_file_is_renamed_aside_and_defaults_used()
    {
        File.WriteAllText(Path.Combine(_dir, "appconfig.json"), "{ not json");
        var r = Store().Load(); Assert.Equal(LoadOutcome.Corrupt, r.Outcome); Assert.Single(Directory.GetFiles(_dir, "appconfig.json.corrupt-*")); Assert.Equal(2, r.Value.FastIntervalSeconds);
    }
    [Fact] public void Newer_schema_than_supported_is_treated_as_corrupt()
    {
        File.WriteAllText(Path.Combine(_dir, "appconfig.json"), """{"schemaVersion": 99}"""); Assert.Equal(LoadOutcome.Corrupt, Store().Load().Outcome);
    }
    [Fact] public void V0_file_on_disk_loads_as_migrated_and_is_resaved()
    {
        string path = Path.Combine(_dir, "appconfig.json");
        File.WriteAllText(path, """{"pollSeconds": 5, "language": "fa"}""");
        var r = Store().Load();
        Assert.Equal(LoadOutcome.Migrated, r.Outcome); Assert.Equal(5, r.Value.FastIntervalSeconds); Assert.Equal("fa", r.Value.Language);
        string onDisk = File.ReadAllText(path);
        Assert.Contains($"\"schemaVersion\": {AppConfig.CurrentSchemaVersion}", onDisk); Assert.DoesNotContain("pollSeconds", onDisk);
    }
    [Fact] public void Save_returns_false_when_the_file_cannot_be_written()
    {
        // The real failure is an unwritable data folder; holding the target file with FileShare.None
        // reproduces it deterministically on Windows and in CI without touching ACLs.
        string path = Path.Combine(_dir, "appconfig.json");
        var s = Store(); Assert.True(s.Save(new AppConfig { Language = "fa" }));
        using var handle = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        bool saved = true;
        var ex = Record.Exception(() => saved = s.Save(new AppConfig { Language = "en" }));
        Assert.Null(ex);            // never throws into MainWindow.Closing / the settings page
        Assert.False(saved);
    }
    [Fact] public void Migration_with_failed_resave_is_still_Migrated()
    {
        // A migration that cannot be written back is NOT a corrupt file: the previous code re-saved
        // inside the corrupt-classifying try, so an unwritable folder renamed the customer's config
        // aside and reported Corrupt.
        string path = Path.Combine(_dir, "appconfig.json");
        File.WriteAllText(path, """{"pollSeconds": 5, "language": "fa"}""");
        using var handle = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);   // readable, not writable
        var r = Store().Load();
        Assert.Equal(LoadOutcome.Migrated, r.Outcome);
        Assert.Equal(5, r.Value.FastIntervalSeconds); Assert.Equal("fa", r.Value.Language);
        Assert.Contains("could not write", r.Detail);
        Assert.Empty(Directory.GetFiles(_dir, "appconfig.json.corrupt-*"));
    }
    [Fact] public void Locked_file_is_treated_as_corrupt_not_a_crash()
    {
        string path = Path.Combine(_dir, "appconfig.json");
        Store().Save(new AppConfig());
        using var handle = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        LoadResult<AppConfig> result = default;
        var ex = Record.Exception(() => result = Store().Load());
        Assert.Null(ex); Assert.Equal(LoadOutcome.Corrupt, result.Outcome);
    }
}

public class OverlayDefaultsMigrationTests
{
    [Fact] public void Old_default_look_and_game_set_get_orbit_and_load_rings()
    {
        var o = new Migration5To6().Apply(System.Text.Json.Nodes.JsonNode.Parse("""{"overlayLayout":"list","overlayPreset":"game","overlayItems":[{"id":"gpu.load","chart":false},{"id":"cpu.load","chart":true,"style":"bars"}]}""")!.AsObject());
        Assert.Equal("orbit", o["overlayLayout"]!.ToString());
        Assert.Equal(["ring", "bars", "ring"], o["overlayItems"]!.AsArray().Select(i => i!["style"]!.ToString()));
    }
    [Fact] public void A_picked_look_and_a_hand_picked_set_stay()
    {
        var o = new Migration5To6().Apply(System.Text.Json.Nodes.JsonNode.Parse("""{"overlayLayout":"vector","overlayPreset":"custom","overlayItems":[{"id":"gpu.load","chart":false}]}""")!.AsObject());
        Assert.Equal("vector", o["overlayLayout"]!.ToString()); Assert.False(o["overlayItems"]![0]!["chart"]!.GetValue<bool>());
    }
}
