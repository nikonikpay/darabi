using System.Drawing.Drawing2D; using System.Runtime.InteropServices;
using Mazesta.Persistence;
namespace Mazesta.Tray;

/// <summary>
/// The tray's summary: the last CPU and GPU temperatures (with the GPU's hot spot), the drives' health, and the recent checks with any problem in
/// red, drawn in the app's ink-and-yellow with each part's own colour (CPU blue, GPU violet, storage orange, as in the app). It only shows what the
/// checks measured: a value a check could not read says so, and the time of each check is written next to it, so an old reading never passes for
/// a current one. Every length is in 96-DPI pixels scaled by <see cref="S"/>: the fonts are in points and grow with the screen's scaling, so a
/// fixed pixel layout would overlap them on a 4K screen at 150–200 %.
/// </summary>
internal sealed class SummaryForm : Popup
{
    private static readonly Color Paper = Theme.Paper, Paper2 = Theme.CapText, Paper3 = Theme.Paper2, Rule = Theme.Line, Yellow = Theme.Yellow, Fail = Theme.Fail, Pass = Theme.Pass, Cpu = Theme.Cpu, Gpu = Theme.Gpu, Storage = Theme.Storage;
    private readonly TrayContext _tray; private readonly Canvas _canvas; private readonly Button _check, _open;
    private readonly Font _body = Theme.Reg(10f), _small = Theme.Reg(8.75f), _bold = Theme.Semi(10.5f),
        _big = Theme.Semi(26f);

    public SummaryForm(TrayContext tray)
    {
        _tray = tray;
        Text = TrayText.SummaryTitle; Sizable = false; MaximizeBox = false; ShowInTaskbar = true; StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None; ClientSize = new Size(S(500), S(660));
        var area = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 720);
        Location = new Point(area.Right - Width - S(16), area.Bottom - Height - S(16));   // next to the tray, like Windows' own flyouts
        _canvas = new Canvas { Dock = DockStyle.Fill }; _canvas.Paint += (_, e) => Draw(e.Graphics);
        _check = Theme.Button(TrayText.CheckNow); _check.Click += async (_, _) => await _tray.CheckAllAsync();
        _open = Theme.Button(TrayText.OpenApp, true); _open.Click += (_, _) => _tray.OpenApp();
        var bar = Foot();
        bar.Controls.AddRange([_open, _check]);
        Controls.Add(_canvas); Controls.Add(new HairLine(DockStyle.Bottom)); Controls.Add(bar); Controls.Add(new HairLine(DockStyle.Top)); Controls.Add(Theme.Banner("\uE9D9", TrayText.SummaryTitle));
        _tray.Changed += OnChanged;
        FormClosed += (_, _) => _tray.Changed -= OnChanged;

        OnChanged();
    }

    /// <summary>A length in 96-DPI pixels, at this screen's scaling.</summary>
    private int S(int px) => (int)Math.Round(px * DeviceDpi / 96.0);

    private void OnChanged()
    {
        if (IsDisposed) return;
        _check.Enabled = !_tray.IsChecking; _check.Text = _tray.IsChecking ? TrayText.Checking : TrayText.CheckNow;
        _canvas.Invalidate();
    }

    /// <summary>The height one line of <paramref name="font"/> needs, with a little air.</summary>
    private static int Line(Graphics g, Font font) => (int)Math.Ceiling(font.GetHeight(g) * 1.15);

    private void Draw(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        int w = _canvas.ClientSize.Width, pad = S(18), y = S(14);
        var checks = _tray.Checks;
        var temps = checks.LastOrDefault(c => c.Kind == "temps" && c.Error is null);
        var health = checks.LastOrDefault(c => c.Kind == "health" && c.Error is null);

        int smallH = Line(g, _small), bodyH = Line(g, _body);
        var last = checks.LastOrDefault();
        Write(g, _tray.IsChecking ? TrayText.Checking : TrayText.Status(last?.Time, null), _small, Paper3, new Rectangle(pad, y, w - 2 * pad, smallH)); y += smallH + S(12);

        // Two temperature tiles, each in its part's colour, with the time of the reading; the GPU's hot spot small under its core temperature.
        int tileW = (w - 2 * pad - S(12)) / 2, tileH = S(12) + bodyH + Line(g, _big) + smallH + S(10);
        Tile(g, new Rectangle(w - pad - tileW, y, tileW, tileH), Cpu, TrayText.Cpu, temps?.CpuTempC, temps?.Time, null);
        Tile(g, new Rectangle(pad, y, tileW, tileH), Gpu, TrayText.Gpu, temps?.GpuTempC, temps?.Time, temps?.GpuHotSpotC);
        y += tileH + S(16);

        // Drives, from the last health check: the verdict and the life left, and the temperature.
        Heading(g, TrayText.Drives, Storage, health?.Time, ref y, w, pad);
        if (health is null || health.Drives.Count == 0) { Write(g, TrayText.NoDrives, _body, Paper3, new Rectangle(pad, y, w - 2 * pad, bodyH)); y += bodyH + S(4); }
        else foreach (var d in health.Drives.Take(5))
        {
            // The verdict in the drive report's colour, the temperature in its own level's (amber, then red past the drive's limits), then each finding on its own line.
            int statusW = S(170), tempW = S(52);
            Color Of(string? level, Color fine) => level switch { "Fail" => Fail, "Watch" => Yellow, _ => fine };
            Write(g, TrayText.DriveName(d), _body, Paper, new Rectangle(pad + statusW + S(8), y, w - 2 * pad - statusW - S(8), bodyH), latin: true);
            Write(g, TrayText.DriveHealth(d), _body, d.NeedsAttention ? Fail : Of(d.Level, d.Status == "Warning" ? Yellow : d.Status == "Healthy" ? Pass : Paper2), new Rectangle(pad + tempW, y, statusW - tempW, bodyH), alignFar: true);
            if (d.TemperatureC is { } t) Write(g, $"{TrayText.Num(t, "0")}°C", _body, Of(d.TempLevel, Paper2), new Rectangle(pad, y, tempW - S(4), bodyH), latin: true);
            y += bodyH + S(4);
            foreach (var issue in d.Issues ?? [])
            {
                var size = TextRenderer.MeasureText(g, "• " + issue, _small, new Size(w - 2 * pad - S(12), int.MaxValue), TextFormatFlags.WordBreak | (TrayText.Rtl ? TextFormatFlags.RightToLeft : 0));
                Write(g, "• " + issue, _small, Of(d.Level, Paper2), new Rectangle(pad, y, w - 2 * pad - S(12), size.Height), wrap: true);
                y += size.Height + S(2);
            }
            using var rule = new Pen(Rule); g.DrawLine(rule, pad, y - S(2), w - pad, y - S(2));
        }
        y += S(10);

        // The recent checks, newest first; a problem or a failed check is red and says what it was.
        Heading(g, TrayText.Recent, Yellow, null, ref y, w, pad);
        if (checks.Count == 0) Write(g, TrayText.NoChecks, _body, Paper3, new Rectangle(pad, y, w - 2 * pad, bodyH));
        int bottom = _canvas.ClientSize.Height - S(8), timeW = S(48), whatW = new[] { TrayText.Health, TrayText.Temps, TrayText.Hardware }.Max(t => TextRenderer.MeasureText(g, t, _small).Width) + S(14), textW = w - 2 * pad - timeW - whatW - S(8);
        foreach (var c in checks.Reverse())
        {
            string what = c.Kind switch { "health" => TrayText.Health, "hardware" => TrayText.Hardware, _ => TrayText.Temps };
            string result = c.Error is { } e ? $"{TrayText.CheckFailed}: {e}" : c.Problems.Count > 0 ? string.Join(" ", c.Problems) : TrayText.AllGood;
            if (c.Error is null && c.Kind == "temps" && c.Problems.Count == 0)
                result = $"CPU {(c.CpuTempC is { } ct ? TrayText.Num(ct, "0") + "°C" : "—")} · GPU {(c.GpuTempC is { } gt ? TrayText.Num(gt, "0") + "°C" : "—")}";
            var size = TextRenderer.MeasureText(g, result, _small, new Size(textW, int.MaxValue), TextFormatFlags.WordBreak | (TrayText.Rtl ? TextFormatFlags.RightToLeft : 0));
            int rowH = Math.Max(smallH, size.Height) + S(6);
            if (y + rowH > bottom) break;
            Write(g, TrayText.Time(c.Time), _small, Paper3, new Rectangle(w - pad - timeW, y, timeW, smallH), latin: true);
            Write(g, what, _small, Paper2, new Rectangle(w - pad - timeW - whatW, y, whatW - S(4), smallH));
            Write(g, result, _small, c.IsProblem ? Fail : Paper2, new Rectangle(pad, y, textW, rowH), wrap: true);
            y += rowH;
        }
    }

    private void Tile(Graphics g, Rectangle r, Color hue, string label, double? value, DateTimeOffset? time, double? hotSpot)
    {
        var flipped = M(r);
        using (var path = Theme.RoundRect(flipped, S(10))) using (var back = new SolidBrush(Theme.Ink3)) g.FillPath(back, path);
        int bodyH = Line(g, _body), bigH = Line(g, _big), smallH = Line(g, _small), inner = r.Width - S(24), y = r.Y + S(10);
        Write(g, label, _body, hue, new Rectangle(r.X + S(12), y, inner, bodyH)); y += bodyH;
        if (value is { } v) Write(g, TrayText.Num(v, "0") + " °C", _big, Paper, new Rectangle(r.X + S(12), y, inner, bigH), latin: true);
        else Write(g, TrayText.NotAvailable, _bold, Paper3, new Rectangle(r.X + S(12), y + (bigH - bodyH) / 2, inner, bodyH));
        y += bigH;
        if (time is { } t) Write(g, TrayText.Time(t), _small, Paper3, new Rectangle(r.X + S(12), y, inner, smallH), latin: true);
        if (hotSpot is { } hs) Write(g, $"{TrayText.HotSpot} {TrayText.Num(hs, "0")} °C", _small, Paper2, new Rectangle(r.X + S(12), y, inner, smallH), alignFar: true);
    }

    private void Heading(Graphics g, string text, Color hue, DateTimeOffset? time, ref int y, int w, int pad)
    {
        int h = Line(g, _bold);
        using (var mark = new SolidBrush(hue)) g.FillEllipse(mark, M(new Rectangle(w - pad - S(7), y + (h - S(7)) / 2, S(7), S(7))));
        Write(g, text, _bold, Paper, new Rectangle(pad, y, w - 2 * pad - S(14), h));
        if (time is { } t) Write(g, TrayText.Time(t), _small, Paper3, new Rectangle(pad, y, S(60), h), latin: true, alignFar: true);
        y += h + S(2);
        using var rule = new Pen(Rule); g.DrawLine(rule, pad, y, w - pad, y);
        y += S(8);
    }

    /// <summary>The rectangle as laid out for Persian, turned into its mirror image for English.</summary>
    private Rectangle M(Rectangle r) => TrayText.Rtl ? r : new Rectangle(_canvas.ClientSize.Width - r.Right, r.Y, r.Width, r.Height);

    /// <summary>Text starts at the right in Persian and at the left in English; <paramref name="latin"/> runs (names, numbers) keep their own order; <paramref name="alignFar"/> puts text at the other edge. Centred in its row's height.</summary>
    private void Write(Graphics g, string s, Font font, Color color, Rectangle r, bool latin = false, bool alignFar = false, bool wrap = false)
    {
        bool fa = TrayText.Rtl; r = M(r); alignFar ^= !fa;   // in the mirror image "far" is the right edge
        var flags = TextFormatFlags.NoPrefix | (wrap ? TextFormatFlags.WordBreak : TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter)
            | (alignFar ? TextFormatFlags.Left : TextFormatFlags.Right) | (latin || !fa ? 0 : TextFormatFlags.RightToLeft);
        TextRenderer.DrawText(g, s, font, r, color, flags);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _body.Dispose(); _small.Dispose(); _bold.Dispose(); _big.Dispose(); }
        base.Dispose(disposing);
    }

    private sealed class Canvas : Control
    {
        public Canvas() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true); BackColor = Theme.Ink; }
    }
}
