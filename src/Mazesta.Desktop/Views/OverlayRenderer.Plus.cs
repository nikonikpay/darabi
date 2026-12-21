using System.Drawing; using System.Drawing.Drawing2D; using System.Globalization;
using Mazesta.Core.Hardware; using Mazesta.Core.Overlay; using Mazesta.Desktop.ViewModels;
namespace Mazesta.Desktop.Views;

/// <summary>"Orbit +" and "Racing +" of the owner's preview page. Both show the chosen items with the chart each was given; a load drawn as a ring
/// goes to the look's dials (Orbit: the three rings; Racing: the segmented arc), as a number it is an ordinary line.</summary>
public static partial class OverlayRenderer
{
    private sealed partial class Sheet
    {
        private static bool Charted(OverlayRow r) => r.HasChart && r.Style != "ring";
        /// <summary>A temperature is drawn over its own range so it can be seen to move; everything else from zero.</summary>
        private void Plot(RectangleF r, OverlayRow row, Color c)
        {
            if (row.Style != "bars" && row.Unit == Unit.Celsius) Swing(r, row.Trend, c);
            else Chart(r, row, c);
        }
        /// <summary>The order the two processor columns list their readings in.</summary>
        private static readonly string[] Order = [".load", ".temp", ".clock", ".pclock", ".eclock", ".power", ".voltage", ".hotspot", ".vramtemp", ".vram", ".vramload", ".memclock", ".fan", ".fanrpm", ".hotcore"];
        private static int Rank(OverlayRow r) { int i = Array.FindIndex(Order, r.Id.EndsWith); return i < 0 ? Order.Length : i; }
        /// <summary>The frame figures: the lows and the session's first, then the frame-generation ones, those only while frames are being generated.</summary>
        private IEnumerable<OverlayRow> FrameRows(OverlaySection s)
        {
            string[] first = ["low1", "low01", "fps.avg", "fps.min", "fps.max"];
            bool generating = Fg().Length > 0;
            return s.Rows.Where(r => generating || r.Id is not ("appfps" or "fgx" or "fgtech" or "appft" or "inputlag"))
                .OrderBy(r => Array.IndexOf(first, r.Id) is var i && i < 0 ? first.Length : i);
        }
        private IEnumerable<OverlaySection> InOrder(params OverlayPart[] parts) => vm.Sections.Where(s => parts.Contains(s.Part)).OrderBy(s => Array.IndexOf(parts, s.Part));
        private static float Gigabytes(string? text) => text is not null && float.TryParse(text.Split(' ')[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var v)
            ? text.EndsWith("MB", StringComparison.Ordinal) ? v / 1024 : v : 0;

        // ——— Orbit +: cream, the loads as rings around the frame rate, processor and card in two columns, the other parts under them ———
        private SizeF OrbitPlus()
        {
            const float Wd = 354, x = 10, w = Wd - 2 * x;
            Color cream = Hex("#F2EFE7"), ink = Hex("#181A1E"), muted = Hex("#50545C"), rule = Hex("#CCC9C1"), box = Hex("#E0DED6"), line = Hex("#00796C"), hotInk = Hex("#A0390F"), hotLine = Hex("#AD461C"), hotBox = Hex("#FFE0C8");
            Card(cream, 16);
            Badge(x + 6, 11, 28); T("MAZESTA", 16, ink, x + 42, 25); T(Say("SystemLoad"), 12, muted, x + w - 6, 25, 1, false);
            float y = 49;

            var rings = new[] { ("gpu.load", "GPU", Hex("#FFDC16")), ("cpu.load", "CPU", Hex("#FF9063")), ("ram.load", "RAM", Hex("#67EBC3")) }.Where(r => R(r.Item1)?.Style == "ring").ToList();
            var fps = R("fps"); bool centred = fps is not null && !Charted(fps) && rings.Count > 0;
            if (rings.Count > 0)
            {
                Box(new RectangleF(x, y, w, 172), Hex("#17191D"), 13);
                float cx = x + 89, cy = y + 86;
                for (int i = 0; i < rings.Count; i++) Ring(cx, cy, 69 - i * 13, 9.5f, Share(rings[i].Item1), Hex("#373D45"), rings[i].Item3);
                if (centred) { T(N("fps"), 32, Color.White, cx, cy - 7, 2, num: true); T("FPS", 12, Hex("#BDC2CB"), cx, cy + 18, 2); }
                float left = x + 186, right = x + w - 14, ry = cy - (rings.Count - 1) * 24;
                for (int i = 0; i < rings.Count; i++, ry += 48)
                {
                    var (id, tag, hue) = rings[i];
                    if (i > 0) Rule(left, ry - 24, right, ry - 24, Hex("#40434A"));
                    Dot(left + 5, ry, 4.5f, hue); T(tag, 13, hue, left + 20, ry); T(V(id), 22, Color.White, right, ry, 1, num: true);
                }
                y += 172;
            }
            var inRings = rings.Select(r => r.Item1).ToHashSet(); if (centred) inRings.Add("fps");

            void Divider() { y += 7; Rule(x + 6, y, x + w - 6, y, rule); y += 6; }
            // A label, its chart between, its value at the far end.
            void Reading(OverlayRow r, float left, float width, string? label = null)
            {
                bool hot = r.Id == "gpu.hotspot";
                if (hot) Box(new RectangleF(left - 6, y, width + 12, 25), hotBox, 6);
                float lw = T(label ?? ShortLabel(r), 12.5f, hot ? hotInk : muted, left, y + 12, bold: false, max: width * 0.45f);
                float vw = T(Cell(r.Id), 15, hot ? hotInk : ink, left + width, y + 12, 1, num: true);
                if (Charted(r)) Plot(new RectangleF(left + Math.Max(lw, 70) + 10, y + 3, Math.Max(20, width - Math.Max(lw, 70) - vw - 22), 19), r, hot ? hotLine : line);
                y += 25;
            }
            // Figures without a chart, label over value, up to five (frames) or three across.
            void Tiles(IReadOnlyList<OverlayRow> rows, int most)
            {
                if (rows.Count == 0) return;
                int per = Math.Min(most, rows.Count); float cw = (w - 12) / per;
                for (int i = 0; i < rows.Count; i++)
                {
                    float left = x + 6 + i % per * cw, top = y + i / per * 40;
                    if (i % per > 0) Rule(left, top + 4, left, top + 36, rule);
                    T(ShortLabel(rows[i]), 11.5f, muted, left + cw / 2, top + 11, 2, false, max: cw - 4);
                    T(Cell(rows[i].Id), 16, ink, left + cw / 2, top + 29, 2, num: true);
                }
                y += (rows.Count + per - 1) / per * 40;
            }

            foreach (var s in InOrder(OverlayPart.Gaming))
            {
                var rows = FrameRows(s).Where(r => !inRings.Contains(r.Id)).ToList(); if (rows.Count == 0) continue;
                y += 9;
                foreach (var r in rows.Where(Charted)) Reading(r, x + 8, w - 16, r.Id == "frametime" ? Say("FrameTime") : null);
                Tiles([.. rows.Where(r => !Charted(r) && !r.Item.IsTextItem)], 5);
                foreach (var r in rows.Where(r => !Charted(r) && r.Item.IsTextItem)) Reading(r, x + 8, w - 16);   // words, not figures: they need the width of a line
                Divider();
            }

            // The processor and the card side by side; a chart sits under its own label, the width of the column.
            var pair = InOrder(OverlayPart.Cpu, OverlayPart.Gpu).Select(s => (Section: s, Rows: s.Rows.Where(r => !inRings.Contains(r.Id)).OrderBy(Rank).ToList())).Where(p => p.Rows.Count > 0).ToList();
            if (pair.Count > 0)
            {
                float top = y + 4, bottom = top, cw = pair.Count == 1 ? w - 12 : (w - 12) / 2 - 10;
                for (int k = 0; k < pair.Count; k++)
                {
                    var (s, rows) = pair[k]; float left = x + 6 + k * ((w - 12) / 2 + 10);
                    y = top; T(s.Title, 17, ink, left, y + 10); T(s.Subtitle, 12.5f, muted, left, y + 31, bold: false, max: cw); y += 46;
                    foreach (var r in rows)
                    {
                        bool hot = r.Id == "gpu.hotspot", plot = Charted(r); float h = plot ? 49 : 25;
                        if (hot) Box(new RectangleF(left - 4, y, cw + 8, h - 1), hotBox, 6);
                        float vw = T(Cell(r.Id), 14.5f, hot ? hotInk : ink, left + cw, y + 12, 1, num: true);
                        T(ShortLabel(r), 12, hot ? hotInk : muted, left, y + 12, bold: false, max: cw - vw - 6);
                        if (plot) Plot(new RectangleF(left, y + 24, cw, 20), r, hot ? hotLine : line);
                        y += h;
                    }
                    bottom = Math.Max(bottom, y);
                }
                if (pair.Count == 2) Rule(x + w / 2, top + 2, x + w / 2, bottom - 4, rule);
                y = bottom + 4;
            }

            foreach (var s in InOrder(OverlayPart.Memory, OverlayPart.Storage, OverlayPart.Network))
            {
                var rows = s.Rows.Where(r => !inRings.Contains(r.Id)).ToList(); if (rows.Count == 0) continue;
                var key = rows.FirstOrDefault(r => !Charted(r) && r.Id.Split('.') is [.., "used" or "temp" or "ping"] && (s.Part != OverlayPart.Memory || r.Id == "ram.used"));
                var plots = rows.Where(Charted).ToList(); var tiles = rows.Where(r => r != key && !Charted(r)).ToList();
                float h = 28 + plots.Count * 25 + (tiles.Count + 2) / 3 * 40 + 4;
                if (s.Part == OverlayPart.Memory) { y += 6; Box(new RectangleF(x, y, w, h + 4), box, 10); y += 3; }
                else Divider();
                T(s.Title, 14, ink, x + 9, y + 13);
                if (key is not null) { float vw = T(V(key.Id), 16, ink, x + w - 9, y + 13, 1, num: true); T(key.Label, 12, muted, x + w - 17 - vw, y + 13, 1, false); }
                y += 28;
                foreach (var r in plots) Reading(r, x + 9, w - 18);
                Tiles(tiles, 3);
                y += 4;
            }
            return new SizeF(Wd, y + 12);
        }

        // ——— Racing +: a dark cut-corner panel, the frame rate and its trace, a segmented dial for each processor, the memories as segments ———
        private SizeF RacingPlus()
        {
            const float Wd = 340, x = 15, w = Wd - 30, Cut = 22;
            Color bg = Hex("#101419"), head = Hex("#24292F"), unit = Hex("#1E242C"), ramBg = Hex("#161C23"), edge = Hex("#37404A"), off = Hex("#38424D"),
                gold = Hex("#FFDC00"), blue = Hex("#94BFFF"), mint = Hex("#66E8C7"), muted = Hex("#BBC5CF"), hotInk = Hex("#FFAB70"), white = Hex("#F8FAFC");
            using var shape = new GraphicsPath();
            shape.AddPolygon([new PointF(X(0), 0), new(X(_size.Width - Cut), 0), new(X(_size.Width), Cut), new(X(_size.Width), _size.Height - Cut), new(X(_size.Width - Cut), _size.Height), new(X(0), _size.Height)]);
            GraphicsState? clip = null;
            if (_g is not null) { using var b = new SolidBrush(Plate(bg)); _g.FillPath(b, shape); clip = _g.Save(); _g.SetClip(shape, CombineMode.Intersect); }
            var time = R("frametime"); var fps = R("fps");
            Box(new RectangleF(0, 0, Wd, 46), Plate(head), 0); Badge(x, 11, 24); T("MAZESTA", 15, white, x + 32, 23); T(Say(time is not null ? "FrameTimeTitle" : "SystemLoad"), 12, gold, Wd - 21, 23, 1);
            float y = 46;
            var used = new HashSet<string>();

            if (fps is not null || time is not null)
            {
                if (fps is not null)
                {
                    float nw = T(N("fps"), 48, white, x, y + 37, num: true); T("FPS", 14, gold, x + nw + 8, y + 47); used.Add("fps");
                    if (Charted(fps)) { Chart(new RectangleF(x, y + 68, 120, 18), fps, gold); }
                }
                if (time is not null)
                {
                    used.Add("frametime");
                    if (Charted(time)) Chart(new RectangleF(x + w - 150, y + 12, 150, 42), time, gold);
                    else T(Say("FrameTime"), 12, muted, x + w - 70, y + 66, 1, false);
                    T(V("frametime"), 15, gold, x + w, y + 66, 1, num: true);
                }
                y += fps is { HasChart: true, Style: not "ring" } ? 92 : 78;
            }
            var stats = new[] { "low1", "low01", "fps.avg", "fps.min", "fps.max" }.Select(R).OfType<OverlayRow>().Where(r => !Charted(r)).ToList();
            if (stats.Count > 0)
            {
                float cw = w / stats.Count;
                for (int i = 0; i < stats.Count; i++)
                {
                    float left = x + i * cw; used.Add(stats[i].Id);
                    if (i > 0) Rule(left, y + 6, left, y + 40, edge);
                    T(ShortLabel(stats[i]).ToUpperInvariant(), 10.5f, muted, left + cw / 2, y + 13, 2, false, max: cw - 4);
                    T(N(stats[i].Id), 15, white, left + cw / 2, y + 33, 2, num: true);
                }
                y += 48;
            }
            void Reading(OverlayRow r, float left, float width, Color ink)
            {
                bool hot = r.Id == "gpu.hotspot";
                float lw = T(ShortLabel(r), 12.5f, hot ? hotInk : muted, left, y + 11, bold: false, max: width * 0.55f);
                float vw = T(Cell(r.Id), 14.5f, hot ? hotInk : white, left + width, y + 11, 1, num: true);
                if (Charted(r)) Plot(new RectangleF(left + Math.Max(lw, 74) + 8, y + 3, Math.Max(20, width - Math.Max(lw, 74) - vw - 18), 17), r, hot ? hotInk : ink);
                y += 23;
            }
            foreach (var s in InOrder(OverlayPart.Gaming))
                foreach (var r in FrameRows(s).Where(r => !used.Contains(r.Id))) Reading(r, x, w, gold);
            y += 6;
            // The gold flash between the frame figures and the parts.
            if (_g is not null) { using var b = new SolidBrush(gold); _g.FillPolygon(b, [new PointF(X(0), y), new(X(Wd * 0.43f), y), new(X(Wd * 0.46f), y + 6), new(X(0), y + 6)]); }
            y += 10;

            bool first = true;
            foreach (var s in InOrder(OverlayPart.Cpu, OverlayPart.Gpu, OverlayPart.Memory))
            {
                var ink = s.Part == OverlayPart.Gpu ? gold : blue;
                var load = s.Part == OverlayPart.Memory ? null : s.Rows.FirstOrDefault(r => r.Id.EndsWith(".load", StringComparison.Ordinal) && r.Style == "ring");
                var (memId, memLabel, whole) = s.Part == OverlayPart.Gpu ? ("gpu.vram", "VRAM", vm.VramTotalText) : s.Part == OverlayPart.Memory ? ("ram.used", Say("Used"), vm.RamTotalText) : ("", "", null);
                var mem = s.Rows.FirstOrDefault(r => r.Id == memId && Gigabytes(whole) > 0);
                var beside = s.Rows.Where(r => r != load && r != mem && !Charted(r)).OrderBy(Rank).ToList(); var plots = s.Rows.Where(r => r != load && r != mem && Charted(r)).ToList();
                float side = Math.Max(beside.Count * 23, load is null ? 0 : 106), h = 28 + side + plots.Count * 23 + (mem is null ? 0 : 27) + 10;
                if (!first) Rule(0, y, Wd, y, edge);
                first = false;
                Box(new RectangleF(0, y + 1, Wd, h), Plate(s.Part == OverlayPart.Memory ? ramBg : unit), 0);
                y += 8;
                float tw = T(s.Title, 14, ink, x, y + 9); T(s.Part == OverlayPart.Memory && whole is not null ? whole : s.Subtitle, 12.5f, muted, x + w, y + 9, 1, false, max: w - tw - 14);
                y += 22;
                float top = y, rx = x, rw = w;
                if (load is not null)
                {
                    Arc(x + 52, top + 54, Share(load.Id), off, ink);
                    T(V(load.Id), 24, Color.White, x + 52, top + 52, 2, num: true); T(s.Title, 13, ink, x + 52, top + 76, 2);
                    rx += 126; rw -= 126; Rule(rx - 12, top + 4, rx - 12, top + side - 4, edge);
                }
                foreach (var r in beside) Reading(r, rx, rw, ink);
                y = top + side;
                foreach (var r in plots) Reading(r, x, w, ink);
                if (mem is not null)
                {
                    T(memLabel, 13, ink, x, y + 15);
                    float vw = T($"{mem.Number} / {whole}", 14.5f, white, x + w, y + 15, 1, num: true);
                    Segments(x + 52, y + 11, w - 62 - Math.Max(vw, 104), 8, 24, Gigabytes(mem.Value) / Gigabytes(whole), ink, off);
                    y += 27;
                }
                y += 4;
            }
            foreach (var s in InOrder(OverlayPart.Storage, OverlayPart.Network))
            {
                Rule(x, y + 5, x + w, y + 5, edge); y += 12;
                T(s.Title, 14, mint, x, y + 9); y += 22;
                var ping = s.Rows.FirstOrDefault(r => r.Id == "net.ping");
                if (ping is not null)
                {
                    var beside = s.Rows.Where(r => r.Id is "net.jitter" or "net.loss" && !Charted(r)).ToList();
                    T(Say("Ping"), 11, muted, x, y + 8, bold: false); T(V(ping.Id), 21, white, x, y + 31, num: true);
                    if (Charted(ping)) Plot(new RectangleF(x + 72, y + 2, beside.Count > 0 ? 96 : w - 72, 38), ping, mint);
                    float ry = y;
                    foreach (var r in beside) { T(r.Label, 12, muted, x + w - 130, ry + 11, bold: false, max: 80); T(V(r.Id), 14, white, x + w, ry + 11, 1, num: true); ry += 22; }
                    y += 46;
                    foreach (var r in s.Rows.Where(r => r != ping && !beside.Contains(r))) Reading(r, x, w, mint);
                }
                else foreach (var r in s.Rows) Reading(r, x, w, mint);
            }
            y += 14;
            if (clip is not null) _g!.Restore(clip);
            return new SizeF(Wd, y);
        }

        /// <summary>The dial of Racing: 40 segments over 260 degrees from the lower left, a thin circle inside.</summary>
        private void Arc(float cx, float cy, double share, Color off, Color on)
        {
            if (_g is null) return;
            const int n = 40; const float R = 50, step = 260f / n; int lit = (int)Math.Round(n * Math.Clamp(share, 0, 1));
            cx = X(cx); var box = new RectangleF(cx - R + 3.5f, cy - R + 3.5f, 2 * R - 7, 2 * R - 7);
            for (int i = 0; i < n; i++) { using var p = new Pen(i < lit ? on : off, 7); _g.DrawArc(p, box, 140 + i * step, step * 0.8f); }
            using var inner = new Pen(off, 1.2f); _g.DrawArc(inner, cx - 40, cy - 40, 80, 80, 140, 260);
        }
    }
}
