using System.Drawing; using System.Drawing.Drawing2D; using System.Drawing.Imaging;
using Mazesta.Core.Overlay; using Mazesta.Desktop.ViewModels;
namespace Mazesta.Desktop.Views;

/// <summary>
/// The owner's designed looks: cards, strips and bars, each with the Mazesta mark. All are Latin and read left to right. A figure the machine has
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
        var sheet = new Sheet(vm);
        using var probe = new Bitmap(1, 1); using var pg = Graphics.FromImage(probe); Prepare(pg);
        var size = sheet.Run(pg, null, default);
        var bmp = new Bitmap(Math.Max(1, (int)Math.Ceiling(size.Width * ppd)), Math.Max(1, (int)Math.Ceiling(size.Height * ppd)), PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(bmp);
        Prepare(g); g.Clear(Color.Transparent); g.ScaleTransform(ppd, ppd);
        sheet.Run(pg, g, size);
        return bmp;
    }

    /// <summary>One drawing of a designed look. Run twice: without a picture to find the size, then onto it. Positions come only from the text
    /// measure, so both passes agree.</summary>
    private sealed partial class Sheet(OverlayViewModel vm)
    {
        private Graphics _m = null!; private Graphics? _g; private SizeF _size;
        private readonly Dictionary<string, OverlayRow> _rows = vm.Sections.SelectMany(s => s.Rows).GroupBy(r => r.Id).ToDictionary(x => x.Key, x => x.First());

        public SizeF Run(Graphics m, Graphics? g, SizeF size)
        {
            _m = m; _g = g; _size = size;
            return vm.Layout switch
            {
                "orbit" => Orbit(), "load" => Load(), "frametime" => FrameTime(), "bar" => Bar(), "performance" => Performance(), "table" => Table(), "thermals" => Thermals(), "sensors" => Sensors(),
                "vector" => Studio(Look.Vector), "ledger" => Studio(Look.Ledger), "relay" => Studio(Look.Relay), "mosaic" => Studio(Look.Mosaic), "twin" => Studio(Look.Twin), "compare" => Studio(Look.Compare),
                "inline" => Inline(), "sprint" => Sprint(),
                "strip-light" => Strip(Cream, CreamInk, CreamGrey, Rust, Rust, null, false),
                "strip-dark" => Strip(Hex("#15171C"), Color.White, Soft, Yellow, Yellow, null, true),
                _ => Strip(Color.Transparent, Color.White, Soft, Hex("#7CEBD3"), Hex("#5FF0CF"), Hex("#12262B"), false),
            };
        }

        // ——— Pieces ———
        private OverlayRow? R(string id) => _rows.GetValueOrDefault(id);
        private bool Has(string id) => _rows.ContainsKey(id);
        private static string Tight(string s) => s.Replace(" °C", "°C").Replace(" %", "%");
        private string V(string id) => Tight(R(id)?.Value ?? OverlayViewModel.Missing);
        private string N(string id) => R(id)?.Number ?? OverlayViewModel.Missing;
        /// <summary>The frame rates of a list or strip are named by their label, so they go without the "FPS" after each.</summary>
        private string Cell(string id) => id is "fps" or "low1" or "low01" or "fps.avg" or "fps.min" or "fps.max" or "appfps" ? N(id) : V(id);
        private static string ShortLabel(OverlayRow r) => r.Id switch { "appfps" => "Raw FPS", "fgx" => "FG", "appft" => "Raw time", "inputlag" => "Input lag", "fps.avg" => "Avg", "fps.min" => "Min", "fps.max" => "Max", _ => r.Label };
        private double[] Trend(string id) => R(id)?.Trend ?? [];
        private double Share(string id) => R(id) is { } r && r.Number != OverlayViewModel.Missing ? r.Fraction : 0;
        private OverlaySection? Section(OverlayPart part) => vm.Sections.FirstOrDefault(s => s.Part == part);
        private string Name(OverlayPart part) => Section(part)?.Subtitle ?? "";
        private static string Join(params string?[] parts) => string.Join("  ·  ", parts.Where(p => !string.IsNullOrEmpty(p) && p != OverlayViewModel.Missing));
        /// <summary>"8.2 / 24 GB" when the whole is known, else the used figure alone.</summary>
        private string Of(string id, string? whole) => whole is null || N(id) == OverlayViewModel.Missing ? V(id) : $"{N(id)} / {whole}";
        /// <summary>The frame-generation figures, only while frames are being generated: "FG ×2.0 · RAW 56 FPS · LAG 48 ms".</summary>
        private string Fg() => R("fgx") is { } x && x.Number.StartsWith('×') && x.Number != "×1.0"
            ? Join("FG " + x.Number, Has("appfps") ? "RAW " + V("appfps") : null, Has("inputlag") ? "LAG " + V("inputlag") : null) : "";

        private float W(string s, float px, bool bold = true, bool num = false) => Text(_m, s, num ? NumFace : bold ? UiBold : Ui, px, num ? FontStyle.Bold : FontStyle.Regular).Width;
        /// <summary>A line of text whose middle is at <paramref name="cy"/>; align: 0 from x, 1 ending at x, 2 centred on x. Returns its width.</summary>
        private float T(string s, float px, Color c, float x, float cy, int align = 0, bool bold = true, bool num = false, float max = 0)
        {
            var face = num ? NumFace : bold ? UiBold : Ui; var style = num ? FontStyle.Bold : FontStyle.Regular;
            var z = Text(_m, s, face, px, style); cy += px * 0.11f;   // Bahnschrift sits high in its line
            float w = max > 0 ? Math.Min(z.Width, max) : z.Width, at = align == 1 ? x - w : align == 2 ? x - w / 2 : x;
            if (_g is not null) { if (w < z.Width) DrawClipped(_g, s, face, px, style, c, new RectangleF(at, cy - z.Height / 2, w, z.Height)); else Draw(_g, s, face, px, style, c, at, cy - z.Height / 2); }
            return w;
        }
        private void Box(RectangleF r, Color fill, float radius) { if (_g is null || fill.A == 0) return; using var p = Rounded(r, radius); using var b = new SolidBrush(fill); _g.FillPath(b, p); }
        private void Rule(float x1, float y1, float x2, float y2, Color c, float width = 1) { if (_g is null) return; using var p = new Pen(c, width); _g.DrawLine(p, x1, y1, x2, y2); }
        private void Dot(float cx, float cy, float r, Color c) { if (_g is null) return; using var b = new SolidBrush(c); _g.FillEllipse(b, cx - r, cy - r, 2 * r, 2 * r); }
        /// <summary>A light plate lets through a third as much as a dark one: its dark text is unreadable over whatever shows behind it.</summary>
        private Color Plate(Color c) => Color.FromArgb((int)Math.Round((c.GetBrightness() > 0.7f ? 1 - (1 - vm.Opacity) / 3 : vm.Opacity) * 255), c);
        private void Card(Color c, float radius) => Box(new RectangleF(0, 0, _size.Width, _size.Height), Plate(c), radius);

        /// <summary>The Mazesta mark: its wordmark in ink on the yellow disc.</summary>
        private void Badge(float x, float y, float d)
        {
            if (_g is null) return;
            Dot(x + d / 2, y + d / 2, d / 2, Yellow);
            var path = Logo(); var box = path.GetBounds(); float k = d * 0.72f / box.Width;
            var saved = _g.Save(); _g.TranslateTransform(x + d / 2 - (box.X + box.Width / 2) * k, y + d / 2 - (box.Y + box.Height / 2) * k); _g.ScaleTransform(k, k);
            using (var b = new SolidBrush(Hex("#111111"))) _g.FillPath(b, path);
            _g.Restore(saved);
        }
        /// <summary>The mark and the name, the look's title at the far end.</summary>
        private float Header(float x, float y, float w, Color ink, string title, Color titleInk)
        {
            Badge(x, y, 26);
            T("MAZESTA", 14, ink, x + 33, y + 13);
            T(title, 10.5f, titleInk, x + w, y + 13, 1);
            return y + 26;
        }

        /// <summary>The last minute on 0..max (a little above the highest shown when null); a missing reading breaks the line.</summary>
        private void Graph(RectangleF r, double[] values, Color stroke, double? max = null, bool fill = false, bool dot = false)
        {
            if (_g is null || values.Count(double.IsFinite) < 2) return;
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
            if (dot && double.IsFinite(values[^1])) { var p = P(values.Length - 1); Dot(p.X, p.Y, 3, stroke); }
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
            double top = Math.Max(values.Where(double.IsFinite).Max() * 1.15, 1e-9); float step = r.Width / OverlayViewModel.TrendLength, x0 = r.Right - values.Length * step;
            using var b = new SolidBrush(c);
            for (int i = 0; i < values.Length; i++)
                if (double.IsFinite(values[i])) { float h = Math.Max(1.5f, (float)(values[i] / top) * r.Height); _g.FillRectangle(b, x0 + i * step, r.Bottom - h, Math.Max(1, step - 1.2f), h); }
        }
        private void Ring(float cx, float cy, float r, float thick, double share, Color track, Color hue)
        {
            if (_g is null) return;
            var box = new RectangleF(cx - r, cy - r, 2 * r, 2 * r);
            using (var p = new Pen(track, thick)) _g.DrawEllipse(p, box);
            if (share > 0) { using var p = new Pen(hue, thick); _g.DrawArc(p, box, -90, (float)(360 * Math.Clamp(share, 0, 1))); }
        }
        private void Segments(float x, float y, float w, float h, int n, double share, Color on, Color off)
        {
            float step = w / n; int lit = (int)Math.Round(n * Math.Clamp(share, 0, 1));
            for (int i = 0; i < n; i++) Box(new RectangleF(x + i * step, y, step - 2, h), i < lit ? on : off, 1);
        }
        private void Gauge(float cx, float cy, float r, double share, Color on, Color off)
        {
            if (_g is null) return;
            const int n = 30; int lit = (int)Math.Round(n * Math.Clamp(share, 0, 1));
            for (int i = 0; i < n; i++)
            {
                double a = (140 + i * (260.0 / (n - 1))) * Math.PI / 180; float c = (float)Math.Cos(a), s = (float)Math.Sin(a);
                using var p = new Pen(i < lit ? on : off, 4);
                _g.DrawLine(p, cx + c * (r - 8), cy + s * (r - 8), cx + c * r, cy + s * r);
            }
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

        // ——— Orbit: rings on a dark panel, the frame figures in a grid, then the chosen readings by part ———
        private SizeF Orbit()
        {
            const float Wd = 310, x = 14, w = Wd - 28;
            Card(Cream, 16);
            float y = Header(x, 12, w, CreamInk, "ORBIT", CreamGrey) + 10;
            y = Rings(x, y, w, dots: false, fgLine: false) + 8;
            var grid = new[] { ("frametime", "Frame time"), ("low1", "1% Low"), ("low01", "0.1% Low"), ("fps.avg", "Avg"), ("fps.min", "Min"), ("fps.max", "Max"), ("appfps", "Raw FPS"), ("fgx", "Frame gen"), ("appft", "Raw frame time"), ("inputlag", "Input lag") }
                .Where(c => Has(c.Item1) && !(c.Item1 == "frametime" && R("frametime")!.HasChart)).ToList();
            for (int i = 0; i < grid.Count; i++)
            {
                var (id, label) = grid[i]; float cx = x + 6 + i % 3 * (w / 3), cy = y + i / 3 * 36;
                if (i % 3 > 0) Rule(cx - 8, cy + 2, cx - 8, cy + 30, CreamRule);
                T(label, 10.5f, CreamGrey, cx, cy + 8, bold: false);
                T(Cell(id), 15, CreamInk, cx, cy + 24, num: true);
            }
            y += (grid.Count + 2) / 3 * 36;
            foreach (var s in vm.Sections)
            {
                var rows = s.Rows.Where(r => s.Part == OverlayPart.Gaming ? r.Id == "frametime" && r.HasChart : r.Id is not ("gpu.load" or "cpu.load" or "ram.load")).ToList();
                if (rows.Count == 0) continue;
                y += 4; Rule(x, y, x + w, y, CreamRule); y += 3;
                if (s.Part != OverlayPart.Gaming)
                {
                    float tw = T(s.Title, 12.5f, CreamInk, x + 4, y + 11);
                    T(s.Subtitle, 10.5f, CreamGrey, x + w - 4, y + 11, 1, false, max: w - tw - 24);
                    y += 22;
                }
                foreach (var r in rows)
                {
                    bool hot = r.Id == "gpu.hotspot";
                    if (hot) Box(new RectangleF(x - 2, y, w + 4, 22), Hex("#FFDFCB"), 5);
                    T(r.Label, 12, hot ? Rust : CreamInk, x + 4, y + 11, bold: false, max: 118);
                    if (r.HasChart) Chart(new RectangleF(x + 128, y + 4, 76, 14), r, hot ? Rust : Teal);
                    T(V(r.Id), 14.5f, hot ? Rust : CreamInk, x + w - 4, y + 11, 1, num: true);
                    y += 22;
                }
            }
            return new SizeF(Wd, y + 12);
        }

        /// <summary>The dark panel of rings: graphics, processor and memory load around the frame rate, their figures beside them.</summary>
        private float Rings(float x, float y, float w, bool dots, bool fgLine)
        {
            var rings = new[] { ("gpu.load", "GPU", Yellow), ("cpu.load", "CPU", Coral), ("ram.load", "RAM", Mint) }.Where(r => Has(r.Item1)).ToList();
            if (rings.Count == 0 && !Has("fps")) return y;
            const float h = 134;
            Box(new RectangleF(x, y, w, h), Dark, 10);
            float cx = x + 68, cy = y + h / 2;
            for (int i = 0; i < rings.Count; i++) Ring(cx, cy, 57 - i * 11, 6.5f, Share(rings[i].Item1), Hex("#363B44"), rings[i].Item3);
            if (Has("fps")) { T(N("fps"), 24, Color.White, cx, cy - 6, 2, num: true); T("FPS", 9.5f, Soft, cx, cy + 13, 2); }
            float ry = y + h / 2 - (rings.Count - 1) * 18;
            foreach (var (id, tag, hue) in rings)
            {
                float tx = x + 146;
                if (dots) { Dot(tx, ry + 1, 3.5f, hue); tx += 10; }
                T(tag, 11.5f, hue, tx, ry);
                T(V(id), 18, Color.White, x + w - 14, ry, 1, num: true);
                ry += 36;
            }
            if (fgLine && Fg() is var fg && fg.Length > 0) { Box(new RectangleF(x, y + h + 4, w, 20), Dark, 6); T(fg, 10.5f, Yellow, x + w / 2, y + h + 14, 2); return y + h + 24; }
            return y + h;
        }

        // ——— System load: the rings, processor and card side by side, the memory tile, the drive ———
        private SizeF Load()
        {
            const float Wd = 300, x = 12, w = Wd - 24;
            Card(Hex("#F2F0E8"), 14);
            float y = Header(x, 12, w, CreamInk, "SYSTEM LOAD", CreamGrey) + 10;
            y = Rings(x, y, w, dots: true, fgLine: true) + 10;
            float bottom = y;
            foreach (var (part, p, col) in new[] { (OverlayPart.Cpu, "cpu", 0), (OverlayPart.Gpu, "gpu", 1) })
            {
                float cx = x + 8 + col * (w / 2), cw = w / 2 - 16, cy = y;
                T(p.ToUpperInvariant(), 15, CreamInk, cx, cy + 10); T(Name(part), 11, CreamGrey, cx, cy + 29, bold: false, max: cw); cy += 40;
                foreach (var (k, label) in new[] { ("temp", "Temp"), ("clock", "Clock"), ("power", "Power"), ("voltage", "Voltage") })
                {
                    if (!Has($"{p}.{k}")) continue;
                    T(label, 11.5f, CreamGrey, cx, cy + 10, bold: false); T(V($"{p}.{k}"), 14, CreamInk, cx + cw, cy + 10, 1, num: true); cy += 21;
                }
                bottom = Math.Max(bottom, cy);
            }
            Rule(x + w / 2, y + 4, x + w / 2, bottom - 2, CreamRule);
            y = bottom + 8;
            var tiles = new[] { ("ram.used", "RAM"), ("gpu.vram", "VRAM"), ("gpu.fanrpm", "GPU FAN") }.Where(t => Has(t.Item1)).ToList();
            if (tiles.Count > 0)
            {
                Box(new RectangleF(x, y, w, 52), Hex("#DEDDD5"), 9);
                for (int i = 0; i < tiles.Count; i++) { float cx = x + (i + 0.5f) * w / tiles.Count; T(tiles[i].Item2, 9.5f, CreamGrey, cx, y + 15, 2); T(V(tiles[i].Item1), 15, CreamInk, cx, y + 35, 2, num: true); }
                y += 60;
            }
            if (Has("storage.read") || Has("storage.write") || Has("storage.temp"))
            {
                T("DISK", 12, CreamInk, x + 8, y + 10); if (Has("storage.temp")) T(V("storage.temp"), 13, CreamInk, x + w - 6, y + 10, 1, num: true); y += 22;
                foreach (var (id, label, hue) in new[] { ("storage.read", "Read", Teal), ("storage.write", "Write", Rust) })
                {
                    if (!Has(id)) continue;
                    T(label, 11.5f, CreamGrey, x + 8, y + 11, bold: false); Columns(new RectangleF(x + 56, y + 3, 128, 16), Trend(id), hue); T(V(id), 13, CreamInk, x + w - 6, y + 11, 1, num: true); y += 23;
                }
            }
            return new SizeF(Wd, y + 8);
        }

        // ——— Frame time: the trace on top, an arc gauge for each processor, the memories as segments, the link ———
        private SizeF FrameTime()
        {
            const float Wd = 300, x = 14, w = Wd - 28;
            Color bg = Hex("#1D232F"), band = Hex("#11151C"), blue = Hex("#93BCFF"), off = Hex("#3A4252");
            if (_g is not null)
            {
                float wd = _size.Width, ht = _size.Height, c = 16;
                using var shape = new GraphicsPath(); shape.AddPolygon([new PointF(0, 0), new(wd - c, 0), new(wd, c), new(wd, ht - c), new(wd - c, ht), new(0, ht)]);
                using (var b = new SolidBrush(Plate(bg))) _g.FillPath(b, shape);
                var saved = _g.Save(); _g.SetClip(shape);
                using (var head = new SolidBrush(Plate(band))) _g.FillRectangle(head, 0, 0, wd, 152);
                Rule(0, 153, 132, 153, Yellow, 4);
                _g.Restore(saved);
            }
            Header(x, 7, w, Color.White, "FRAME TIME", Yellow);
            float y = 46;
            if (Has("fps")) FrameRow(x, y, w, Color.White, Yellow, 44);
            y += 64;
            var stats = new[] { ("low1", "1% LOW"), ("low01", "0.1% LOW"), ("fps.avg", "AVG") }.Where(s => Has(s.Item1)).ToList();
            for (int i = 0; i < stats.Count; i++)
            {
                float cx = x + i * (w / 3);
                if (i > 0) Rule(cx - 8, y + 10, cx - 8, y + 28, off);
                float tw = T(stats[i].Item2, 9.5f, Soft, cx, y + 19); T(N(stats[i].Item1), 16, Color.White, cx + tw + 7, y + 19, num: true);
            }
            y = 160;
            if (Fg() is var fg && fg.Length > 0) { T(fg, 10.5f, Yellow, Wd / 2, y + 6, 2); y += 16; }
            float top = y, bottom = y;
            foreach (var (part, p, hue, col) in new[] { (OverlayPart.Cpu, "cpu", blue, 0), (OverlayPart.Gpu, "gpu", Yellow, 1) })
            {
                float cx = x + w / 4 + col * (w / 2), cy = top;
                T(Name(part), 12, Color.White, cx, cy + 12, 2, max: w / 2 - 10); cy += 26;
                if (Has(p + ".load")) { Gauge(cx, cy + 46, 46, Share(p + ".load"), hue, off); T(V(p + ".load"), 23, Color.White, cx, cy + 44, 2, num: true); T(p.ToUpperInvariant(), 11, hue, cx, cy + 66, 2); cy += 86; }
                float lx = x + col * (w / 2) + 4, rx = lx + w / 2 - 14;
                foreach (var (k, label) in new[] { ("temp", "Temp"), ("clock", "Clock"), ("power", "Power") })
                {
                    if (!Has($"{p}.{k}")) continue;
                    T(label, 11.5f, Soft, lx, cy + 10, bold: false); T(V($"{p}.{k}"), 14, Color.White, rx, cy + 10, 1, num: true); cy += 21;
                }
                bottom = Math.Max(bottom, cy);
            }
            Rule(x + w / 2, top + 30, x + w / 2, bottom - 4, off);
            y = bottom + 10;
            Rule(0, y, Wd, y, Hex("#2C3444")); y += 6;
            foreach (var (used, load, label, total, hue) in new[] { ("ram.used", "ram.load", "RAM", vm.RamTotalText, blue), ("gpu.vram", "gpu.vramload", "VRAM", vm.VramTotalText, Yellow) })
            {
                if (!Has(used)) continue;
                T(label, 12, hue, x, y + 12);
                if (Has(load)) Segments(x + 52, y + 6, 118, 12, 18, Share(load), hue, off);
                T(Of(used, total), 13, Color.White, x + w, y + 12, 1, num: true); y += 28;
            }
            if (Has("net.ping"))
            {
                Rule(x, y + 4, x + w, y + 4, off); y += 12;
                T("PING", 10, Soft, x, y + 8); T(V("net.ping"), 20, Color.White, x, y + 32, num: true);
                Graph(new RectangleF(x + 74, y + 8, 100, 34), Trend("net.ping"), Mint, fill: true, dot: true);
                if (Has("net.jitter")) T("Jitter  " + V("net.jitter"), 11.5f, Color.White, x + w, y + 13, 1);
                if (Has("net.loss")) T("Loss  " + V("net.loss"), 11.5f, Color.White, x + w, y + 34, 1);
                y += 48;
            }
            return new SizeF(Wd, y + 8);
        }

        // ——— Bar: one low strip, the rate with its trace, then each part's figure with two small ones under it ———
        private SizeF Bar()
        {
            const float H = 56;
            Color rule = Hex("#333A45");
            Card(Hex("#161B22"), 10);
            Badge(12, 15, 26); float x = 45; x += T("MAZESTA", 13, Color.White, x, H / 2) + 16;
            if (Has("fps"))
            {
                Rule(x, 10, x, H - 10, rule); x += 14;
                float slot = vm.Hold("bar/fps", W(N("fps"), 28, num: true));
                T(N("fps"), 28, Color.White, x, H / 2, num: true); x += slot + 5;
                x += T("FPS", 11, Yellow, x, H / 2 + 6) + 10;
                if (Has("frametime")) { Graph(new RectangleF(x, 16, 70, 24), Trend("frametime"), Yellow); x += 70; }
                if (Fg() is var fg && fg.Length > 0) x += T(fg, 10.5f, Yellow, x + 10, H / 2) + 10;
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
            if (Has("cpu.load")) Cell("CPU", Hex("#7FBFFF"), V("cpu.load"), Join(V("cpu.temp"), V("cpu.power")));
            if (Has("ram.used")) Cell("RAM", Hex("#5EDCC8"), V("ram.used"), vm.RamTotalText is { } t ? "of " + t : "");
            if (Has("net.ping")) Cell("NET", Hex("#FF9DBB"), V("net.ping"), Has("net.down") ? $"↓ {V("net.down")}  ↑ {V("net.up")}" : "");
            return new SizeF(x, H);
        }

        // ——— Performance: the rate and its trace, then one line for each part ———
        private SizeF Performance()
        {
            const float Wd = 310, x = 14, w = Wd - 28;
            Color rule = Hex("#333A45");
            Card(Hex("#171A21"), 12);
            float y = Header(x, 12, w, Color.White, "PERFORMANCE", Soft) + 9;
            Rule(x, y, x + w, y, rule); y += 8;
            if (Has("fps")) { FrameRow(x, y, w, Color.White, Yellow, 44); y += 56; }
            if (Has("low1") || Has("low01"))
            {
                float a = T("1% LOW", 10.5f, Soft, x, y + 10); T(N("low1"), 16, Color.White, x + a + 10, y + 10, num: true);
                T("0.1% LOW", 10.5f, Soft, x + w / 2, y + 10); T(N("low01"), 16, Color.White, x + w, y + 10, 1, num: true);
                y += 24;
            }
            if (Fg() is var fg && fg.Length > 0) { T(fg, 10.5f, Yellow, x, y + 8); y += 18; }
            y += 4;
            void Line(string name, Color hue, string main, string side)
            {
                Rule(x, y, x + w, y, rule);
                Box(new RectangleF(x, y + 8, 3, 14), hue, 1); T(name, 12, hue, x + 8, y + 15);
                T(main, 14.5f, Color.White, x + 74, y + 15, num: true); T(side, 12, Soft, x + w, y + 15, 1, false); y += 30;
            }
            if (Has("gpu.load")) Line("GPU", Hex("#B7A3FF"), Join(V("gpu.load"), V("gpu.temp")), V("gpu.power"));
            if (Has("cpu.load")) Line("CPU", Hex("#7FBFFF"), Join(V("cpu.load"), V("cpu.temp")), V("cpu.power"));
            if (Has("gpu.vram")) Line("VRAM", Hex("#B7A3FF"), Of("gpu.vram", vm.VramTotalText), Has("gpu.vramload") ? V("gpu.vramload") : "");
            if (Has("ram.used")) Line("RAM", Hex("#5EDCC8"), Of("ram.used", vm.RamTotalText), Has("ram.load") ? V("ram.load") : "");
            if (Has("net.ping")) Line("NET", Hex("#FF9DBB"), V("net.ping"), Has("net.down") ? $"↓ {V("net.down")}   ↑ {V("net.up")}" : "");
            return new SizeF(Wd, y + 8);
        }

        // ——— Table: the rate and its trace, a device table, the memories as bars, the link ———
        private SizeF Table()
        {
            const float Wd = 360, x = 14, w = Wd - 28;
            Color rule = Hex("#4A4B4F"), track = Hex("#47484C");
            Card(Hex("#1C1D20"), 10);
            Box(new RectangleF(x, 11, 4, 20), Yellow, 1); Badge(x + 10, 10, 22); T("MAZESTA", 14, Color.White, x + 39, 21);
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
                if (Fg() is var fg && fg.Length > 0) { T(fg, 10.5f, Yellow, x, y + 8); y += 18; }
                Rule(x - 6, y + 2, x + w + 6, y + 2, rule); y += 6;
            }
            float c1 = x + 182, c2 = x + 252, c3 = x + w;
            T("DEVICE", 10.5f, Soft, x, y + 10); T("LOAD", 10.5f, Soft, c1, y + 10, 1); T("TEMP", 10.5f, Soft, c2, y + 10, 1); T("POWER", 10.5f, Soft, c3, y + 10, 1); y += 22;
            foreach (var (part, p) in new[] { (OverlayPart.Gpu, "gpu"), (OverlayPart.Cpu, "cpu") })
            {
                if (Section(part) is null) continue;
                Rule(x - 4, y, x + w + 4, y, rule);
                T(Name(part) is { Length: > 0 } n ? n : p.ToUpperInvariant(), 13, Color.White, x, y + 15, max: 128);
                T(V(p + ".load"), 15, Color.White, c1, y + 15, 1, num: true); T(V(p + ".temp"), 15, Color.White, c2, y + 15, 1, num: true); T(V(p + ".power"), 15, Color.White, c3, y + 15, 1, num: true);
                y += 30;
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
                float a = T("PING", 11, Soft, x, y + 15); T(V("net.ping"), 14, Color.White, x + a + 10, y + 15, num: true);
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
            Badge(x, 12, 26); T("MAZESTA", 14, Color.White, x + 33, 25);
            float tw = T("THERMALS", 11, teal, x + w, 25, 1); Dot(x + w - tw - 9, 25, 3.5f, teal);
            float y = 46;
            var (id, label) = Has("gpu.hotspot") ? ("gpu.hotspot", "GPU HOT SPOT") : Has("gpu.temp") ? ("gpu.temp", "GPU CORE") : ("cpu.temp", "CPU PACKAGE");
            if (Has(id))
            {
                Box(new RectangleF(x, y, w, 92), Hex("#153139"), 12);
                T(label, 10.5f, teal, x + 12, y + 17); T(V(id), 32, Color.White, x + 12, y + 46, num: true); T("PEAK  " + Tight(R(id)!.PeakText), 11, grey, x + 12, y + 75);
                for (int i = 0; i <= 5; i++) Rule(x + 122 + i * 30, y + 12, x + 122 + i * 30, y + 80, grid);
                for (int i = 0; i <= 2; i++) Rule(x + 122, y + 12 + i * 34, x + 272, y + 12 + i * 34, grid);
                Swing(new RectangleF(x + 122, y + 14, 146, 64), R(id)!.Trend, teal, fill: true);
                y += 102;
            }
            T("SENSOR", 10, grey, x + 8, y + 9); T("NOW", 10, grey, x + w - 62, y + 9, 1); T("MAX", 10, grey, x + w - 8, y + 9, 1); y += 22;
            var groups = new (string Name, string Sub, Color Hue, (string Id, string Label)[] Rows)[]
            {
                ("CPU", Name(OverlayPart.Cpu), blue, [("cpu.temp", "Package"), ("cpu.hotcore", "Hottest core"), ("cpu.tctl", "Tctl/Tdie"), .. Enumerable.Range(1, 8).Select(n => ($"cpu.ccdtemp{n}", $"CCD {n}"))]),
                ("GPU", Name(OverlayPart.Gpu), teal, [("gpu.temp", "Core"), ("gpu.vramtemp", "VRAM")]),
                ("SYSTEM", "", amber, [("ram.temp", "RAM"), ("storage.temp", "Disk")]),
            };
            foreach (var (name, sub, hue, list) in groups)
            {
                var rows = list.Where(r => Has(r.Id)).ToList(); if (rows.Count == 0) continue;
                Box(new RectangleF(x, y, w, 24), head, 6); float a = T(name, 11, hue, x + 8, y + 12); T(sub, 11, Color.White, x + w - 8, y + 12, 1, max: w - a - 30); y += 27;
                foreach (var (rid, text) in rows)
                {
                    T(text, 12, Color.White, x + 8, y + 12, bold: false); Swing(new RectangleF(x + 98, y + 5, 70, 14), R(rid)!.Trend, hue);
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
            float y = Header(x, 12, w, Color.White, "FULL SENSORS", Soft) + 9;
            foreach (var s in vm.Sections)
            {
                Rule(x, y, x + w, y, rule); y += 8;
                var hue = Hex(s.Hue); Box(new RectangleF(x, y + 3, 3, 13), hue, 1);
                float a = T(s.Title, 13, hue, x + 8, y + 10);
                T(s.Part == OverlayPart.Memory && vm.RamTotalText is { } total ? total + " installed" : s.Subtitle, 11, Soft, x + w, y + 10, 1, false, max: w - a - 30);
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
            if (tile is { } brand) Box(new RectangleF(0, 0, 122, H), Plate(brand), 8);
            Badge(x, H / 2 - 13, 26); x += 32; x += T("MAZESTA", 13, ink, x, H / 2) + 12;
            if (tile is not null) x = 122;
            foreach (var s in vm.Sections)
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
