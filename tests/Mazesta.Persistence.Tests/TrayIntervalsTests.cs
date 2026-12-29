using Xunit; using Mazesta.Persistence;
namespace Mazesta.Persistence.Tests;

public class TrayIntervalsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "mazesta-tray-" + Guid.NewGuid().ToString("N"));
    private string File_ => Path.Combine(_dir, "appconfig.json");
    public TrayIntervalsTests() => Directory.CreateDirectory(_dir);
    public void Dispose() => Directory.Delete(_dir, true);

    [Fact] public void Missing_file_gives_the_defaults() => Assert.Equal(new TrayIntervals(300, 10, 60, 1440), TrayIntervals.Read(File_));
    [Fact] public void Values_are_read_from_the_file()
    { File.WriteAllText(File_, """{"trayFirstCheckSeconds":45,"trayIdleIntervalMinutes":5,"trayWatchIntervalSeconds":15,"trayHealthIntervalMinutes":60}"""); Assert.Equal(new TrayIntervals(45, 5, 15, 60), TrayIntervals.Read(File_)); }
    [Fact] public void Zero_negative_or_non_numeric_values_fall_back_to_the_default_not_a_crashing_timer()
    { File.WriteAllText(File_, """{"trayFirstCheckSeconds":0,"trayIdleIntervalMinutes":-3,"trayWatchIntervalSeconds":"soon"}"""); Assert.Equal(new TrayIntervals(300, 10, 60, 1440), TrayIntervals.Read(File_)); }
    [Fact] public void A_damaged_file_gives_the_defaults_and_is_left_alone()
    { File.WriteAllText(File_, "{ not json"); Assert.Equal(new TrayIntervals(300, 10, 60, 1440), TrayIntervals.Read(File_)); Assert.Equal("{ not json", File.ReadAllText(File_)); Assert.Empty(Directory.GetFiles(_dir, "*.corrupt-*")); }
    [Fact] public void An_old_schema_file_is_not_migrated_or_rewritten_by_reading()
    { const string v2 = """{"schemaVersion":2,"language":"fa"}"""; File.WriteAllText(File_, v2); TrayIntervals.Read(File_); Assert.Equal(v2, File.ReadAllText(File_)); }
    [Fact] public void An_unmigrated_file_still_holding_the_old_defaults_follows_the_new_schedule_but_keeps_what_a_person_chose()
    { File.WriteAllText(File_, """{"schemaVersion":3,"trayIdleIntervalMinutes":10,"trayWatchIntervalSeconds":45,"trayHealthIntervalMinutes":30,"trayCpuAlertC":100}"""); var t = TrayIntervals.Read(File_); Assert.Equal((10, 45, 1440, 98), (t.IdleMinutes, t.WatchSeconds, t.HealthMinutes, t.CpuAlertC)); }
    [Theory] [InlineData("{}", true)] [InlineData("{ not json", true)] [InlineData("""{"menusOffInGames":true}""", true)] [InlineData("""{"menusOffInGames":false}""", false)]
    public void The_menus_stay_out_of_games_unless_the_person_switched_that_off(string json, bool off) { File.WriteAllText(File_, json); Assert.Equal(off, TrayIntervals.MenusOffInGames(File_)); }
    [Theory] [InlineData(300, 0, 300)] [InlineData(300, 100, 200)] [InlineData(300, 290, 20)] [InlineData(300, 4000, 20)] [InlineData(300, -5, 300)] [InlineData(5, 0, 5)] [InlineData(5, 4000, 5)]
    public void The_first_check_counts_its_delay_from_sign_in(int first, int sinceSignIn, int delay) => Assert.Equal(TimeSpan.FromSeconds(delay), new TrayIntervals(first, 10, 60, 1440).FirstDelay(TimeSpan.FromSeconds(sinceSignIn)));
    [Theory] [InlineData(11, 20, 300)] [InlineData(12, 20, 20)] [InlineData(11, 45, 45)]
    public void A_file_not_yet_migrated_with_the_old_20_seconds_waits_five_minutes(int schema, int written, int read)
    { File.WriteAllText(File_, $$"""{"schemaVersion":{{schema}},"trayFirstCheckSeconds":{{written}}}"""); Assert.Equal(read, TrayIntervals.Read(File_).FirstCheckSeconds); }
}
