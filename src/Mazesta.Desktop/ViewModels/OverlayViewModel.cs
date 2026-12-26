using System.Collections.ObjectModel; using System.Globalization; using CommunityToolkit.Mvvm.ComponentModel;
using Mazesta.Core.Hardware; using Mazesta.Core.Overlay; using Mazesta.Desktop.Localization; using Mazesta.Monitoring;
namespace Mazesta.Desktop.ViewModels;

/// <summary>One line of the overlay: what it is, its value now, and (when its chart is on) its last minute as a line in its part's colour, drawn
/// right under its own label so a chart is never anonymous. The value is the not-available dash when there is no good reading.</summary>
public sealed partial class OverlayRow : ObservableObject
{
    internal OverlayRow(OverlayItem item, string label, Unit unit, IReadOnlyList<SensorId> sensors, bool chart, string hue, string? style = null, bool wide = false)
    {
        Style = chart ? style ?? "line" : null; Wide = wide;
        Item = item; Label = label; Unit = unit; Sensors = sensors; HasChart = chart; Hue = hue; _trendMax = item.FixedMax ?? 1;
    }
    internal OverlayItem Item { get; }
    public string Id => Item.Id;
    public string Label { get; }
    internal Unit Unit { get; }
    /// <summary>Usually one sensor; Max and Sum items read several (every core, drive or adapter).</summary>
    internal IReadOnlyList<SensorId> Sensors { get; }
    public bool HasChart { get; }
    /// <summary>How a designed look draws the chart: "line", "bars" or "ring"; null without one.</summary>
    public string? Style { get; }
    /// <summary>The user gave it a line of its own, so its chart has room (<see cref="OverlayViewModel.HasWide"/>).</summary>
    public bool Wide { get; }
    public string Hue { get; }
    internal readonly Queue<double> History = new();
    /// <summary>The highest reading since the overlay came on; null until there is one.</summary>
    internal double? Peak;
    internal string PeakText = OverlayViewModel.Missing;
    [ObservableProperty] private string _value = OverlayViewModel.Missing;
    /// <summary>The value split for drawing: the number big and white, its unit small in the part's colour.</summary>
    [ObservableProperty] private string _number = OverlayViewModel.Missing;
    [ObservableProperty] private string _unitText = "";
    /// <summary>How full the row's bar is (value over its fixed top); a row without a fixed top, or charted, has no bar.</summary>
    [ObservableProperty] private double _fraction;
    public bool HasBar => Item.FixedMax is not null && !HasChart;
    [ObservableProperty] private double[] _trend = [];
    /// <summary>The chart's top: fixed for percentages and temperatures (0-100), otherwise a little above the highest point shown.</summary>
    [ObservableProperty] private double _trendMax;
    /// <summary>The chart's top written out ("max 71 °C"), so its scale can be read.</summary>
    [ObservableProperty] private string _trendCaption = "";
    /// <summary>The chart's top value alone ("71 °C"): the overlay draws it in its own left-to-right run next to the word, because WPF would
    /// reorder "71 °C" inside a right-to-left caption.</summary>
    [ObservableProperty] private string _trendMaxValue = "";
}

/// <summary>A block of the overlay (GAME, GPU, CPU, RAM, DISK, NET) in its part's colour. The game block names the program being measured; a
/// drive's own block names the drive.</summary>
public sealed partial class OverlaySection(OverlayPart part, string title, string hue, string? device = null) : ObservableObject
{
    public OverlayPart Part { get; } = part;
    public string? Device { get; } = device;
    public string Title { get; } = title;
    public string Hue { get; } = hue;
    /// <summary>The block's own box: its edge in the part's colour at a third, its ground washed with a tenth of it.</summary>
    public string HueEdge { get; } = "#59" + hue.TrimStart('#');
    public string HueTint { get; } = "#1A" + hue.TrimStart('#');
    public ObservableCollection<OverlayRow> Rows { get; } = [];
    [ObservableProperty] private string _subtitle = "";
}

/// <summary>
/// The always-on-top overlay: the items the technician chose (or a preset: game, render, troubleshooting), grouped by part in each part's colour,
/// each optionally with a labelled one-minute chart. It reads the monitor's own snapshots (no extra polling) and only while it is shown; the frame
/// rate comes from <see cref="IFrameRateSource"/>, which runs only while a frame item is shown. Every value is measured: an item the machine has
/// no sensor for is left out, one without a current reading shows a dash, and a frame rate that cannot be measured (Vulkan, OpenGL, nothing in
/// front) shows a dash too, never a guess.
/// </summary>
public sealed partial class OverlayViewModel : ObservableObject, IDisposable
{
    public const string Missing = "—";
    public const int TrendLength = 60;
    private static readonly Dictionary<OverlayPart, (string Title, string Hue)> Look = new()
    {
        // The same hues as the web edition's parts (css --c-*), so a part is one colour everywhere.
        [OverlayPart.Gaming] = ("GAME", "#FDD400"), [OverlayPart.Gpu] = ("GPU", "#B38BFF"), [OverlayPart.Cpu] = ("CPU", "#5BA8FF"),
        [OverlayPart.Memory] = ("RAM", "#35D0E0"), [OverlayPart.Storage] = ("DISK", "#FF9A4D"), [OverlayPart.Network] = ("NET", "#FF78B9"),
    };
    private readonly PollingEngine _engine; private readonly Func<Action, object> _dispatch; private readonly IFrameRateSource? _frames; private readonly IPingSource? _ping; private readonly Func<Core.Inventory.MemoryFacts?>? _memory;
    // Only the sensors the overlay shows are kept from each snapshot (a snapshot holds every sensor of the machine, often several hundred).
    private readonly Dictionary<SensorId, double?> _latest = [];
    private readonly HashSet<SensorId> _wanted;
    private bool _active;

    public IReadOnlyList<OverlaySection> Sections { get; }
    /// <summary>The part cards under the frame-rate card: every block but the game's.</summary>
    public IReadOnlyList<OverlaySection> Blocks { get; }
    /// <summary>The frame-rate block: the frame rate big, the 1 % low and frame time beside it, the last minute as a trace. Each is null when its item is
    /// not chosen, and the card is not drawn when none is.</summary>
    public OverlayRow? HeroFps { get; }
    public OverlayRow? HeroLow { get; }
    public OverlayRow? HeroLow01 { get; }
    public OverlayRow? HeroFrameTime { get; }
    /// <summary>The session's average, lowest and highest frame rate (<see cref="FrameRateSession"/>), each shown when chosen.</summary>
    public OverlayRow? HeroAvg { get; }
    public OverlayRow? HeroMin { get; }
    public OverlayRow? HeroMax { get; }
    /// <summary>The frame-generation and input-lag figures, each with its short tag. The frame-rate box draws only what is listed here or above.</summary>
    public IReadOnlyList<(OverlayRow Row, string Tag)> HeroExtra { get; private set; } = [];
    public bool HasHero => HeroFps is not null || HeroLow is not null || HeroLow01 is not null || HeroFrameTime is not null || HasSessionStats || HeroExtra.Count > 0;
    public bool HasSessionStats => HeroAvg is not null || HeroMin is not null || HeroMax is not null;
    private readonly FrameRateSession _session = new();
    /// <summary>The session's numbers for the web page's preview; null until the program in front has drawn.</summary>
    public double? SessionAverage => _session.Average;
    public double? SessionMin => _session.Min;
    public double? SessionMax => _session.Max;
    [ObservableProperty] private double[] _heroTrend = [];
    /// <summary>The 1 % low now, drawn as a level across the trace; NaN when it is not shown or not measured.</summary>
    [ObservableProperty] private double _heroLowValue = double.NaN;
    [ObservableProperty] private string _heroApp = "";
    private readonly Queue<double> _heroHistory = new();
    public double Opacity { get; }
    public double Scale { get; }
    /// <summary>The designed looks (<see cref="Views.OverlayRenderer"/>). "orbit" and the strips show the chosen items; the dashboards have fixed places, so each reads its own set.</summary>
    public static readonly string[] Themes = ["case-dark", "case-light", "case-line-dark", "case-line-light", "vector", "ledger", "relay", "mosaic", "twin", "compare", "inline", "sprint", "orbit", "strip-light", "strip-dark", "strip-tiles", "frametime", "bar", "performance", "table", "thermals", "sensors", "cards", "column", "heat"];
    /// <summary>"case" is the app's own look, dark or light with the app (<see cref="Services.OverlayService.Look"/>); the plain two columns and single column come last.</summary>
    public static readonly string[] Layouts = ["case", "case-dark", "case-light", "case-line-dark", "case-line-light", "orbit", "frametime", .. Themes.Where(t => !t.StartsWith("case", StringComparison.Ordinal) && t is not ("orbit" or "frametime")), "line", "compact", "columns", "list"];   // the order the menu, the page and Alt+L offer them in
    /// <summary>The looks along an edge of the screen: they break into rows, every other look into columns (<see cref="Across"/>).</summary>
    public static bool InRows(string layout) => layout is "line" or "bar" or "inline" or "sprint" || layout.StartsWith("strip-", StringComparison.Ordinal) || layout.StartsWith("case-line-", StringComparison.Ordinal);
    public const int MaxAcross = 4;
    /// <summary>How many columns (or rows, <see cref="InRows"/>) a look has while the user has chosen none.</summary>
    public static int OwnAcross(string layout) => layout is "case" or "case-dark" or "case-light" or "columns" ? 2 : 1;
    /// <summary>The looks that give a chosen reading a whole line.</summary>
    public static bool HasWide(string layout, OverlayPart part) => layout.StartsWith("case", StringComparison.Ordinal) || part == OverlayPart.Gaming && layout is "vector" or "ledger" or "relay" or "mosaic" or "twin" or "compare";
    /// <summary>The looks that place the parts in the user's order; the others have a place for each.</summary>
    public static bool OrdersParts(string layout) => !HasFixedSet(layout) && layout is not ("orbit" or "frametime");
    public bool IsThemed => Themes.Contains(Layout);
    /// <summary>The page shows the overlay's own picture of this look: a designed one, or one in more columns or rows than the page's sketch has.</summary>
    public bool AsPicture => IsThemed || Across != OwnAcross(Layout);
    /// <summary>The looks that draw a ring beside a percentage when the user picks one; the others have no place for it.</summary>
    public static bool DrawsRing(string layout) => layout.StartsWith("case", StringComparison.Ordinal) || layout is "vector" or "ledger" or "relay" or "mosaic" or "twin" or "compare" or "orbit" or "frametime";
    public static bool HasFixedSet(string layout) => ThemeSet(layout) is not null;
    private static string? ThemeSet(string layout) => layout switch
    {
        "bar" => "fps fgx fgtech res upscaler frametime gpu.load gpu.temp gpu.power cpu.load cpu.temp cpu.clock cpu.pclock cpu.eclock cpu.effclock cpu.peffclock cpu.eeffclock cpu.power ram.used net.ping net.down net.up",
        "performance" or "table" => "fps low1 low01 fgx fgtech res upscaler frametime gpu.load gpu.temp gpu.power cpu.load cpu.temp cpu.clock cpu.pclock cpu.eclock cpu.effclock cpu.peffclock cpu.eeffclock cpu.power gpu.vram gpu.vramload ram.used ram.load net.ping net.down net.up",
        "thermals" => "cpu.temp cpu.hotcore cpu.tctl cpu.ccdtemp1 cpu.ccdtemp2 cpu.ccdtemp3 cpu.ccdtemp4 cpu.ccdtemp5 cpu.ccdtemp6 cpu.ccdtemp7 cpu.ccdtemp8 cpu.clock cpu.pclock cpu.eclock cpu.effclock cpu.peffclock cpu.eeffclock gpu.hotspot gpu.temp gpu.vramtemp ram.temp storage.temp",
        "sensors" => "cpu.load cpu.maxthread cpu.temp cpu.hotcore cpu.tctl cpu.ccdtemp1 cpu.ccdtemp2 cpu.ccdtemp3 cpu.ccdtemp4 cpu.ccdtemp5 cpu.ccdtemp6 cpu.ccdtemp7 cpu.ccdtemp8 cpu.clock cpu.pclock cpu.eclock cpu.effclock cpu.peffclock cpu.eeffclock cpu.maxclock cpu.power cpu.voltage gpu.load gpu.temp gpu.hotspot gpu.vramtemp gpu.vram gpu.vramload gpu.clock gpu.memclock gpu.power gpu.voltage gpu.fan gpu.fanrpm ram.load ram.used ram.temp ram.speed storage.temp storage.activity storage.read storage.write",
        "cards" => "fps fgx fgtech res upscaler frametime low1 low01 gpu.load gpu.temp gpu.clock gpu.power gpu.voltage cpu.load cpu.temp cpu.clock cpu.pclock cpu.eclock cpu.effclock cpu.peffclock cpu.eeffclock cpu.power cpu.voltage ram.used ram.load net.ping net.loss net.jitter net.down net.up",
        "column" => "fps fgx fgtech res upscaler frametime low1 low01 gpu.load gpu.temp gpu.clock gpu.power cpu.load cpu.temp cpu.clock cpu.pclock cpu.eclock cpu.effclock cpu.peffclock cpu.eeffclock cpu.power gpu.vram gpu.vramload ram.used ram.load net.ping net.loss net.down net.up",
        "heat" => "cpu.temp cpu.hotcore cpu.tctl cpu.ccdtemp1 cpu.ccdtemp2 cpu.ccdtemp3 cpu.ccdtemp4 cpu.ccdtemp5 cpu.ccdtemp6 cpu.ccdtemp7 cpu.ccdtemp8 cpu.clock cpu.pclock cpu.eclock cpu.effclock cpu.peffclock cpu.eeffclock gpu.temp gpu.hotspot gpu.vramtemp ram.temp storage.temp",
        _ => null,
    };
    public static IReadOnlySet<string> ThemePool(string layout) => (ThemeSet(layout) ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
    /// <summary>What a look shows when the user has not chosen: its places, less the ones it offers but starts without.</summary>
    private static string? ThemeStart(string layout) => layout switch
    {
        "cards" => "fps fgx fgtech res upscaler frametime low1 low01 gpu.load gpu.temp gpu.clock gpu.power cpu.load cpu.temp cpu.clock cpu.pclock cpu.eclock cpu.effclock cpu.peffclock cpu.eeffclock cpu.power ram.used net.ping net.loss",
        "column" => "fps fgx fgtech res upscaler frametime low1 low01 gpu.load gpu.temp gpu.power cpu.load cpu.temp cpu.clock cpu.pclock cpu.eclock cpu.effclock cpu.peffclock cpu.eeffclock cpu.power gpu.vram gpu.vramload ram.used ram.load net.ping net.down net.up",
        "heat" => "cpu.temp cpu.hotcore cpu.tctl cpu.ccdtemp1 cpu.ccdtemp2 cpu.clock cpu.pclock cpu.eclock cpu.effclock cpu.peffclock cpu.eeffclock gpu.temp gpu.hotspot gpu.vramtemp ram.temp storage.temp",
        _ => ThemeSet(layout),
    };
    /// <summary>The readings a fixed look draws a graph for: only these can have their chart chosen.</summary>
    public static IReadOnlySet<string> ThemeCharts(string layout) => layout switch
    {
        "bar" or "performance" or "table" or "cards" or "column" => new HashSet<string> { "frametime" },
        "thermals" or "heat" => (ThemeSet(layout) ?? "").Split(' ').Except(OverlayCatalog.CpuClocks).ToHashSet(),
        _ => new HashSet<string>(),
    };
    /// <summary>The readings a fixed look shows now: the user's choice for it, else its start set; always in the look's own order, each with the chart choice it has.</summary>
    public static IReadOnlyList<OverlayChoice> ThemeChoices(string layout, IReadOnlyList<OverlayChoice>? saved)
    {
        var pool = (ThemeSet(layout) ?? "").Split(' '); var charts = ThemeCharts(layout);
        var list = saved is not null ? saved.Where(c => pool.Contains(c.Id)).Select(c => new OverlayChoice(c.Id, c.Chart && charts.Contains(c.Id))) : (ThemeStart(layout) ?? "").Split(' ').Select(id => new OverlayChoice(id, charts.Contains(id)));
        return [.. list.OrderBy(c => Array.IndexOf(pool, c.Id))];
    }
    /// <summary>The readings of a fixed look whose graph the user turned off.</summary>
    internal IReadOnlySet<string> NoChart { get; } = new HashSet<string>();
    /// <summary>The whole of the memory in use figures ("23.5 / 64 GB"), for the designed looks; null when the machine does not report it.</summary>
    internal string? RamTotalText => Total(_ramTotal) ?? (Now(_ramUsed) is { } u && Now(_ramFree) is { } f ? Format(u + f, _ramUsed!.Unit) : null);   // most boards report no total: in use and available are the whole
    internal string? VramTotalText => Total(_vramTotal);
    private SensorDefinition? _ramTotal, _vramTotal, _ramUsed, _ramFree;
    private double? Now(SensorDefinition? s) => s is null ? null : _latest.GetValueOrDefault(s.Id);
    private string? Total(SensorDefinition? s) => s is not null && _latest.GetValueOrDefault(s.Id) is { } v ? Format(v, s.Unit) : null;
    /// <summary>"list": one column of boxes; "columns": two boxes side by side; "line": everything in one row along the screen's edge, as a strip.</summary>
    /// <summary>No plate and no boxes: the text alone, outlined, the numbers in the part's colour.</summary>
    public bool Bare { get; init; }
    /// <summary>The rows or columns the user chose; 0 for the look's own.</summary>
    public int Split { get; init; }
    public int Across => Split > 0 ? Math.Min(Split, MaxAcross) : OwnAcross(Layout);
    /// <summary>Where a designed look was cut into its rows or columns (how many parts each has). Kept, so a figure gaining a digit does not move a part to another column.</summary>
    internal IReadOnlyList<int>? Cuts { get; set; }
    public string Layout { get; }
    public bool IsLine => Layout == "line";
    /// <summary>One line for each part, its name first and its figures one after another, under the frame rate: no labels and no charts but the frame rate's.</summary>
    public bool IsCompact => Layout == "compact";
    public bool IsStacked => !IsLine && !IsCompact;
    /// <summary>Titles and labels in English, the layout left to right, whatever the app's language is.</summary>
    public bool English { get; }
    internal string T(string key) => Loc.GetIn(English ? "en" : "fa", key);
    /// <summary>The widest the boxes have needed since the overlay came on: the panel only ever widens, so a figure gaining a digit does not make it jump back and forth.</summary>
    public float SeenWidth { get; set; }
    private readonly Dictionary<string, float> _seen = [];
    /// <summary>The widest <paramref name="key"/> has been since the overlay came on: the line mode keeps each figure's slot at that width, so the strip does not shrink and grow with every reading.</summary>
    internal float Hold(string key, float width) { _seen.TryGetValue(key, out var w); return _seen[key] = Math.Max(w, width); }
    /// <summary>Each box keeps 4 px on every side and the list gives back 4 px at its edges: two boxes and the 8 px between them fill the panel.
    /// The strip has no fixed width: it is as long as what it shows.</summary>
    public double PanelWidth => IsLine ? double.NaN : SeenWidth * Across + 8 * (Across - 1);
    public bool NeedsFrames { get; }
    /// <summary>A ping, loss or jitter item is shown: the echoes are sent only then, and only while the overlay is on screen.</summary>
    public bool NeedsPing { get; }
    /// <summary>The link as last measured while a ping item is shown (the web page's preview shows it too).</summary>
    public PingReading? Ping { get; private set; }
    /// <summary>The last frame reading while a frame item is shown (the web page's preview shows it too).</summary>
    public FrameRateReading? Frames { get; private set; }
    public event Action? Updated;
    /// <summary>The drive letters of a drive by its name ("C: D:"), when they are known: a drive block says which drive it reads, and a block over every drive lists their letters.</summary>
    public Func<string, string?>? DriveLetters { get; init; }

    public OverlayViewModel(PollingEngine engine, Func<Action, object> dispatch, IReadOnlyList<OverlayChoice>? items = null, IFrameRateSource? frames = null, double opacity = 0.9, double scale = 1, string layout = "list",
        IPingSource? ping = null, bool? english = null, Func<Core.Inventory.MemoryFacts?>? memory = null, IReadOnlyList<OverlayChoice>? themeItems = null)
    {
        _memory = memory; Layout = layout != "case" && Layouts.Contains(layout) ? layout : "case-dark"; English = english ?? !Loc.IsRtl;
        if (ThemeSet(Layout) is not null) { items = ThemeChoices(Layout, themeItems); NoChart = items.Where(c => !c.Chart).Select(c => c.Id).ToHashSet(); }
        // A look with no place for a ring shows that reading as its number and bar, never as a line the user did not ask for.
        if (items is not null && !DrawsRing(Layout)) items = [.. items.Select(c => c.Style == "ring" ? c with { Chart = false, Style = null } : c)];
        _engine = engine; _dispatch = dispatch; _frames = frames; _ping = ping;
        Opacity = Math.Clamp(opacity, 0.5, 1); Scale = Math.Clamp(scale, 0.7, 1.6);
        Sections = Build(engine.Hardware, items ?? OverlayCatalog.Presets[OverlayCatalog.DefaultPreset], English);
        _wanted = [.. Sections.SelectMany(s => s.Rows).SelectMany(r => r.Sensors)];
        if (IsThemed)
        {
            _ramTotal = OverlayCatalog.Resolve(new("ram.total", OverlayPart.Memory, "", [SensorRole.RamTotal]), engine.Hardware).FirstOrDefault();
            _vramTotal = OverlayCatalog.Resolve(new("gpu.vramtotal", OverlayPart.Gpu, "", [SensorRole.GpuVramTotal]), engine.Hardware).FirstOrDefault();
            _ramUsed = OverlayCatalog.Resolve(new("ram.inuse", OverlayPart.Memory, "", [SensorRole.RamUsed]), engine.Hardware).FirstOrDefault();
            _ramFree = OverlayCatalog.Resolve(new("ram.free", OverlayPart.Memory, "", [SensorRole.RamFree]), engine.Hardware).FirstOrDefault();
            foreach (var s in new[] { _ramTotal, _vramTotal, _ramUsed, _ramFree }) if (s is not null) _wanted.Add(s.Id);
        }
        NeedsFrames = Sections.Any(s => s.Part == OverlayPart.Gaming); NeedsPing = Sections.Any(s => s.Rows.Any(r => r.Item.IsPingItem));
        Blocks = [.. Sections.Where(s => s.Part != OverlayPart.Gaming)];
        var game = Sections.FirstOrDefault(s => s.Part == OverlayPart.Gaming)?.Rows ?? [];
        HeroFps = game.FirstOrDefault(r => r.Id == "fps"); HeroLow = game.FirstOrDefault(r => r.Id == "low1"); HeroLow01 = game.FirstOrDefault(r => r.Id == "low01"); HeroFrameTime = game.FirstOrDefault(r => r.Id == "frametime");
        HeroAvg = game.FirstOrDefault(r => r.Id == "fps.avg"); HeroMin = game.FirstOrDefault(r => r.Id == "fps.min"); HeroMax = game.FirstOrDefault(r => r.Id == "fps.max");
        var tags = new Dictionary<string, string> { ["res"] = "RES", ["upscaler"] = "SCALER", ["appfps"] = "REAL FPS", ["fgx"] = "FG", ["fgtech"] = "FG TYPE", ["appft"] = "REAL MS", ["inputlag"] = "LAG MS" };
        HeroExtra = [.. game.Where(r => tags.ContainsKey(r.Id)).Select(r => (r, tags[r.Id]))];   // in the user's order
        engine.SnapshotPublished += OnSnapshot;
    }

    /// <summary>Snapshots are only read while the overlay is on screen; turning it on starts the charts afresh (and the frame tracing, if needed).</summary>
    public void SetActive(bool active)
    {
        _active = active;
        if (NeedsFrames && _frames is not null) { if (active) _frames.Start(); else _frames.Stop(); }
        if (NeedsPing && _ping is not null) { if (active) _ping.Start(); else _ping.Stop(); }
        if (!active) return;
        foreach (var r in Sections.SelectMany(s => s.Rows)) { r.History.Clear(); r.Trend = []; r.Peak = null; r.PeakText = Missing; }
        _heroHistory.Clear(); HeroTrend = []; HeroLowValue = double.NaN; _session.Reset(); SeenWidth = 0; _seen.Clear();
    }

    /// <summary>The chosen items this machine can show, grouped into blocks (a part, or one drive's own block), the blocks in the order their first
    /// item was put and the items in their chosen order: the technician's order is the overlay's order.</summary>
    internal static IReadOnlyList<OverlaySection> Build(IReadOnlyList<HardwareNode> hardware, IReadOnlyList<OverlayChoice> choices, bool? english = null)
    {
        bool Include(HardwareNode n) => n.Kind != HardwareKind.Network || (!NetworkAdapterFilter.IsVirtualBinding(n.Name) && !n.Name.StartsWith("vEthernet", StringComparison.OrdinalIgnoreCase));
        var sections = new List<OverlaySection>();
        foreach (var choice in choices)
        {
            if (OverlayCatalog.Find(choice.Id) is not { } item || sections.Any(s => s.Rows.Any(r => r.Id == item.Id))) continue;
            IReadOnlyList<SensorDefinition> sensors = item.IsMeasured ? [] : OverlayCatalog.Resolve(item, hardware, Include);
            if (!item.IsMeasured && sensors.Count == 0) continue;
            var section = sections.FirstOrDefault(s => s.Part == item.Part && s.Device == item.Device);
            if (section is null)
            {
                var (title, hue) = Look[item.Part];
                // The part names stay (CPU, GPU, RAM); the three that are words are said in Persian.
                if (!(english ?? !Loc.IsRtl) && title is "GAME" or "DISK" or "NET") title = Loc.GetIn("fa", "Overlay_Word_" + (title == "GAME" ? "Game" : title == "DISK" ? "Disk" : "Net"));
                section = new OverlaySection(item.Part, title, hue, item.Device);
                if (item.Device is not null) section.Subtitle = hardware.FirstOrDefault(n => n.Id.Value == item.Device)?.Name ?? "";
                else section.Subtitle = PartName(item.Part, hardware, sensors);
                sections.Add(section);
            }
            section.Rows.Add(new(item, item.SensorId is not null ? sensors[0].Name : Loc.GetIn(english ?? !Loc.IsRtl ? "en" : "fa", item.LabelKey), item.IsMeasured ? Unit.None : item.Of is not null ? Unit.Percent : sensors[0].Unit, [.. sensors.Select(s => s.Id)], choice.Chart, section.Hue, choice.Style, choice.Wide));
        }
        return sections;
    }

    private string? DriveSubtitle(OverlaySection section)
    {
        var owners = section.Rows.SelectMany(r => r.Sensors).Select(id => id.Hardware).Distinct().Select(id => Root(_engine.Hardware, id)).OfType<HardwareNode>().DistinctBy(n => n.Id).ToList();
        if (owners.Count == 0) return null;
        string Letters(HardwareNode n) => DriveLetters?.Invoke(n.Name) ?? "";
        if (owners.Count == 1) return string.Join("  ", new[] { OverlayNames.Short(owners[0].Name), Letters(owners[0]) }.Where(x => x.Length > 0));
        // Several drives add up in one block: name them all by their letters (the name of a drive with no letter) so the figure is not anonymous.
        return string.Join(" ", owners.Select(n => Letters(n) is { Length: > 0 } l ? l : OverlayNames.Short(n.Name)));
    }

    /// <summary>The name of the part a block shows, for the top of the block: the processor's, the graphics card's, the one drive's or adapter's it reads (a block over several drives or adapters has no single name).
    /// The memory's comes with the facts of the modules (see <see cref="Apply"/>); the game block names the program being measured.</summary>
    private static string PartName(OverlayPart part, IReadOnlyList<HardwareNode> hardware, IReadOnlyList<SensorDefinition> sensors)
    {
        if (part is OverlayPart.Gaming or OverlayPart.Memory || sensors.Count == 0) return "";
        var owners = sensors.Select(s => s.Hardware).Distinct().Select(id => Root(hardware, id)).Distinct().ToList();
        return owners.Count == 1 && owners[0] is { } node ? OverlayNames.Short(node.Name) : "";
    }

    private static HardwareNode? Root(IReadOnlyList<HardwareNode> hardware, HardwareId id)
    {
        var node = hardware.FirstOrDefault(n => n.Id == id);
        while (node?.ParentId is { } parent && hardware.FirstOrDefault(n => n.Id == parent) is { } up) node = up;
        return node;
    }

    private void OnSnapshot(SensorSnapshot snapshot) { if (_active) _dispatch(() => Apply(snapshot)); }

    internal void Apply(SensorSnapshot snapshot)
    {
        foreach (var r in snapshot.Readings) if (_wanted.Contains(r.Id)) _latest[r.Id] = r.Quality == DataQuality.Ok ? r.Value : null;
        Frames = NeedsFrames ? _frames?.Read() : null;
        Ping = NeedsPing ? _ping?.Read() : null;
        _session.Add(Frames);
        foreach (var section in Sections)
        {
            if (section.Part == OverlayPart.Gaming) { var app = Frames?.App ?? ""; section.Subtitle = app.Contains("claude", StringComparison.OrdinalIgnoreCase) ? "" : app; HeroApp = section.Subtitle; }
            else if (section.Part == OverlayPart.Memory) section.Subtitle = _memory?.Invoke()?.Type ?? "";
            else if (section.Part == OverlayPart.Storage && DriveSubtitle(section) is { } drive) section.Subtitle = drive;
            foreach (var row in section.Rows)
            {
                if (row.Item.IsTextItem)
                {
                    // Words, not a number: no chart, no peak, no bar.
                    row.Value = TextValue(row.Id, Frames) ?? Missing; row.Number = row.Value; row.UnitText = ""; row.Fraction = 0;
                    continue;
                }
                double? v = row.Item.IsStatic ? StaticValue(row.Id) : row.Item.IsFrameItem ? FrameValue(row.Id, Frames) : row.Item.IsPingItem ? PingValue(row.Id, Ping)
                    : row.Item.Of is not null ? Share(_latest.GetValueOrDefault(row.Sensors[0]), _latest.GetValueOrDefault(row.Sensors[1]))
                    : OverlayCatalog.Combine(row.Item.Aggregate, row.Sensors.Select(id => _latest.GetValueOrDefault(id)));
                row.Value = v is { } x ? Text(row, x) : Missing;
                int cut = row.Value.LastIndexOf(' ');
                (row.Number, row.UnitText) = cut > 0 ? (row.Value[..cut], row.Value[(cut + 1)..]) : (row.Value, "");
                row.Fraction = v is { } f && row.Item.FixedMax is { } top ? Math.Clamp(f / top, 0, 1) : 0;
                if (row.HasChart || IsThemed) Chart(row, v);   // a designed look draws its own graphs, charted or not
                if (v is { } seen && !(seen <= row.Peak)) { row.Peak = seen; row.PeakText = Text(row, seen); }
                if (row == HeroFps)
                {
                    // The frame-rate block always draws its last minute, charted or not: it is what the block is for.
                    _heroHistory.Enqueue(v ?? double.NaN); while (_heroHistory.Count > TrendLength) _heroHistory.Dequeue();
                    HeroTrend = [.. _heroHistory];
                }
                if (row == HeroLow) HeroLowValue = v ?? double.NaN;
            }
        }
        Updated?.Invoke();
    }

    /// <summary>What the machine is, not what it does: the speed the RAM is set to run at (the app read it once from the modules); null until known, then the dash.</summary>
    private double? StaticValue(string id) => id == "ram.speed" ? _memory?.Invoke()?.SpeedMts : null;

    /// <summary>The words of a text item, or null while the game is not drawing or the thing cannot be told.</summary>
    internal static string? TextValue(string id, FrameRateReading? f) => f is null ? null : id switch { "res" => f.OutputResolution, "upscaler" => f.Upscaler, "fgtech" => f.FrameGenTech, _ => null };

    private double? FrameValue(string id, FrameRateReading? f) => id switch
    {
        // The session's numbers stay while the game is in front but has not drawn for a moment; the live ones do not.
        "fps.avg" => _session.Average, "fps.min" => _session.Min, "fps.max" => _session.Max,
        _ => f is null ? null : id switch { "fps" => f.Fps, "low1" => f.Low1Fps, "low01" => f.Low01Fps, "appfps" => f.AppFps, "fgx" => f.Multiplier, "frametime" => f.FrameTimeMs, "appft" => f.AppFrameTimeMs, "inputlag" => f.InputLagMs, _ => null },
    };

    private void Chart(OverlayRow row, double? value)
    {
        row.History.Enqueue(value ?? double.NaN);
        while (row.History.Count > TrendLength) row.History.Dequeue();
        double[] points = [.. row.History];
        double seen = double.NaN;
        foreach (double p in points) if (double.IsFinite(p) && !(p <= seen)) seen = p;
        row.TrendMax = row.Item.FixedMax ?? Math.Max((double.IsNaN(seen) ? 0 : seen) * 1.15, 1e-6);
        row.TrendMaxValue = double.IsNaN(seen) ? "" : Text(row, seen);
        row.TrendCaption = row.TrendMaxValue.Length > 0 ? string.Format(CultureInfo.InvariantCulture, T("Overlay_ChartMax"), row.TrendMaxValue) : "";
        row.Trend = points;
    }

    /// <summary>A lost echo has no time: the ping is then the dash, not a number.</summary>
    /// <summary>A part of a whole as a percentage; null when either was not read (never 0).</summary>
    internal static double? Share(double? part, double? whole) => part is { } p && whole is > 0 ? Math.Clamp(p / whole.Value * 100, 0, 100) : null;
    internal static double? PingValue(string id, PingReading? p) => id switch { "net.ping" => p?.PingMs, "net.loss" => p?.LossPercent, "net.jitter" => p?.JitterMs, _ => null };
    internal static string FormatPing(string id, double v) => id == "net.loss" ? v.ToString("F0", CultureInfo.InvariantCulture) + " %" : v.ToString(id == "net.jitter" ? "F1" : "F0", CultureInfo.InvariantCulture) + " ms";
    private static string Text(OverlayRow row, double v) => row.Item.IsStatic ? v.ToString("F0", CultureInfo.InvariantCulture) + " MT/s" : row.Item.IsFrameItem ? FormatFrame(row.Id, v) : row.Item.IsPingItem ? FormatPing(row.Id, v) : Format(v, row.Unit);

    internal static string FormatFrame(string id, double v) => id == "fgx" ? "×" + v.ToString("0.#", CultureInfo.InvariantCulture) : id is "frametime" or "appft" or "inputlag" ? v.ToString("F1", CultureInfo.InvariantCulture) + " ms" : v.ToString("F0", CultureInfo.InvariantCulture) + " FPS";

    /// <summary>Short forms for a glance: whole numbers except voltage; memory in GB once it passes a gigabyte.</summary>
    internal static string Format(double v, Unit unit)
    {
        string F(string format) => v.ToString(format, CultureInfo.InvariantCulture);
        return unit switch
        {
            Unit.Celsius => F("F0") + " °C", Unit.Percent => F("F0") + " %", Unit.MegaHertz => F("F0") + " MHz", Unit.Watt => F("F0") + " W", Unit.Volt => F("F3") + " V",
            Unit.Rpm => F("F0") + " RPM", Unit.Gigabyte => F("F1") + " GB",
            Unit.Megabyte => v >= 1024 ? (v / 1024).ToString("F1", CultureInfo.InvariantCulture) + " GB" : F("F0") + " MB",
            _ => Units.FormatWithSymbol(v, unit)
        };
    }

    public void Dispose() { _engine.SnapshotPublished -= OnSnapshot; if (_active && NeedsFrames) _frames?.Stop(); if (_active && NeedsPing) _ping?.Stop(); }
}
