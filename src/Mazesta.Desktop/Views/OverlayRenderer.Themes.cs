using System.Drawing; using System.Drawing.Drawing2D; using System.Drawing.Imaging;
using Mazesta.Core.Overlay; using Mazesta.Desktop.ViewModels;
namespace Mazesta.Desktop.Views;

/// <summary>
/// The owner's designed looks: cards, strips and bars, each with the Mazesta mark. In Persian the whole layout is mirrored (the graphs still run left to right in time). A figure the machine has
/// no sensor for is left out; one without a reading is a dash and its ring, gauge or bar stays empty. Every graph is what was measured.
/// </summary>
public static partial class OverlayRenderer
{
    /// <summary>No shadow under the text: a designed look sits on its own plate (a shadow muddies colour on a light one).</summary>
    [ThreadStatic] private static bool s_flat;
    private static readonly FontFamily Ui = Family("Bahnschrift", "Segoe UI"), UiBold = Family("Bahnschrift", "Segoe UI Semibold", "Segoe UI");
    private static readonly Color Cream = Hex("#F4F3EE"), CreamInk = Hex("#17191C"), CreamGrey = Hex("#5A5F66"), CreamRule = Hex("#D5D3CC"),
        Dark = Hex("#1B1E23"), Yellow = Hex("#FFD814"), Coral = Hex("#FF8A5C"), Mint = Hex("#66EBC1"), Soft = Hex("#B9BFC8"), Teal = Hex("#0F7A68"), Rust = Hex("#B5441F");

    private static Bitmap Themed(OverlayViewModel vm, float ppd)
    {
        s_flat = true;
        using var probe = new Bitmap(1, 1); using var pg = Graphics.FromImage(probe); Prepare(pg);
        bool rows = OverlayViewModel.InRows(vm.Layout); var sheets = Sheets(vm, pg, rows); int n = sheets.Count;
        // The rows are as wide as the widest and the columns as tall as the tallest, on one plate where the look has one.
        var sizes = sheets.Select(s => s.Run(pg, null, default)).ToList(); var cell = new SizeF(sizes.Max(s => s.Width), sizes.Max(s => s.Height)); float gap = sheets[0].Gap;
        var size = rows ? new SizeF(cell.Width, n * cell.Height + (n - 1) * gap) : new SizeF(n * cell.Width + (n - 1) * gap, cell.Height);
        var bmp = new Bitmap(Math.Max(1, (int)Math.Ceiling(size.Width * ppd)), Math.Max(1, (int)Math.Ceiling(size.Height * ppd)), PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(bmp);
        Prepare(g); g.Clear(Color.Transparent); g.ScaleTransform(ppd, ppd);
        for (int i = 0; i < n; i++)
        {
            float dx = rows ? 0 : (vm.English ? i : n - 1 - i) * (cell.Width + gap), dy = rows ? i * (cell.Height + gap) : 0;
            var saved = g.Save(); g.TranslateTransform(dx, dy); s_at = new(dx, dy);
            try { sheets[i].Plate_ = i == 0 ? new RectangleF(-dx, -dy, size.Width, size.Height) : null; sheets[i].Run(pg, g, cell); } finally { s_at = default; g.Restore(saved); }
        }
        return bmp;
    }

    /// <summary>The look once for each row or column, each with the parts that go in it: the user's order stays, and the longest is as short as it can be.</summary>
    private static List<Sheet> Sheets(OverlayViewModel vm, Graphics m, bool rows)
    {
        // The app's own look flows its cards itself.
        int n = vm.Layout is "case-dark" or "case-light" ? 1 : Math.Min(vm.Across, vm.Sections.Count);
        if (n <= 1) return [new(vm, vm.Sections, true)];
        List<OverlaySection> Part(int from, int count) => [.. vm.Sections.Skip(from).Take(count)];
        vm.Cuts ??= Cut(vm.Sections.Count, n, (from, count) => new Sheet(vm, Part(from, count), from == 0).Run(m, null, default) is var s && rows ? s.Width : s.Height);
        var sheets = new List<Sheet>(); int at = 0;
        foreach (int count in vm.Cuts) { sheets.Add(new(vm, Part(at, count), at == 0)); at += count; }
        return sheets;
    }

    /// <summary>How many of <paramref name="count"/> things in a row go in each of <paramref name="n"/> groups, so that the longest group is as short as it can be.</summary>
    internal static List<int> Cut(int count, int n, Func<int, int, float> length)
    {
        n = Math.Clamp(n, 1, Math.Max(1, count)); var known = new Dictionary<(int, int), float>();
        float Of(int from, int c) => known.TryGetValue((from, c), out var v) ? v : known[(from, c)] = length(from, c);
        (float Longest, List<int> Groups) Best(int from, int left)
        {
            if (left == 1) return (Of(from, count - from), [count - from]);
            (float Longest, List<int> Groups) best = (float.MaxValue, []);
            for (int c = 1; c <= count - from - (left - 1); c++) { var rest = Best(from + c, left - 1); float longest = Math.Max(Of(from, c), rest.Longest); if (longest < best.Longest) best = (longest, [c, .. rest.Groups]); }
            return best;
        }
        return Best(0, n).Groups;
    }

    /// <summary>One drawing of a designed look. Run twice: without a picture to find the size, then onto it. Positions come only from the text
    /// measure, so both passes agree.</summary>
    private sealed partial class Sheet(OverlayViewModel vm, IReadOnlyList<OverlaySection> sections, bool lead)
    {
        /// <summary>The whole panel, for the first row or column: it paints the plate under all of them.</summary>
        public RectangleF? Plate_;
        /// <summary>Between two rows or columns: none on one plate, a little where each piece stands by itself.</summary>
        public float Gap { get; private set; } = 6;
        private Graphics _m = null!; private Graphics? _g; private SizeF _size;
        private readonly Dictionary<string, OverlayRow> _rows = sections.SelectMany(s => s.Rows).GroupBy(r => r.Id).ToDictionary(x => x.Key, x => x.First());

        public SizeF Run(Graphics m, Graphics? g, SizeF size)
        {
            _m = m; _g = g; _size = size;
            return vm.Layout switch
            {
                "orbit" => OrbitPlus(), "cards" => Cards(), "column" => Column(), "heat" => Heat(), "frametime" => RacingPlus(), "bar" => Bar(), "performance" => Performance(), "table" => Table(), "thermals" => Thermals(), "sensors" => Sensors(),
                "vector" => Studio(Look.Vector), "ledger" => Studio(Look.Ledger), "relay" => Studio(Look.Relay), "mosaic" => Studio(Look.Mosaic), "twin" => Studio(Look.Twin), "compare" => Studio(Look.Compare),
                "inline" => Inline(), "sprint" => Sprint(),
                "case-dark" => Case(CaseDark), "case-light" => Case(CaseLight), "case-line-dark" => CaseLine(CaseDark), "case-line-light" => CaseLine(CaseLight),
                "strip-light" => Strip(Cream, CreamInk, CreamGrey, Rust, Rust, null, false),
                "strip-dark" => Strip(Hex("#15171C"), Color.White, Soft, Yellow, Yellow, null, true),
                _ => Strip(Color.Transparent, Color.White, Soft, Hex("#7CEBD3"), Hex("#5FF0CF"), Hex("#12262B"), false),
            };
        }

        // ——— Pieces ———
        private OverlayRow? R(string id) => _rows.GetValueOrDefault(id);
        private bool Has(string id) => _rows.ContainsKey(id);
        private static string Tight(string s) => s.Replace(" °C", "°C").Replace(" %", "%");
        // While the overlay is being arranged each reading's text is an instance of its own, so the place it is drawn at tells whose it is.
        private readonly Dictionary<string, string> _whose = new(ReferenceEqualityComparer.Instance);
        private string Own(string id, string s) { if (s_spots is null || _g is null || !_rows.ContainsKey(id)) return s; s = new string(s.AsSpan()); _whose[s] = id; return s; }
        private string V(string id) => Own(id, Tight(R(id)?.Value ?? OverlayViewModel.Missing));
        private string N(string id) => Own(id, R(id)?.Number ?? OverlayViewModel.Missing);
        /// <summary>The frame rates of a list or strip are named by their label, so they go without the "FPS" after each.</summary>
        private string Cell(string id) => id is "fps" or "low1" or "low01" or "fps.avg" or "fps.min" or "fps.max" or "appfps" ? N(id) : V(id);
        private string ShortLabel(OverlayRow r) => Own(r.Id, ShortName(r));
        private string ShortName(OverlayRow r) => r.Id switch { "appfps" => Say("RawFps"), "fgx" => Say("Fg"), "appft" => Say("RawTime"), "inputlag" => Say("InputLag"), "res" => Say("Res"), "upscaler" => Say("Scaler"), "fgtech" => Say("FgType"), "fps.avg" => Say("Avg"), "fps.min" => Say("Min"), "fps.max" => Say("Max"), _ => r.Label };
        private double[] Trend(string id) => vm.NoChart.Contains(id) ? [] : R(id)?.Trend ?? [];
        private double Share(string id) => R(id) is { } r && r.Number != OverlayViewModel.Missing ? r.Fraction : 0;
        private OverlaySection? Section(OverlayPart part) => sections.FirstOrDefault(s => s.Part == part);
        private string Name(OverlayPart part) => Section(part)?.Subtitle ?? "";
        private static string Join(params string?[] parts) => string.Join("  ·  ", parts.Where(p => !string.IsNullOrEmpty(p) && p != OverlayViewModel.Missing));
        /// <summary>"8.2 / 24 GB" when the whole is known, else the used figure alone.</summary>
        private string Of(string id, string? whole) => whole is null || N(id) == OverlayViewModel.Missing ? V(id) : $"{N(id)} / {whole}";
        /// <summary>The processor's clocks in one line, whatever kind it is: "4200  ·  EFF 4170 MHz", or "P 5500  E 4200  ·  EFF P 5100  E 3900 MHz" for a hybrid. Empty when none is shown.</summary>
        private string CpuClockLine()
        {
            string Pair(string p, string e) => string.Join("  ", new[] { ("P ", N(p)), ("E ", N(e)) }.Where(c => c.Item2 != OverlayViewModel.Missing).Select(c => c.Item1 + c.Item2));
            string now = Has("cpu.clock") ? N("cpu.clock") : Pair("cpu.pclock", "cpu.eclock"), eff = Has("cpu.effclock") ? N("cpu.effclock") : Pair("cpu.peffclock", "cpu.eeffclock");
            var line = Join(now, eff.Length > 0 && eff != OverlayViewModel.Missing ? "EFF " + eff : null);
            return line.Length > 0 ? line + " MHz" : "";
        }
        /// <summary>The size the game is drawn at and the upscaler it has loaded: "1920×1080  ·  DLSS".</summary>
        private string Scale() => Join(Has("res") ? N("res") : null, Has("upscaler") ? N("upscaler") : null);
        /// <summary>The line under the frame rate: the size and upscaler, then the frame-generation figures.</summary>
        private string FgLine() => Join(Scale(), Fg());
        /// <summary>The frame-generation figures, only while frames are being generated: "FG ×2.0 · RAW 56 FPS · LAG 48 ms".</summary>
        private string Fg() => R("fgx") is { } x && x.Number.StartsWith('×') && x.Number != "×1"
            ? Join(Say("Fg") + " " + x.Number + (Has("fgtech") && N("fgtech") != OverlayViewModel.Missing ? " " + N("fgtech") : ""), Has("appfps") ? Say("Raw") + " " + V("appfps") : null, Has("inputlag") ? Say("Lag") + " " + V("inputlag") : null) : "";

        /// <summary>Where something <paramref name="w"/> wide at <paramref name="x"/> goes: unchanged in English, mirrored in Persian.</summary>
        private float X(float x, float w = 0) => vm.English || _g is null ? x : _size.Width - x - w;
        private RectangleF Flip(RectangleF r) => new(X(r.X, r.Width), r.Y, r.Width, r.Height);
        /// <summary>The look's own words ("Temp", "SYSTEM LOAD"), in the overlay's language.</summary>
        private string Say(string word) => vm.T("Overlay_Word_" + word);
        private static bool Persian(string s) => s.Any(c => c is >= '\u0600' and <= '\u06FF');
        /// <summary>Inside Persian words a figure keeps its own order: without a left-to-right mark "42°C" comes out as "C°42".</summary>
        private static string Ordered(string s) => Persian(s) ? System.Text.RegularExpressions.Regex.Replace(s, @"(?<=^|\s)(?=[×\d])", "\u200E") : s;
        private static FontFamily Face(string s, bool bold, bool num) => Persian(s) ? bold ? PersianText : PersianPlain : num ? NumFace : bold ? UiBold : Ui;
        private float W(string s, float px, bool bold = true, bool num = false) => Text(_m, Ordered(s), Face(s, bold, num), px, num ? FontStyle.Bold : FontStyle.Regular, Persian(s)).Width; //_m, s, Face(s, bold, num), px, num ? FontStyle.Bold : FontStyle.Regular, Persian(s)).Width;
        /// <summary>A line of text whose middle is at <paramref name="cy"/>; align: 0 from x, 1 ending at x, 2 centred on x. Returns its width.</summary>
        private float T(string s, float px, Color c, float x, float cy, int align = 0, bool bold = true, bool num = false, float max = 0)
        {
            var id = _whose.GetValueOrDefault(s); s = Ordered(s); bool fa = Persian(s); var face = Face(s, bold, num); var style = num || fa && bold ? FontStyle.Bold : FontStyle.Regular;
            var z = Text(_m, s, face, px, style, fa); if (!fa) cy += px * 0.11f;   // Bahnschrift sits high in its line
            float w = max > 0 ? Math.Min(z.Width, max) : z.Width, at = align == 1 ? x - w : align == 2 ? x - w / 2 : x;
            if (id is not null) Note(id, new RectangleF(X(at, w), cy - z.Height / 2, w, z.Height));
            if (_g is not null) { if (w < z.Width) DrawClipped(_g, s, face, px, style, c, new RectangleF(X(at, w), cy - z.Height / 2, w, z.Height), fa); else Draw(_g, s, face, px, style, c, X(at, w), cy - z.Height / 2, fa); }
            return w;
        }
        private void Box(RectangleF r, Color fill, float radius) { if (_g is null || fill.A == 0) return; using var p = Rounded(Flip(r), radius); using var b = new SolidBrush(fill); _g.FillPath(b, p); }
        private void Rule(float x1, float y1, float x2, float y2, Color c, float width = 1) { if (_g is null) return; using var p = new Pen(c, width); _g.DrawLine(p, X(x1), y1, X(x2), y2); }
        private void Dot(float cx, float cy, float r, Color c) => Spot(X(cx), cy, r, c);
        private void Spot(float cx, float cy, float r, Color c) { if (_g is null) return; using var b = new SolidBrush(c); _g.FillEllipse(b, cx - r, cy - r, 2 * r, 2 * r); }
        /// <summary>A light plate lets through a third as much as a dark one: its dark text is unreadable over whatever shows behind it.</summary>
        private Color Plate(Color c) => Color.FromArgb((int)Math.Round((c.GetBrightness() > 0.7f ? 1 - (1 - vm.Opacity) / 3 : vm.Opacity) * 255), c);
        private void Card(Color c, float radius, Color? edge = null)
        {
            Gap = 0; if (_g is null || Plate_ is not { } r) return;
            using (var p = Rounded(r, radius)) using (var b = new SolidBrush(Plate(c))) _g.FillPath(b, p);
            if (edge is { } e) { r.Inflate(-0.5f, -0.5f); using var rim = Rounded(r, radius - 0.5f); using var pen = new Pen(e, 1); _g.DrawPath(pen, rim); }
        }

        /// <summary>The Mazesta mark: its wordmark in ink on the yellow disc.</summary>
        private void Badge(float x, float y, float d)
        {
            if (_g is null || !lead) return;
            Dot(x + d / 2, y + d / 2, d / 2, Yellow);
            var path = Logo(); var box = path.GetBounds(); float k = d * 0.72f / box.Width;
            var saved = _g.Save(); _g.TranslateTransform(X(x + d / 2) - (box.X + box.Width / 2) * k, y + d / 2 - (box.Y + box.Height / 2) * k); _g.ScaleTransform(k, k);
            using (var b = new SolidBrush(Hex("#111111"))) _g.FillPath(b, path);
            _g.Restore(saved);
        }
        /// <summary>The name beside the mark, once for the whole panel.</summary>
        private float Brand(float px, Color ink, float x, float cy) => lead ? T("MAZESTA", px, ink, x, cy) : 0;
        /// <summary>The mark and the name, the look's title at the far end.</summary>
        private float Header(float x, float y, float w, Color ink, string title, Color titleInk)
        {
            Badge(x, y, 26);
            Brand(14, ink, x + 33, y + 13);
            if (lead) T(title, 10.5f, titleInk, x + w, y + 13, 1);
            return y + 26;
        }

        /// <summary>The last minute on 0..max (a little above the highest shown when null); a missing reading breaks the line.</summary>
        private void Graph(RectangleF r, double[] values, Color stroke, double? max = null, bool fill = false, bool dot = false)
        {
            if (_g is null || values.Count(double.IsFinite) < 2) return;
            r = Flip(r);
            double top = max ?? values.Where(double.IsFinite).Max() * 1.15; if (top <= 0) top = 1;
            float step = r.Width / (OverlayViewModel.TrendLength - 1), x0 = r.Right - (values.Length - 1) * step;
            PointF P(int i) => new(x0 + i * step, r.Bottom - (float)Math.Clamp(values[i] / top, 0, 1) * r.Height);
            using var pen = new Pen(stroke, 1.4f) { LineJoin = LineJoin.Round }; using var tint = new SolidBrush(Color.FromArgb(48, stroke));
            foreach (var run in Runs(values, P))
            {
                if (run.Count < 2) continue;
                if (fill) { using var area = new GraphicsPath(); area.AddLines([.. run, new PointF(run[^1].X, r.Bottom), new PointF(run[0].X, r.Bottom)]); _g.FillPath(tint, area); }
                _g.DrawLines(pen, run.ToArray());
            }
            if (dot && double.IsFinite(values[^1])) { var p = P(values.Length - 1); Spot(p.X, p.Y, 3, stroke); }
        }
        /// <summary>A temperature's graph is scaled to its own range, so its movement shows.</summary>
        private void Swing(RectangleF r, double[] values, Color stroke, bool fill = false)
        {
            var finite = values.Where(double.IsFinite).ToList(); if (finite.Count < 2) return;
            double low = finite.Min() - 2, high = finite.Max() + 2;
            Graph(r, [.. values.Select(v => v - low)], stroke, high - low, fill, dot: true);
        }
        private void Columns(RectangleF r, double[] values, Color c)
        {
            if (_g is null || !values.Any(double.IsFinite)) return;
            r = Flip(r);
            double top = Math.Max(values.Where(double.IsFinite).Max() * 1.15, 1e-9); float step = r.Width / OverlayViewModel.TrendLength, x0 = r.Right - values.Length * step;
            using var b = new SolidBrush(c);
            for (int i = 0; i < values.Length; i++)
                if (double.IsFinite(values[i])) { float h = Math.Max(1.5f, (float)(values[i] / top) * r.Height); _g.FillRectangle(b, x0 + i * step, r.Bottom - h, Math.Max(1, step - 1.2f), h); }
        }
        private void Ring(float cx, float cy, float r, float thick, double share, Color track, Color hue)
        {
            if (_g is null) return;
            var box = new RectangleF(X(cx) - r, cy - r, 2 * r, 2 * r);
            using (var p = new Pen(track, thick)) _g.DrawEllipse(p, box);
            if (share > 0) { using var p = new Pen(hue, thick); _g.DrawArc(p, box, -90, (float)(360 * Math.Clamp(share, 0, 1))); }
        }
        private void Segments(float x, float y, float w, float h, int n, double share, Color on, Color off)
        {
            float step = w / n; int lit = (int)Math.Round(n * Math.Clamp(share, 0, 1));
            for (int i = 0; i < n; i++) Box(new RectangleF(x + i * step, y, step - 2, h), i < lit ? on : off, 1);
        }
        /// <summary>The rate big, "FPS" by it, its frame time's last minute beside it and the frame time under the trace.</summary>
        private void FrameRow(float x, float y, float w, Color ink, Color accent, float big)
        {
            float nw = T(N("fps"), big, ink, x, y + 26, num: true);
            float fw = T("FPS", 12, accent, x + nw + 6, y + 34);
            float gx = x + Math.Max(nw + 6 + fw + 14, 108);
            Graph(new RectangleF(gx, y + 6, x + w - gx, 30), Trend("frametime"), accent, fill: true, dot: true);
            if (Has("frametime")) T(V("frametime"), 12, accent, x + w, y + 47, 1, num: true);
        }

        // ——— Bar: one low strip, the rate with its trace, then each part's figure with two small ones under it ———
        private SizeF Bar()
        {
            const float H = 56;
            Color rule = Hex("#333A45");
            Card(Hex("#161B22"), 10);
            Badge(12, 15, 26); float x = lead ? 45 : -18; x += Brand(13, Color.White, x, H / 2) + 16;   // a later row starts with its first part, that part's rule outside the plate
            if (Has("fps"))
            {
                Rule(x, 10, x, H - 10, rule); x += 14;
                float slot = vm.Hold("bar/fps", W(N("fps"), 28, num: true));
                T(N("fps"), 28, Color.White, x, H / 2, num: true); x += slot + 5;
                x += T("FPS", 11, Yellow, x, H / 2 + 6) + 10;
                if (Has("frametime")) { Graph(new RectangleF(x, 16, 70, 24), Trend("frametime"), Yellow); x += 70; }
                if (FgLine() is var fg && fg.Length > 0) x += T(fg, 10.5f, Yellow, x + 10, H / 2) + 10;
                x += 14;
            }
            void Cell(string name, Color hue, string main, string sub)
            {
                Rule(x, 10, x, H - 10, rule); x += 14;
                Box(new RectangleF(x, 12, 3, 13), hue, 1);
                float a = 7 + T(name, 11.5f, hue, x + 7, 19); a += 10 + T(main, 17, Color.White, x + a + 10, 19, num: true);
                float b = T(sub, 11, Soft, x, 39, bold: false);
                x += vm.Hold("bar/" + name, Math.Max(a, b)) + 16;
            }
            if (Has("gpu.load")) Cell("GPU", Hex("#B7A3FF"), V("gpu.load"), Join(V("gpu.temp"), V("gpu.power")));
            if (Has("cpu.load")) Cell("CPU", Hex("#7FBFFF"), V("cpu.load"), Join(V("cpu.temp"), V("cpu.power"), CpuClockLine()));
            if (Has("ram.used")) Cell("RAM", Hex("#5EDCC8"), V("ram.used"), vm.RamTotalText is { } t ? Say("Of") + " " + t : "");
            if (Has("net.ping")) Cell(Say("Net"), Hex("#FF9DBB"), V("net.ping"), Has("net.down") ? $"↓ {V("net.down")}  ↑ {V("net.up")}" : "");
            return new SizeF(x, H);
        }

        // ——— Performance: the rate and its trace, then one line for each part ———
        private SizeF Performance()
        {
            const float Wd = 310, x = 14, w = Wd - 28;
            Color rule = Hex("#333A45");
            Card(Hex("#171A21"), 12);
            float y = Header(x, 12, w, Color.White, Say("Performance"), Soft) + 9;
            Rule(x, y, x + w, y, rule); y += 8;
            if (Has("fps")) { FrameRow(x, y, w, Color.White, Yellow, 44); y += 56; }
            if (Has("low1") || Has("low01"))
            {
                float a = T("1% LOW", 10.5f, Soft, x, y + 10); T(N("low1"), 16, Color.White, x + a + 10, y + 10, num: true);
                T("0.1% LOW", 10.5f, Soft, x + w / 2, y + 10); T(N("low01"), 16, Color.White, x + w, y + 10, 1, num: true);
                y += 24;
            }
            if (FgLine() is var fg && fg.Length > 0) { T(fg, 10.5f, Yellow, x, y + 8); y += 18; }
            y += 4;
            void Line(string name, Color hue, string main, string side)
            {
                Rule(x, y, x + w, y, rule);
                Box(new RectangleF(x, y + 8, 3, 14), hue, 1); T(name, 12, hue, x + 8, y + 15);
                T(main, 14.5f, Color.White, x + 74, y + 15, num: true); T(side, 12, Soft, x + w, y + 15, 1, false); y += 30;
            }
            if (Has("gpu.load")) Line("GPU", Hex("#B7A3FF"), Join(V("gpu.load"), V("gpu.temp")), V("gpu.power"));
            if (Has("cpu.load")) Line("CPU", Hex("#7FBFFF"), Join(V("cpu.load"), V("cpu.temp")), V("cpu.power"));
            if (CpuClockLine() is { Length: > 0 } clocks) { T(clocks, 11, Soft, x + 8, y + 4, bold: false); y += 16; }
            if (Has("gpu.vram")) Line("VRAM", Hex("#B7A3FF"), Of("gpu.vram", vm.VramTotalText), Has("gpu.vramload") ? V("gpu.vramload") : "");
            if (Has("ram.used")) Line("RAM", Hex("#5EDCC8"), Of("ram.used", vm.RamTotalText), Has("ram.load") ? V("ram.load") : "");
            if (Has("net.ping")) Line(Say("Net"), Hex("#FF9DBB"), V("net.ping"), Has("net.down") ? $"↓ {V("net.down")}   ↑ {V("net.up")}" : "");
            return new SizeF(Wd, y + 8);
        }

        // ——— Table: the rate and its trace, a device table, the memories as bars, the link ———
        private SizeF Table()
        {
            const float Wd = 360, x = 14, w = Wd - 28;
            Color rule = Hex("#4A4B4F"), track = Hex("#47484C");
            Card(Hex("#1C1D20"), 10);
            if (lead) Box(new RectangleF(x, 11, 4, 20), Yellow, 1); Badge(x + 10, 10, 22); Brand(14, Color.White, x + 39, 21);
            float y = 38; Rule(x - 6, y, x + w + 6, y, rule); y += 8;
            if (Has("fps"))
            {
                float nw = T(N("fps"), 46, Color.White, x, y + 26, num: true); nw += 6 + T("FPS", 15, Soft, x + nw + 6, y + 34);
                float left = x + Math.Max(nw + 10, 128), right = x + w - 82;
                Rule(left, y + 4, left, y + 48, rule); Rule(right + 8, y + 4, right + 8, y + 48, rule);
                if (Has("frametime")) { Graph(new RectangleF(left + 8, y + 10, right - left - 8, 32), Trend("frametime"), Yellow); T(V("frametime"), 18, Color.White, x + w, y + 26, 1, num: true); }
                y += 54;
                float a = T("1% LOW", 10.5f, Soft, x, y + 9); T(N("low1"), 15, Color.White, x + a + 10, y + 9, num: true);
                a = T("0.1% LOW", 10.5f, Soft, x + w / 2, y + 9); T(N("low01"), 15, Color.White, x + w / 2 + a + 10, y + 9, num: true);
                y += 22;
                if (FgLine() is var fg && fg.Length > 0) { T(fg, 10.5f, Yellow, x, y + 8); y += 18; }
                Rule(x - 6, y + 2, x + w + 6, y + 2, rule); y += 6;
            }
            float c1 = x + 182, c2 = x + 252, c3 = x + w;
            T(Say("Device"), 10.5f, Soft, x, y + 10); T(Say("Load"), 10.5f, Soft, c1, y + 10, 1); T(Say("Temp"), 10.5f, Soft, c2, y + 10, 1); T(Say("Power"), 10.5f, Soft, c3, y + 10, 1); y += 22;
            foreach (var (part, p) in new[] { (OverlayPart.Gpu, "gpu"), (OverlayPart.Cpu, "cpu") })
            {
                if (Section(part) is null) continue;
                Rule(x - 4, y, x + w + 4, y, rule);
                T(Name(part) is { Length: > 0 } n ? n : p.ToUpperInvariant(), 13, Color.White, x, y + 15, max: 128);
                T(V(p + ".load"), 15, Color.White, c1, y + 15, 1, num: true); T(V(p + ".temp"), 15, Color.White, c2, y + 15, 1, num: true); T(V(p + ".power"), 15, Color.White, c3, y + 15, 1, num: true);
                y += 30;
                if (p == "cpu" && CpuClockLine() is { Length: > 0 } clocks) { T(clocks, 11.5f, Soft, x, y + 4, bold: false); y += 16; }
            }
            Rule(x - 6, y + 2, x + w + 6, y + 2, rule); y += 8;
            if (Has("gpu.vram") || Has("ram.used"))
            {
                foreach (var (used, load, label, total, col) in new[] { ("gpu.vram", "gpu.vramload", "VRAM", vm.VramTotalText, 0), ("ram.used", "ram.load", "RAM", vm.RamTotalText, 1) })
                {
                    if (!Has(used)) continue;
                    float cx = x + col * (w / 2 + 6), cw = w / 2 - 6;
                    float a = T(label, 11, Soft, cx, y + 9); T(Of(used, total), 13.5f, Color.White, cx + a + 8, y + 9, num: true);
                    Box(new RectangleF(cx, y + 20, cw, 9), track, 1); if (Share(load) > 0) Box(new RectangleF(cx, y + 20, (float)(cw * Share(load)), 9), Yellow, 1);
                }
                Rule(x + w / 2, y + 2, x + w / 2, y + 30, rule); y += 36;
            }
            if (Has("net.ping"))
            {
                Rule(x - 6, y, x + w + 6, y, rule);
                float a = T(Say("Ping"), 11, Soft, x, y + 15); T(V("net.ping"), 14, Color.White, x + a + 10, y + 15, num: true);
                if (Has("net.down")) T("↓ " + V("net.down"), 14, Color.White, x + w / 2 + 12, y + 15, 2, num: true);
                if (Has("net.up")) T("↑ " + V("net.up"), 14, Color.White, x + w, y + 15, 1, num: true);
                y += 28;
            }
            return new SizeF(Wd, y + 8);
        }

        // ——— Thermals: the hottest point big with its trace, then every temperature now and its highest since the overlay came on ———
        private SizeF Thermals()
        {
            const float Wd = 300, x = 12, w = Wd - 24;
            Color teal = Hex("#66EBC1"), blue = Hex("#93BCFF"), amber = Hex("#F5C083"), head = Hex("#1E3A41"), grey = Hex("#9DB0B6"), grid = Hex("#24474F");
            Card(Hex("#0C1D21"), 16);
            Badge(x, 12, 26); Brand(14, Color.White, x + 33, 25);
            float tw = T(Say("Thermals"), 11, teal, x + w, 25, 1); Dot(x + w - tw - 9, 25, 3.5f, teal);
            float y = 46;
            var (id, label) = Has("gpu.hotspot") ? ("gpu.hotspot", Say("GpuHotSpot")) : Has("gpu.temp") ? ("gpu.temp", Say("GpuCore")) : ("cpu.temp", Say("CpuPackage"));
            if (Has(id))
            {
                Box(new RectangleF(x, y, w, 92), Hex("#153139"), 12);
                T(label, 10.5f, teal, x + 12, y + 17); T(V(id), 32, Color.White, x + 12, y + 46, num: true); T(Say("Peak") + "  " + Tight(R(id)!.PeakText), 11, grey, x + 12, y + 75);
                for (int i = 0; i <= 5; i++) Rule(x + 122 + i * 30, y + 12, x + 122 + i * 30, y + 80, grid);
                for (int i = 0; i <= 2; i++) Rule(x + 122, y + 12 + i * 34, x + 272, y + 12 + i * 34, grid);
                Swing(new RectangleF(x + 122, y + 14, 146, 64), Trend(id), teal, fill: true);
                y += 102;
            }
            T(Say("Sensor"), 10, grey, x + 8, y + 9); T(Say("Now"), 10, grey, x + w - 62, y + 9, 1); T(Say("Max"), 10, grey, x + w - 8, y + 9, 1); y += 22;
            var groups = new (string Name, string Sub, Color Hue, (string Id, string Label)[] Rows)[]
            {
                ("CPU", Name(OverlayPart.Cpu), blue, [("cpu.temp", Say("Package")), ("cpu.hotcore", Say("HotCore")), ("cpu.tctl", "Tctl/Tdie"), .. Enumerable.Range(1, 8).Select(n => ($"cpu.ccdtemp{n}", $"CCD {n}"))]),
                ("GPU", Name(OverlayPart.Gpu), teal, [("gpu.temp", Say("Core")), ("gpu.vramtemp", "VRAM")]),
                (Say("System"), "", amber, [("ram.temp", "RAM"), ("storage.temp", Say("Disk"))]),
            };
            foreach (var (name, sub, hue, list) in groups)
            {
                var rows = list.Where(r => Has(r.Id)).ToList(); string clocks = name == "CPU" ? CpuClockLine() : ""; if (rows.Count == 0 && clocks.Length == 0) continue;
                Box(new RectangleF(x, y, w, 24), head, 6); float a = T(name, 11, hue, x + 8, y + 12); T(sub, 11, Color.White, x + w - 8, y + 12, 1, max: w - a - 30); y += 27;
                if (clocks.Length > 0) { T(clocks, 11, grey, x + 8, y + 8, bold: false); y += 20; }
                foreach (var (rid, text) in rows)
                {
                    T(text, 12, Color.White, x + 8, y + 12, bold: false); Swing(new RectangleF(x + 98, y + 5, 70, 14), Trend(rid), hue);
                    T(V(rid), 15, Color.White, x + w - 62, y + 12, 1, num: true); T(Tight(R(rid)!.PeakText), 14, grey, x + w - 8, y + 12, 1, num: true); y += 25;
                }
                y += 4;
            }
            return new SizeF(Wd, y + 8);
        }

        // ——— Full sensors: every reading of each part in two columns ———
        private SizeF Sensors()
        {
            const float Wd = 340, x = 13, w = Wd - 26;
            Color rule = Hex("#333A45");
            Card(Hex("#161920"), 12);
            float y = Header(x, 12, w, Color.White, Say("FullSensors"), Soft) + 9;
            foreach (var s in sections)
            {
                Rule(x, y, x + w, y, rule); y += 8;
                var hue = Hex(s.Hue); Box(new RectangleF(x, y + 3, 3, 13), hue, 1);
                float a = T(s.Title, 13, hue, x + 8, y + 10);
                T(s.Part == OverlayPart.Memory && vm.RamTotalText is { } total ? total + " " + Say("Installed") : s.Subtitle, 11, Soft, x + w, y + 10, 1, false, max: w - a - 30);
                y += 24;
                for (int i = 0; i < s.Rows.Count; i++)
                {
                    var r = s.Rows[i]; float cx = x + i % 2 * (w / 2 + 5), cw = w / 2 - 5, cy = y + i / 2 * 21 + 10;
                    float vw = T(V(r.Id), 13, Color.White, cx + cw, cy, 1);
                    T(r.Label, 11.5f, Soft, cx, cy, bold: false, max: cw - vw - 6);
                }
                y += (s.Rows.Count + 1) / 2 * 21 + 7;
            }
            return new SizeF(Wd, y + 6);
        }

        // ——— Strips: the mark, then each part's chosen readings side by side, a label over its number ———
        private SizeF Strip(Color plate, Color ink, Color label, Color title, Color accent, Color? tile, bool lively)
        {
            const float H = 52, Gap = 14;
            if (plate.A > 0) Card(plate, 10);
            float x = 12;
            if (lead && tile is { } brand) Box(new RectangleF(0, 0, 122, H), Plate(brand), 8);
            Badge(x, H / 2 - 13, 26); x += 32; x += Brand(13, ink, x, H / 2) + 12;
            if (tile is not null) x = lead ? 122 : -6; else if (!lead) x = -2;
            foreach (var s in sections)
            {
                var cells = s.Rows.Select(r => (Row: r, Value: Cell(r.Id), W: vm.Hold(s.Title + "/" + r.Id, Math.Max(W(ShortLabel(r), 10, false), W(Cell(r.Id), 15, num: true))))).ToList();
                float head = W(s.Title, 11.5f) + (tile is null ? 0 : 14);
                float width = 12 + head + 14 + cells.Sum(c => c.W) + Gap * Math.Max(0, cells.Count - 1) + 12;
                if (tile is { } tc) { x += 6; Box(new RectangleF(x, 0, width, H), Plate(tc), 8); }
                else Rule(x, 10, x, H - 10, Color.FromArgb(70, label));
                float cx = x + 12;
                if (tile is not null) { Box(new RectangleF(cx, H / 2 - 10, head, 20), title, 4); T(s.Title, 11.5f, Hex("#10282C"), cx + head / 2, H / 2, 2); }
                else T(s.Title, 11.5f, title, cx, H / 2);
                cx += head + 14;
                foreach (var (row, value, cw) in cells)
                {
                    bool hot = row.Id == "gpu.hotspot" || (lively && row.Id is "fps" or "cpu.load" or "gpu.load" or "ram.load" or "net.ping");
                    T(ShortLabel(row), 10, label, cx, 17, bold: false); T(value, 15, hot ? accent : ink, cx, 35, num: true);
                    cx += cw + Gap;
                }
                x += width;
            }
            return new SizeF(x, H);
        }
    }
}
