using System.Text.Json.Nodes;
namespace Mazesta.Persistence;
public sealed record WindowPlacement(double Left, double Top, double Width, double Height, bool Maximized);
public sealed record OverlaySetLook(string Layout, double Scale, double Opacity, bool Bare, bool OneColumn = false, int Rows = 1, int Columns = 0);
public sealed record ChartWindowConfig(string SensorId, WindowPlacement? Placement, int WindowMinutes);
public sealed class AppConfig : IVersionedDocument
{
    public const int CurrentSchemaVersion = 12;
    public static IReadOnlyList<IMigration> Migrations { get; } = [new Migration0To1(), new Migration1To2(), new Migration2To3(), new Migration3To4(), new Migration4To5(), new Migration5To6(), new Migration6To7(), new Migration7To8(), new Migration8To9(), new Migration9To10(), new Migration10To11(), new Migration11To12()];
    public int SchemaVersion { get; set; } = CurrentSchemaVersion;
    public string Language { get; set; } = "fa";
    /// <summary>Which install's language choice this user's settings have already taken over (see <see cref="SetupChoice"/>); empty for none.</summary>
    public string SetupStamp { get; set; } = "";
    /// <summary>The theme picked in that install ("light" or "dark"; empty when it asked for none), for the page to take over once.</summary>
    public string SetupTheme { get; set; } = "";
    /// <summary>"auto" lets WPF use the GPU; "software" draws the whole UI on the CPU - for a machine whose graphics driver cannot be trusted (a repair shop meets those), where the window otherwise comes up blank.</summary>
    public string RenderMode { get; set; } = "auto";
    public int FastIntervalSeconds { get; set; } = 2;
    public int StorageIntervalSeconds { get; set; } = 900;
    /// <summary>The name a user's shared benchmark results go under, if they chose one; empty means the one name every unnamed user gets.</summary>
    public string DisplayName { get; set; } = "";
    public const int MaxDisplayName = 40;
    /// <summary>The service job being worked on (spec 7.1): printed on every report while set. Saved with the settings so the job survives a
    /// restart or a reboot during a test; empty when there is none.</summary>
    public string ServiceNumber { get; set; } = "";
    /// <summary>The company's edition: the Data folder of the users' copy whose reports it lists and sends (found at the installed place, or chosen with Browse);
    /// empty means the usual place is tried each start.</summary>
    public string ReportsSourceDir { get; set; } = "";
    public List<string> ExpandedGroups { get; set; } = [];
    public WindowPlacement? MainWindow { get; set; }
    public List<ChartWindowConfig> ChartWindows { get; set; } = [];
    /// <summary>The tray monitor starts together with the app; "turn the tray off" in the settings switches this off. Absent in older files, so on.</summary>
    /// <summary>Send anonymous usage statistics to the shop's site (what is in <c>Data/logs/usage.jsonl</c>: tests, benchmark figures, tuning results - nothing personal). On unless the user switches it off in the settings.</summary>
    public bool UsageReport { get; set; } = true;
    public bool TrayWithApp { get; set; } = true;
    /// <summary>The users' edition has already decided whether the tray starts with Windows: it registers that on its first start (the default is on),
    /// and from then on only the settings page changes it. Absent in older files, so the first start after the update does it once.</summary>
    public bool TrayLogonDecided { get; set; }
    /// <summary>How long after sign-in the tray makes its first check: five minutes, so Windows, the drivers and the startup programs have loaded.</summary>
    public int TrayFirstCheckSeconds { get; set; } = 300;
    /// <summary>How often the tray checks while nothing is wrong.</summary>
    public int TrayIdleIntervalMinutes { get; set; } = 10;
    /// <summary>The tray puts its temperature check off while a game (a full-screen program) is in front.</summary>
    public bool TraySkipInGames { get; set; }
    /// <summary>The tray keeps every drive's file names for the quick file search (its shortcut opens the window). Off frees that memory.</summary>
    public bool FileSearch { get; set; } = true;
    /// <summary>The quick file search's global shortcut (see Hotkey); a setting that is not usable falls back to the default.</summary>
    public string FileSearchKey { get; set; } = Mazesta.Core.Tray.FileSearchSignals.DefaultKey;
    /// <summary>The shortcut of the search for everything (programs, Windows' pages, tools and files).</summary>
    public string QuickSearchKey { get; set; } = Mazesta.Core.Tray.FileSearchSignals.DefaultQuickKey;
    /// <summary>The screen colour picker's global shortcut.</summary>
    public string ColorPickKey { get; set; } = Mazesta.Core.Tray.FileSearchSignals.DefaultColorKey;
    /// <summary>The tray's round menu opens with its shortcut.</summary>
    public bool RadialMenu { get; set; } = true;
    public string RadialMenuKey { get; set; } = Mazesta.Core.Tray.FileSearchSignals.DefaultWheelKey;
    /// <summary>The searches' and the round menu's shortcuts are left to the game while one (a full-screen program) is in front.</summary>
    public bool MenusOffInGames { get; set; } = true;
    /// <summary>AI programs on this computer may use the app's tools (Model Context Protocol). Off until the user switches it on.</summary>
    public bool McpEnabled { get; set; }
    /// <summary>They may start tests and benchmarks without the question on the screen; a change is always asked about.</summary>
    public bool McpRunWithoutAsking { get; set; }
    /// <summary>How often the tray checks while a health rule is building towards an alert (HealthAlerts.IsWatching).</summary>
    public int TrayWatchIntervalSeconds { get; set; } = 60;
    /// <summary>How often the tray reads the drives' health (SMART / Windows' verdict, wear, uncorrected errors). Absent in older files, so 30.</summary>
    public int TrayHealthIntervalMinutes { get; set; } = 1440;
    /// <summary>The processor's and the graphics card's temperature (°C) above which the tray and the app warn. Absent in older files, so the defaults below.</summary>
    public int TrayCpuAlertC { get; set; } = 98;   // Ryzen 7000/9000 hold 95 °C by design under a long load, Intel 13th/14th gen K chips 100
    /// <summary>The graphics card's average (core) temperature.</summary>
    public int TrayGpuAlertC { get; set; } = 90;
    /// <summary>The graphics card's hot spot temperature.</summary>
    public int TrayGpuHotSpotAlertC { get; set; } = 98;
    /// <summary>The graphics card's memory (VRAM) temperature at which a test that has "stop when a part overheats" on counts the hold; absent in older files, so 100.</summary>
    public int TrayVramAlertC { get; set; } = 100;
    /// <summary>The hottest drive's temperature (°C) above which the tray warns (after the same hold).</summary>
    public int TraySsdAlertC { get; set; } = 70;
    /// <summary>How long (minutes) a part must stay over its temperature at full load before the tray warns.</summary>
    public int TrayHoldMinutes { get; set; } = 10;
    /// <summary>RAM in use (percent) from which the tray warns, once it has stayed there for <see cref="TrayRamHoldMinutes"/>; at most once a day.</summary>
    public int TrayRamAlertPercent { get; set; } = 90;
    public int TrayRamHoldMinutes { get; set; } = 5;
    /// <summary>How often the tray reads the RAM in use (minutes); a cheap read, no sensor driver involved.</summary>
    public int TrayRamCheckMinutes { get; set; } = 1;
    /// <summary>The on-screen overlay was on when the app last closed: it comes back on at start. Absent in older files, so off.</summary>
    public bool OverlayVisible { get; set; }
    /// <summary>TopLeft, TopRight, BottomLeft or BottomRight of the primary screen.</summary>
    public string OverlayCorner { get; set; } = "TopLeft";
    /// <summary>Where the overlay was put with the mouse (Alt+M), in screen pixels; null: it sits in <see cref="OverlayCorner"/>. Choosing a corner clears it.</summary>
    public int? OverlayX { get; set; }
    public int? OverlayY { get; set; }
    /// <summary>What the overlay shows, in order, each with its chart on or off (ids from OverlayCatalog). Null in older files: the game preset.</summary>
    public List<Mazesta.Core.Overlay.OverlayChoice>? OverlayItems { get; set; }
    /// <summary>The preset the items came from ("game", "render", "troubleshoot"), or "custom" once they were changed by hand.</summary>
    public string OverlayPreset { get; set; } = Mazesta.Core.Overlay.OverlayCatalog.DefaultPreset;
    /// <summary>The overlay's global shortcuts (see Hotkey): show or hide, move and resize, the next layout, the next set of items. A setting that is not usable falls back to the defaults.</summary>
    public string OverlayKeyToggle { get; set; } = "Alt+O";
    public string OverlayKeyMove { get; set; } = "Alt+M";
    public string OverlayKeyLayout { get; set; } = "Alt+U";
    public string OverlayKeyPreset { get; set; } = "Alt+P";
    public string OverlayKeyMenu { get; set; } = "Alt+I";
    /// <summary>The user's own hand-picked set, kept when the shortcut (or a preset button) takes the overlay to another set, so cycling never throws it away.</summary>
    public List<Mazesta.Core.Overlay.OverlayChoice>? OverlayCustomItems { get; set; }
    /// <summary>The overlay panel's opacity, 0.5 to 1.</summary>
    public double OverlayOpacity { get; set; } = 0.9;
    /// <summary>The overlay without any background: only the text, outlined, in colour. Absent in older files, so off.</summary>
    public bool OverlayBare { get; set; }
    /// <summary>The overlay's size: 0.85 small, 1 normal, 1.2 large.</summary>
    public double OverlayScale { get; set; } = 1.0;
    /// <summary>"list" (one column) or "columns" (two blocks side by side, the denser layout of the first overlay). Absent in older files: list.</summary>
    public string OverlayLayout { get; set; } = "case";
    /// <summary>The app's page is in its light theme: what the overlay's "case" look follows. The page tells it (the choice itself is the page's own).</summary>
    public bool AppLight { get; set; }
    /// <summary>What <see cref="OverlayColumns"/> was before there were more than two; only read, while that one is not set.</summary>
    public bool OverlayOneColumn { get; set; }
    /// <summary>The rows of a look along the screen's edge, and the columns of any other (0: as many as the look has by itself). Kept apart, so two columns of one never break the other's line.</summary>
    public int OverlayRows { get; set; } = 1;
    public int OverlayColumns { get; set; }
    /// <summary>The overlay's titles, labels and layout in English whatever language the app is in (the layout turns left to right). Absent in older files: on (English is the default).</summary>
    public bool OverlayEnglish { get; set; } = true;
    /// <summary>The sets of items the user saved under a name on the overlay page (the preset is then "user:" and the name). Absent in older files: none.</summary>
    public Dictionary<string, List<Mazesta.Core.Overlay.OverlayChoice>>? OverlayUserPresets { get; set; }
    /// <summary>The look, size and opacity saved with each set of the user's own, put back when that set is picked. Absent in older files: none.</summary>
    public Dictionary<string, OverlaySetLook>? OverlayUserLooks { get; set; }
    /// <summary>The readings each look with places of its own shows, and which of them have their chart (look name, then its items). Absent for a look: its own default set.</summary>
    public Dictionary<string, List<Mazesta.Core.Overlay.OverlayChoice>>? OverlayThemeItems { get; set; }
    /// <summary>"fa" or "en" for the overlay's menu and words, picked in the menu; null follows the app's language.</summary>
    public string? OverlayLanguage { get; set; }
    /// <summary>The address (or name) the overlay's ping, packet loss and jitter are measured to. Absent in older files: Google's resolver.</summary>
    public string OverlayPingTarget { get; set; } = "8.8.8.8";
    /// <summary>How often the sensors are read while the overlay is shown, in seconds, 0.05 to 10 (400 ms by default). Older files, which had no choice of their own: 2.</summary>
    public double OverlayRefresh { get => OverlayRefreshChosen || _refresh != 2 ? _refresh : 0.4; set => _refresh = value; }
    private double _refresh = 0.4;
    /// <summary>The person has picked the overlay's refresh themselves. Until then the old default of 2 s that older files carry reads as the 400 ms the overlay now starts with.</summary>
    public bool OverlayRefreshChosen { get; set; }
    /// <summary>The services the game mode stops (see <see cref="Mazesta.Core.Gaming.GameBoost"/>); null takes its defaults.</summary>
    public List<string>? GameModeServices { get; set; }
    /// <summary>What each service was before the game mode stopped it; not empty means the mode is on, and switching it off puts these back.</summary>
    public List<Mazesta.Core.Gaming.ServiceSnapshot>? GameModeSaved { get; set; }
    /// <summary>The shop's key for its site (the Mazesta Connect plugin): with it this copy sends report summaries and benchmark runs. Empty: it only reads.</summary>
    public string SiteKey { get; set; } = "";
}
public sealed class Migration0To1 : IMigration
{
    public int From => 0;
    public JsonObject Apply(JsonObject d)
    {
        var o = new JsonObject();
        if (d["pollSeconds"] is JsonNode p) o["fastIntervalSeconds"] = p.DeepClone();
        foreach (var key in new[] { "language", "fastIntervalSeconds", "storageIntervalSeconds", "shopName", "expandedGroups", "mainWindow", "chartWindows" })
            if (d[key] is JsonNode n) o[key] = n.DeepClone();
        return o;
    }
}
/// <summary>The product is Persian-first (spec §0): every config written before this version carries the
/// old English default, so it is reset to Persian once. The Settings page still switches back; this
/// runs only when an older file is loaded, never again for a v2 file.</summary>
public sealed class Migration1To2 : IMigration
{
    public int From => 1;
    public JsonObject Apply(JsonObject d) { var o = (JsonObject)d.DeepClone(); o["language"] = "fa"; return o; }
}
/// <summary>Adds the tray's check-interval settings; a document written before they existed just
/// keeps every other field and picks up the new ones' C# defaults on deserialize.</summary>
public sealed class Migration2To3 : IMigration
{
    public int From => 2;
    public JsonObject Apply(JsonObject d) => (JsonObject)d.DeepClone();
}
/// <summary>The tray's checks were every 10 minutes (30 s while a rule built up) and the drives every 30; the new defaults are hourly, a minute while watching,
/// and daily. A value still equal to the old default moves to the new one; anything a person chose is kept.</summary>
public sealed class Migration3To4 : IMigration
{
    public int From => 3;
    public JsonObject Apply(JsonObject d)
    {
        var o = (JsonObject)d.DeepClone();
        void Move(string key, int old, int now) { if (o[key] is JsonValue v && v.TryGetValue<int>(out int n) && n == old) o[key] = now; }
        Move("trayIdleIntervalMinutes", 10, 60); Move("trayWatchIntervalSeconds", 30, 60); Move("trayHealthIntervalMinutes", 30, 1440); Move("trayCpuAlertC", 100, 98); Move("trayGpuAlertC", 95, 90);
        return o;
    }
}
/// <summary>The tray keeps its sensors open, so its temperature check is cheap: every 10 minutes instead of hourly. An hour still set (the old default) moves to 10.</summary>
public sealed class Migration4To5 : IMigration
{
    public int From => 4;
    public JsonObject Apply(JsonObject d) { var o = (JsonObject)d.DeepClone(); if (o["trayIdleIntervalMinutes"] is JsonValue v && v.TryGetValue<int>(out int n) && n == 60) o["trayIdleIntervalMinutes"] = 10; return o; }
}
/// <summary>The overlay now starts as Orbit with the processor, graphics card and memory loads as rings. A look still on the old default moves; the game set
/// (never a hand-picked one) is the new default one.</summary>
public sealed class Migration5To6 : IMigration
{
    public int From => 5;
    public JsonObject Apply(JsonObject d)
    {
        var o = (JsonObject)d.DeepClone();
        if (o["overlayLayout"] is JsonValue l && l.TryGetValue<string>(out var look) && look is "list" or "load") o["overlayLayout"] = "orbit";   // "load" (System load) went: Orbit + shows the same
        // The game set, never hand-picked, takes the new one with its charts and rings.
        if (o["overlayPreset"]?.ToString() is null or "game") o.Remove("overlayItems");
        return o;
    }
}
/// <summary>The round menu took Ctrl+Space, the search for everything Ctrl+Alt+F and the file search Ctrl+Alt+Shift+F. A shortcut still on its old default moves; a chosen one stays.</summary>
public sealed class Migration6To7 : IMigration
{
    public int From => 6;
    public JsonObject Apply(JsonObject d)
    {
        var o = (JsonObject)d.DeepClone();
        void Move(string key, string old, string now) { if (o[key]?.ToString() == old) o[key] = now; }
        Move("fileSearchKey", "Ctrl+Alt+F", "Ctrl+Alt+Shift+F"); Move("quickSearchKey", "Ctrl+Space", "Ctrl+Alt+F"); Move("radialMenuKey", "Ctrl+Alt+W", "Ctrl+Space");
        return o;
    }
}
/// <summary>The app's own look, dark or light with the app, became the overlay's default: an overlay still on the old default moves to it.</summary>
public sealed class Migration7To8 : IMigration
{
    public int From => 7;
    public JsonObject Apply(JsonObject d) { var o = (JsonObject)d.DeepClone(); if (o["overlayLayout"] is JsonValue l && l.TryGetValue<string>(out var look) && look == "orbit") o["overlayLayout"] = "case"; return o; }
}
/// <summary>The P-core, E-core and effective clocks join every saved overlay list that shows the processor, after its last clock; taken off again, they stay off.</summary>
public sealed class Migration8To9 : IMigration
{
    public int From => 8;
    public JsonObject Apply(JsonObject d)
    {
        var o = (JsonObject)d.DeepClone(); var clocks = Mazesta.Core.Overlay.OverlayCatalog.CpuClocks;
        void Add(JsonNode? node)
        {
            if (node is not JsonArray list) return;
            var ids = list.Select(n => (n as JsonObject)?["id"]?.ToString() ?? "").ToList();
            int at = ids.FindLastIndex(clocks.Contains); if (at < 0) at = ids.FindLastIndex(id => id.StartsWith("cpu.", StringComparison.Ordinal));
            if (at >= 0) foreach (var id in clocks.Except(ids)) list.Insert(++at, new JsonObject { ["id"] = id, ["chart"] = false });
        }
        Add(o["overlayItems"]); Add(o["overlayCustomItems"]);
        foreach (var key in new[] { "overlayUserPresets", "overlayThemeItems" }) if (o[key] is JsonObject sets) foreach (var (_, list) in sets) Add(list);
        return o;
    }
}
/// <summary>The window opens 200 wider than it did: one still at the old default size lets go of it, one the user sized stays as it is.</summary>
public sealed class Migration9To10 : IMigration
{
    public int From => 9;
    public JsonObject Apply(JsonObject d)
    {
        var o = (JsonObject)d.DeepClone();
        if (o["mainWindow"] is JsonObject w && w["maximized"]?.GetValue<bool>() != true && Is(w["width"], 1360) && Is(w["height"], 860)) o.Remove("mainWindow");
        return o;
        static bool Is(JsonNode? n, double size) => n is JsonValue v && v.TryGetValue(out double x) && Math.Abs(x - size) <= 1;
    }
}
/// <summary>Ctrl+Space, the round menu's old default, selects files in Explorer: a menu still on it moves to Alt+~.</summary>
public sealed class Migration10To11 : IMigration
{
    public int From => 10;
    public JsonObject Apply(JsonObject d) { var o = (JsonObject)d.DeepClone(); if (o["radialMenuKey"]?.ToString() == "Ctrl+Space") o["radialMenuKey"] = "Alt+~"; return o; }
}
/// <summary>The tray's first check was 20 seconds after sign-in, while Windows was still loading; it is now five minutes. A delay a person chose stays.</summary>
public sealed class Migration11To12 : IMigration
{
    public int From => 11;
    public JsonObject Apply(JsonObject d) { var o = (JsonObject)d.DeepClone(); if (o["trayFirstCheckSeconds"] is JsonValue v && v.TryGetValue<int>(out int n) && n == 20) o["trayFirstCheckSeconds"] = 300; return o; }
}
