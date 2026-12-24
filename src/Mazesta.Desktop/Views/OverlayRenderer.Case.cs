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
            const float Wd = 404, x = 12, w = Wd - 2 * x, gap = 8, cw = (w - gap) / 2;
            Card(c.Bg, 20);
            if (_g is not null) { using var rim = Rounded(new RectangleF(0.5f, 0.5f, Wd - 1, _size.Height - 1), 19.5f); using var pen = new Pen(c.Edge, 1); _g.DrawPath(pen, rim); }
            float y = CaseStage(c, x, x, w);
            var game = vm.Sections.FirstOrDefault(s => s.Part == OverlayPart.Gaming);
            if (game?.Rows.Any(r => r.Id is not ("fps" or "frametime")) == true) y = GameStats(c, x + 4, y + 2, w - 8, false, false) + 6;
            // Each card goes under the shorter column, so the panel stays compact whatever was chosen; a card on its own takes the whole width.
            var parts = vm.Sections.Where(s => s.Part != OverlayPart.Gaming).ToList();
            if (parts.Count == 1) return new SizeF(Wd, CasePart(c, parts[0], x, y, w) + x);
            float a = y, b = y;
            foreach (var s in parts) if (a <= b) a = CasePart(c, s, x, a, cw) + gap; else b = CasePart(c, s, x + cw + gap, b, cw) + gap;
            return new SizeF(Wd, Math.Max(a, b) - (parts.Count > 0 ? gap : 0) + x);
        }

        /// <summary>The frame rate and the frame time's last minute, by the mark; the mark alone when neither is shown.</summary>
        private float CaseStage(Palette c, float x, float y, float w)
        {
            bool fps = Has("fps"), time = Has("frametime");
            if (!fps && !time) { Badge(x + 2, y, 26); T("MAZESTA", 13, c.Fg, x + 38, y + 13); return y + 34; }
            Box(new RectangleF(x, y, w, 84), c.Alt, 14);
            Badge(x + 12, y + 12, 22); float gx = x + 48;
            if (fps)
            {
                float nw = T(N("fps"), 50, c.Fg, x + 46, y + 44, num: true), fw = T("FPS", 12, c.Muted, x + 46 + nw + 7, y + 56);
                gx = x + Math.Max(46 + nw + 7 + fw + 18, 178);
            }
            if (time)
            {
                Chart(new RectangleF(gx, y + 14, x + w - 14 - gx, 38), R("frametime")!, c.Accent);
                T(Say("FrameTime"), 11, c.Muted, gx, y + 66, bold: false); T(V("frametime"), 14, c.Fg, x + w - 14, y + 66, 1, num: true);
            }
            return y + 84 + 8;
        }

        private float CasePart(Palette c, OverlaySection s, float x, float y, float w)
        {
            var hue = CaseHue(s.Part, c == CaseLight); var on = c with { Accent = hue }; const float pad = 12; float ix = x + pad, iw = w - 2 * pad;
            // The share of the whole leads (load, use, activity); a part with none leads with its first reading, and has no ticks.
            var lead = s.Rows.FirstOrDefault(r => r.UnitText == "%"); bool share = lead is not null; lead ??= s.Rows[0];
            var rest = s.Rows.Where(r => r != lead).ToList();
            float name = s.Subtitle.Length > 0 ? 34 : 18, h = 12 + name + 30 + (share ? 14 : 0) + rest.Count * 23 + 8;
            Box(new RectangleF(x, y, w, h), c.Tile, 14);
            float iy = y + 12; float tw = T(s.Title, 12.5f, hue, ix, iy + 6); T(lead.Label, 11, c.Muted, ix + iw, iy + 6, 1, max: iw - tw - 10);
            if (s.Subtitle.Length > 0) T(s.Subtitle, 10.5f, c.Muted, ix, iy + 22, bold: false, max: iw);
            iy += name;
            float vw = T(V(lead.Id), 23, c.Fg, ix, iy + 13, num: true), lx = ix + vw + 8;
            if (lead.HasChart) Chart(new RectangleF(lx, iy + 1, ix + iw - lx, 24), lead, hue);
            iy += 30;
            if (share) { CaseTicks(ix, iy + 2, iw, Share(lead.Id), hue, c.Edge); iy += 14; }
            foreach (var r in rest) { Line(on, r, ix, iy, iw, band: false); iy += 23; }
            return y + h;
        }

        /// <summary>The dashboard's tick row: as many lit as the share of the whole; none lit when nothing was read.</summary>
        private void CaseTicks(float x, float y, float w, double share, Color on, Color off)
        {
            int n = (int)(w / 5), lit = (int)Math.Round(n * Math.Clamp(share, 0, 1)); float step = (w - 2) / (n - 1);
            for (int i = 0; i < n; i++) Box(new RectangleF(x + i * step, y, 2, 7), i < lit ? on : off, 0.9f);
        }
    }
}
