using System.Runtime.InteropServices; using Mazesta.Core.Windows;
namespace Mazesta.Tray.Colors;

/// <summary>
/// The colour just picked, in a small window of its own (as PowerToys' picker shows it): a large swatch, its HEX, RGB and HSL each with a copy
/// button, two lighter and two darker shades, and the last colours picked (kept in a text file beside the tray's log). A swatch click shows that
/// colour; "pick again" goes back to the screen. Esc or a click elsewhere hides it.
/// </summary>
internal sealed class ColorForm : Popup
{
    private const int Keep = 20;
    private static readonly Color Line = Theme.Rule, Text1 = Theme.Paper, Dim = Theme.Paper2;
    private readonly string _file; private readonly Theme.RoundPanel _swatch = new() { Dock = DockStyle.Left, Width = 120, Edge = Theme.Rule };
    private readonly TableLayoutPanel _codes = new() { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3, Padding = new Padding(12, 0, 0, 0) };
    private readonly FlowLayoutPanel _shades = new() { Dock = DockStyle.Top, Height = 40, Padding = new Padding(0, 8, 0, 0), WrapContents = false };
    private readonly FlowLayoutPanel _recent = new() { Dock = DockStyle.Fill, Padding = new Padding(0, 4, 0, 0) };
    private readonly ToolTip _tip = new(); private readonly System.Windows.Forms.Timer _settle = new() { Interval = 400 }; private long _shown; private List<Color> _history;

    public ColorForm(string file, Action again)
    {
        _file = file; _history = Read(file);
        Text = TrayText.Color; Sizable = false; ShowInTaskbar = false; TopMost = true; StartPosition = FormStartPosition.Manual; KeyPreview = true;
        var pick = Theme.Button(TrayText.ColorAgain, true, "\uEF3C"); pick.Click += (_, _) => again(); var bar = Foot(); bar.Controls.Add(pick);
        var body = new Panel { Dock = DockStyle.Top, Height = 120 };
        body.Controls.Add(_codes); body.Controls.Add(_swatch);
        _codes.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); _codes.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        for (int i = 0; i < 3; i++) _codes.RowStyles.Add(new RowStyle(SizeType.Percent, 33.3f));
        var recentTitle = new Label { Text = TrayText.ColorRecent, Dock = DockStyle.Top, Height = 26, ForeColor = Dim, RightToLeft = TrayText.Dir, TextAlign = ContentAlignment.BottomLeft, Font = Theme.Reg(9f) };
        var inside = new Panel { Dock = DockStyle.Fill, Padding = new Padding(14, 12, 14, 6) };
        inside.Controls.Add(_recent); inside.Controls.Add(recentTitle); inside.Controls.Add(_shades); inside.Controls.Add(body);
        Controls.Add(inside); Controls.Add(new HairLine(DockStyle.Bottom)); Controls.Add(bar); Controls.Add(new HairLine(DockStyle.Top)); Controls.Add(Theme.Banner("\uEF3C", TrayText.Color));
        // the picker's closing hands the front back to the window it took it from, a moment after this one is shown: that is not a click elsewhere
        Deactivate += (_, _) => { if (Environment.TickCount64 - _shown > 700) Hide(); };
        _settle.Tick += (_, _) => { _settle.Stop(); if (Visible && !ContainsFocus) Front(this); };
    }

    /// <summary>A new pick: kept first in the history, shown near the mouse, in front.</summary>
    public void Summon(Color c)
    {
        c = Color.FromArgb(c.R, c.G, c.B);
        _history = [c, .. _history.Where(x => x.ToArgb() != c.ToArgb()).Take(Keep - 1)];
        try { Directory.CreateDirectory(Path.GetDirectoryName(_file)!); File.WriteAllLines(_file, _history.Select(x => ColorText.Hex(x.R, x.G, x.B))); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        ShowColor(c);
        var area = Screen.FromPoint(Cursor.Position).WorkingArea; var size = new Size(U(460), U(400));
        Bounds = new Rectangle(Math.Clamp(Cursor.Position.X - size.Width / 2, area.X, area.Right - size.Width), Math.Clamp(Cursor.Position.Y + 24, area.Y, area.Bottom - size.Height), size.Width, size.Height);
        _shown = Environment.TickCount64; base.Show(); Front(this); _settle.Start();
    }

    private void ShowColor(Color c)
    {
        _swatch.Fill = c; _swatch.Invalidate();
        SuspendLayout();
        foreach (Control x in _codes.Controls.Cast<Control>().Concat(_shades.Controls.Cast<Control>()).Concat(_recent.Controls.Cast<Control>()).ToList()) x.Dispose();
        string[] codes = [ColorText.Hex(c.R, c.G, c.B), ColorText.Rgb(c.R, c.G, c.B), ColorText.Hsl(c.R, c.G, c.B)];
        for (int i = 0; i < codes.Length; i++)
        {
            string code = codes[i];
            _codes.Controls.Add(new Label { Text = code, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Consolas", 11f) }, 0, i);
            var copy = Theme.Button(TrayText.ColorCopy); copy.Click += (_, _) => { try { Clipboard.SetText(code); copy.Text = TrayText.ColorCopied; } catch (ExternalException) { } };
            _codes.Controls.Add(copy, 1, i);
        }
        // two lighter and two darker, mixed with white and black, the colour itself in the middle
        foreach (double k in new[] { 0.5, 0.25, 0, -0.25, -0.5 }) _shades.Controls.Add(Swatch(Mix(c, k), 64, k == 0));
        foreach (var x in _history) _recent.Controls.Add(Swatch(x, 26, x.ToArgb() == c.ToArgb()));
        ResumeLayout();
    }

    private static Color Mix(Color c, double k)
    {
        int M(byte v) => (int)Math.Round(k >= 0 ? v + (255 - v) * k : v * (1 + k));
        return Color.FromArgb(M(c.R), M(c.G), M(c.B));
    }

    private Control Swatch(Color c, int width, bool current)
    {
        var b = new Patch(c, current) { Width = U(width), Height = U(26), Margin = new Padding(0, 0, 6, 6), Cursor = Cursors.Hand, AccessibleName = ColorText.Hex(c.R, c.G, c.B) };
        _tip.SetToolTip(b, ColorText.Hex(c.R, c.G, c.B));
        b.Click += (_, _) => { string hex = ColorText.Hex(c.R, c.G, c.B); try { Clipboard.SetText(hex); } catch (ExternalException) { } ShowColor(c); };
        return b;
    }

    private sealed class Patch : Button
    {
        private readonly Color _color; private readonly bool _current;
        public Patch(Color c, bool current) { _color = c; _current = current; SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(Parent?.BackColor ?? Theme.Ink); g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias; using var path = Theme.RoundRect(new Rectangle(1, 1, Width - 3, Height - 3), 6);
            using (var b = new SolidBrush(_color)) g.FillPath(b, path); bool on = _current || Focused && ShowFocusCues; using var pen = new Pen(on ? Text1 : Line, on ? 2 : 1); g.DrawPath(pen, path);
        }
    }

    private static List<Color> Read(string file)
    {
        try { return [.. File.ReadAllLines(file).Select(l => l.Trim()).Where(l => l.Length == 7 && l[0] == '#').Select(l => int.TryParse(l.AsSpan(1), System.Globalization.NumberStyles.HexNumber, null, out int v) ? Color.FromArgb(v >> 16 & 255, v >> 8 & 255, v & 255) : Color.Empty).Where(x => !x.IsEmpty).Take(Keep)]; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    protected override void Dispose(bool disposing) { if (disposing) { _tip.Dispose(); _settle.Dispose(); } base.Dispose(disposing); }

    protected override bool ProcessCmdKey(ref Message msg, Keys keys) { if (keys == Keys.Escape) { Hide(); return true; } return base.ProcessCmdKey(ref msg, keys); }

}
