using System.Globalization; using Mazesta.Core.Inventory; using Mazesta.Diagnostics.Gpu.Scene; using Mazesta.Monitoring;
namespace Mazesta.Diagnostics.Gpu.Cfd;

/// <summary>How far a simulation's run is, for the readout: the speed of the last block of steps and of all of them so far (null: none solved
/// yet), the share of the work done (0 to 1) and what that share is of.</summary>
internal readonly record struct CfdProgress(double? Speed, double? Average, double Fraction, string Stage);

/// <summary>
/// The readout in the corner of a simulation's window: what is being computed, how fast right now, how far it is, and what the monitor reads
/// of the processor and the RAM. A figure that was not read is left out. It is drawn into the picture between blocks of steps, so it is never
/// inside the time the speed is measured over; its text is laid out at most twice a second, and between those only copied.
/// </summary>
internal sealed class CfdReadout : IDisposable
{
    private readonly CfdKind _kind; private readonly PollingEngine? _engine; private readonly MemoryFactsSource? _memory;
    private readonly Canvas _c; private readonly int _width, _height, _u;
    private readonly System.Diagnostics.Stopwatch _wall = System.Diagnostics.Stopwatch.StartNew();
    private uint[] _panel = []; private int _used; private long _composed;

    public CfdReadout(CfdKind kind, int pictureHigh, PollingEngine? engine, MemoryFactsSource? memory)
    {
        _kind = kind; _engine = engine; _memory = memory;
        _u = Math.Max(15, pictureHigh / 56); _width = _u * 29; _height = _u * 34;
        _c = new Canvas(_width, _height);
    }

    public void Draw(Canvas3D picture, ICfdScene scene, CfdProgress p)
    {
        if (_composed == 0 || System.Diagnostics.Stopwatch.GetElapsedTime(_composed).TotalMilliseconds >= 500) { Compose(scene, p); _composed = System.Diagnostics.Stopwatch.GetTimestamp(); }
        // Over the picture, as the graphics card's readout is over its frames: a pixel's brightness is its coverage of a darkened panel.
        int left = _u, top = _u, w = Math.Min(_width, picture.Width - left), h = Math.Min(_used, picture.Height - top);
        var frame = picture.Pixels;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                uint t = _panel[y * _width + x] & 0xFFFFFF, b = frame[(y + top) * picture.Width + x + left];
                uint cover = Math.Max(t & 255, Math.Max(t >> 8 & 255, t >> 16 & 255)), keep = (255 - cover) * 56 / 255;   // of 256: the picture stays faintly visible
                uint dim = ((b & 0xFF00FF) * keep >> 8 & 0xFF00FF) | ((b & 0x00FF00) * keep >> 8 & 0x00FF00);
                frame[(y + top) * picture.Width + x + left] = t + dim;
            }
    }

    private void Compose(ICfdScene scene, CfdProgress p)
    {
        const uint White = 0xFFFFFF, Label = 0xC3C7CC, Faint = 0x8A9097, Rule = 0x2A2D31;
        static string N(double? v, string f) => v is { } d ? d.ToString(f, CultureInfo.InvariantCulture) : "—";
        int u = _u, x0 = u * 7 / 10, x1 = _width - x0, y = x0, line = u * 29 / 20;
        _c.Clear();
        _c.Text(x0, y, x1, y + u, $"MAZESTA · CPU CFD · {(_kind.Id == "water" ? "WATER" : "EXPLOSION")} · {(_kind.Light ? "LIGHT" : "HEAVY")}", SceneOverlay.Game, u * 4 / 5, 800);
        y += line;
        _c.Text(x0, y, x1, y + u, scene.What, Faint, u * 11 / 16, 400); y += line;

        // the speed right now, large, with the average so far beside it
        string now = N(p.Speed, "F2"); int big = u * 12 / 5, w = _c.Measure(now, big, 700);
        _c.Text(x0, y, x0 + w + u, y + u * 3, now, White, big, 700);
        _c.Text(x0 + w + u / 3, y + u * 13 / 10, x1, y + u * 3, _kind.SpeedUnit + " NOW", SceneOverlay.Game, u * 7 / 10, 800);
        _c.Text(x0, y + u / 5, x1, y + u * 6 / 5, "AVERAGE", SceneOverlay.Game, u * 3 / 5, 800, right: true);
        _c.Text(x0, y + u, x1, y + u * 5 / 2, N(p.Average, "F2"), White, u * 23 / 20, 700, right: true);
        y += u * 3;
        _c.Fill(x0, y, x1, y + u / 4, Rule); _c.Fill(x0, y, x0 + (int)((x1 - x0) * Math.Clamp(p.Fraction, 0, 1)), y + u / 4, SceneOverlay.Game); y += u / 2;
        _c.Text(x0, y, x1, y + u, p.Stage, Label, u * 3 / 4, 700);
        var time = _wall.Elapsed;
        _c.Text(x0, y, x1, y + u, $"{(int)time.TotalMinutes:00}:{time.Seconds:00}", Label, u * 3 / 4, 700, right: true);
        y += line;

        var rows = scene.Computing().ToList();
        rows.Add(new("CPU", SceneOverlay.CpuHue, [new(scene.Crew.Count.ToString(CultureInfo.InvariantCulture), "THREADS")]));
        rows.AddRange(GpuSceneExecutor.Rows(_engine, null, DateTimeOffset.UtcNow, _memory?.Invoke()).Where(r => r.Name is "CPU" or "CCD" or "RAM").Select(r => r.Name == "CPU" ? r with { Name = "" } : r));
        if (_kind.Id != "water") rows.Add(new("", SceneOverlay.RamHue, [new((_kind.Bytes >> 20).ToString(CultureInfo.InvariantCulture), "MB HELD BY THE SIMULATION")]));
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
        foreach (var part in scene.Shares().Replace("time solving: ", "").Replace("%, ", "%|").Split('|'))
        {
            _c.Text(x0, y, x1, y + u, part, Label, u * 11 / 16, 400); y += u;
        }
        _c.Text(x0, y, x1, y + u, "O hides this readout · Esc cancels", Faint, u * 5 / 8, 400); y += u * 3 / 2;
        _c.Flush();
        _used = Math.Min(y, _height);
        _panel = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(_c.Pixels).ToArray();
        for (int i = 0; i < _width; i++) _panel[i] = _panel[(_used - 1) * _width + i] = Rule;
        for (int i = 0; i < _used; i++) _panel[i * _width] = _panel[i * _width + _width - 1] = Rule;
    }

    public void Dispose() => _c.Dispose();
}
