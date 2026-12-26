using System.Runtime.InteropServices; using System.Windows.Forms;
using Mazesta.Core.Overlay; using Mazesta.Desktop.Composition; using Mazesta.Desktop.Localization; using Mazesta.Desktop.ViewModels; using Mazesta.Desktop.Views; using Mazesta.Monitoring; using Mazesta.Persistence;
namespace Mazesta.Desktop.Services;

/// <summary>
/// Shows and hides the on-screen overlay and remembers it (and its corner) in the settings. Ctrl+Shift+O toggles it from anywhere, also while a
/// game has the keyboard. The overlay window and its view model are made on first use and kept; hidden, the view model ignores the monitor's
/// snapshots, so an unused overlay costs nothing. It is not owned by the main window, so it stays up while the app is minimised - and, when the
/// tray runs, after the main window is closed (the app then lives on for the overlay alone; see Mazesta.App's App).
/// What it shows (items, charts, preset), its opacity and size come from the settings; changing them rebuilds the view model in place.
/// </summary>
public sealed class OverlayService(PollingEngine engine, AppConfig config, IFrameRateSource? frames = null, IPingSource? ping = null, Core.Inventory.MemoryFactsSource? memory = null, Core.Providers.IDriveHealthProvider? drives = null) : IDisposable
{
    /// <summary>The overlay's shortcuts as set (a setting that is not usable, or two the same, gives the defaults).</summary>
    public Core.Tray.OverlayHotkeys Keys => new Core.Tray.OverlayHotkeys(config.OverlayKeyToggle, config.OverlayKeyMove, config.OverlayKeyLayout, config.OverlayKeyPreset, config.OverlayKeyMenu).Valid();
    public string HotkeyText => Keys.Toggle;
    public string MoveHotkeyText => Keys.Move;
    // What the RAM runs at: read once, off the UI thread (it asks the modules), and shown once it is there.
    private Task<Core.Inventory.MemoryFacts?>? _facts;
    /// <summary>The text of a fixed fact the overlay can show (the RAM's speed), or null while it is not known.</summary>
    public string? StaticText(string id) => id == "ram.speed" && Facts()?.SpeedMts is { } mts ? $"{mts} MT/s" : null;
    private Task<IReadOnlyList<Core.Providers.DriveHealth>>? _drives;
    /// <summary>The letters of the drive of that name, read once off the UI thread (it asks Windows) and shown once they are there.</summary>
    private string? LettersOf(string name)
    {
        if (drives is null) return null;
        if (_drives is null || _drives.IsFaulted) _drives = Task.Run(drives.Read);
        if (!_drives.IsCompletedSuccessfully) return null;
        static string Key(string x) => new([.. x.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant)]);
        string k = Key(name);
        return k.Length < 4 ? null : _drives.Result.FirstOrDefault(d => Key(d.Name) is { Length: > 3 } n && (n == k || n.EndsWith(k, StringComparison.Ordinal) || k.EndsWith(n, StringComparison.Ordinal)))?.Letters;
    }
    private Core.Inventory.MemoryFacts? Facts() 
    {
        // An answer of "not known" is asked again: the inventory may still be loading when the overlay comes on with the app (the source keeps a real answer itself).
        if (_facts is null || _facts is { IsCompletedSuccessfully: true, Result: null }) _facts = Task.Run(() => memory?.Invoke());
        return _facts.IsCompletedSuccessfully ? _facts.Result : null;
    }
    public static readonly string[] Corners = ["TopLeft", "TopRight", "BottomLeft", "BottomRight"];
    // Alt+O shows or hides it, Alt+M puts it in the mode where the mouse moves and resizes it; Ctrl+Shift+O, the shortcut of the earlier releases, still works.
    private const int HotkeyId = 0x4D5A, AltOId = 0x4D5B, AltMId = 0x4D5C, LayoutId = 0x4D5D, PresetId = 0x4D5E, MenuId = 0x4D5F, WmHotkey = 0x0312, ModAlt = 0x1, ModControl = 0x2, ModShift = 0x4, ModNoRepeat = 0x4000, VkO = 0x4F, VkM = 0x4D;
    private OverlayWindow? _window; private OverlayViewModel? _vm; private HotkeyWindow? _source;

    public bool IsVisible => _window?.Visible == true;
    public string Layout => config.OverlayLayout;
    /// <summary>The look drawn: "case" is the Mazesta look in the app's own theme.</summary>
    public string Look => config.OverlayLayout == "case" ? config.AppLight ? "case-light" : "case-dark" : config.OverlayLayout;
    public bool InRows => OverlayViewModel.InRows(Layout);
    /// <summary>The rows or columns the user chose for this kind of look; 0 for the look's own.</summary>
    private int Split => InRows ? config.OverlayRows : config.OverlayColumns > 0 ? config.OverlayColumns : config.OverlayOneColumn ? 1 : 0;
    public int Across => Split > 0 ? Math.Min(Split, OverlayViewModel.MaxAcross) : OverlayViewModel.OwnAcross(Look);
    public void SetAcross(int n)
    {
        n = Math.Clamp(n, 1, OverlayViewModel.MaxAcross);
        if (InRows) config.OverlayRows = n; else { config.OverlayColumns = n; config.OverlayOneColumn = false; }
        Rebuild();
    }
    /// <summary>The app's page went light or dark; true when that is new.</summary>
    public bool SetAppLight(bool light) { if (config.AppLight == light) return false; config.AppLight = light; if (config.OverlayLayout == "case") Rebuild(); return true; }
    public string Preset => config.OverlayPreset;
    public double Scale => config.OverlayScale;
    public double Opacity => config.OverlayOpacity;
    /// <summary>The sensor refresh in seconds (400 ms until it is set).</summary>
    public double Refresh => config.OverlayRefresh > 0 ? config.OverlayRefresh : 0.4;
    public void SetOpacity(double opacity) => SetAppearance(opacity, config.OverlayScale);
    public string Language => config.OverlayLanguage ?? "en";   // English until Persian is chosen, whatever the app's language is
    public void SetLanguage(string language) { config.OverlayLanguage = language; config.OverlayEnglish = language == "en"; Rebuild(); }
    public IEnumerable<string> UserPresets => (config.OverlayUserPresets ?? []).Keys.Order(StringComparer.CurrentCultureIgnoreCase);
    public void SetScale(double scale) => SetAppearance(config.OverlayOpacity, scale);
    /// <summary>A change made outside the app's own page: the settings are to be saved, and the page shows it.</summary>
    public void NotifyChanged() => Saved?.Invoke();

    /// <summary>Every item this machine can show, with its name: the catalog's, each drive's own, and any single sensor already chosen.</summary>
    public IEnumerable<(OverlayItem Item, string Label)> Available()
    {
        var chosen = Items.Select(c => OverlayCatalog.Find(c.Id)).OfType<OverlayItem>().Where(i => i.SensorId is not null);
        var pool = FixedLook ? OverlayViewModel.ThemePool(config.OverlayLayout) : null;   // a fixed look offers its own places only
        foreach (var item in pool is null ? OverlayCatalog.All.Concat(OverlayCatalog.ForDrives(engine.Hardware)).Concat(chosen) : OverlayCatalog.All.Where(i => pool.Contains(i.Id)))
        {
            var sensors = item.IsMeasured ? [] : OverlayCatalog.Resolve(item, engine.Hardware);
            if (!item.IsMeasured && sensors.Count == 0) continue;
            string label = item.SensorId is not null ? sensors[0].Name : Loc.GetIn(Language, item.LabelKey);
            if (item.Device is not null) label += " · " + engine.Hardware.FirstOrDefault(n => n.Id.Value == item.Device)?.Name;
            yield return (item, label);
        }
    }

    /// <summary>One item on or off, and how its chart is drawn: the list keeps its order, a new item goes to the end; the set becomes the user's own.</summary>
    public void SetItem(string id, bool on, bool chart, string? style, bool? wide = null)
    {
        var item = OverlayCatalog.Find(id) ?? throw new ArgumentException("unknown item");
        if (FixedLook) { SetLookItem(item.Id, on, chart); return; }
        var list = Items.ToList();
        int at = list.FindIndex(c => c.Id == item.Id);
        var choice = new OverlayChoice(item.Id, chart, chart && style is not null && OverlayChoice.Styles.Contains(style) ? style : null, wide ?? (at >= 0 && list[at].Wide));
        if (!on) { if (at >= 0) list.RemoveAt(at); }
        else if (at >= 0) list[at] = choice;
        else list.Add(choice);
        Configure(list, "custom");
    }

    /// <summary>A reading, or its whole part, dropped on another one on the overlay itself; the preset stays, as when the page's list is reordered.</summary>
    public void Move(string id, string target) { if (!FixedLook) Configure(OverlayChoice.Move(Items, id, target), config.OverlayPreset); }

    /// <summary>Two items of the user's set change places (the menu's arrows); a fixed look has no order to change.</summary>
    public void Swap(string a, string b)
    {
        var list = Items.ToList(); int i = list.FindIndex(c => c.Id == a), j = list.FindIndex(c => c.Id == b);
        if (FixedLook || i < 0 || j < 0) return;
        (list[i], list[j]) = (list[j], list[i]); Configure(list, "custom");
    }

    /// <summary>One reading of a fixed look on or off, and whether its graph is drawn; kept for that look only.</summary>
    private void SetLookItem(string id, bool on, bool chart)
    {
        if (!OverlayViewModel.ThemePool(config.OverlayLayout).Contains(id)) return;
        var list = ShownItems.ToList(); int at = list.FindIndex(c => c.Id == id);
        var choice = new OverlayChoice(id, chart);
        if (!on) { if (at >= 0) list.RemoveAt(at); } else if (at >= 0) list[at] = choice; else list.Add(choice);
        (config.OverlayThemeItems ??= [])[config.OverlayLayout] = list; Rebuild();
    }

    public void UsePreset(string id)
    {
        var items = id == "custom" ? config.OverlayCustomItems : id.StartsWith("user:", StringComparison.Ordinal) ? config.OverlayUserPresets?.GetValueOrDefault(id[5..]) : OverlayCatalog.Presets.GetValueOrDefault(id);
        if (items is not { Count: > 0 }) return;
        // A set of the user's own brings back the look it was saved with.
        if (id.StartsWith("user:", StringComparison.Ordinal) && config.OverlayUserLooks?.GetValueOrDefault(id[5..]) is { } look)
        {
            if (Layouts.Contains(look.Layout)) config.OverlayLayout = look.Layout; (config.OverlayOneColumn, config.OverlayRows, config.OverlayColumns) = (look.OneColumn, look.Rows, look.Columns);
            config.OverlayScale = Math.Clamp(look.Scale, 0.7, 1.6); config.OverlayOpacity = Math.Clamp(look.Opacity, 0.5, 1); config.OverlayBare = look.Bare;
        }
        Configure(items, id);
    }

    private OverlayMenu? _menu;
    /// <summary>The overlay's menu, over whatever is in front: shows the overlay too, so each change is seen.</summary>
    public void ReopenMenu() { _menu?.Close(); ToggleMenu(); }
    public void ToggleMenu()
    {
        if (_menu is not null) { _menu.Close(); return; }
        SetVisible(true); if (!IsVisible) return;
        _menu = new OverlayMenu(this); _menu.FormClosed += (_, _) => { if (_window is not null) _window.Under = 0; _menu?.Dispose(); _menu = null; };
        _menu.Show(); _menu.Activate(); SetForegroundWindow(_menu.Handle); _window!.Under = _menu.Handle;
    }
    public event Action<bool>? VisibilityChanged;
    /// <summary>The overlay was moved or resized with the mouse and the mode has ended: the place is in the settings, to be saved.</summary>
    public event Action? PlaceChanged;
    public bool Editing => _window?.Editing == true;
    /// <summary>Raised after each poll the overlay showed, with what it showed (the web page mirrors it in its preview).</summary>
    public event Action<OverlayViewModel>? Updated;
    public IFrameRateSource? FrameSource => frames;
    public IPingSource? PingSource => ping;
    public OverlayViewModel? Current => _vm;

    /// <summary>The look in use has places of its own: its readings are chosen apart from the user's set.</summary>
    public bool FixedLook => OverlayViewModel.HasFixedSet(config.OverlayLayout);
    private IReadOnlyList<OverlayChoice>? ThemeSaved => config.OverlayThemeItems?.GetValueOrDefault(config.OverlayLayout);
    /// <summary>What the page and the menu list as chosen: the look's own readings for a fixed look, else the user's set.</summary>
    public IReadOnlyList<OverlayChoice> ShownItems => FixedLook ? OverlayViewModel.ThemeChoices(config.OverlayLayout, ThemeSaved) : Items;
    public IReadOnlySet<string> LookCharts => OverlayViewModel.ThemeCharts(config.OverlayLayout);
    public IReadOnlyList<OverlayChoice> Items => config.OverlayItems is { Count: > 0 } items ? WithSessionStats(items) : OverlayCatalog.Presets[OverlayCatalog.DefaultPreset];

    /// <summary>The game set gained the session's average, lowest and highest frame rate after it was first saved: a saved game set without them
    /// gets them after the 1 % low, once, so the owner does not have to pick the preset again. A custom set is left as it was chosen.</summary>
    private List<OverlayChoice> WithSessionStats(List<OverlayChoice> items)
    {
        string[] stats = ["fps.avg", "fps.min", "fps.max"];
        int fps = items.FindIndex(c => c.Id == "fps");
        if (config.OverlayPreset != "game" || fps < 0) return items;
        if (!items.Any(c => stats.Contains(c.Id)))
        {
            int low = items.FindIndex(c => c.Id == "low1");
            items.InsertRange((low >= 0 ? low : fps) + 1, stats.Select(id => new OverlayChoice(id, false)));
        }
        // The same for the link (ping, loss, jitter, traffic), which the game set gained later still: added at its end, once.
        string[] link = ["net.ping", "net.loss", "net.jitter", "net.down", "net.up"];
        if (!items.Any(c => link.Contains(c.Id))) items.AddRange(link.Select(id => new OverlayChoice(id, false)));
        // And the 0.1 % low, the processor's clocks (all cores, P-cores, E-cores) and power, and the graphics card's hot spot.
        void Add(string id, params string[] after)
        {
            int at = -1; foreach (var a in after) { at = items.FindIndex(c => c.Id == a); if (at >= 0) break; }
            items.Insert(at >= 0 ? at + 1 : items.Count, new OverlayChoice(id, false));
        }
        if (!items.Any(c => c.Id == "low01")) Add("low01", "low1", "fps");
        foreach (var id in new[] { "appfps", "fgx", "appft", "inputlag" }) if (!items.Any(c => c.Id == id)) Add(id, "low01", "low1", "fps");
        if (!items.Any(c => c.Id == "gpu.hotspot")) Add("gpu.hotspot", "gpu.temp");
        foreach (var id in new[] { "cpu.clock", "cpu.pclock", "cpu.eclock", "cpu.power" })
            if (!items.Any(c => c.Id == id)) Add(id, id == "cpu.clock" ? "cpu.load" : id == "cpu.pclock" ? "cpu.clock" : id == "cpu.eclock" ? "cpu.pclock" : "cpu.eclock", "cpu.temp");
        return items;
    }

    /// <summary>New items (from a preset or by hand): kept in the settings and shown at once if the overlay is up.</summary>
    public void Configure(IReadOnlyList<OverlayChoice> items, string preset)
    {
        // The hand-picked set is kept when the overlay goes to another one, so a shortcut (or a preset button) never throws it away.
        if (config.OverlayPreset == "custom" && preset != "custom") config.OverlayCustomItems = [.. Items];
        config.OverlayItems = [.. items]; config.OverlayPreset = preset;
        Rebuild();
    }

    public void SetAppearance(double opacity, double scale)
    {
        config.OverlayOpacity = Math.Clamp(opacity, 0.5, 1); config.OverlayScale = Math.Clamp(scale, 0.7, 1.6);
        Rebuild();
    }

    public void SetBare(bool bare) { config.OverlayBare = bare; Rebuild(); }

    /// <summary>The overlay's own pace: while it is shown the sensors are read every <paramref name="seconds"/> (50 ms to 10 s, 400 ms when not given);
    /// hidden, the monitor goes back to the interval of the Settings page. Only the monitor's allowed intervals are taken.</summary>
    public void SetRefresh(double seconds) { config.OverlayRefreshChosen = true; config.OverlayRefresh = seconds is >= MonitoringOptions.MinOverlaySeconds and <= MonitoringOptions.MaxOverlaySeconds ? Math.Round(seconds, 3) : 0.4; Pace(config.OverlayVisible); }
    private void Pace(bool shown)
    {
        bool own = shown && config.OverlayRefresh > 0; var interval = TimeSpan.FromSeconds(own ? config.OverlayRefresh : config.FastIntervalSeconds);
        if ((own ? MonitoringOptions.IsOverlayAllowed(interval) : MonitoringOptions.IsAllowed(interval)) && engine.FastInterval != interval) engine.SetFastInterval(interval, own);
    }

    /// <summary>The overlay's own language: English titles and a left-to-right layout whatever the app's language is.</summary>
    public void SetEnglish(bool english) => SetLanguage(english ? "en" : "fa");

    /// <summary>The current items kept under a name (a saved set of the user's own); the preset becomes that set. False for a name that is empty, too long or a ready-made one.</summary>
    public bool SavePreset(string name)
    {
        name = name.Trim();
        if (name.Length is 0 or > 40 || OverlayCatalog.Presets.ContainsKey(name) || name.Equals("custom", StringComparison.OrdinalIgnoreCase)) return false;
        (config.OverlayUserPresets ??= [])[name] = [.. Items]; config.OverlayPreset = "user:" + name;
        (config.OverlayUserLooks ??= [])[name] = new(config.OverlayLayout, config.OverlayScale, config.OverlayOpacity, config.OverlayBare, config.OverlayOneColumn, config.OverlayRows, config.OverlayColumns); return true;
    }

    public void DeletePreset(string name)
    {
        if (config.OverlayUserPresets?.Remove(name) != true) return;
        config.OverlayUserLooks?.Remove(name);
        if (config.OverlayPreset == "user:" + name) config.OverlayPreset = "custom";
    }

    /// <summary>The overlay's next layout (list, columns, compact, line, and round again); the new one's name is returned.</summary>
    public string CycleLayout() 
    {
        string drawn = Look, next = config.OverlayLayout;
        do next = Layouts[(Array.IndexOf(Layouts, next) + 1) % Layouts.Length]; while (next == drawn);   // the app's look and its own dark or light one are the same picture
        SetLayout(next); return next;
    }

    /// <summary>The overlay's next set of items: the three ready-made ones, the user's own saved ones, then their hand-picked set when one is kept. Returns the preset's id.</summary>
    public string CyclePreset()
    {
        string next = OverlayCatalog.NextPreset(config.OverlayPreset, (config.OverlayUserPresets ?? []).Keys, config.OverlayCustomItems is { Count: > 0 } || config.OverlayPreset == "custom");
        UsePreset(next);
        return next;
    }

    public static readonly string[] Layouts = OverlayViewModel.Layouts;
    public void SetLayout(string layout) { if (!Layouts.Contains(layout)) return; config.OverlayLayout = layout; Rebuild(); }

    /// <summary>A view model for the page's picture of the look while the overlay is not shown: the same items and look, no frame tracing and no pings.</summary>
    public OverlayViewModel CreatePreview() => new(engine, UiDispatcher.Post, Items, null, config.OverlayOpacity, config.OverlayScale, Look, null, Language != "fa", Facts, ThemeSaved) { Bare = config.OverlayBare, Split = Split, DriveLetters = LettersOf };

    private OverlayViewModel Create()
    {
        var vm = new OverlayViewModel(engine, UiDispatcher.Post, Items, frames, config.OverlayOpacity, config.OverlayScale, Look, ping, Language != "fa", Facts, ThemeSaved) { Bare = config.OverlayBare, Split = Split, DriveLetters = LettersOf };
        int listed = engine.Hardware.Count;
        // Hardware that joined after the rows were made (the memory and drives of an overlay-only start) gets its rows.
        vm.Updated += () => { Updated?.Invoke(vm); if (vm == _vm && engine.Hardware.Count != listed) { listed = engine.Hardware.Count; UiDispatcher.Post(Rebuild); } };
        return vm;
    }

    private void Rebuild()
    {
        if (_vm is null) return;
        bool visible = IsVisible;
        _vm.SetActive(false); _vm.Dispose();
        _vm = Create();
        _window?.SetModel(_vm);
        if (visible) _vm.SetActive(true);
        KeepDrivesLive();
    }

    /// <summary>The drives are read every 15 minutes by default, which is right for a temperature but leaves the overlay's read and write rates frozen: while it shows a drive, the drives are read as fast as the rest.</summary>
    private void KeepDrivesLive() => engine.KeepLive(ShownKinds().Contains(Core.Hardware.HardwareKind.Storage) ? new HashSet<Core.Hardware.HardwareKind> { Core.Hardware.HardwareKind.Storage } : null);

    public void Toggle() => SetVisible(!IsVisible);

    /// <summary>The kinds of hardware the overlay reads while it is on screen (none while hidden): the monitor keeps polling these during a benchmark.</summary>
    public IReadOnlySet<Core.Hardware.HardwareKind> ShownKinds()
    {
        if (!IsVisible || _vm is null) return new HashSet<Core.Hardware.HardwareKind>();
        var ids = _vm.Sections.SelectMany(s => s.Rows).SelectMany(r => r.Sensors).Select(s => s.Hardware).ToHashSet();
        return engine.Hardware.Where(n => ids.Contains(n.Id)).Select(n => n.Kind).ToHashSet();
    }

    public void SetVisible(bool visible)
    {
        if (visible)
        {
            if (engine.Hardware.Count == 0) return;   // the hardware scan has not finished: there is nothing to show yet
            _vm ??= Create();
            if (_window is null)
            {
                _window = new OverlayWindow(_vm, Loc.IsRtl);
                _window.Placed += (x, y) => { config.OverlayX = x; config.OverlayY = y; };
                _window.Removed += id => { SetItem(id, false, false, null); NotifyChanged(); };
                _window.Moved += (id, target) => { Move(id, target); NotifyChanged(); };
                _window.AddRequested += ToggleMenu;
                _window.SaveRequested += () => { ToggleMove(); NotifyChanged(); };
                _window.Resized += scale => { SetAppearance(config.OverlayOpacity, scale); PlaceChanged?.Invoke(); };
            }
            _window.SetPlace(config.OverlayX, config.OverlayY);
            _vm.SetActive(true); _window.SetCorner(Corners.Contains(config.OverlayCorner) ? config.OverlayCorner : Corners[0]); _window.Show();
        }
        else { _menu?.Close(); _window?.SetEditing(false); _vm?.SetActive(false); _window?.Hide(); }
        if (config.OverlayRefresh > 0) Pace(visible);
        KeepDrivesLive();
        LookKeys();
        config.OverlayVisible = visible;
        VisibilityChanged?.Invoke(visible);
    }

    public void SetCorner(string corner) { if (!Corners.Contains(corner)) return; config.OverlayCorner = corner; config.OverlayX = config.OverlayY = null; _window?.SetPlace(null, null); _window?.SetCorner(corner); }

    /// <summary>Alt+M: shows the overlay if it is hidden and puts it in the mode where the mouse moves and resizes it; again, out of it, keeping the place.</summary>
    public void ToggleMove()
    {
        if (!IsVisible) { SetVisible(true); if (!IsVisible) return; }
        bool on = _window is { Editing: false };
        _window!.SetEditing(on);
        if (!on) PlaceChanged?.Invoke();
    }

    /// <summary>Registers the global shortcuts (the settings' five, and Ctrl+Shift+O of the earliest releases) on a hidden message-only window of its own, so they work with or without
    /// the main window. A key another program already holds is not registered (the overlay still works from its button and the tray, so the caller only logs it); false when the
    /// show-or-hide key could not be had.</summary>
    public bool RegisterHotkey()
    {
        _source ??= new HotkeyWindow(id => { switch (id) { case MenuId: ToggleMenu(); break; case AltMId: ToggleMove(); break; case LayoutId: CycleLayout(); Saved?.Invoke(); break; case PresetId: CyclePreset(); Saved?.Invoke(); break; default: Toggle(); break; } });
        foreach (int id in new[] { HotkeyId, AltOId }) UnregisterHotKey(_source.Handle, id);
        LookKeys();
        var k = Keys.Parsed();
        bool old = RegisterHotKey(_source.Handle, HotkeyId, ModControl | ModShift | ModNoRepeat, VkO);
        return RegisterHotKey(_source.Handle, AltOId, k[0].Modifiers | ModNoRepeat, k[0].VirtualKey) || old;   // (when the tray holds it, it signals the app: see OverlaySignals)
    }

    /// <summary>The keys that change the overlay (move, layout, set, menu) are held only while it is on screen: hidden, they change nothing and belong to other programs.</summary>
    private void LookKeys()
    {
        if (_source is null) return;
        int[] ids = [AltMId, LayoutId, PresetId, MenuId]; var k = Keys.Parsed();
        for (int i = 0; i < ids.Length; i++) { UnregisterHotKey(_source.Handle, ids[i]); if (IsVisible) RegisterHotKey(_source.Handle, ids[i], k[i + 1].Modifiers | ModNoRepeat, k[i + 1].VirtualKey); }
    }

    /// <summary>The layout or the set changed by a shortcut: the settings are to be saved (the page shows the change too).</summary>
    public event Action? Saved;

    /// <summary>One shortcut changed on the settings page: false (and nothing changed) when the text is not a usable shortcut or another of the four already has it.</summary>
    public bool SetKey(string which, string text)
    {
        if (Core.Tray.Hotkey.Normalize(text) is not { } key) return false;
        var now = Keys;
        var next = which switch { "toggle" => now with { Toggle = key }, "move" => now with { Move = key }, "layout" => now with { Layout = key }, "preset" => now with { Preset = key }, "menu" => now with { Menu = key }, _ => null };
        if (next is null || next.Valid() != next) return false;
        (config.OverlayKeyToggle, config.OverlayKeyMove, config.OverlayKeyLayout, config.OverlayKeyPreset, config.OverlayKeyMenu) = (next.Toggle, next.Move, next.Layout, next.Preset, next.Menu);
        if (_source is not null) RegisterHotkey();
        return true;
    }

    /// <summary>A message-only window (no screen presence) that receives the shortcuts.</summary>
    private sealed class HotkeyWindow : NativeWindow
    {
        private readonly Action<int> _pressed;
        public HotkeyWindow(Action<int> pressed) { _pressed = pressed; CreateHandle(new CreateParams { Caption = "Mazesta overlay hotkey", Parent = -3 /* HWND_MESSAGE */ }); }
        protected override void WndProc(ref Message m) { if (m.Msg == WmHotkey && (int)m.WParam is HotkeyId or AltOId or AltMId or LayoutId or PresetId or MenuId) { _pressed((int)m.WParam); return; } base.WndProc(ref m); }
    }

    public void Dispose()
    {
        if (_source is not null) { foreach (int id in new[] { HotkeyId, AltOId, AltMId, LayoutId, PresetId, MenuId }) UnregisterHotKey(_source.Handle, id); _source.DestroyHandle(); }
        _menu?.Close(); _window?.Close(); _window?.Dispose(); _vm?.Dispose();
    }

    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterHotKey(nint hWnd, int id, int modifiers, int vk);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool UnregisterHotKey(nint hWnd, int id);
}
