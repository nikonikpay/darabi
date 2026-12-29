using Xunit;
using System.Text.Json; using System.Text.Json.Nodes; using Mazesta.Persistence;
namespace Mazesta.Persistence.Tests;
public class AppConfigMigrationTests
{
    [Fact] public void V0_document_migrates_pollSeconds_to_fastIntervalSeconds()
    {
        var doc = JsonNode.Parse("""{"pollSeconds": 5, "language": "fa", "unknownThing": 1}""")!.AsObject();
        var migrated = new SchemaMigrator([new Migration0To1()]).Migrate(doc, 1, out var steps);
        Assert.Equal(1, steps); Assert.Equal(5, (int)migrated["fastIntervalSeconds"]!); Assert.Equal(1, (int)migrated["schemaVersion"]!); Assert.Null(migrated["pollSeconds"]); Assert.Equal("fa", (string)migrated["language"]!);
    }
    [Fact] public void Migrator_throws_when_a_step_is_missing()
        => Assert.Throws<InvalidOperationException>(() => new SchemaMigrator([]).Migrate(JsonNode.Parse("""{"schemaVersion":0}""")!.AsObject(), 1, out _));

    [Fact] public void V1_document_with_the_old_english_default_is_reset_to_persian_and_keeps_everything_else()
    {
        var doc = JsonNode.Parse("""{"schemaVersion":1,"language":"en","fastIntervalSeconds":5,"shopName":"x"}""")!.AsObject();
        var migrated = new SchemaMigrator(AppConfig.Migrations).Migrate(doc, 2, out var steps);
        Assert.Equal(1, steps); Assert.Equal("fa", (string)migrated["language"]!); Assert.Equal(5, (int)migrated["fastIntervalSeconds"]!); Assert.Equal("x", (string)migrated["shopName"]!);
    }
    [Fact] public void V2_document_migrates_to_v3_and_keeps_everything_else()
    {
        var doc = JsonNode.Parse("""{"schemaVersion":2,"language":"fa","fastIntervalSeconds":5,"shopName":"x"}""")!.AsObject();
        var migrated = new SchemaMigrator(AppConfig.Migrations).Migrate(doc, 3, out var steps);
        Assert.Equal(1, steps); Assert.Equal(3, (int)migrated["schemaVersion"]!); Assert.Equal("x", (string)migrated["shopName"]!);
        var config = migrated.Deserialize<AppConfig>(JsonStore<AppConfig>.Options)!;
        Assert.Equal((300, 10, 60), (config.TrayFirstCheckSeconds, config.TrayIdleIntervalMinutes, config.TrayWatchIntervalSeconds));
    }
    [Fact] public void V4_moves_the_hourly_tray_check_to_ten_minutes_but_keeps_a_chosen_value()
    {
        var m = new SchemaMigrator(AppConfig.Migrations);
        Assert.Equal(10, (int)m.Migrate(JsonNode.Parse("""{"schemaVersion":4,"trayIdleIntervalMinutes":60}""")!.AsObject(), 5, out _)["trayIdleIntervalMinutes"]!);
        Assert.Equal(30, (int)m.Migrate(JsonNode.Parse("""{"schemaVersion":4,"trayIdleIntervalMinutes":30}""")!.AsObject(), 5, out _)["trayIdleIntervalMinutes"]!);
    }
    [Fact] public void V3_moves_the_old_default_tray_schedule_to_the_new_one_but_keeps_a_chosen_value()
    {
        var doc = JsonNode.Parse("""{"schemaVersion":3,"trayIdleIntervalMinutes":10,"trayWatchIntervalSeconds":30,"trayHealthIntervalMinutes":15,"trayCpuAlertC":100,"trayGpuAlertC":88}""")!.AsObject();
        var o = new SchemaMigrator(AppConfig.Migrations).Migrate(doc, 4, out var steps);
        Assert.Equal(1, steps); Assert.Equal((60, 60, 15, 98, 88), ((int)o["trayIdleIntervalMinutes"]!, (int)o["trayWatchIntervalSeconds"]!, (int)o["trayHealthIntervalMinutes"]!, (int)o["trayCpuAlertC"]!, (int)o["trayGpuAlertC"]!));
    }
    [Theory] [InlineData(20, 300)] [InlineData(45, 45)]
    public void The_old_first_check_delay_becomes_five_minutes_and_a_chosen_one_stays(int before, int after)
        => Assert.Equal(after, (int)new Migration11To12().Apply(JsonNode.Parse($$"""{"trayFirstCheckSeconds":{{before}}}""")!.AsObject())["trayFirstCheckSeconds"]!);
    [Fact] public void Old_default_shortcuts_move_and_a_chosen_one_stays()
    {
        var o = new Migration6To7().Apply(JsonNode.Parse("""{"fileSearchKey":"Ctrl+Alt+F","quickSearchKey":"Ctrl+Space","radialMenuKey":"Ctrl+Alt+W"}""")!.AsObject());
        Assert.Equal(["Ctrl+Alt+Shift+F", "Ctrl+Alt+F", "Ctrl+Space"], new[] { "fileSearchKey", "quickSearchKey", "radialMenuKey" }.Select(k => o[k]!.ToString()));
        var d = new AppConfig(); var now = new Migration10To11().Apply(o); Assert.Equal((d.FileSearchKey, d.QuickSearchKey, d.RadialMenuKey), (now["fileSearchKey"]!.ToString(), now["quickSearchKey"]!.ToString(), now["radialMenuKey"]!.ToString()));
        Assert.Equal("Ctrl+Alt+Space", new Migration10To11().Apply(JsonNode.Parse("""{"radialMenuKey":"Ctrl+Alt+Space"}""")!.AsObject())["radialMenuKey"]!.ToString());
        Assert.Equal("Win+F8", new Migration6To7().Apply(JsonNode.Parse("""{"radialMenuKey":"Win+F8"}""")!.AsObject())["radialMenuKey"]!.ToString());
    }

    [Theory] [InlineData("orbit", "case")] [InlineData("vector", "vector")]
    public void The_overlay_s_old_default_look_becomes_the_app_s_own(string before, string after)
        => Assert.Equal(after, new Migration7To8().Apply(JsonNode.Parse($$"""{"overlayLayout":"{{before}}"}""")!.AsObject())["overlayLayout"]!.ToString());

    [Fact] public void Saved_overlay_lists_that_show_the_processor_get_the_new_clocks_once()
    {
        var o = new Migration8To9().Apply(JsonNode.Parse("""
            {"overlayItems":[{"id":"cpu.temp","chart":true},{"id":"cpu.clock","chart":true},{"id":"cpu.power","chart":false}],"overlayCustomItems":[{"id":"fps","chart":false}],
             "overlayUserPresets":{"mine":[{"id":"cpu.load","chart":false},{"id":"ram.used","chart":false}]},"overlayThemeItems":null}
            """)!.AsObject());
        static string Ids(JsonNode? list) => string.Join(' ', list!.AsArray().Select(n => n!["id"]!.ToString()));
        const string more = "cpu.pclock cpu.eclock cpu.effclock cpu.peffclock cpu.eeffclock";
        Assert.Equal($"cpu.temp cpu.clock {more} cpu.power", Ids(o["overlayItems"])); Assert.True((bool)o["overlayItems"]![1]!["chart"]!);
        Assert.Equal("fps", Ids(o["overlayCustomItems"])); Assert.Equal($"cpu.load cpu.clock {more} ram.used", Ids(o["overlayUserPresets"]!["mine"]));
    }

    [Theory] [InlineData(1360, false, false)] [InlineData(1598, false, true)] [InlineData(1360, true, true)]
    public void Only_a_window_still_at_the_old_default_size_takes_the_new_one(double width, bool maximized, bool kept)
        => Assert.Equal(kept, new Migration9To10().Apply(JsonNode.Parse($$"""{"mainWindow":{"left":5,"top":5,"width":{{width}},"height":860,"maximized":{{(maximized ? "true" : "false")}} } }""")!.AsObject())["mainWindow"] is not null);
}
