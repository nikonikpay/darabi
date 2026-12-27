using Mazesta.Core.Tray;
namespace Mazesta.Persistence;

/// <summary>Every global shortcut the program takes, by name, over <see cref="AppConfig"/>. No two may be the same: Windows gives a combination to one of them only.</summary>
public static class ShortcutSettings
{
    /// <summary>The overlay has taken this one for show-or-hide since the earliest releases, so no other shortcut may.</summary>
    public const string Reserved = "Ctrl+Shift+O";

    private static readonly (string Name, Func<AppConfig, string> Get, Action<AppConfig, string> Set)[] All =
    [
        ("quickSearch", c => c.QuickSearchKey, (c, v) => c.QuickSearchKey = v), ("fileSearch", c => c.FileSearchKey, (c, v) => c.FileSearchKey = v),
        ("wheel", c => c.RadialMenuKey, (c, v) => c.RadialMenuKey = v), ("colorPick", c => c.ColorPickKey, (c, v) => c.ColorPickKey = v),
        ("overlayToggle", c => c.OverlayKeyToggle, (c, v) => c.OverlayKeyToggle = v), ("overlayMove", c => c.OverlayKeyMove, (c, v) => c.OverlayKeyMove = v),
        ("overlayLayout", c => c.OverlayKeyLayout, (c, v) => c.OverlayKeyLayout = v), ("overlayPreset", c => c.OverlayKeyPreset, (c, v) => c.OverlayKeyPreset = v),
        ("overlayMenu", c => c.OverlayKeyMenu, (c, v) => c.OverlayKeyMenu = v),
    ];

    /// <summary>The shortcuts in force: a setting that is not usable reads as the default, as the tray reads it.</summary>
    public static Dictionary<string, string> Read(AppConfig config)
    {
        var d = new AppConfig();
        var keys = All.ToDictionary(a => a.Name, a => Hotkey.Normalize(a.Get(config)) ?? a.Get(d));
        var o = new OverlayHotkeys(config.OverlayKeyToggle, config.OverlayKeyMove, config.OverlayKeyLayout, config.OverlayKeyPreset, config.OverlayKeyMenu).Valid();
        (keys["overlayToggle"], keys["overlayMove"], keys["overlayLayout"], keys["overlayPreset"], keys["overlayMenu"]) = (o.Toggle, o.Move, o.Layout, o.Preset, o.Menu);
        return keys;
    }

    /// <summary>Why <paramref name="text"/> cannot be <paramref name="name"/>'s shortcut: "" when it is not a usable one, the name of the shortcut that already has it, or null when it can.</summary>
    public static string? Problem(AppConfig config, string name, string? text)
    {
        var keys = Read(config);
        if (!keys.ContainsKey(name)) throw new ArgumentException("unknown shortcut", nameof(name));
        if (Hotkey.Normalize(text) is not { } key) return "";
        keys[name] = key;
        return TakenBy(keys, name);
    }

    /// <summary>Puts the shortcut in the settings; nothing changes when <see cref="Problem"/> is not null, which is returned.</summary>
    public static string? Set(AppConfig config, string name, string? text)
    {
        if (Problem(config, name, text) is { } problem) return problem;
        var keys = Read(config); keys[name] = Hotkey.Normalize(text)!; Write(config, keys);
        return null;
    }

    /// <summary>These back to their defaults, all at once (two that were swapped go back together). Nothing changes when another one holds a default: its name is returned.</summary>
    public static string? Reset(AppConfig config, IReadOnlyCollection<string> names)
    {
        var keys = Read(config); var d = Read(new AppConfig());
        foreach (var n in names) keys[n] = d.TryGetValue(n, out var v) ? v : throw new ArgumentException("unknown shortcut", nameof(names));
        foreach (var n in names) if (TakenBy(keys, n) is { } other) return other;
        Write(config, keys);
        return null;
    }

    private static string? TakenBy(Dictionary<string, string> keys, string name)
    {
        var key = keys[name];
        if (key == Reserved && name != "overlayToggle") return "overlayToggle";
        // while the colour picker is on its default it falls back to a second one, when another program holds the first
        if (key == FileSearchSignals.FallbackColorKey && name != "colorPick" && keys["colorPick"] == FileSearchSignals.DefaultColorKey) return "colorPick";
        return keys.FirstOrDefault(o => o.Key != name && o.Value == key).Key;
    }

    private static void Write(AppConfig config, Dictionary<string, string> keys) { foreach (var a in All) a.Set(config, keys[a.Name]); }
}
