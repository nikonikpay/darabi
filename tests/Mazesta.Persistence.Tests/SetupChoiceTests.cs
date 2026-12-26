using Xunit;
namespace Mazesta.Persistence.Tests;

public sealed class SetupChoiceTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("mz-setup-").FullName;
    private void Choose(string text) => File.WriteAllText(Path.Combine(_dir, SetupChoice.FileName), text);
    public void Dispose() => Directory.Delete(_dir, true);

    [Fact] public void No_file_changes_nothing() { var c = new AppConfig(); Assert.False(SetupChoice.Apply(c, _dir)); Assert.Equal("fa", c.Language); }

    [Fact] public void An_update_in_English_changes_settings_already_there()
    {
        Choose("en 2026-11-29T10:00:00.0000000Z");
        var c = new AppConfig { Language = "fa" };
        Assert.True(SetupChoice.Apply(c, _dir)); Assert.Equal("en", c.Language);
    }

    [Fact] public void A_language_changed_in_the_app_stays_until_the_next_install()
    {
        Choose("en 2026-11-29T10:00:00.0000000Z");
        var c = new AppConfig(); SetupChoice.Apply(c, _dir); c.Language = "fa";
        Assert.False(SetupChoice.Apply(c, _dir)); Assert.Equal("fa", c.Language);
        Choose("en 2026-11-30T10:00:00.0000000Z");
        Assert.True(SetupChoice.Apply(c, _dir)); Assert.Equal("en", c.Language);
    }

    [Fact] public void The_theme_picked_in_the_setup_is_taken_over_and_an_older_installer_says_none()
    {
        Choose("fa 2026-12-26T10:00:00.0000000Z light"); var c = new AppConfig();
        Assert.True(SetupChoice.Apply(c, _dir)); Assert.Equal("light", c.SetupTheme); Assert.True(c.AppLight); Assert.False(SetupChoice.Apply(c, _dir));
        Choose("fa 2026-12-27T10:00:00.0000000Z"); Assert.True(SetupChoice.Apply(c, _dir)); Assert.Equal("", c.SetupTheme); Assert.True(c.AppLight);
    }

    [Theory] [InlineData("")] [InlineData("en")] [InlineData("de 2026-11-29T10:00:00Z")]
    public void A_file_that_says_nothing_usable_is_ignored(string text) { Choose(text); var c = new AppConfig(); Assert.False(SetupChoice.Apply(c, _dir)); Assert.Equal("fa", c.Language); }
}
