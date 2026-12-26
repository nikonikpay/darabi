using System.Drawing; using System.Drawing.Drawing2D; using System.Drawing.Imaging; using System.Drawing.Text; using System.Globalization;
using Mazesta.Core.Overlay; using Mazesta.Desktop.Localization; using Mazesta.Desktop.ViewModels;
namespace Mazesta.Desktop.Views;

/// <summary>
/// Draws the on-screen overlay into a picture with an alpha channel (the window shows it as is; see <see cref="OverlayWindow"/>): a small
/// translucent plate. Stacked (one column or two): on top the frame-rate box - the rate big, 1 % low and frame time beside it, the session's
/// average, lowest and highest under it, and the last minute as a trace on a scope screen with the 1 % low as a dashed level - then a box per part
/// in the part's colour (edge and a faint wash), its title bold on a solid tag: each reading's label, its number white with the unit small in the
/// hue, and a thin scale for a share of a fixed top; a charted item draws its last minute instead. As a line: the same boxes side by side in one
/// strip, each reading a small label over its number, no charts. Numbers are set in Bahnschrift, the DIN face Windows ships. In a right-to-left
/// language the boxes, labels and titles mirror; numbers and the frame-rate box read left to right. Sizes are in device-independent pixels.
/// </summary>
public static partial class OverlayRenderer
{
    private static readonly Color Ink = Color.FromArgb(0x0E, 0x10, 0x12), Label = Hex("#FFE6E9ED"), Faint = Hex("#FFB4BAC2"), Game = Hex("#FFFDD400"),
        GameEdge = Hex("#59FDD400"), GameTint = Hex("#14FDD400"), Mark = Hex("#FFA4A8AD");
    private static readonly FontFamily NumFace = Family("Bahnschrift SemiCondensed", "Bahnschrift", "Segoe UI"), TagFace = Family("Bahnschrift", "Segoe UI");
    /// <summary>Persian labels and captions in the app's own face (Vazirmatn, as on its pages), else Segoe UI; figures are always set in the Latin face.</summary>
    private static readonly FontFamily PersianText = AppFace() ?? Family("Segoe UI Semibold", "Segoe UI"), PersianPlain = AppFace() ?? Family("Segoe UI");
    /// <summary>Latin words are set in Bahnschrift, else in the face used before it.</summary>
    private static readonly FontFamily LatinText = Family("Bahnschrift", PersianText.Name, "Segoe UI");
    private static bool Latin => s_english;
    private static FontFamily TextFace => Latin ? LatinText : PersianText;
    private static FontFamily PlainFace => Latin ? LatinText : PersianPlain;
    private static System.Drawing.Text.PrivateFontCollection? s_fonts;
    // Labels and captions are set heavier and larger than a plain "regular": thin strokes of Persian at the small size broke up against a game.
    private const float LabelSize = 12, LineLabelSize = 10.5f, CaptionSize = 10.5f, UnitSize = 10, LineUnitSize = 9.5f, ChartWordSize = 9;
    private const FontStyle LabelStyle = FontStyle.Bold;
    private const float HeroSize = 44;
    /// <summary>The look being drawn: no plate, no boxes, the text alone with a dark outline and the numbers in the part's colour. Set by
    /// <see cref="Render"/> (one overlay is drawn at a time, on the UI thread) so the many draw calls need not carry it.</summary>
    [ThreadStatic] private static bool s_bare;
    /// <summary>The overlay's own words in English whatever the app's language is (set by <see cref="Render"/> like <see cref="s_bare"/>).</summary>
    [ThreadStatic] private static bool s_english;
    private static string Tr(string key) => Loc.GetIn(s_english ? "en" : "fa", key);
    private static Color Num(Color hue) => s_bare ? hue : Color.White;

    private static FontFamily? AppFace()
    {
        if (s_fonts is not null) return s_fonts.Families.FirstOrDefault();
        try
        {
            var fonts = new System.Drawing.Text.PrivateFontCollection();
            foreach (var file in new[] { "Vazirmatn-Regular.ttf", "Vazirmatn-Bold.ttf" })
            {
                using var stream = typeof(OverlayRenderer).Assembly.GetManifestResourceStream("Fonts." + file);
                if (stream is null) return null;
                byte[] data = new byte[stream.Length]; stream.ReadExactly(data);
                // GDI+ reads the font from this memory for as long as the collection lives: it is never freed (one copy for the process).
                nint at = System.Runtime.InteropServices.Marshal.AllocCoTaskMem(data.Length);
                System.Runtime.InteropServices.Marshal.Copy(data, 0, at, data.Length);
                fonts.AddMemoryFont(at, data.Length);
                uint added = 0; _ = AddFontMemResourceEx(at, (uint)data.Length, 0, ref added);   // for the menu's controls, which draw with GDI
            }
            s_fonts = fonts;
            return fonts.Families.FirstOrDefault();
        }
        catch (Exception e) when (e is IOException or ArgumentException or System.Runtime.InteropServices.ExternalException) { return null; }
    }
    private static readonly StringFormat Tight = MakeFormat(false), TightRtl = MakeFormat(true);
    internal static FontFamily? PersianFace => AppFace();
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] private static extern nint AddFontMemResourceEx(nint data, uint size, nint reserved, ref uint count);

    /// <summary>The overlay at <paramref name="pixelsPerDip"/> (the screen's scale times the user's size), drawn premultiplied for a layered window.</summary>
    /// <param name="spots">Filled with where each reading and each part's block was drawn (dips), when given: the moving mode takes hold of them.</param>
    public static Bitmap Render(OverlayViewModel vm, bool rtl, float pixelsPerDip, List<Spot>? spots = null)
    {
        s_spots = spots; spots?.Clear();
        try { return Paint(vm, rtl, pixelsPerDip); }
        finally
        {
            s_spots = null;
            // A look that draws no box round a part gets one from its readings.
            if (spots is not null) foreach (var s in vm.Sections)
                if (s.Rows.Count > 0 && !spots.Any(p => p.IsPart && p.Id == s.Rows[0].Id) && spots.Where(p => s.Rows.Any(r => r.Id == p.Id)).Select(p => p.Area).ToList() is { Count: > 0 } areas)
                    spots.Add(new(s.Rows[0].Id, true, RectangleF.Inflate(areas.Aggregate(RectangleF.Union), 5, 4)));
        }
    }

    /// <summary>One reading, or a whole part (named by its first reading), and where it was drawn.</summary>
    public readonly record struct Spot(string Id, bool IsPart, RectangleF Area);
    private static List<Spot>? s_spots;
    /// <summary>Where the row or column being drawn begins on the panel.</summary>
    [ThreadStatic] private static PointF s_at;
    /// <summary>A reading drawn in pieces (label, value, chart) is one spot around them all.</summary>
    private static void Note(string id, RectangleF at, bool part = false)
    {
        if (s_spots is null) return;
        at.Offset(s_at);
        int i = s_spots.FindIndex(p => p.Id == id && p.IsPart == part);
        if (i < 0) s_spots.Add(new(id, part, at)); else s_spots[i] = new(id, part, RectangleF.Union(s_spots[i].Area, at));
    }

    private static Bitmap Paint(OverlayViewModel vm, bool rtl, float pixelsPerDip)
    {
        s_flat = false;
        if (vm.IsThemed) { s_bare = false; s_english = vm.English; return Themed(vm, pixelsPerDip); }
        s_bare = vm.Bare; s_english = vm.English;
        if (vm.IsCompact) rtl = false;   // its names and figures are Latin, and it reads from the left in either language
        using var probe = new Bitmap(1, 1); using var pg = Graphics.FromImage(probe);
        Prepare(pg);
        var size = vm.IsLine ? Line(pg, vm, rtl, 0, 0, null) : vm.IsCompact ? Compact(pg, vm, rtl, 0, 0, null) : Stack(pg, vm, rtl, 0, 0, null);
        float pad = 9;   // the plate's 1 px edge and 8 px padding
        float w = size.Width + 2 * pad, h = size.Height + 2 * pad;
        var bmp = new Bitmap(Math.Max(1, (int)Math.Ceiling(w * pixelsPerDip)), Math.Max(1, (int)Math.Ceiling(h * pixelsPerDip)), PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(bmp);
        Prepare(g); g.Clear(Color.Transparent); g.ScaleTransform(pixelsPerDip, pixelsPerDip);
        if (!vm.Bare) using (var plate = Rounded(new RectangleF(0.5f, 0.5f, w - 1, h - 1), 9))
        {
            using var fill = new SolidBrush(Color.FromArgb((int)Math.Round(vm.Opacity * 255), Ink)); g.FillPath(fill, plate);
            using var edge = new Pen(Hex("#1FFFFFFF"), 1); g.DrawPath(edge, plate);
        }
        if (vm.IsLine) Line(g, vm, rtl, pad, pad, g); else if (vm.IsCompact) Compact(g, vm, rtl, pad, pad, g); else Stack(g, vm, rtl, pad, pad, g);
        return bmp;
    }

    // The wordmark (no circle) from the logo's own paths, in a 564-unit-high box; the paths only use M, l, c and z.
    private const float LogoH = 10, LogoW = LogoH * 2096.27f / 564.04f;
    private static GraphicsPath? s_logo;
    internal static GraphicsPath Logo()
    {
        if (s_logo is not null) return s_logo;
        var gp = new GraphicsPath(FillMode.Winding);
        foreach (var d in Mazesta.Reporting.MazestaLogo.Paths)
        {
            var t = System.Text.RegularExpressions.Regex.Matches(d, @"[a-zA-Z]|-?\d*\.?\d+"); int i = 0;
            float N() => float.Parse(t[i++].Value, CultureInfo.InvariantCulture);
            PointF p = default, start = default; char cmd = 'M';
            while (i < t.Count)
            {
                if (char.IsLetter(t[i].Value[0])) cmd = t[i++].Value[0];
                switch (cmd)
                {
                    case 'M': gp.StartFigure(); p = start = new PointF(N(), N()); cmd = 'L'; break;
                    case 'L': { var q = new PointF(N(), N()); gp.AddLine(p, q); p = q; break; }
                    case 'l': { var q = new PointF(p.X + N(), p.Y + N()); gp.AddLine(p, q); p = q; break; }
                    case 'c': { var a = new PointF(p.X + N(), p.Y + N()); var b = new PointF(p.X + N(), p.Y + N()); var e = new PointF(p.X + N(), p.Y + N()); gp.AddBezier(p, a, b, e); p = e; break; }
                    default: gp.CloseFigure(); p = start; break;
                }
            }
        }
        return s_logo = gp;
    }

    // ——— Stacked: the header, the frame-rate box, then the part boxes wrapping at the panel's width ———
    private static SizeF Stack(Graphics m, OverlayViewModel vm, bool rtl, float x0, float y0, Graphics? g)
    {
        int perRow = Math.Min(vm.Across, Math.Max(2, vm.Blocks.Count));
        float sw = FitWidth(m, vm, rtl), W = perRow * sw + (perRow - 1) * 8, y = y0;
        // The mark, and the program the frame rate is measured in.
        float head = 13, hy = y + 1;
        if (g is not null)
        {
            float barX = rtl ? x0 + W - 4 - 3 : x0 + 4;
            using (var b = new SolidBrush(Game)) g.FillRectangle(b, barX, hy + (head - 10) / 2, 3, 10);
            float tagX = rtl ? barX - 7 - LogoW : barX + 3 + 7;
            var saved = g.Save(); g.TranslateTransform(tagX, hy + (head - LogoH) / 2); g.ScaleTransform(LogoH / 564.04f, LogoH / 564.04f);
            using (var b = new SolidBrush(Mark)) g.FillPath(b, Logo());
            g.Restore(saved);
            if (vm.HeroApp.Length > 0)
            {
                float room = W - 8 - LogoW - 3 - 7 - 10;
                var app = Text(m, vm.HeroApp, NumFace, 10, FontStyle.Regular);
                float aw = Math.Min(app.Width, room), ax = rtl ? x0 + 4 : x0 + W - 4 - aw;
                DrawClipped(g, vm.HeroApp, NumFace, 10, FontStyle.Regular, Faint, new RectangleF(ax, hy + (head - app.Height) / 2, aw, app.Height));
            }
        }
        y += 1 + head + 7;
        if (vm.HasHero) y += Hero(m, vm, rtl, x0, y, W, g) + 8;
        // The part boxes: one per line, or two to four side by side; they wrap from the start edge.
        var blocks = vm.Blocks;
        for (int i = 0; i < blocks.Count; i += perRow)
        {
            float rowH = 0;
            for (int k = 0; k < perRow && i + k < blocks.Count; k++)
            {
                float bx = x0 + k * (sw + 8); if (rtl) bx = x0 + W - (bx - x0) - sw;
                rowH = Math.Max(rowH, Block(m, blocks[i + k], rtl, bx, y, sw, g));
            }
            y += rowH + (i + perRow < blocks.Count ? 8 : 0);
        }
        if (blocks.Count == 0 && vm.HasHero) y -= 8;
        return new SizeF(W, y - y0);
    }

    /// <summary>The narrowest box that holds every row (its label, a gap, its number and unit), the frame-rate box and the titles: the panel
    /// is as wide as what it shows, not a fixed width.</summary>
    private static float FitWidth(Graphics m, OverlayViewModel vm, bool rtl)
    {
        float need = 150;   // the frame-rate box: the rate big, its side figures and the three session figures
        if (vm.HasHero)
        {
            float rate = vm.HeroFps is { } f ? Text(m, f.Number, NumFace, HeroSize, FontStyle.Bold).Width + 36 : 0;
            float side = new[] { vm.HeroLow, vm.HeroLow01, vm.HeroFrameTime }.Where(r => r is not null).Select(r => Text(m, r!.Number, NumFace, 16, FontStyle.Bold).Width + 52).DefaultIfEmpty(0).Max();
            need = Math.Max(need, rate + side + 20);
            float stats = new[] { vm.HeroAvg, vm.HeroMin, vm.HeroMax }.Where(r => r is not null).Sum(r => Math.Max(Text(m, "AVG", TagFace, 9, FontStyle.Bold).Width, Text(m, r!.Number, NumFace, 17, FontStyle.Bold).Width) + 14);
            need = Math.Max(need, stats + 20);
            float extra = vm.HeroExtra.Sum(p => Math.Max(Text(m, p.Tag, TagFace, 9, FontStyle.Bold).Width, Text(m, p.Row.Number, NumFace, 17, FontStyle.Bold).Width) + 14);
            need = Math.Max(need, extra + 20);
        }
        foreach (var s in vm.Blocks)
        {
            var chip = Chip(m, s.Title);
            need = Math.Max(need, chip.Width + 18 + (s.Subtitle.Length > 0 ? Math.Min(Text(m, s.Subtitle, NumFace, CaptionSize, FontStyle.Bold).Width + 8, 190) : 0));
            foreach (var row in s.Rows)
            {
                float l = Text(m, row.Label, TextFace, LabelSize, LabelStyle, rtl).Width, n = Text(m, row.Number, NumFace, 15.5f, FontStyle.Bold).Width + (row.UnitText.Length > 0 ? 3 + Text(m, row.UnitText, NumFace, UnitSize, FontStyle.Bold).Width : 0);
                need = Math.Max(need, l + 12 + n + 18);
            }
        }
        return vm.SeenWidth = Math.Max(vm.SeenWidth, (float)Math.Ceiling(need));
    }

    /// <summary>A box measured first, then its wash and edge painted, then its content over them.</summary>
    private static float Boxed(Func<Graphics?, float> body, Graphics? g, RectangleF at, Color tint, Color edge)
    {
        float h = body(null);
        if (g is null) return h;
        if (s_bare) { body(g); return h; }
        using (var box = Rounded(new RectangleF(at.X + 0.5f, at.Y + 0.5f, at.Width - 1, h - 1), 6))
        using (var b = new SolidBrush(tint)) using (var e = new Pen(edge, 1)) { g.FillPath(b, box); g.DrawPath(e, box); }
        body(g);
        return h;
    }

    private static float Hero(Graphics m, OverlayViewModel vm, bool rtl, float x0, float y0, float W, Graphics? g)
        => Boxed(gg => HeroBody(m, vm, rtl, x0, y0, W, gg), g, new RectangleF(x0, y0, W, 0), GameTint, GameEdge);

    private static float HeroBody(Graphics m, OverlayViewModel vm, bool rtl, float x0, float y0, float W, Graphics? g)
    {
        float ix = x0 + 10, iw = W - 20, y = y0 + 7;
        var chip = Chip(m, "GAME");
        if (g is not null) DrawChip(g, "GAME", Game, rtl ? ix + iw - chip.Width : ix, y);
        y += chip.Height + 2;
        // The rate big at the left, the 1 % low and frame time stacked at the right: numbers read left to right in either language.
        float bigH = 40, rightH = 0;
        var right = new List<(OverlayRow Row, string Tag)>();
        if (vm.HeroLow is { } low) right.Add((low, "1% LOW"));
        if (vm.HeroLow01 is { } low01) right.Add((low01, "0.1% LOW"));
        if (vm.HeroFrameTime is { } ft) right.Add((ft, "MS"));
        foreach (var _ in right) rightH += 20;
        float gridH = Math.Max(vm.HeroFps is null ? 0 : bigH, rightH);
        if (g is not null)
        {
            if (vm.HeroFps is { } fps)
            {
                var n = Text(m, fps.Number, NumFace, HeroSize, FontStyle.Bold);
                Draw(g, fps.Number, NumFace, HeroSize, FontStyle.Bold, Num(Game), ix, y + gridH - n.Height + 4); Note(fps.Id, new RectangleF(ix, y, n.Width + 30, gridH));
                var t = Text(m, "FPS", TagFace, 10.5f, FontStyle.Bold);
                Draw(g, "FPS", TagFace, 10.5f, FontStyle.Bold, Game, ix + n.Width + 6, y + gridH - t.Height - 2);
            }
            float ry = y + gridH - rightH, tagW = right.Select(r => Text(m, r.Tag, TagFace, 9, FontStyle.Bold).Width).DefaultIfEmpty(0).Max() + 6;
            foreach (var (row, tag) in right)
            {
                var n = Text(m, row.Number, NumFace, 16, FontStyle.Bold);
                float tx = ix + iw - tagW;
                Draw(g, tag, TagFace, 9, FontStyle.Bold, Faint, tx + 5, ry + 20 - Text(m, tag, TagFace, 9, FontStyle.Bold).Height - 3);
                Draw(g, row.Number, NumFace, 16, FontStyle.Bold, Num(Game), tx - n.Width, ry + 20 - n.Height); Note(row.Id, new RectangleF(tx - n.Width, ry, n.Width + tagW, 20));
                ry += 20;
            }
        }
        y += gridH;
        // A row of figures under the rate: the session's, then the frame-generation ones.
        foreach (var figures in new[] { new[] { (vm.HeroAvg, "AVG"), (vm.HeroMin, "MIN"), (vm.HeroMax, "MAX") }, vm.HeroExtra.Select(p => ((OverlayRow?)p.Row, p.Tag)).ToArray() })
        {
            if (figures.All(f => f.Item1 is null)) continue;
            y += 7;
            float sx = ix;
            foreach (var (row, tag) in figures)
            {
                if (row is null) continue;
                var t = Text(m, tag, TagFace, 9, FontStyle.Bold); var n = Text(m, row.Number, NumFace, 17, FontStyle.Bold);
                if (g is not null) { Draw(g, tag, TagFace, 9, FontStyle.Bold, Game, sx, y); Draw(g, row.Number, NumFace, 17, FontStyle.Bold, Num(Game), sx, y + t.Height); Note(row.Id, new RectangleF(sx, y, Math.Max(t.Width, n.Width), t.Height + n.Height)); }
                sx += Math.Max(t.Width, n.Width) + 14;
            }
            y += Text(m, "AVG", TagFace, 9, FontStyle.Bold).Height + Text(m, "0", NumFace, 17, FontStyle.Bold).Height;
        }
        if (vm.HeroFps is not null)
        {
            y += 8;
            if (g is not null) FrameChart(g, new RectangleF(ix, y, iw, 72), vm.HeroTrend, vm.HeroLowValue, Game, OverlayViewModel.TrendLength);
            y += 72;
        }
        y += 9;
        return y - y0;
    }

    private static float Block(Graphics m, OverlaySection s, bool rtl, float x0, float y0, float w, Graphics? g)
    {
        float h = Boxed(gg => BlockBody(m, s, rtl, x0, y0, w, gg), g, new RectangleF(x0, y0, w, 0), Hex(s.HueTint), Hex(s.HueEdge));
        if (g is not null) Note(s.Rows[0].Id, new RectangleF(x0, y0, w, h), part: true);
        return h;
    }

    private static float BlockBody(Graphics m, OverlaySection s, bool rtl, float x0, float y0, float w, Graphics? g)
    {
        float ix = x0 + 9, iw = w - 18, y = y0 + 7;
        var hue = Hex(s.Hue);
        var chip = Chip(m, s.Title);
        if (g is not null)
        {
            DrawChip(g, s.Title, hue, rtl ? ix + iw - chip.Width : ix, y);
            if (s.Subtitle.Length > 0)
            {
                var sub = Text(m, s.Subtitle, NumFace, CaptionSize, FontStyle.Bold);
                float room = iw - chip.Width - 8, sw = Math.Min(sub.Width, room);
                DrawClipped(g, s.Subtitle, NumFace, CaptionSize, FontStyle.Bold, Faint, new RectangleF(rtl ? ix : ix + iw - sw, y + (chip.Height - sub.Height) / 2, sw, sub.Height));
            }
        }
        y += chip.Height + 4;
        foreach (var row in s.Rows)
        {
            y += 3;
            var label = Text(m, row.Label, TextFace, LabelSize, LabelStyle, rtl);
            var n = Text(m, row.Number, NumFace, 15.5f, FontStyle.Bold); var u = Text(m, row.UnitText, NumFace, UnitSize, FontStyle.Bold);
            float lineH = Math.Max(label.Height, n.Height);
            if (g is not null)
            {
                Draw(g, row.Label, TextFace, LabelSize, LabelStyle, Label, rtl ? ix + iw - label.Width : ix, y + (lineH - label.Height) / 2, rtl);
                float numW = n.Width + (row.UnitText.Length > 0 ? 3 + u.Width : 0), nx = rtl ? ix : ix + iw - numW;
                Draw(g, row.Number, NumFace, 15.5f, FontStyle.Bold, Num(hue), nx, y + (lineH - n.Height) / 2);
                if (row.UnitText.Length > 0) Draw(g, row.UnitText, NumFace, UnitSize, FontStyle.Bold, hue, nx + n.Width + 3, y + (lineH + n.Height) / 2 - u.Height - 2);
            }
            if (g is not null) Note(row.Id, new RectangleF(ix, y, iw, lineH));
            y += lineH;
            if (row.HasBar)
            {
                y += 4;
                if (g is not null)
                {
                    using (var back = new SolidBrush(Hex("#1AFFFFFF"))) g.FillRectangle(back, ix, y, iw, 2);
                    float fw = (float)(iw * Math.Clamp(row.Fraction, 0, 1));
                    using var fill = new SolidBrush(hue); g.FillRectangle(fill, ix, y, fw, 2);   // fills from the left in either language, as before
                }
                y += 2;
            }
            if (row.HasChart)
            {
                y += 4;
                if (g is not null)
                {
                    var r = new RectangleF(ix, y, iw, 26);
                    if (!s_bare) using (var screen = Rounded(r, 2)) using (var b = new SolidBrush(Hex("#4D000000"))) g.FillPath(b, screen);
                    Sparkline(g, r, row.Trend, row.TrendMax, hue, OverlayViewModel.TrendLength);
                    if (row.TrendMaxValue.Length > 0)
                    {
                        // The word, then the value in its own left-to-right run ("71 °C" would be reordered inside right-to-left text).
                        string word = Tr("Overlay_ChartMaxWord"); var wd = Text(m, word, PlainFace, ChartWordSize, FontStyle.Bold, rtl); var vl = Text(m, row.TrendMaxValue, NumFace, ChartWordSize, FontStyle.Bold);
                        var dim = Hex("#E6FFFFFF");
                        if (rtl) { Draw(g, word, PlainFace, ChartWordSize, FontStyle.Bold, dim, r.Right - 4 - wd.Width, r.Y + 1, true); Draw(g, row.TrendMaxValue, NumFace, ChartWordSize, FontStyle.Bold, dim, r.Right - 4 - wd.Width - 3 - vl.Width, r.Y + 1); }
                        else { Draw(g, word, PlainFace, ChartWordSize, FontStyle.Bold, dim, r.X + 4, r.Y + 1); Draw(g, row.TrendMaxValue, NumFace, ChartWordSize, FontStyle.Bold, dim, r.X + 4 + wd.Width + 3, r.Y + 1); }
                    }
                }
                y += 26 + 1;
            }
            y += 2;
        }
        y += 7;
        return y - y0;
    }

    // ——— Compact: the frame rate on top (the rate big, a few figures beside it, its last minute under it), then one line for each part: the part's name first,
    // then its figures one after another, each a number with its unit small; no labels and no charts of their own. A line too long wraps under its own name. ———
    private sealed record Strip(string Title, string Hue, List<OverlayRow> Rows);

    /// <summary>The lines of the compact layout: a line for each part, the graphics card's memory (its use, clock and temperature) on a line of its own.</summary>
    private static List<Strip> Strips(OverlayViewModel vm)
    {
        var list = new List<Strip>();
        foreach (var s in vm.Blocks)
        {
            if (s.Part == OverlayPart.Gpu)
            {
                var vram = s.Rows.Where(r => r.Id is "gpu.vram" or "gpu.vramload" or "gpu.memclock" or "gpu.vramtemp").ToList();
                var gpu = s.Rows.Where(r => !vram.Contains(r)).ToList();
                if (gpu.Count > 0) list.Add(new("GPU", s.Hue, gpu));
                if (vram.Count > 0) list.Add(new("VRAM", s.Hue, vram));
            }
            else list.Add(new(s.Part == OverlayPart.Memory ? "MEM" : s.Title, s.Hue, [.. s.Rows]));
        }
        return list;
    }

    /// <summary>The figures beside the big frame rate: the 1 % and 0.1 % lows, the frame time, then the session's average, lowest and highest.</summary>
    private static List<(OverlayRow Row, string Tag)> HeroSide(OverlayViewModel vm)
    {
        var side = new List<(OverlayRow Row, string Tag)>();
        if (vm.HeroLow is { } low) side.Add((low, "1% LOW"));
        if (vm.HeroLow01 is { } low01) side.Add((low01, "0.1% LOW"));
        if (vm.HeroFrameTime is { } ft) side.Add((ft, "MS"));
        side.AddRange(vm.HeroExtra);
        foreach (var (row, tag) in new[] { (vm.HeroAvg, "AVG"), (vm.HeroMin, "MIN"), (vm.HeroMax, "MAX") }) if (row is not null) side.Add((row, tag));
        return side;
    }

    private static SizeF Compact(Graphics m, OverlayViewModel vm, bool rtl, float x0, float y0, Graphics? g)
    {
        const float Gap = 14, MaxLine = 540, TitleSize = 12.5f, NumSize = 15.5f, UnitPx = 9.5f, LinePad = 5, SideRow = 17;
        var strips = Strips(vm);
        float titleW = strips.Select(st => Text(m, st.Title, TagFace, TitleSize, FontStyle.Bold).Width).DefaultIfEmpty(0).Max() + 12;
        float numH = Text(m, "0", NumFace, NumSize, FontStyle.Bold).Height, rowH = numH + 2 * LinePad;
        // Its figures carry no names, but one clock of the processor cannot be told from another without a tag.
        static string? Kind(string id) => id switch { "cpu.pclock" => "P", "cpu.eclock" => "E", "cpu.effclock" => "EFF", "cpu.peffclock" => "P EFF", "cpu.eeffclock" => "E EFF", _ => null };
        float TagW(OverlayRow r) => Kind(r.Id) is { } k ? Text(m, k, TagFace, 9, FontStyle.Bold).Width + 3 : 0;
        float Fig(OverlayRow r) { var n = Text(m, r.Number, NumFace, NumSize, FontStyle.Bold); var u = Text(m, r.UnitText, NumFace, UnitPx, FontStyle.Bold); return TagW(r) + n.Width + (r.UnitText.Length > 0 ? 2 + u.Width : 0); }
        // The figures laid out in lines that wrap at MaxLine; the first line of a part carries its name.
        var lines = new List<(Strip Strip, bool First, List<OverlayRow> Rows)>(); float need = 120;
        foreach (var st in strips)
        {
            var cur = new List<OverlayRow>(); float w = titleW; bool first = true;
            foreach (var r in st.Rows)
            {
                float fw = Fig(r);
                if (cur.Count > 0 && w + Gap + fw > MaxLine) { lines.Add((st, first, cur)); first = false; cur = []; w = titleW; }
                w += (cur.Count > 0 ? Gap : 0) + fw; cur.Add(r); need = Math.Max(need, w);
            }
            if (cur.Count > 0) lines.Add((st, first, cur));
        }
        var side = HeroSide(vm);
        if (vm.HasHero)
        {
            float rate = vm.HeroFps is { } f ? Text(m, f.Number, NumFace, HeroSize, FontStyle.Bold).Width + 8 + Text(m, "FPS", TagFace, 10.5f, FontStyle.Bold).Width : 0;
            float sideW = side.Select(p => Text(m, p.Row.Number, NumFace, 15, FontStyle.Bold).Width + 6 + Text(m, p.Tag, TagFace, 9, FontStyle.Bold).Width).DefaultIfEmpty(0).Max();
            need = Math.Max(need, rate + 24 + sideW);
        }
        // Only ever wider than before, so a figure gaining a digit does not make the panel jump back and forth.
        float colW = vm.SeenWidth = Math.Max(vm.SeenWidth, (float)Math.Ceiling(need)), y = y0; bool hero = false;
        var starts = Enumerable.Range(0, lines.Count).Where(i => lines[i].First).Append(lines.Count).ToList(); const float Between = 22;
        var cols = Cut(starts.Count - 1, vm.Across, (from, count) => starts[from + count] - starts[from]); float W = cols.Count * colW + (cols.Count - 1) * Between;
        // The frame-rate part reads left to right in either language.
        if (vm.HasHero)
        {
            hero = true;
            float bigH = Text(m, "0", NumFace, HeroSize, FontStyle.Bold).Height, topH = Math.Max(vm.HeroFps is null ? 0 : bigH, side.Count * SideRow);
            if (g is not null)
            {
                if (vm.HeroFps is { } fps)
                {
                    var n = Text(m, fps.Number, NumFace, HeroSize, FontStyle.Bold);
                    Draw(g, fps.Number, NumFace, HeroSize, FontStyle.Bold, Num(Game), x0, y + (topH - n.Height) / 2); Note(fps.Id, new RectangleF(x0, y, n.Width + 34, topH));
                    var tg = Text(m, "FPS", TagFace, 10.5f, FontStyle.Bold);
                    Draw(g, "FPS", TagFace, 10.5f, FontStyle.Bold, Game, x0 + n.Width + 6, y + (topH + n.Height) / 2 - tg.Height - 4);
                }
                float sy = y + (topH - side.Count * SideRow) / 2;
                foreach (var (row, tag) in side)
                {
                    var n = Text(m, row.Number, NumFace, 15, FontStyle.Bold); var tg = Text(m, tag, TagFace, 9, FontStyle.Bold);
                    Draw(g, tag, TagFace, 9, FontStyle.Bold, Faint, x0 + W - tg.Width, sy + SideRow - tg.Height - 2);
                    Draw(g, row.Number, NumFace, 15, FontStyle.Bold, Num(Game), x0 + W - tg.Width - 6 - n.Width, sy + SideRow - n.Height); Note(row.Id, new RectangleF(x0 + W - tg.Width - 6 - n.Width, sy, tg.Width + 6 + n.Width, SideRow));
                    sy += SideRow;
                }
            }
            y += topH;
            if (vm.HeroFps is not null)
            {
                y += 6;
                if (g is not null) FrameChart(g, new RectangleF(x0, y, W, 40), vm.HeroTrend, vm.HeroLowValue, Game, OverlayViewModel.TrendLength);
                y += 40;
            }
            if (lines.Count > 0) y += 4;
        }
        float bodyTop = y, bottom = y; int col = 0, until = starts[cols[0]], before = cols[0];
        for (int i = 0; i < lines.Count; i++)
        {
            if (i == until && col < cols.Count - 1) { col++; before += cols[col]; until = starts[before]; y = bodyTop; }
            float left = x0 + col * (colW + Between);
            var (strip, first, rows) = lines[i]; var hue = Hex(strip.Hue);
            if (g is not null)
            {
                if (first && (y > bodyTop || hero)) using (var sep = new Pen(Hex("#1FFFFFFF"), 1)) g.DrawLine(sep, left, y + 0.5f, left + colW, y + 0.5f);
                var tt = Text(m, strip.Title, TagFace, TitleSize, FontStyle.Bold);
                if (first) Draw(g, strip.Title, TagFace, TitleSize, FontStyle.Bold, hue, rtl ? left + colW - tt.Width : left, y + (rowH - tt.Height) / 2);
                float cx = rtl ? left + colW - titleW : left + titleW;
                foreach (var r in rows)
                {
                    var n = Text(m, r.Number, NumFace, NumSize, FontStyle.Bold); var u = Text(m, r.UnitText, NumFace, UnitPx, FontStyle.Bold); float fw = Fig(r), at = rtl ? cx - fw : cx, fx = at + TagW(r);
                    if (Kind(r.Id) is { } k) Draw(g, k, TagFace, 9, FontStyle.Bold, Faint, at, y + (rowH + n.Height) / 2 - Text(m, k, TagFace, 9, FontStyle.Bold).Height - 2);
                    Draw(g, r.Number, NumFace, NumSize, FontStyle.Bold, Num(hue), fx, y + (rowH - n.Height) / 2); Note(r.Id, new RectangleF(at, y, fw, rowH));
                    if (r.UnitText.Length > 0) Draw(g, r.UnitText, NumFace, UnitPx, FontStyle.Bold, s_bare ? hue : Faint, fx + n.Width + 2, y + (rowH + n.Height) / 2 - u.Height - 2);
                    cx = rtl ? at - Gap : at + fw + Gap;
                }
            }
            y += rowH; bottom = Math.Max(bottom, y);
        }
        return new SizeF(W, Math.Max(1, bottom - y0));
    }

    // ——— Line: one strip of boxes side by side, each reading a label over its number ———
    private static SizeF Line(Graphics m, OverlayViewModel vm, bool rtl, float x0, float y0, Graphics? g)
    {
        // Measured first in reading order, then placed: from the left, or from the right in a right-to-left language.
        var items = new List<(float W, Func<float, float, Graphics, float> Paint)>();
        float tagH = Text(m, "AVG", TagFace, 9, FontStyle.Bold).Height, numH = Text(m, "0", NumFace, 15, FontStyle.Bold).Height;
        float inner = Math.Max(tagH + numH, Text(m, "0", NumFace, 26, FontStyle.Bold).Height);
        float H = inner + 10;
        items.Add((3 + 2 + 6, (x, y, gg) => { using var b = new SolidBrush(Game); gg.FillRectangle(b, x + (rtl ? 6 : 2), y + 4, 3, H - 8); return 0; }));
        if (vm.HasHero)
        {
            var parts = new List<(float W, Action<float, float, Graphics> Paint)>();
            if (vm.HeroFps is { } fps)
            {
                var n = Text(m, fps.Number, NumFace, 26, FontStyle.Bold); var t = Text(m, "FPS", TagFace, 10, FontStyle.Bold);
                parts.Add((vm.Hold("hero/fps", n.Width + 4 + t.Width + 12), (x, y, gg) =>
                {
                    Draw(gg, fps.Number, NumFace, 26, FontStyle.Bold, Num(Game), x, y + (inner - n.Height) / 2); Note(fps.Id, new RectangleF(x, y, n.Width + 4 + t.Width, inner));
                    Draw(gg, "FPS", TagFace, 10, FontStyle.Bold, Game, x + n.Width + 4, y + (inner + n.Height) / 2 - t.Height - 4);
                }));
            }
            var stats = new[] { (vm.HeroLow, "1% LOW"), (vm.HeroLow01, "0.1% LOW"), (vm.HeroAvg, "AVG"), (vm.HeroMin, "MIN"), (vm.HeroMax, "MAX"), (vm.HeroFrameTime, "MS") }.Concat(vm.HeroExtra.Select(p => ((OverlayRow?)p.Row, p.Tag))).Where(p => p.Item1 is not null).ToList();
            for (int i = 0; i < stats.Count; i++)
            {
                var (row, tag) = stats[i]; var t = Text(m, tag, TagFace, 9, FontStyle.Bold); var n = Text(m, row!.Number, NumFace, 15, FontStyle.Bold);
                parts.Add((vm.Hold("hero/" + tag, Math.Max(t.Width, n.Width)) + (i < stats.Count - 1 ? 14 : 0), (x, y, gg) =>
                {
                    float top = y + (inner - tagH - numH) / 2;
                    Draw(gg, tag, TagFace, 9, FontStyle.Bold, Game, x, top); Draw(gg, row.Number, NumFace, 15, FontStyle.Bold, Num(Game), x, top + tagH); Note(row.Id, new RectangleF(x, top, Math.Max(t.Width, n.Width), tagH + numH));
                }));
            }
            float hw = 9 + parts.Sum(p => p.W) + 9;
            items.Add((hw + 6, (x, y, gg) =>
            {
                float bx = rtl ? x + 6 : x;
                if (!s_bare)
                {
                    using var box = Rounded(new RectangleF(bx + 0.5f, y + 0.5f, hw - 1, H - 1), 6);
                    using (var tint = new SolidBrush(GameTint)) gg.FillPath(tint, box);
                    using (var edge = new Pen(GameEdge, 1)) gg.DrawPath(edge, box);
                }
                float px = bx + 9; foreach (var p in parts) { p.Paint(px, y + 5, gg); px += p.W; }   // the frame-rate box reads left to right
                return 0;
            }));
        }
        foreach (var s in vm.Blocks)
        {
            var hue = Hex(s.Hue); var chip = Chip(m, s.Title);
            var rows = s.Rows.Select(r =>
            {
                var l = Text(m, r.Label, TextFace, LineLabelSize, LabelStyle, rtl); var n = Text(m, r.Number, NumFace, 15, FontStyle.Bold); var u = Text(m, r.UnitText, NumFace, LineUnitSize, FontStyle.Bold);
                return (Row: r, L: l, N: n, U: u, W: vm.Hold(s.Title + "/" + r.Label, Math.Max(l.Width, n.Width + (r.UnitText.Length > 0 ? 2 + u.Width : 0))));
            }).ToList();
            float bw = 8 + chip.Width + 9 + rows.Sum(r => r.W) + 11 * Math.Max(0, rows.Count - 1) + 9;
            items.Add((bw + 6, (x, y, gg) =>
            {
                float bx = rtl ? x + 6 : x;
                if (!s_bare)
                    using (var box = Rounded(new RectangleF(bx + 0.5f, y + 0.5f, bw - 1, H - 1), 6))
                    using (var tint = new SolidBrush(Hex(s.HueTint))) using (var edge = new Pen(Hex(s.HueEdge), 1)) { gg.FillPath(tint, box); gg.DrawPath(edge, box); }
                float cx = rtl ? bx + bw - 9 - chip.Width : bx + 8;
                DrawChip(gg, s.Title, hue, cx, y + (H - chip.Height) / 2); Note(s.Rows[0].Id, new RectangleF(bx, y, bw, H), part: true);
                float px = rtl ? cx - 9 : cx + chip.Width + 9;
                foreach (var r in rows)
                {
                    float rx = rtl ? px - r.W : px, top = y + 5 + (inner - r.L.Height - r.N.Height) / 2;
                    Draw(gg, r.Row.Label, TextFace, LineLabelSize, LabelStyle, Faint, rtl ? rx + r.W - r.L.Width : rx, top, rtl);
                    Note(r.Row.Id, new RectangleF(rx, y + 3, r.W, H - 6));
                    float nx = rtl ? rx + r.W - (r.N.Width + (r.Row.UnitText.Length > 0 ? 2 + r.U.Width : 0)) : rx;
                    Draw(gg, r.Row.Number, NumFace, 15, FontStyle.Bold, Num(hue), nx, top + r.L.Height);
                    if (r.Row.UnitText.Length > 0) Draw(gg, r.Row.UnitText, NumFace, LineUnitSize, FontStyle.Bold, hue, nx + r.N.Width + 2, top + r.L.Height + r.N.Height - r.U.Height - 2);
                    px = rtl ? rx - 11 : rx + r.W + 11;
                }
                return 0;
            }));
        }
        // The mark's bar stays with what comes after it.
        float Long(int from, int count) => items.Skip(from == 0 ? 0 : from + 1).Take(from == 0 ? count + 1 : count).Sum(i => i.W) - 6;
        if (items.Count == 1) return new SizeF(items[0].W, H);
        var cuts = vm.Cuts ??= Cut(items.Count - 1, vm.Across, Long); float total = 0; int at = 0;
        foreach (int count in cuts) { total = Math.Max(total, Long(at, count)); at += count; }
        if (g is not null)
        {
            at = 0;
            foreach (int count in cuts)
            {
                float x = rtl ? x0 + total : x0;
                foreach (var (w, paint) in items.Skip(at == 0 ? 0 : at + 1).Take(at == 0 ? count + 1 : count)) { if (rtl) { x -= w; paint(x, y0, g); } else { paint(x, y0, g); x += w; } }
                at += count; y0 += H + 6;
            }
        }
        return new SizeF(total, cuts.Count * (H + 6) - 6);
    }

    // ——— Charts ———
    /// <summary>The frame-rate trace on a scope screen: dotted divisions, the area under the line faintly filled, a dashed level (the 1 % low), the
    /// newest point marked; scaled from zero to a little above the highest shown. A missing reading (NaN) breaks the line.</summary>
    private static void FrameChart(Graphics g, RectangleF r, double[] values, double level, Color stroke, int capacity)
    {
        if (!s_bare) using (var screen = Rounded(r, 3)) using (var b = new SolidBrush(Hex("#59000000"))) g.FillPath(b, screen);
        using (var div = new Pen(Hex("#21FFFFFF"), 1) { DashPattern = [1, 3] })
        {
            for (int i = 1; i < 6; i++) { float x = r.X + (float)Math.Round(r.Width * i / 6) + 0.5f; g.DrawLine(div, x, r.Y, x, r.Bottom); }
            for (int i = 1; i < 3; i++) { float y = r.Y + (float)Math.Round(r.Height * i / 3) + 0.5f; g.DrawLine(div, r.X, y, r.Right, y); }
        }
        if (values.Length < 2) return;
        var finite = values.Where(double.IsFinite).ToList();
        if (finite.Count < 2) return;
        double top = Math.Max(finite.Max(), double.IsFinite(level) ? level : 0) * 1.15;
        if (top <= 0) return;
        float step = r.Width / Math.Max(1, capacity - 1), x0 = r.Right - (values.Length - 1) * step;
        float Y(double v) => (float)(r.Bottom - 2 - v / top * (r.Height - 4));
        using (var fill = new LinearGradientBrush(new PointF(0, r.Y), new PointF(0, r.Bottom), Color.FromArgb(0x48, stroke), Color.FromArgb(0, stroke)))
            foreach (var run in Runs(values, i => new PointF(x0 + i * step, Y(values[i]))))
            {
                using var area = new GraphicsPath(); area.AddLines([.. run, new PointF(run[^1].X, r.Bottom), new PointF(run[0].X, r.Bottom)]); g.FillPath(fill, area);
            }
        if (double.IsFinite(level)) { float y = (float)Math.Round(Y(level)) + 0.5f; using var p = new Pen(Hex("#8CFFFFFF"), 1) { DashPattern = [4, 3] }; g.DrawLine(p, r.X, y, r.Right, y); }
        using (var pen = new Pen(stroke, 1.75f) { LineJoin = LineJoin.Round })
            foreach (var run in Runs(values, i => new PointF(x0 + i * step, Y(values[i])))) if (run.Count > 1) g.DrawLines(pen, run.ToArray());
        if (double.IsFinite(values[^1])) using (var dot = new SolidBrush(Color.White)) g.FillEllipse(dot, x0 + (values.Length - 1) * step - 5, Y(values[^1]) - 2.5f, 5, 5);
    }

    /// <summary>A row's last minute on its fixed 0..max scale, filled faintly below the line; NaN is a gap.</summary>
    private static void Sparkline(Graphics g, RectangleF r, double[] values, double max, Color stroke, int capacity)
    {
        using (var grid = new Pen(Hex("#22FFFFFF"), 1) { DashStyle = DashStyle.Dot }) g.DrawLine(grid, r.X, r.Y + r.Height / 2, r.Right, r.Y + r.Height / 2);
        if (values.Length < 2 || max <= 0) return;
        float step = r.Width / Math.Max(1, capacity - 1), x0 = r.Right - (values.Length - 1) * step;
        PointF P(int i) => new(x0 + i * step, r.Bottom - (float)Math.Clamp(values[i] / max, 0, 1) * r.Height);
        using var tint = new SolidBrush(Color.FromArgb(46, stroke)); using var pen = new Pen(stroke, 1.5f) { LineJoin = LineJoin.Round };
        foreach (var run in Runs(values, P))
        {
            using var area = new GraphicsPath(); area.AddLines([.. run, new PointF(run[^1].X, r.Bottom), new PointF(run[0].X, r.Bottom)]); g.FillPath(tint, area);
            if (run.Count > 1) g.DrawLines(pen, run.ToArray());
        }
    }

    private static IEnumerable<List<PointF>> Runs(double[] values, Func<int, PointF> at)
    {
        var run = new List<PointF>();
        for (int i = 0; i < values.Length; i++)
        {
            if (!double.IsFinite(values[i])) { if (run.Count > 0) yield return run; run = []; continue; }
            run.Add(at(i));
        }
        if (run.Count > 0) yield return run;
    }

    // ——— Pieces ———
    /// <summary>A title on a solid tag of its colour, the text in the plate's ink.</summary>
    private static SizeF Chip(Graphics m, string text) { var t = Text(m, text, TagFace, 11, FontStyle.Bold); return new(t.Width + 12, t.Height + 3); }
    private static void DrawChip(Graphics g, string text, Color hue, float x, float y)
    {
        var t = Text(g, text, TagFace, 11, FontStyle.Bold);
        if (s_bare) { Draw(g, text, TagFace, 11, FontStyle.Bold, hue, x + 6, y + 2); return; }
        using (var tag = Rounded(new RectangleF(x, y, t.Width + 12, t.Height + 3), 3)) using (var b = new SolidBrush(hue)) g.FillPath(b, tag);
        Draw(g, text, TagFace, 11, FontStyle.Bold, Ink, x + 6, y + 2);
    }

    private static SizeF Text(Graphics m, string text, FontFamily face, float size, FontStyle style, bool rtl = false)
    {
        if (text.Length == 0) return new SizeF(0, size * 1.2f);
        using var font = new Font(face, size, Usable(face, style), GraphicsUnit.Pixel);
        var s = m.MeasureString(text, font, PointF.Empty, rtl ? TightRtl : Tight);
        return new SizeF(s.Width, font.GetHeight(m));
    }
    private static void Draw(Graphics g, string text, FontFamily face, float size, FontStyle style, Color color, float x, float y, bool rtl = false)
    {
        if (text.Length == 0) return;
        using var font = new Font(face, size, Usable(face, style), GraphicsUnit.Pixel); using var b = new SolidBrush(color);
        var w = g.MeasureString(text, font, PointF.Empty, rtl ? TightRtl : Tight).Width;
        var box = new RectangleF(x, y, w + 1, font.GetHeight(g) + 1);
        Halo(g, text, font, color, box, rtl ? TightRtl : Tight);
        g.DrawString(text, font, b, box, rtl ? TightRtl : Tight);
    }
    /// <summary>Under light text: a dark outline when the plate is gone (the text sits straight on the game), else a soft shadow. Dark text (on a title tag) gets none.</summary>
    private static void Halo(Graphics g, string text, Font font, Color color, RectangleF box, StringFormat fmt)
    {
        if (s_flat || color.GetBrightness() < 0.35f) return;
        using var dark = new SolidBrush(Color.FromArgb(s_bare ? 225 : 110, 0, 0, 0));
        foreach (var (dx, dy) in s_bare ? Outline : Shadow) g.DrawString(text, font, dark, new RectangleF(box.X + dx, box.Y + dy, box.Width, box.Height), fmt);
    }
    private static readonly (float, float)[] Outline = [(-1, 0), (1, 0), (0, -1), (0, 1), (1, 1), (-1, 1)], Shadow = [(0, 1)];
    private static void DrawClipped(Graphics g, string text, FontFamily face, float size, FontStyle style, Color color, RectangleF r, bool rtl = false)
    {
        using var font = new Font(face, size, Usable(face, style), GraphicsUnit.Pixel); using var b = new SolidBrush(color);
        using var f = (StringFormat)(rtl ? TightRtl : Tight).Clone(); f.Trimming = StringTrimming.EllipsisCharacter; f.FormatFlags |= StringFormatFlags.NoWrap;
        var box = new RectangleF(r.X, r.Y, r.Width + 1, r.Height + 1);
        Halo(g, text, font, color, box, f);
        g.DrawString(text, font, b, box, f);
    }
    private static FontStyle Usable(FontFamily face, FontStyle style) => face.IsStyleAvailable(style) ? style : FontStyle.Regular;

    private static StringFormat MakeFormat(bool rtl)
    {
        var f = (StringFormat)StringFormat.GenericTypographic.Clone();
        f.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap;
        if (rtl) f.FormatFlags |= StringFormatFlags.DirectionRightToLeft;
        return f;
    }

    private static void Prepare(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAlias;   // not grid-fitted: snapping each glyph to whole pixels pulls small text apart ("Tem p") and coarsens Persian joins
        g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.CompositingQuality = CompositingQuality.HighSpeed;   // plain sRGB blending, as WPF drew it: gamma-corrected blending makes a faint wash read three times as strong
    }

    private static GraphicsPath Rounded(RectangleF r, float radius)
    {
        var p = new GraphicsPath(); float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        if (d <= 0) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90); p.CloseFigure();
        return p;
    }

    private static FontFamily Family(params string[] names)
    {
        foreach (var n in names) { try { return new FontFamily(n); } catch (ArgumentException) { } }
        return FontFamily.GenericSansSerif;
    }

    /// <summary>"#RRGGBB" or "#AARRGGBB".</summary>
    public static Color Hex(string hex)
    {
        string h = hex.TrimStart('#');
        uint v = uint.Parse(h, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return h.Length == 6 ? Color.FromArgb(255, (int)(v >> 16 & 0xFF), (int)(v >> 8 & 0xFF), (int)(v & 0xFF)) : Color.FromArgb((int)(v >> 24), (int)(v >> 16 & 0xFF), (int)(v >> 8 & 0xFF), (int)(v & 0xFF));
    }
}
