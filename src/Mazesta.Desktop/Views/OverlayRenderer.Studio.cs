using System.Drawing; using System.Drawing.Drawing2D;
using Mazesta.Core.Overlay; using Mazesta.Desktop.ViewModels;
namespace Mazesta.Desktop.Views;

/// <summary>The looks of the owner's studio page (Vector, Ledger, Relay, Mosaic, Twin, Compare, Inline, Sprint). Every one shows the chosen items,
/// each chart drawn the way it was chosen: a line, bars, or a ring for a share of a whole.</summary>
public static partial class OverlayRenderer
{
    private enum Look { Vector, Ledger, Relay, Mosaic, Twin, Compare }

    private sealed record Palette(Color Bg, Color Tile, Color Edge, Color Accent, Color Alt, Color Fg, Color Muted, Color Hot, Color HotTile);
    private static readonly Palette Night = new(Hex("#141521"), Hex("#222435"), Hex("#393B4E"), Hex("#D2FC74"), Hex("#C2B1FF"), Hex("#FAFAFF"), Hex("#C0C1D1"), Hex("#FFAB89"), Hex("#3A2A2A")),
        Paper = new(Hex("#FCFBF6"), Hex("#E9EDF5"), Hex("#D0D5DF"), Hex("#144DD3"), Hex("#175AAF"), Hex("#101C35"), Hex("#475470"), Hex("#BD420E"), Hex("#FFE3CB"));

    private sealed partial class Sheet
    {
        /// <summary>A row's chart as chosen; a ring is drawn as a small dial beside the number, so here it takes a square at the left of the space.</summary>
        private void Chart(RectangleF r, OverlayRow row, Color c)
        {
            if (_g is not null) Note(row.Id, Flip(r));
            if (row.Style == "bars") Columns(r, row.Trend, c);
            else if (row.Style == "ring" && row.Item.FixedMax is not null) Ring(r.Right - r.Height / 2 - 2, r.Y + r.Height / 2, r.Height / 2 + 1, 4, Share(row.Id), Color.FromArgb(60, c), c);
            else Graph(r, row.Trend, c, row.TrendMax);
        }

        private SizeF Studio(Look look)
        {
            var c = look is Look.Ledger or Look.Mosaic or Look.Compare ? Paper : Night;
            float Wd = look is Look.Relay or Look.Mosaic ? 392 : look is Look.Twin or Look.Compare ? 482 : 308;
            const float x = 12; float w = Wd - 2 * x;
            Card(c.Bg, look == Look.Ledger ? 6 : 16);
            if (look == Look.Ledger) Box(new RectangleF(0, 0, Wd, 5), c.Accent, 0);
            float y = Header(x, 12, w, c.Fg, look.ToString().ToUpperInvariant(), c.Muted) + 8;
            y = GameBlock(look, c, x, y, w);
            var parts = sections.Where(s => s.Part != OverlayPart.Gaming).ToList();
            switch (look)
            {
                case Look.Vector: foreach (var s in parts) y = VectorPart(c, s, x, y + 6, w); break;
                case Look.Ledger: foreach (var s in parts) y = LedgerPart(c, s, x, y + 4, w); break;
                case Look.Relay: foreach (var s in parts) y = RelayPart(c, s, x, y, w); break;
                case Look.Mosaic: foreach (var s in parts) y = MosaicPart(c, s, x, y, w); break;
                case Look.Twin: y = Pairs(c, parts, x, y + 6, w); break;
                default: y = Matrix(c, parts, x, y + 6, w); break;
            }
            return new SizeF(Wd, y + 12);
        }

        /// <summary>The frame rate big with the frame time's last minute beside it, then the other frame figures in a grid.</summary>
        private float GameBlock(Look look, Palette c, float x, float y, float w)
        {
            bool fps = Has("fps"), time = Has("frametime");
            if (fps || time)
            {
                Color ink = c.Fg, accent = look == Look.Vector ? Hex("#243312") : c.Accent;
                if (look == Look.Vector) { Box(new RectangleF(x, y, w, 62), c.Accent, 10); ink = Hex("#141521"); }
                if (look == Look.Ledger) ink = c.Accent;
                if (look == Look.Mosaic) Box(new RectangleF(x, y + 6, 5, 50), c.Accent, 0);
                float left = x + 10, gx = left;
                if (fps)
                {
                    float nw = T(N("fps"), 40, ink, left, y + 31, num: true);
                    gx = left + nw + 6 + T("FPS", 11.5f, look == Look.Vector ? ink : c.Accent, left + nw + 6, y + 39) + 14;
                }
                if (time)
                {
                    var row = R("frametime")!; float gw = x + w - 8 - gx;
                    Chart(new RectangleF(gx, y + 7, gw, 28), row, accent);
                    T(Say("FrameTime"), 11, look == Look.Vector ? ink : c.Muted, gx, y + 48, bold: false); T(V("frametime"), 14, ink, gx + gw, y + 47, 1, num: true);
                }
                y += 68;
            }
            return GameStats(c, x, y, w, look == Look.Mosaic, look == Look.Ledger);
        }

        /// <summary>The frame figures under the rate: the numbers in a grid, then each text (size, upscaler, frame generation) on a line of its own.</summary>
        private float GameStats(Palette c, float x, float y, float w, bool tiles, bool rule)
        {
            var stats = sections.FirstOrDefault(s => s.Part == OverlayPart.Gaming)?.Rows.Where(r => r.Id is not ("fps" or "frametime")).ToList() ?? [];
            if (stats.Count == 0) return y;
            // Words (the size, the upscaler, the frame-generation type) are too long for a cell: each gets a line of its own under the figures.
            var words = stats.Where(r => r.Item.IsTextItem).ToList(); stats = [.. stats.Where(r => !r.Item.IsTextItem)];
            if (rule) { Rule(x, y, x + w, y, c.Edge); y += 4; }
            // The ones given a line of their own come first, as wide as the panel, their chart along it.
            foreach (var r in stats.Where(r => r.Wide)) y += Wide(c, r, x + 6, y, w - 12);
            stats.RemoveAll(r => r.Wide);
            int per = w > 480 ? (int)(w / 90) : w > 350 ? 5 : 3; float cw = w / per;
            for (int i = 0; i < stats.Count; i++)
            {
                var r = stats[i]; float cx = x + i % per * cw, cy = y + i / per * 40;
                if (tiles) Box(new RectangleF(cx, cy + 1, cw - 5, 37), c.Tile, 5);
                if (_g is not null) Note(r.Id, Flip(new RectangleF(cx, cy + 1, cw - 5, 37)));
                T(ShortLabel(r), 10.5f, c.Muted, cx + 6, cy + 11, max: cw - 10);
                float vw = T(Cell(r.Id), 14.5f, c.Fg, cx + 6, cy + 27, num: true), room = Math.Min(36, cw - vw - 20);   // a long figure ("48.0 ms") takes from its chart
                if (r.HasChart && room >= 12) Chart(new RectangleF(cx + cw - 8 - room, cy + 18, room, 16), r, c.Accent);
            }
            y += (stats.Count + per - 1) / per * 40 + 2;
            foreach (var r in words)
            {
                if (tiles) Box(new RectangleF(x, y + 1, w - 5, 25), c.Tile, 5);
                if (_g is not null) Note(r.Id, Flip(new RectangleF(x, y + 1, w - 5, 25)));
                float vw = T(V(r.Id), 14, c.Fg, x + w - 11, y + 14, 1, num: true, max: w * 0.62f);
                T(ShortLabel(r), 10.5f, c.Muted, x + 6, y + 14, max: w - vw - 28);
                y += 27;
            }
            return y;
        }

        /// <summary>A reading on a line of its own: its chart as wide as the line lets it be, or under it where the line is short. Returns its height.</summary>
        private float Wide(Palette c, OverlayRow r, float x, float y, float w)
        {
            bool under = r.HasChart && w < 260, hot = r.Id == "gpu.hotspot"; float h = !r.HasChart ? 25 : under ? 53 : 36, cy = y + (under ? 12 : h / 2);
            if (_g is not null) Note(r.Id, Flip(new RectangleF(x, y, w, h)));
            float vw = T(Cell(r.Id), 17, hot ? c.Hot : c.Fg, x + w, cy, 1, num: true), lw = T(ShortLabel(r), 11.5f, hot ? c.Hot : c.Muted, x, cy, max: under || !r.HasChart ? w - vw - 10 : w * 0.3f);
            // The room for the value is held, so the chart's edge does not jump as the figure grows.
            float left = Math.Max(lw, 62) + 12, right = Math.Max(vw, 58) + 12;
            if (r.HasChart) Chart(under ? new RectangleF(x, y + 25, w, 24) : new RectangleF(x + left, y + 5, w - left - right, h - 10), r, hot ? c.Hot : c.Accent);
            return h;
        }

        /// <summary>One reading on a line: the label, its chart if it has one, the value at the far end.</summary>
        private void Line(Palette c, OverlayRow r, float x, float y, float w, float h = 23, bool band = true)
        {
            bool hot = r.Id == "gpu.hotspot"; if (_g is not null) Note(r.Id, Flip(new RectangleF(x, y, w, h)));
            if (hot && band) Box(new RectangleF(x - 4, y + 1, w + 8, h - 2), c.HotTile, 4);
            var ink = hot ? c.Hot : c.Fg; float cy = y + h / 2;
            float vw = T(V(r.Id), 14.5f, ink, x + w, cy, 1, num: true);
            float room = w - Math.Max(vw, 62) - 8;
            T(r.Label, 11.5f, hot ? c.Hot : c.Muted, x, cy, max: r.HasChart ? room - 28 : room);
            // A long label (Persian ones run long) takes from the chart's width before it is cut.
            if (r.HasChart) { float cw = Math.Clamp(room - W(r.Label, 11.5f) - 4, 24, 48); Chart(new RectangleF(x + room - cw, y + 4, cw, h - 8), r, hot ? c.Hot : c.Accent); }
        }

        private float Title(Palette c, OverlaySection s, float x, float y, float w, Color ink, float px = 12.5f)
        {
            float tw = T(s.Title, px, ink, x, y + 11);
            T(s.Subtitle, 10.5f, c.Muted, x + w, y + 11, 1, false, max: w - tw - 12);
            return y + 23;
        }

        /// <summary>The row whose ring is drawn large beside the part's other figures: the one the user gave a ring.</summary>
        private static OverlayRow? Dial(OverlaySection s) => s.Rows.FirstOrDefault(r => r.Style == "ring" && r.Item.FixedMax is not null);

        private float VectorPart(Palette c, OverlaySection s, float x, float y, float w)
        {
            var dial = Dial(s); var rows = s.Rows.Where(r => r != dial).ToList();
            var hue = s.Part == OverlayPart.Gpu ? c.Accent : c.Alt;
            float body = Math.Max(rows.Count * 23, dial is null ? 0 : 80), h = 28 + body + 8;
            Box(new RectangleF(x, y, w, h), c.Tile, 10); Box(new RectangleF(x, y + 2, 3, h - 4), hue, 0);
            float iy = Title(c, s, x + 12, y + 4, w - 22, hue), rx = x + 12, rw = w - 22;
            if (dial is not null)
            {
                float cx = x + 48, cy = iy + Math.Max(body, 80) / 2;
                Ring(cx, cy, 34, 6, Share(dial.Id), c.Edge, hue);
                T(dial.Label, 10, c.Muted, cx, cy - 8, 2); T(V(dial.Id), 15, c.Fg, cx, cy + 8, 2, num: true);
                rx += 84; rw -= 84;
            }
            foreach (var r in rows) { Line(c, r, rx, iy, rw); iy += 23; }
            return y + h;
        }

        private float LedgerPart(Palette c, OverlaySection s, float x, float y, float w)
        {
            Rule(x, y, x + w, y, c.Fg); y = Title(c, s, x, y + 2, w, c.Alt, 14);
            foreach (var r in s.Rows)
            {
                Line(c, r, x + 4, y, w - 8, 22); y += 22;
                if (_g is not null) { using var dots = new Pen(c.Edge, 1) { DashPattern = [1, 2] }; _g.DrawLine(dots, x, y, x + w, y); }
            }
            return y + 4;
        }

        /// <summary>A rail: the part's name in a box, its readings as tiles of four across, a label over each.</summary>
        private float RelayPart(Palette c, OverlaySection s, float x, float y, float w)
        {
            Rule(x, y + 3, x + w, y + 3, c.Edge); y += 10;
            const float name = 44; float cw = (w - name - 8) / 4;
            // A ring takes two places, its dial before the label and number; the others take one.
            var places = new List<(OverlayRow Row, bool Ring, int At)>(); int next = 0;
            foreach (var r in s.Rows)
            {
                bool ring = r.Style == "ring" && r.HasChart && r.Item.FixedMax is not null;
                if (ring && next % 4 == 3) next++;   // never split over two lines
                places.Add((r, ring, next)); next += ring ? 2 : 1;
            }
            int lines = (next + 3) / 4;
            Box(new RectangleF(x, y, name - 2, lines * 38 - 4), c.Tile, 6); T(s.Title, 11, c.Accent, x + (name - 2) / 2, y + (lines * 38 - 4) / 2, 2);
            foreach (var (r, ring, at) in places)
            {
                float cx = x + name + 8 + at % 4 * cw, cy = y + at / 4 * 38; bool hot = r.Id == "gpu.hotspot";
                float room = cw - 6;
                if (ring) { Ring(cx + 16, cy + 17, 15, 5, Share(r.Id), c.Edge, hot ? c.Hot : c.Alt); cx += 40; room = cw * 2 - 46; }
                T(r.Label, 10.5f, hot ? c.Hot : c.Muted, cx, cy + 8, max: room);
                float vw = T(V(r.Id), 13.5f, hot ? c.Hot : c.Fg, cx, cy + 25, num: true);
                if (!ring && r.HasChart && cw - vw > 22) Chart(new RectangleF(cx + vw + 4, cy + 17, cw - vw - 10, 16), r, hot ? c.Hot : c.Accent);
            }
            return y + lines * 38;
        }

        /// <summary>Filled tiles, up to three across, the label at one end and the value at the other; a charted reading takes a whole line.</summary>
        private float MosaicPart(Palette c, OverlaySection s, float x, float y, float w)
        {
            Rule(x, y + 4, x + w, y + 4, c.Edge); T(s.Title, 12, c.Accent, x, y + 17); y += 28;
            var lines = new List<List<OverlayRow>>();
            foreach (var r in s.Rows)
            {
                // One more on the line only while every tile on it still holds its label and value whole.
                bool fits = lines.Count > 0 && lines[^1].Count < 3 && !lines[^1][0].HasChart && lines[^1].Append(r).All(k => W(k.Label, 11.5f) + Math.Max(W(V(k.Id), 14.5f, num: true), 62) + 22 <= (w - 6 * lines[^1].Count) / (lines[^1].Count + 1));
                if (r.HasChart || !fits) lines.Add([r]); else lines[^1].Add(r);
            }
            foreach (var line in lines)
            {
                float cw = (w - 6 * (line.Count - 1)) / line.Count;
                for (int i = 0; i < line.Count; i++)
                {
                    float cx = x + i * (cw + 6); bool hot = line[i].Id == "gpu.hotspot";
                    Box(new RectangleF(cx, y, cw, 27), hot ? c.HotTile : c.Tile, 4);
                    Line(c, line[i], cx + 7, y + 2, cw - 14, 23, band: false);
                }
                y += 32;
            }
            return y - 2;
        }

        /// <summary>Two columns of parts, each under a bar of its colour; a ring beside its number.</summary>
        private float Pairs(Palette c, List<OverlaySection> parts, float x, float y, float w)
        {
            float cw = (w - 8) / 2;
            for (int i = 0; i < parts.Count; i += 2)
            {
                var pair = parts.Skip(i).Take(2).ToList();
                float h = pair.Max(s => 36 + s.Rows.Sum(r => r == Dial(s) ? 48f : 23f));
                for (int k = 0; k < pair.Count; k++)
                {
                    var s = pair[k]; float bx = x + k * (cw + 8), bw = pair.Count == 1 ? w : cw; var hue = s.Part == OverlayPart.Gpu ? c.Accent : c.Alt;
                    Box(new RectangleF(bx, y, bw, h), hue, 10); Box(new RectangleF(bx, y + 3, bw, h - 3), c.Tile, 8);
                    float iy = Title(c, s, bx + 10, y + 8, bw - 20, hue);
                    foreach (var r in s.Rows)
                    {
                        if (r == Dial(s))
                        {
                            T(r.Label, 11.5f, c.Muted, bx + 10, iy + 23);
                            Ring(bx + bw - 90, iy + 23, 19, 5, Share(r.Id), c.Edge, hue);
                            T(V(r.Id), 20, c.Fg, bx + bw - 10, iy + 23, 1, num: true); iy += 48;
                        }
                        else { Line(c, r, bx + 10, iy, bw - 20); iy += 23; }
                    }
                }
                y += h + 8;
            }
            return y - 8;
        }

        /// <summary>The processor and the graphics card side by side, one line for each kind of reading; the other parts in two columns under them.</summary>
        private float Matrix(Palette c, List<OverlaySection> parts, float x, float y, float w)
        {
            var cpu = parts.FirstOrDefault(s => s.Part == OverlayPart.Cpu); var gpu = parts.FirstOrDefault(s => s.Part == OverlayPart.Gpu);
            if (cpu is null || gpu is null) return Pairs(c, parts, x, y, w);
            var keys = cpu.Rows.Concat(gpu.Rows).Select(r => r.Label).Distinct().ToList();
            const float name = 118; float cw = (w - name) / 2;
            Rule(x, y, x + w, y, c.Accent, 2); y += 4;
            Box(new RectangleF(x + name + cw, y, cw, 36 + keys.Count * 24), c.Tile, 2);
            T(Say("Sensor"), 13, c.Fg, x + 6, y + 17);
            foreach (var (s, k) in new[] { (cpu, 0), (gpu, 1) })
            {
                float right = x + name + (k + 1) * cw - 8;
                T(s.Title, 12, c.Alt, right, y + 9, 1); T(s.Subtitle, 10.5f, c.Muted, right, y + 26, 1, false, max: cw - 10);
            }
            y += 36;
            foreach (var key in keys)
            {
                T(key, 11.5f, c.Muted, x + 6, y + 12, max: name - 10);
                foreach (var (s, k) in new[] { (cpu, 0), (gpu, 1) })
                {
                    if (s.Rows.FirstOrDefault(r => r.Label == key) is not { } r) continue;
                    float right = x + name + (k + 1) * cw - 8; bool hot = r.Id == "gpu.hotspot";
                    float vw = T(V(r.Id), 14.5f, hot ? c.Hot : c.Fg, right, y + 12, 1, num: true);
                    if (r.HasChart) Chart(new RectangleF(right - vw - 70, y + 4, 62, 16), r, hot ? c.Hot : c.Accent);
                }
                y += 24;
            }
            var rest = parts.Where(s => s != cpu && s != gpu).ToList();
            return rest.Count == 0 ? y : Pairs(c, rest, x, y + 8, w);
        }

        // ——— Inline: one low dark line, label and value side by side ———
        private SizeF Inline()
        {
            const float H = 36; var c = Night;
            Card(c.Bg, 8);
            float x = 10; Badge(x, 7, 22); x += 28; x += Brand(12, c.Fg, x, H / 2) + 12; if (!lead) x = -2;
            foreach (var s in sections)
            {
                Rule(x, 0, x, H, c.Edge); x += 12;
                x += T(s.Title, 12, c.Accent, x, H / 2) + 10;
                foreach (var r in s.Rows)
                {
                    bool hot = r.Id == "gpu.hotspot";
                    x += T(ShortLabel(r), 11, hot ? c.Hot : c.Muted, x, H / 2) + 5;
                    x += vm.Hold("inline/" + r.Id, W(Cell(r.Id), 15, num: true)) + 12;
                    T(Cell(r.Id), 15, hot ? c.Hot : c.Fg, x - 12, H / 2, 1, num: true);
                }
            }
            return new SizeF(x, H);
        }

        // ——— Sprint: slanted bands, white and pale blue in turn, the mark on the blue one ———
        private SizeF Sprint()
        {
            const float H = 56, Lean = 12; var c = Paper;
            void Band(float x, float w, Color fill)
            {
                if (_g is null) return;
                using var b = new SolidBrush(Plate(fill));
                _g.FillPolygon(b, [new PointF(X(x + Lean), 0), new(X(x + w + Lean), 0), new(X(x + w), H), new(X(x), H)]);
            }
            float x = 0, brand = 58 + W("MAZESTA", 13);
            if (lead) Band(x, brand, Hex("#1845B4")); Badge(20, H / 2 - 12, 24); Brand(13, Color.White, 50, H / 2);
            if (lead) x = brand + 4;
            int i = 0;
            foreach (var s in sections)
            {
                var cells = s.Rows.Select(r => (Row: r, W: vm.Hold("sprint/" + r.Id, Math.Max(W(ShortLabel(r), 10, false), W(Cell(r.Id), 15, num: true))))).ToList();
                float head = W(s.Title, 12), width = 20 + head + 14 + cells.Sum(k => k.W) + 14 * Math.Max(0, cells.Count - 1) + 14;
                Band(x, width, i++ % 2 == 0 ? c.Bg : Hex("#E2EBFF"));
                float cx = x + 20; T(s.Title, 12, c.Accent, cx, H / 2); cx += head + 14;
                foreach (var (r, cw) in cells)
                {
                    bool hot = r.Id == "gpu.hotspot";
                    T(ShortLabel(r), 10, hot ? c.Hot : c.Muted, cx, 19, bold: false); T(Cell(r.Id), 15, hot ? c.Hot : c.Fg, cx, 38, num: true);
                    cx += cw + 14;
                }
                x += width + 4;
            }
            return new SizeF(x - 4 + Lean, H);
        }
    }
}
