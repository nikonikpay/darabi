using System.Drawing;
using Mazesta.Core.Overlay; using Mazesta.Desktop.ViewModels;
namespace Mazesta.Desktop.Views;

/// <summary>The looks of the app's own interface, dark and cream: the frame rate on a stage across the top, then a card for each part in two columns, its share of
/// the whole on a row of ticks in the part's colour, as on the dashboard. The colours are the page's (<c>skin.css</c>, <c>app.css</c>).</summary>
public static partial class OverlayRenderer
{
    // A hot-spot reading is written like the others here: a colour of warning on a healthy card says something that was not measured.
    private static readonly Palette CaseDark = new(Hex("#141413"), Hex("#2A2A27"), Hex("#45453F"), Hex("#FFD400"), Hex("#34332D"), Hex("#F2F0E9"), Hex("#A9A69B"), Hex("#F2F0E9"), Hex("#2C2C28")),
        CaseLight = new(Hex("#EAE7DF"), Hex("#FCFAF4"), Hex("#D6D3CA"), Hex("#805500"), Hex("#F6EFDC"), Hex("#202625"), Hex("#5E625F"), Hex("#202625"), Hex("#F1EEE5"));

    private sealed partial class Sheet
    {
        private static Color CaseHue(OverlayPart part, bool light) => Hex(part switch
        {
            OverlayPart.Cpu => light ? "#1F64C4" : "#5BA8FF", OverlayPart.Gpu => light ? "#6D3FC4" : "#B79BFF", OverlayPart.Memory => light ? "#0A7F8C" : "#35D0E0",
            OverlayPart.Storage => light ? "#B85410" : "#FFB84D", OverlayPart.Network => light ? "#C0307D" : "#FF78B9", _ => light ? "#7A6A45" : "#D9CCB0",
        });

        private SizeF Case(Palette c)
        {
            const float x = 12, gap = 8; bool one = vm.OneColumn; float Wd = one ? 272 : 404, w = Wd - 2 * x, cw = one ? w : (w - gap) / 2;
            Card(c.Bg, 20);
            if (_g is not null) { using var rim = Rounded(new RectangleF(0.5f, 0.5f, Wd - 1, _size.Height - 1), 19.5f); using var pen = new Pen(c.Edge, 1); _g.DrawPath(pen, rim); }
            float y = CaseStage(c, x, x, w, one);
            var game = vm.Sections.FirstOrDefault(s => s.Part == OverlayPart.Gaming);
            if (game?.Rows.Any(r => r.Id is not ("fps" or "frametime")) == true) y = GameStats(c, x + 4, y + 2, w - 8, false, false) + 6;
            // Each card goes under the shorter column, so the panel stays compact whatever was chosen; a card on its own takes the whole width.
            var parts = vm.Sections.Where(s => s.Part != OverlayPart.Gaming).ToList();
            if (parts.Count == 1) return new SizeF(Wd, CasePart(c, parts[0], x, y, w) + x);
            float a = y, b = y;
            foreach (var s in parts) if (one || a <= b) a = CasePart(c, s, x, a, cw) + gap; else b = CasePart(c, s, x + cw + gap, b, cw) + gap;
            return new SizeF(Wd, Math.Max(a, b) - (parts.Count > 0 ? gap : 0) + x);
        }

        /// <summary>The frame rate and the frame time's last minute, by the mark; the mark alone when neither is shown.</summary>
        private float CaseStage(Palette c, float x, float y, float w, bool one)
        {
            bool fps = Has("fps"), time = Has("frametime");
            if (!fps && !time) { Badge(x + 2, y, 26); T("MAZESTA", 13, c.Fg, x + 38, y + 13); return y + 34; }
            // In one column the frame time goes under the rate: beside it there is no room for a chart that can be read.
            bool under = one && fps && time; float h = under ? 128 : 84;
            Box(new RectangleF(x, y, w, h), c.Alt, 14);
            Badge(x + 12, y + 12, 22); float gx = x + 48;
            if (fps)
            {
                float nw = T(N("fps"), 50, c.Fg, x + 46, y + 44, num: true), fw = T("FPS", 12, c.Muted, x + 46 + nw + 7, y + 56);
                gx = x + Math.Max(46 + nw + 7 + fw + 18, 178);
            }
            if (time)
            {
                if (under) gx = x + 14; float top = y + (under ? 72 : 14), line = under ? y + 112 : y + 66;
                Chart(new RectangleF(gx, top, x + w - 14 - gx, under ? 28 : 38), R("frametime")!, c.Accent);
                T(Say("FrameTime"), 11, c.Muted, gx, line, bold: false); T(V("frametime"), 14, c.Fg, x + w - 14, line, 1, num: true);
            }
            return y + h + 8;
        }

        private float CasePart(Palette c, OverlaySection s, float x, float y, float w)
        {
            var hue = CaseHue(s.Part, c == CaseLight); var on = c with { Accent = hue }; const float pad = 12; float ix = x + pad, iw = w - 2 * pad;
            // The share of the whole leads (load, use, activity); a part with none leads with its first reading, and has no ticks.
            var lead = s.Rows.FirstOrDefault(r => r.UnitText == "%"); bool share = lead is not null; lead ??= s.Rows[0];
            var rest = s.Rows.Where(r => r != lead).ToList();
            float name = s.Subtitle.Length > 0 ? 34 : 18, h = 12 + name + 30 + (share ? 14 : 0) + (lead.Wide && lead.HasChart ? 32 : 0) + rest.Sum(r => r.Wide && r.HasChart ? 53 : 23) + 8;
            Box(new RectangleF(x, y, w, h), c.Tile, 14); if (_g is not null) Note(s.Rows[0].Id, Flip(new RectangleF(x, y, w, h)), part: true);
            float iy = y + 12; float tw = T(s.Title, 12.5f, hue, ix, iy + 6); T(lead.Label, 11, c.Muted, ix + iw, iy + 6, 1, max: iw - tw - 10);
            if (s.Subtitle.Length > 0) T(s.Subtitle, 10.5f, c.Muted, ix, iy + 22, bold: false, max: iw);
            iy += name;
            float vw = T(V(lead.Id), 23, c.Fg, ix, iy + 13, num: true), lx = ix + vw + 8;
            if (lead.HasChart) Chart(lead.Wide ? new RectangleF(ix, iy + 29, iw, 28) : new RectangleF(lx, iy + 1, ix + iw - lx, 24), lead, hue);
            iy += lead.Wide && lead.HasChart ? 62 : 30;
            if (share) { CaseTicks(ix, iy + 2, iw, Share(lead.Id), hue, c.Edge); iy += 14; }
            foreach (var r in rest) if (r.Wide && r.HasChart) iy += Wide(on, r, ix, iy, iw); else { Line(on, r, ix, iy, iw, band: false); iy += 23; }
            return y + h;
        }

        /// <summary>The same look as a strip: the rate and the frame time on the stage, then a tile for each part, its share as ticks under its name and its readings
        /// side by side, a charted one with its chart beside the figure.</summary>
        private SizeF CaseLine(Palette c)
        {
            const float H = 68, pad = 6, th = H - 2 * pad, gap = 6, space = 14, Most = 1840;
            Card(c.Bg, 16);
            if (_g is not null) { using var rim = Rounded(new RectangleF(0.5f, 0.5f, _size.Width - 1, _size.Height - 1), 15.5f); using var pen = new Pen(c.Edge, 1); _g.DrawPath(pen, rim); }
            float top = pad;
            // A label over its figure, and the chart beside both; a line of its own means a longer chart here.
            float Cells(IEnumerable<OverlayRow> rows, float cx, Color hue)
            {
                foreach (var r in rows)
                {
                    bool hot = r.Id == "gpu.hotspot"; string label = r.Id == "frametime" ? Say("FrameTime") : ShortLabel(r), value = Cell(r.Id); float plot = !r.HasChart ? 0 : r.Style == "ring" && r.Item.FixedMax is not null ? 30 : r.Wide ? 130 : r.Id == "frametime" ? 92 : 48;
                    float tw = vm.Hold("caseline/" + r.Id, Math.Max(W(label, 10.5f, false), W(value, 16, num: true))), full = tw + (plot > 0 ? 8 + plot : 0);
                    if (_g is not null) Note(r.Id, Flip(new RectangleF(cx, top + 4, full, th - 8)));
                    T(label, 10.5f, hot ? c.Hot : c.Muted, cx, top + 17, bold: false); T(value, 16, hot ? c.Hot : c.Fg, cx, top + 38, num: true);
                    if (plot > 0) Chart(new RectangleF(cx + tw + 8, top + 12, plot, th - 24), r, hue);
                    cx += full + space;
                }
                return cx - space;
            }
            float Measured(IEnumerable<OverlayRow> rows, float from, Color hue) { var (g, spots) = (_g, s_spots); _g = null; s_spots = null; float to = Cells(rows, from, hue); _g = g; s_spots = spots; return to; }
            // Every tile is measured first (its place from its own left edge), so the strip knows whether it needs a second row before anything is painted.
            var tiles = new List<(float W, Action<float, float> Paint)>();
            var game = vm.Sections.FirstOrDefault(s => s.Part == OverlayPart.Gaming); var figures = game?.Rows.Where(r => r.Id != "fps").ToList() ?? [];
            const float start = 48; float end = start; bool fps = Has("fps");
            float nw = fps ? vm.Hold("caseline/fps", W(N("fps"), 32, num: true)) : 0; if (fps) end = start + nw + 6 + W("FPS", 11); else if (figures.Count == 0) end = start + W("MAZESTA", 13);
            float first = fps ? end + 16 : start;
            tiles.Add(((figures.Count > 0 ? Measured(figures, first, c.Accent) : end) + 14, (x, w) =>
            {
                Box(new RectangleF(x, top, w, th), c.Alt, 11); Badge(x + 12, top + th / 2 - 12, 24);
                if (fps) { T(N("fps"), 32, c.Fg, x + start, top + th / 2, num: true); T("FPS", 11, c.Muted, x + start + nw + 6, top + th / 2 + 7); }
                else if (figures.Count == 0) T("MAZESTA", 13, c.Fg, x + start, top + th / 2);
                Cells(figures, x + first, c.Accent);
            }));
            foreach (var s in vm.Sections.Where(s => s.Part != OverlayPart.Gaming))
            {
                var hue = CaseHue(s.Part, c == CaseLight); var lead = s.Rows.FirstOrDefault(r => r.UnitText == "%"); float head = Math.Max(W(s.Title, 13), 44), from = 12 + head + 14;
                tiles.Add((Measured(s.Rows, from, hue) + 12, (x, w) =>
                {
                    var tile = new RectangleF(x, top, w, th); Box(tile, c.Tile, 11); if (_g is not null) Note(s.Rows[0].Id, Flip(tile), part: true);
                    T(s.Title, 13, hue, x + 12, top + (lead is null ? th / 2 : 20)); if (lead is not null) CaseTicks(x + 12, top + 34, head, Share(lead.Id), hue, c.Edge);
                    Cells(s.Rows, x + from, hue);
                }));
            }
            float Width(int from, int to) => tiles.Skip(from).Take(to - from).Sum(t => t.W + gap) - gap;
            // Wider than a full-HD screen: two rows, cut where the longer one is shortest; the shorter one's last tile fills its row.
            int n = tiles.Count, cut = n > 1 && Width(0, n) > Most ? Enumerable.Range(1, n - 1).MinBy(i => Math.Max(Width(0, i), Width(i, n))) : n;
            float whole = cut == n ? Width(0, n) : Math.Max(Width(0, cut), Width(cut, n)), x = pad;
            for (int i = 0; i < n; i++)
            {
                if (i == cut) { x = pad; top += th + gap; }
                bool last = i == cut - 1 || i == n - 1; float w = last ? pad + whole - x : tiles[i].W; tiles[i].Paint(x, w); x += w + gap;
            }
            return new SizeF(whole + 2 * pad, top + th + pad);
        }

        /// <summary>The dashboard's tick row: as many lit as the share of the whole; none lit when nothing was read.</summary>
        private void CaseTicks(float x, float y, float w, double share, Color on, Color off)
        {
            int n = (int)(w / 5), lit = (int)Math.Round(n * Math.Clamp(share, 0, 1)); float step = (w - 2) / (n - 1);
            for (int i = 0; i < n; i++) Box(new RectangleF(x + i * step, y, 2, 7), i < lit ? on : off, 0.9f);
        }
    }
}
