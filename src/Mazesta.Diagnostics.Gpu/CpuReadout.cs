using System.Globalization; using Mazesta.Core.Inventory; using Mazesta.Diagnostics.Cpu; using Mazesta.Diagnostics.Gpu.Scene; using Mazesta.Monitoring;
namespace Mazesta.Diagnostics.Gpu;

/// <summary>What a processor run has to say about itself now: its name, what is being computed, the speed now and on average (null: none yet),
/// how far it is, its own lines of figures and where its time went.</summary>
internal sealed record CpuReadoutContent(string Title, string What, double? Speed, string Unit, double? Average, double Fraction, string Stage,
    IReadOnlyList<SceneOverlay.Row> Rows, IReadOnlyList<string> Notes);

/// <summary>
/// The readout beside the picture of a processor run (the simulations and the renderer): what is being computed, how fast right now, how far it
/// is, the threads by kind of core, and what the monitor reads of the processor and the RAM. A figure that was not read is left out. It has a
/// column of its own, so it never covers the picture; its text is laid out at most twice a second, and between those only copied.
/// </summary>
internal sealed class CpuReadout : IDisposable
{
    private readonly PollingEngine? _engine; private readonly MemoryFactsSource? _memory;
    private readonly Canvas _c; private readonly int _width, _height, _u;
    private readonly System.Diagnostics.Stopwatch _wall = System.Diagnostics.Stopwatch.StartNew();
    private uint[] _panel = [], _frame = []; private int _used; private long _composed;

    public CpuReadout(int pictureHigh, PollingEngine? engine, MemoryFactsSource? memory)
    {
        _engine = engine; _memory = memory;
        _u = Math.Max(15, pictureHigh / 56); _width = _u * 20; _height = _u * 42;
        _c = new Canvas(_width, _height);
    }

    /// <summary>The column's width, in the picture's pixels.</summary>
    public int Column => _width + 2 * _u;

    /// <summary>The window's frame: the column at the left, the picture whole beside it. Hidden, the column is left dark (the window keeps its
    /// size). <paramref name="threads"/> is the figures of <see cref="Threads"/>.</summary>
    public uint[] Beside(uint[] picture, int width, int high, Func<CpuReadoutContent> content, IReadOnlyList<SceneOverlay.Figure> threads, bool hidden)
    {
        const uint Back = 0x0B0E13;
        int wide = Column + width;
        if (_frame.Length != wide * high) _frame = new uint[wide * high];
        if (!hidden && (_composed == 0 || System.Diagnostics.Stopwatch.GetElapsedTime(_composed).TotalMilliseconds >= 500)) { Compose(content(), threads); _composed = System.Diagnostics.Stopwatch.GetTimestamp(); }
        for (int y = 0; y < high; y++)
        {
            int row = y * wide, at = y - _u;
            Array.Fill(_frame, Back, row, Column);
            if (!hidden && at >= 0 && at < _used) Array.Copy(_panel, at * _width, _frame, row + _u, _width);
            Array.Copy(picture, y * width, _frame, row + Column, width);
        }
        return _frame;
    }

    /// <summary>How many threads run, on a hybrid processor apart by kind of core: the cores of the highest efficiency class are the P-cores,
    /// the rest E-cores (and below them, where there are three classes, the low-power ones). <paramref name="processors"/> null: the threads
    /// are not pinned, so only their count is known.</summary>
    public static IReadOnlyList<SceneOverlay.Figure> Threads(int count, IReadOnlyList<(ushort Group, ulong Mask)>? processors, IReadOnlyList<CpuCore> cores)
    {
        static SceneOverlay.Figure F(int n, string unit) => new(n.ToString(CultureInfo.InvariantCulture), unit);
        var classes = cores.Select(c => c.EfficiencyClass).Distinct().OrderDescending().ToList();
        if (processors is null || classes.Count < 2) return [F(count, count == 1 ? "THREAD" : "THREADS")];
        string[] names = classes.Count == 2 ? ["P-CORE THREADS", "E-CORE THREADS"] : ["P-CORE THREADS", "E-CORE THREADS", "LP E-CORE THREADS"];
        return [.. classes.Take(names.Length).Select((k, i) => F(processors.Count(p => cores.Any(c => c.EfficiencyClass == k && c.Group == p.Group && (c.Mask & p.Mask) != 0)), names[i]))];
    }

    private void Compose(CpuReadoutContent p, IReadOnlyList<SceneOverlay.Figure> threads)
    {
        const uint White = 0xFFFFFF, Label = 0xC3C7CC, Faint = 0x8A9097, Rule = 0x2A2D31;
        static string N(double? v) => v is { } d ? d.ToString("F2", CultureInfo.InvariantCulture) : "—";
        int u = _u, x0 = u * 7 / 10, x1 = _width - x0, y = x0, line = u * 29 / 20;
        _c.Clear();
        _c.Text(x0, y, x1, y + u, p.Title, SceneOverlay.Game, u * 4 / 5, 800); y += line;
        Wrapped(p.What, Faint, u * 11 / 16, 400); y += u * 2 / 5;

        // the speed right now, large, with the average so far beside it
        string now = N(p.Speed); int big = u * 12 / 5, w = _c.Measure(now, big, 700);
        _c.Text(x0, y, x0 + w + u, y + u * 3, now, White, big, 700);
        _c.Text(x0 + w + u / 3, y + u * 13 / 10, x1, y + u * 3, p.Unit + " NOW", SceneOverlay.Game, u * 7 / 10, 800);
        _c.Text(x0, y + u / 5, x1, y + u * 6 / 5, "AVERAGE", SceneOverlay.Game, u * 3 / 5, 800, right: true);
        _c.Text(x0, y + u, x1, y + u * 5 / 2, N(p.Average), White, u * 23 / 20, 700, right: true);
        y += u * 3;
        _c.Fill(x0, y, x1, y + u / 4, Rule); _c.Fill(x0, y, x0 + (int)((x1 - x0) * Math.Clamp(p.Fraction, 0, 1)), y + u / 4, SceneOverlay.Game); y += u / 2;
        var time = _wall.Elapsed;
        _c.Text(x0, y, x1, y + u, $"{(int)time.TotalMinutes:00}:{time.Seconds:00}", Label, u * 3 / 4, 700, right: true);
        x1 -= u * 3; Wrapped(p.Stage, Label, u * 3 / 4, 700); x1 += u * 3; y += u * 2 / 5;

        var rows = p.Rows.ToList();
        rows.Add(new("CPU", SceneOverlay.CpuHue, threads));
        rows.AddRange(GpuSceneExecutor.Rows(_engine, null, DateTimeOffset.UtcNow, _memory?.Invoke()).Where(r => r.Name is "CPU" or "CCD" or "RAM").Select(r => r.Name == "CPU" ? r with { Name = "" } : r));
        foreach (var row in rows)
        {
            _c.Fill(x0, y, x1, y + 1, Rule);
            _c.Text(x0, y, x0 + u * 3, y + line, row.Name, row.Rgb, u * 4 / 5, 800, middle: true);
            int fx = x0 + u * 16 / 5;
            foreach (var f in row.Figures)
            {
                int vw = _c.Measure(f.Value, u, 700), uw = _c.Measure(f.Unit, u * 13 / 20, 700);
                if (fx + vw + uw > x1) { y += line; fx = x0 + u * 16 / 5; }   // a full line goes on below
                _c.Text(fx, y, fx + vw + 2, y + line, f.Value, White, u, 700, middle: true);
                _c.Text(fx + vw + u / 8, y + u / 6, x1, y + line, f.Unit, row.Rgb, u * 13 / 20, 700, middle: true);
                fx += vw + uw + u * 3 / 5;
            }
            y += line;
        }
        _c.Fill(x0, y, x1, y + 1, Rule); y += u * 3 / 10;
        foreach (var part in p.Notes) Wrapped(part, Label, u * 11 / 16, 400);
        _c.Text(x0, y, x1, y + u, "O hides this readout · Esc cancels", Faint, u * 5 / 8, 400); y += u * 3 / 2;
        _c.Flush();
        _used = Math.Min(y, _height);
        _panel = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(_c.Pixels).ToArray();
        for (int i = 0; i < _panel.Length; i++) _panel[i] &= 0xFFFFFF;
        for (int i = 0; i < _width; i++) _panel[i] = _panel[(_used - 1) * _width + i] = Rule;
        for (int i = 0; i < _used; i++) _panel[i * _width] = _panel[i * _width + _width - 1] = Rule;

        // A text wider than the column goes on to further lines, broken between words.
        void Wrapped(string text, uint colour, int size, int weight)
        {
            string row = "";
            foreach (var word in text.Split(' '))
            {
                string longer = row.Length == 0 ? word : row + " " + word;
                if (row.Length > 0 && _c.Measure(longer, size, weight) > x1 - x0) { Put(row); row = word; }
                else row = longer;
            }
            Put(row);
            void Put(string line) { _c.Text(x0, y, x1, y + u, line, colour, size, weight); y += u; }
        }
    }

    public void Dispose() => _c.Dispose();
}
