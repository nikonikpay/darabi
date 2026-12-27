using Mazesta.Persistence;
using Xunit;

namespace Mazesta.Persistence.Tests;

public sealed class ShortcutSettingsTests
{
    [Fact] public void Every_default_is_in_the_spelling_the_settings_keep() { var d = new AppConfig(); foreach (var (n, k) in ShortcutSettings.Read(d)) Assert.Equal(k, Mazesta.Core.Tray.Hotkey.Normalize(k)); Assert.Equal(d.ColorPickKey, ShortcutSettings.Read(d)["colorPick"]); }

    [Fact] public void The_defaults_do_not_clash() { var c = new AppConfig(); foreach (var (n, k) in ShortcutSettings.Read(c)) Assert.Null(ShortcutSettings.Problem(c, n, k)); }

    [Fact] public void One_feature_cannot_take_anothers_shortcut_or_an_unusable_one()
    {
        var c = new AppConfig();
        Assert.Equal("quickSearch", ShortcutSettings.Set(c, "wheel", "alt+ctrl+f"));
        Assert.Equal("overlayMove", ShortcutSettings.Set(c, "fileSearch", "Alt+M"));
        Assert.Equal("overlayToggle", ShortcutSettings.Set(c, "wheel", "Ctrl+Shift+O"));
        Assert.Equal("colorPick", ShortcutSettings.Set(c, "wheel", "Ctrl+Alt+C"));
        Assert.Equal("", ShortcutSettings.Set(c, "wheel", "Shift+A"));
        Assert.Equal(ShortcutSettings.Read(new AppConfig()), ShortcutSettings.Read(c));
    }

    [Fact] public void A_new_one_is_kept_in_one_spelling() { var c = new AppConfig(); Assert.Null(ShortcutSettings.Set(c, "wheel", "shift+ctrl+space")); Assert.Equal("Ctrl+Shift+Space", c.RadialMenuKey); }

    [Fact] public void Reset_puts_swapped_ones_back_together_and_refuses_a_default_held_elsewhere()
    {
        var c = new AppConfig { OverlayKeyToggle = "Alt+M", OverlayKeyMove = "Alt+O" };
        Assert.Null(ShortcutSettings.Reset(c, ["overlayToggle", "overlayMove"]));
        Assert.Equal(("Alt+O", "Alt+M"), (c.OverlayKeyToggle, c.OverlayKeyMove));
        Assert.Null(ShortcutSettings.Set(c, "quickSearch", "Ctrl+Alt+G")); Assert.Null(ShortcutSettings.Set(c, "wheel", "Ctrl+Alt+F"));
        Assert.Equal("wheel", ShortcutSettings.Reset(c, ["quickSearch"]));
        Assert.Equal("Ctrl+Alt+G", c.QuickSearchKey);
    }
}
