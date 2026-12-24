using System.Drawing.Drawing2D; using System.Runtime.InteropServices;
namespace Mazesta.Tray;

/// <summary>
/// The look of the tray's windows, the one the quick search came with (<see cref="Popup"/> is its frame): one dark panel, thin lines between its parts, small grey
/// headings, the logo's yellow only on what is chosen and on icons. One place for the colours, the header, buttons and options like key caps,
/// a readable drop-down and lists (the system's dark header had text nobody could read).
/// Native on purpose: a web view per window would add browser processes and hundreds of MB to a tray that is meant to stay small.
/// </summary>
internal static class Theme
{
    // The app's own typeface (Vazirmatn, which the page loads as a web font): the setup installs it for Windows, and when it is not installed the copy
    // beside the exe is loaded for this process alone, so GDI and GDI+ both find it. Without either, Segoe UI.
    // GDI+ finds a family by name only among the installed fonts, so a font loaded for this process alone is held in a collection and fonts are made from its
    // families. The same file is also added to GDI (FR_PRIVATE), because the controls draw their
    // text with GDI (TextRenderer, the list views) and look the face up by name there.
    private static readonly System.Drawing.Text.PrivateFontCollection? Own = LoadOwn();
    public static readonly string Face = Own is null ? "Segoe UI" : "Vazirmatn";
    private static System.Drawing.Text.PrivateFontCollection? LoadOwn()
    {
        try
        {
            string file = Path.Combine(AppContext.BaseDirectory, "wwwroot", "fonts", "Vazirmatn-Variable.ttf");
            if (!File.Exists(file) || AddFontResourceEx(file, 0x10 /* FR_PRIVATE */, 0) == 0) return null;
            var c = new System.Drawing.Text.PrivateFontCollection(); c.AddFontFile(file); return c.Families.Any(f => f.Name == "Vazirmatn") ? c : null;
        }
        catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException) { return null; }
    }
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] private static extern int AddFontResourceEx(string file, uint flags, nint reserved);
    private static Font Make(float size, bool semi, GraphicsUnit unit)
    {
        if (Own is null) return new Font(Face, size, semi ? FontStyle.Bold : FontStyle.Regular, unit);
        return new Font(Own.Families.First(f => f.Name == "Vazirmatn"), size, semi ? FontStyle.Bold : FontStyle.Regular, unit);   // the "SemiBold" instance would do in GDI+, but GDI draws nothing with it
    }
    public static Font Reg(float size, FontStyle style = FontStyle.Regular) => Make(size, (style & FontStyle.Bold) != 0, GraphicsUnit.Point);
    public static Font Reg(float size, GraphicsUnit unit) => Make(size, false, unit);
    public static Font Semi(float size) => Make(size, true, GraphicsUnit.Point);
    public static Font Semi(float size, GraphicsUnit unit) => Make(size, true, unit);

    public static readonly Color Ink = Color.FromArgb(0x1D, 0x1D, 0x1B), Ink3 = Color.FromArgb(0x29, 0x29, 0x26), Ink4 = Color.FromArgb(0x37, 0x37, 0x33), Line = Color.FromArgb(0x31, 0x31, 0x2D), Rule = Color.FromArgb(0x45, 0x45, 0x3F),
        Paper = Color.FromArgb(0xF2, 0xF0, 0xE9), Paper2 = Color.FromArgb(0xB3, 0xB0, 0xA6), Paper3 = Color.FromArgb(0x96, 0x93, 0x88), CapText = Color.FromArgb(0xDA, 0xD7, 0xCD),
        Yellow = Color.FromArgb(0xFF, 0xD4, 0x00), Select = Color.FromArgb(0x35, 0x34, 0x2D), SelectEdge = Color.FromArgb(0x5A, 0x57, 0x4A), Pass = Color.FromArgb(0x2E, 0xC0, 0x8E), Fail = Color.FromArgb(0xF0, 0x6A, 0x5E), Warn = Color.FromArgb(0xF2, 0xA1, 0x22),
        Cpu = Color.FromArgb(0x5B, 0xA8, 0xFF), Gpu = Color.FromArgb(0xB7, 0x9B, 0xFF), Storage = Color.FromArgb(0xFF, 0xB8, 0x4D);

    /// <summary>What the main button and a chosen chip are written in: ink on the light key, as in the app.</summary>
    public static readonly Color KeyInk = Color.FromArgb(0x17, 0x17, 0x15);

    // Segoe MDL2 Assets glyphs (on every Windows 10 and 11)
    public const string Lock = "", Edit = "", Picture = "", Drive = "", Search = "", Volume = "";

    private static readonly Font Glyphs = new("Segoe MDL2 Assets", 11f), HeadGlyphs = new("Segoe MDL2 Assets", 8f), HeadTitle = Semi(11f), Small = Reg(9f), CapFont = new("Consolas", 8.25f);
    internal const TextFormatFlags OneLine = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;

    /// <summary>Round corners for a window without a frame: Windows 11 draws them, Windows 10 leaves it square.</summary>
    public static void RoundCorners(nint window) { int round = 2; _ = DwmSetWindowAttribute(window, 33 /* DWMWA_WINDOW_CORNER_PREFERENCE */, ref round, 4); }

    public static int CapWidth(Control c, string text) => TextRenderer.MeasureText(text, CapFont, Size.Empty, TextFormatFlags.NoPadding).Width + c.LogicalToDeviceUnits(14);
    /// <summary>A key as it looks on the keyboard: what a hint is written in.</summary>
    public static void Cap(Control c, Graphics g, string text, Rectangle r, bool hot = false)
    {
        int h = c.LogicalToDeviceUnits(20); r = new Rectangle(r.X, r.Y + (r.Height - h) / 2, r.Width - 1, h); g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var path = RoundRect(r, c.LogicalToDeviceUnits(5))) { using var fill = new SolidBrush(hot ? Ink4 : Ink3); g.FillPath(fill, path); using var edge = new Pen(Rule); g.DrawPath(edge, path); }
        g.SmoothingMode = SmoothingMode.Default; TextRenderer.DrawText(g, text, CapFont, r, CapText, OneLine | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);
    }

    /// <summary>A window's header, which is also what it is moved by: the tool's symbol, its name, and one line saying what it is for; at the other end the window's buttons, or the Esc key for one that a click elsewhere closes.</summary>
    public static Control Banner(string glyph, string title, string? subtitle = null) => new HeadBar(glyph, title, subtitle);

    private sealed class HeadBar : Control
    {
        private readonly string _glyph, _title, _sub;
        public HeadBar(string glyph, string title, string? sub)
        {
            _glyph = glyph; _title = title; _sub = sub ?? ""; Dock = DockStyle.Top; Height = LogicalToDeviceUnits(_sub.Length > 0 ? 60 : 48); SetStyle(ControlStyles.Selectable, false); TabStop = false; DoubleBuffered = true; ResizeRedraw = true; AccessibleName = title;
        }
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e); if (Controls.Count > 0 || FindForm() is not Popup f) return;
            if (!f.ShowInTaskbar) { Controls.Add(new HeadButton("Esc", TrayText.RenameClose, f.Close, CapWidth(this, "Esc"))); Place(); return; }
            int w = LogicalToDeviceUnits(36); Controls.Add(new HeadButton("\uE8BB", TrayText.RenameClose, f.Close, w));
            if (f.MaximizeBox)
            {
                var max = new HeadButton("\uE922", TrayText.WindowMax, f.ToggleMax, w); Controls.Add(max);
                f.SizeChanged += (_, _) => { bool on = f.WindowState == FormWindowState.Maximized; max.Text = on ? "\uE923" : "\uE922"; max.AccessibleName = on ? TrayText.WindowRestore : TrayText.WindowMax; };
            }
            if (f.MinimizeBox) Controls.Add(new HeadButton("\uE921", TrayText.WindowMin, () => f.WindowState = FormWindowState.Minimized, w));
            Place();
        }
        private void Place() { int x = LogicalToDeviceUnits(8); foreach (Control c in Controls) { c.Bounds = new Rectangle(TrayText.Rtl ? x : Width - x - c.Width, (Height - c.Height) / 2, c.Width, c.Height); x += c.Width; } }
        protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); Place(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left && FindForm() is Popup f) { if (e.Clicks == 2) f.ToggleMax(); else f.Drag(); } }
        protected override void OnPaint(PaintEventArgs e)
        {
            int U(int px) => LogicalToDeviceUnits(px); bool rtl = TrayText.Rtl; int lead = U(54), trail = U(16) + Controls.Cast<Control>().Sum(c => c.Width);
            Rectangle M(int x, int y, int w, int h) => new(rtl ? Width - x - w : x, y, w, h);
            var side = OneLine | (rtl ? TextFormatFlags.Right | TextFormatFlags.RightToLeft : TextFormatFlags.Left); int room = Math.Max(1, Width - lead - trail);
            // the tool's symbol on the yellow disc: the one bright thing of the window, as the phone is on the app's side bar
            var disc = M(U(12), (Height - U(30)) / 2, U(30), U(30)); e.Graphics.SmoothingMode = SmoothingMode.AntiAlias; using (var b = new SolidBrush(Yellow)) e.Graphics.FillEllipse(b, disc); e.Graphics.SmoothingMode = SmoothingMode.Default;
            TextRenderer.DrawText(e.Graphics, _glyph, Glyphs, disc, KeyInk, OneLine | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(e.Graphics, _title, HeadTitle, _sub.Length > 0 ? M(lead, U(7), room, U(24)) : M(lead, 0, room, Height), Paper, side);
            if (_sub.Length > 0) TextRenderer.DrawText(e.Graphics, _sub, Small, M(lead, U(30), room, U(20)), Paper2, side);
        }
    }

    // not a stop for Tab, like the buttons of any title bar: the keyboard has Alt+F4, Alt+Space and Esc
    private sealed class HeadButton : Button
    {
        private bool _hot;
        public HeadButton(string glyph, string name, Action click, int width)
        {
            Text = glyph; AccessibleName = name; TabStop = false; Size = new Size(width, LogicalToDeviceUnits(28)); SetStyle(ControlStyles.Selectable, false); SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); Click += (_, _) => click();
        }
        protected override void OnMouseEnter(EventArgs e) { _hot = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hot = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Bare(g, ClientRectangle, Parent?.BackColor ?? Ink); if (Text == "Esc") { Cap(this, g, Text, ClientRectangle, _hot); return; }
            if (_hot) { g.SmoothingMode = SmoothingMode.AntiAlias; using var path = RoundRect(new Rectangle(1, 0, Width - 3, Height - 1), LogicalToDeviceUnits(6)); using var b = new SolidBrush(Ink3); g.FillPath(b, path); g.SmoothingMode = SmoothingMode.Default; }
            TextRenderer.DrawText(g, Text, HeadGlyphs, ClientRectangle, _hot ? Paper : Paper2, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }

    public static Button Button(string text, bool primary = false, string glyph = "") => new RoundButton(text, primary, glyph);

    /// <summary>A button with round corners, drawn here (the flat system button is square and its text sits wherever the system puts it); an icon beside the text when given.</summary>
    private sealed class RoundButton : Button
    {
        private readonly bool _primary, _hasIcon; private readonly string _glyph; private bool _hot; private static readonly Font IconFont = new("Segoe MDL2 Assets", 11f);
        public RoundButton(string text, bool primary, string glyph)
        {
            _primary = primary; _glyph = glyph; _hasIcon = glyph.Length > 0; Text = text; AutoSize = true; MinimumSize = new Size(0, 34); Cursor = Cursors.Hand; Margin = new Padding(4); Font = Theme.Reg(9.5f);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }
        public override Size GetPreferredSize(Size proposed) => new(TextRenderer.MeasureText(Text, Font, new Size(int.MaxValue, 40), TextFormatFlags.NoPrefix).Width + 30 + (_hasIcon ? 26 : 0), 34);
        protected override void OnMouseEnter(EventArgs e) { _hot = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hot = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; Bare(g, ClientRectangle, Parent?.BackColor ?? Ink);
            Color fill = !Enabled ? Ink : _primary ? (_hot ? Color.White : Paper) : _hot ? Ink4 : Ink3, edge = _primary && Enabled ? fill : Rule;
            using (var path = RoundRect(new Rectangle(0, 0, Width - 1, Height - 1), Math.Min(12, (Height - 2) / 2))) { using var b = new SolidBrush(fill); g.FillPath(b, path); using var pen = new Pen(Focused && ShowFocusCues ? _primary ? Yellow : Paper : edge, Focused && ShowFocusCues && _primary ? 2 : 1); g.DrawPath(pen, path); }
            Color fore = !Enabled ? Paper3 : _primary ? KeyInk : CapText; bool rtl = RightToLeft == RightToLeft.Yes; int icon = _hasIcon ? 26 : 0;
            if (_hasIcon) TextRenderer.DrawText(g, _glyph, IconFont, new Rectangle(rtl ? Width - 14 - 18 : 14, 0, 18, Height), fore, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, Text, Font, rtl ? new Rectangle(0, 0, Width - icon, Height) : new Rectangle(icon, 0, Width - icon, Height), fore, (rtl ? TextFormatFlags.RightToLeft : 0) | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }
    }

    public static GraphicsPath RoundRect(Rectangle r, int radius)
    {
        var p = new GraphicsPath(); int d = radius * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90); p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90); p.CloseFigure(); return p;
    }

    /// <summary>A panel with round corners (and a border that turns yellow while <see cref="Active"/> says so): the frame of a text box or a list.</summary>
    public sealed class RoundPanel : Panel
    {
        public Color Fill = Ink3, Edge = Rule; public int Radius = 12; public Func<bool>? Active;
        public RoundPanel() { DoubleBuffered = true; ResizeRedraw = true; }
        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width < 4 || Height < 4) return;
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; Bare(g, ClientRectangle, Parent?.BackColor ?? Ink);
            using var path = RoundRect(new Rectangle(0, 0, Width - 1, Height - 1), Radius);
            using (var b = new SolidBrush(Fill)) g.FillPath(b, path);
            bool on = Active?.Invoke() == true; using var pen = new Pen(on ? Yellow : Edge); g.DrawPath(pen, path);
        }
    }

    private static readonly Font ChipFont = Theme.Reg(9.5f), QuietFont = Theme.Reg(9f);

    /// <summary>An option as a chip with an icon: like a key cap when off, yellow when on (a plain check box is a white square on the dark window). A <paramref name="quiet"/> one is only its text until it is chosen.</summary>
    public static CheckBox Chip(string text, string glyph = "", bool quiet = false) => new ChipBox(text, glyph, quiet);

    private sealed class ChipBox : CheckBox
    {
        private readonly string _glyph; private readonly bool _quiet; private bool _hot; private static readonly Font IconFont = new("Segoe MDL2 Assets", 11f);
        public ChipBox(string text, string glyph, bool quiet)
        {
            _glyph = glyph; _quiet = quiet; Text = text; Appearance = Appearance.Button; AutoSize = false; Font = quiet ? QuietFont : ChipFont; Height = quiet ? 28 : 32; Cursor = Cursors.Hand; Margin = quiet ? new Padding(0, 2, 2, 2) : new Padding(0, 3, 5, 3);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            Fit();
        }
        // sized by hand: the automatic size of a button-looking check box cut the end off a long right-to-left text. Again once it has a window: its text may have changed while it was hidden
        private void Fit() { int w = TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.NoPrefix).Width + LogicalToDeviceUnits((_quiet ? 16 : 20) + (_glyph.Length > 0 ? 22 : 0)); Width = _quiet ? Math.Min(LogicalToDeviceUnits(240), w) : w; }
        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Fit(); }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Fit(); }
        protected override void OnMouseEnter(EventArgs e) { _hot = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hot = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnCheckedChanged(EventArgs e) { Invalidate(); base.OnCheckedChanged(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; Bare(g, ClientRectangle, Parent?.BackColor ?? Ink);
            Color fill = Checked ? Enabled ? Paper : Ink4 : _hot ? Ink4 : Ink3, edge = Focused && ShowFocusCues ? Checked ? Yellow : Paper : Checked ? fill : Rule, fore = !Enabled ? Paper3 : Checked ? KeyInk : CapText;
            if (_quiet) { fill = Checked ? Theme.Select : _hot || Focused ? Ink3 : Parent?.BackColor ?? Ink; edge = Focused && ShowFocusCues ? Paper3 : fill; fore = Checked ? Paper : Paper2; }
            if (!_quiet || Checked || _hot || Focused) using (var path = RoundRect(new Rectangle(0, 0, Width - 1, Height - 1), 10)) { using (var b = new SolidBrush(fill)) g.FillPath(b, path); using var pen = new Pen(edge); g.DrawPath(pen, path); }
            bool rtl = RightToLeft == RightToLeft.Yes; int pad = _quiet ? 7 : 9, icon = _glyph.Length > 0 ? 22 : 0;
            if (icon > 0) TextRenderer.DrawText(g, _glyph, IconFont, new Rectangle(rtl ? Width - pad - 18 : pad, 0, 18, Height), fore, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            var text = rtl ? Rectangle.FromLTRB(pad, 0, Width - pad - icon, Height) : Rectangle.FromLTRB(pad + icon, 0, Width - pad, Height);
            TextRenderer.DrawText(g, Text, Font, text, fore, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | (rtl ? TextFormatFlags.Right | TextFormatFlags.RightToLeft : TextFormatFlags.Left));
        }
    }

    /// <summary>
    /// A caption for a group (<paramref name="strong"/>) or a field: its icon at the right edge, the text beside it reading from the right, and, when
    /// <paramref name="help"/> is given, a round "?" at the left edge that opens the explanation in a small card.
    /// </summary>
    public static Control Caption(string glyph, string text, bool strong = false, string? help = null, int width = 370) => new CaptionBar(glyph, text, strong, help, width);

    private sealed class CaptionBar : Control
    {
        private readonly string _glyph, _text; private readonly bool _strong; private readonly string? _help; private bool _hot;
        private static readonly Font IconFont = new("Segoe MDL2 Assets", 11f);
        private bool Rtl => RightToLeft == RightToLeft.Yes;
        private Rectangle Q => new(Rtl ? 0 : Width - 24, (Height - 24) / 2, 24, 24);
        public CaptionBar(string glyph, string text, bool strong, string? help, int width)
        {
            _glyph = glyph; _text = text; _strong = strong; _help = help; Width = width; Height = strong ? 32 : 26; RightToLeft = TrayText.Dir;
            Margin = strong ? new Padding(0, 8, 0, 2) : new Padding(0, 6, 0, 0); Font = strong ? Theme.Semi(10.5f) : Theme.Reg(9.5f);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }
        protected override void OnMouseMove(MouseEventArgs e) { bool on = _help is not null && Q.Contains(e.Location); if (on != _hot) { _hot = on; Cursor = on ? Cursors.Hand : Cursors.Default; Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { _hot = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseClick(MouseEventArgs e) { if (_help is not null && Q.Contains(e.Location)) ShowHelp(this, _text, _help); base.OnMouseClick(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; Bare(g, ClientRectangle, Parent?.BackColor ?? Ink);
            Color tone = _strong ? Paper : Paper2;
            bool rtl = Rtl; int helpRoom = _help is null ? 0 : 30;
            TextRenderer.DrawText(g, _glyph, IconFont, new Rectangle(rtl ? Width - 22 : 2, 0, 20, Height), _strong ? Yellow : Paper3, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, _text, Font, rtl ? Rectangle.FromLTRB(helpRoom, 0, Width - 28, Height) : Rectangle.FromLTRB(28, 0, Width - helpRoom, Height), tone,
                (rtl ? TextFormatFlags.Right | TextFormatFlags.RightToLeft : TextFormatFlags.Left) | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            if (_help is null) return;
            using (var b = new SolidBrush(_hot ? Ink4 : Ink3)) g.FillEllipse(b, Q);
            TextRenderer.DrawText(g, "", IconFont, Q, _hot ? Paper : CapText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }

    /// <summary>The explanation card under a caption's "?": a title and a few short lines, closing when anything else is clicked.</summary>
    private static void ShowHelp(Control owner, string title, string text)
    {
        const int w = 360; var body = Theme.Reg(10f);
        int h = TextRenderer.MeasureText(text, body, new Size(w - 32, 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | (TrayText.Rtl ? TextFormatFlags.RightToLeft : 0)).Height;
        var card = new RoundPanel { Width = w, Height = h + 62, Fill = Ink3, Edge = Line, Radius = 14, Padding = new Padding(16, 10, 16, 12), RightToLeft = TrayText.Dir };
        card.Controls.Add(new Label { Dock = DockStyle.Fill, Text = text, Font = body, ForeColor = Paper, BackColor = Ink3, RightToLeft = TrayText.Dir, TextAlign = ContentAlignment.TopLeft });
        card.Controls.Add(new Label { Dock = DockStyle.Top, Height = 30, Text = title, Font = Theme.Semi(10.5f), ForeColor = Paper, BackColor = Ink3, RightToLeft = TrayText.Dir, TextAlign = ContentAlignment.MiddleLeft });
        var drop = new ToolStripDropDown { AutoClose = true, Padding = Padding.Empty, BackColor = Ink, DropShadowEnabled = true };
        drop.Items.Add(new ToolStripControlHost(card) { Margin = Padding.Empty, Padding = Padding.Empty, AutoSize = false, Size = card.Size });
        drop.Closed += (_, _) => drop.Dispose();
        drop.Show(owner, new Point(TrayText.Rtl ? 0 : owner.Width - w, owner.Height));   // under the "?", which sits at the far side from the text's start
    }

    /// <summary>A text (or number) box inside a round frame that rings yellow while it has the focus.</summary>
    public static RoundPanel Boxed(Control inner, int width, int height = 36)
    {
        inner.BackColor = Ink3; inner.ForeColor = Paper; inner.Dock = DockStyle.Fill;
        if (inner is TextBox t) t.BorderStyle = BorderStyle.None; else if (inner is NumericUpDown n) { n.BorderStyle = BorderStyle.None; n.Controls[0].Paint += (_, e) => Spin(e.Graphics, n.Controls[0].ClientRectangle); }
        var p = new RoundPanel { Width = width, Height = height, Fill = Ink3, Radius = 11, Padding = new Padding(10, (height - 20) / 2, 10, 0), Margin = new Padding(0, 4, 0, 2) };
        p.Active = () => inner.ContainsFocus; inner.GotFocus += (_, _) => p.Invalidate(); inner.LostFocus += (_, _) => p.Invalidate();
        p.Controls.Add(inner); return p;
    }

    // the up and down arrows of a number box: the system's are light
    private static void Spin(Graphics g, Rectangle r)
    {
        g.Clear(Ink3); int h = r.Height / 2;
        TextRenderer.DrawText(g, "\uE70E", HeadGlyphs, new Rectangle(0, 0, r.Width, h), Paper2, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        TextRenderer.DrawText(g, "\uE70D", HeadGlyphs, new Rectangle(0, h, r.Width, h), Paper2, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }

    // in a right-to-left drop-down Persian text reads from the right edge; Latin text ("1280 px") sits at the same edge but keeps its own order
    private static TextFormatFlags Side(ComboBox c, string text) =>
        c.RightToLeft != RightToLeft.Yes ? TextFormatFlags.Left : text.Any(ch => ch >= '؀' && ch <= 'ۿ') ? TextFormatFlags.Right | TextFormatFlags.RightToLeft : TextFormatFlags.Right;

    /// <summary>A drop-down drawn by hand: the system's draws the chosen row in blue with dark text.</summary>
    public static void Combo(ComboBox c)
    {
        c.DropDownStyle = ComboBoxStyle.DropDownList; c.FlatStyle = FlatStyle.Flat; c.BackColor = Ink3; c.ForeColor = Paper; c.DrawMode = DrawMode.OwnerDrawFixed; c.ItemHeight = 26;
        _ = new ComboSkin(c);
        c.DrawItem += (_, e) =>
        {
            if (e.Index < 0) return;
            bool hot = (e.State & DrawItemState.Selected) != 0 && (e.State & DrawItemState.ComboBoxEdit) == 0;
            using (var face = new Bitmap(1, 1)) { face.SetPixel(0, 0, hot ? Select : Ink3); e.Graphics.InterpolationMode = InterpolationMode.NearestNeighbor; e.Graphics.PixelOffsetMode = PixelOffsetMode.Half; e.Graphics.DrawImage(face, e.Bounds); }   // a picture, not a fill: that one goes through GDI and lets the glass of the window through
            TextRenderer.DrawText(e.Graphics, c.GetItemText(c.Items[e.Index]), c.Font, Rectangle.Inflate(e.Bounds, -6, 0), Paper, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | Side(c, c.GetItemText(c.Items[e.Index]) ?? ""));
        };
    }

    /// <summary>
    /// A details list drawn by hand: small grey headings (the sorted one yellow with an arrow, when <paramref name="sort"/> says which), tall rows without a grid, and the chosen
    /// row in a round field. Icons and the indent of a tree row (the item's image and <see cref="ListViewItem.IndentCount"/>) are drawn here too.
    /// </summary>
    public static void List(ListView lv, Func<(int Column, bool Ascending)?>? sort = null, Action<int>? clicked = null, int flex = -1)
    {
        lv.OwnerDraw = true; lv.BackColor = Ink; lv.ForeColor = Paper; lv.BorderStyle = BorderStyle.None; lv.FullRowSelect = true; lv.HeaderStyle = ColumnHeaderStyle.Clickable;   // a non-clickable header was painted by the system, white, and skipped DrawColumnHeader
        Tall(lv, 30); _ = new BareEnd(lv);
        lv.ColumnClick += (_, e) => clicked?.Invoke(e.Column);
        // one column (the last, unless told) takes what the others leave, so no bare (white) stretch of the system's header shows after it. One routine, guarded:
        // setting a width raises the width event, and the old two-way handlers fed each other, so the columns kept growing and shrinking while the window was dragged.
        bool busy = false;
        void Fill()
        {
            if (busy || lv.Columns.Count < 2 || !lv.IsHandleCreated) return;
            int at = flex < 0 ? lv.Columns.Count - 1 : flex, others = 0; for (int i = 0; i < lv.Columns.Count; i++) if (i != at) others += lv.Columns[i].Width;
            int want = Math.Max(80, lv.ClientSize.Width - others);
            if (want == lv.Columns[at].Width) return;
            busy = true; try { lv.Columns[at].Width = want; } finally { busy = false; }
            Settle(lv, at, on => busy = on);
        }
        typeof(Control).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.SetValue(lv, true);
        lv.ClientSizeChanged += (_, _) => Fill(); lv.HandleCreated += (_, _) => Fill(); lv.ColumnWidthChanged += (_, e) => { if (e.ColumnIndex != (flex < 0 ? lv.Columns.Count - 1 : flex)) Fill(); };
        HeaderSkin.Attach(lv, sort);
        lv.DrawColumnHeader += (_, _) => { };   // HeaderSkin paints it
        lv.DrawItem += (_, _) => { };
        lv.DrawSubItem += (_, e) =>
        {
            var g = e.Graphics; var item = e.Item!; Row(g, item, e.Bounds);
            var r = e.Bounds; r.Inflate(-8, 0);
            if (e.ColumnIndex == 0)
            {
                int indent = item.IndentCount * 18; r.X += indent; r.Width -= indent;
                if (lv.SmallImageList is { } il && item.ImageIndex >= 0 && item.ImageIndex < il.Images.Count) { g.DrawImage(il.Images[item.ImageIndex], r.X, e.Bounds.Top + (e.Bounds.Height - il.ImageSize.Height) / 2, il.ImageSize.Width, il.ImageSize.Height); r.X += il.ImageSize.Width + 6; r.Width -= il.ImageSize.Width + 6; }
            }
            var align = lv.Columns[e.ColumnIndex].TextAlign == HorizontalAlignment.Right ? TextFormatFlags.Right : TextFormatFlags.Left;
            Color fore = item.ForeColor == SystemColors.WindowText || item.ForeColor.IsEmpty ? Paper : item.ForeColor;
            TextRenderer.DrawText(g, e.SubItem!.Text, lv.Font, r, e.ColumnIndex > 0 && fore == Paper ? Paper2 : fore, align | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        };
    }

    // a list works out its sideways bar before its columns have followed a new size (or made room for the other bar), and keeps it until a width changes once more
    private static void Settle(ListView lv, int at, Action<bool>? busy = null) => lv.BeginInvoke(() =>
    {
        if (!lv.IsHandleCreated || at >= lv.Columns.Count) return;
        int now = lv.Columns[at].Width; busy?.Invoke(true); try { lv.Columns[at].Width = now - 1; lv.Columns[at].Width = now; } finally { busy?.Invoke(false); }
    });

    /// <summary>The window's own ground under a control, filled by GDI: GDI+ marks its pixels opaque, and they stood as boxes on the glass of <see cref="Popup"/>.</summary>
    internal static void Bare(Graphics g, Rectangle r, Color ground)
    {
        nint dc = g.GetHdc(), brush = CreateSolidBrush(ColorTranslator.ToWin32(ground)); var at = new Box { Left = r.Left, Top = r.Top, Right = r.Right, Bottom = r.Bottom };
        try { _ = FillRect(dc, ref at, brush); } finally { DeleteObject(brush); g.ReleaseHdc(dc); }
    }
    private struct Box { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern int FillRect(nint dc, ref Box at, nint brush);
    [DllImport("gdi32.dll")] private static extern nint CreateSolidBrush(int color);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint thing);

    /// <summary>
    /// A list of things done or found, two lines a row as in the quick search: the first column's text (with the item's icon), the second column's under it in the item's own
    /// colour, and the third's and fourth's at the other end. The columns stay, unseen, for screen readers.
    /// </summary>
    public static void Cards(ListView lv)
    {
        lv.OwnerDraw = true; lv.BackColor = Ink; lv.ForeColor = Paper; lv.BorderStyle = BorderStyle.None; lv.FullRowSelect = true; lv.HeaderStyle = ColumnHeaderStyle.None; Tall(lv, 52); _ = new BareEnd(lv);
        typeof(Control).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.SetValue(lv, true);
        void Fill()
        {
            if (!lv.IsHandleCreated || lv.Columns.Count == 0) return;
            for (int i = 1; i < lv.Columns.Count; i++) if (lv.Columns[i].Width != 0) lv.Columns[i].Width = 0;
            if (lv.Columns[0].Width == lv.ClientSize.Width) return;
            lv.Columns[0].Width = lv.ClientSize.Width; Settle(lv, 0);
        }
        lv.ClientSizeChanged += (_, _) => Fill(); lv.HandleCreated += (_, _) => Fill();
        lv.DrawItem += (_, _) => { };
        lv.DrawSubItem += (_, e) =>
        {
            if (e.ColumnIndex != 0) return;
            var g = e.Graphics; var item = e.Item!; var b = item.Bounds; bool rtl = TrayText.Rtl; int U(int px) => lv.LogicalToDeviceUnits(px); Row(g, item, b);
            Rectangle M(int x, int y, int w) => new(rtl ? b.Right - x - w : b.X + x, b.Y + U(y), Math.Max(1, w), U(20));
            void Text(string s, Font f, Rectangle r, Color c, bool far = false) { bool right = rtl != far; TextRenderer.DrawText(g, s, f, r, c, OneLine | (right ? TextFormatFlags.Right : TextFormatFlags.Left) | (Speaks(s) ? TextFormatFlags.RightToLeft : 0)); }
            string Sub(int i) => item.SubItems.Count > i ? item.SubItems[i].Text : "";
            g.SmoothingMode = SmoothingMode.AntiAlias; using (var tile = RoundRect(M(U(11), 0, U(34)) with { Y = b.Y + (b.Height - U(34)) / 2, Height = U(34) }, U(9))) using (var fill = new SolidBrush(item.Selected ? Ink4 : Ink3)) g.FillPath(fill, tile); g.SmoothingMode = SmoothingMode.Default;
            if (lv.SmallImageList is { } il && item.ImageIndex >= 0 && item.ImageIndex < il.Images.Count) g.DrawImage(il.Images[item.ImageIndex], M(U(20), 0, il.ImageSize.Width).X, b.Y + (b.Height - il.ImageSize.Height) / 2, il.ImageSize.Width, il.ImageSize.Height);
            int lead = U(54), end = b.Width - U(18), far = Math.Max(TextRenderer.MeasureText(Sub(2), Small).Width, TextRenderer.MeasureText(Sub(3), Small).Width);
            if (far > 0) { end -= far; Text(Sub(2), Small, M(end, 6, far), Paper2, true); Text(Sub(3), Small, M(end, 27, far), Paper2, true); end -= U(12); }
            Text(item.Text, lv.Font, M(lead, Sub(1).Length > 0 ? 6 : 16, end - lead), Paper); Text(Sub(1), Small, M(lead, 27, end - lead), item.ForeColor == SystemColors.WindowText || item.ForeColor.IsEmpty ? Paper2 : item.ForeColor);
        };
    }

    // a sentence that starts in Persian is laid out from the right, also when a number comes first
    private static bool Speaks(string s) { char c = s.FirstOrDefault(char.IsLetter); return c is >= '\u0600' and <= '\u06FF'; }

    /// <summary>The kind of each file as Windows shows it, for <see cref="Cards"/>: its place in the list's icons.</summary>
    public static int FileIcon(ListView lv, string path)
    {
        var all = lv.SmallImageList!.Images; string ext = Path.GetExtension(path); bool own = ext.Equals(".exe", StringComparison.OrdinalIgnoreCase); string key = own ? path : ext;
        if (!all.ContainsKey(key) && FileSearch.SearchForm.ShellIcon(path, ext, false, own) is { } icon) AddIcon(lv.SmallImageList, key, icon);
        return all.IndexOfKey(key);
    }

    // the dark theme, which a list needs for its scroll bar, also rules lines between the columns down the empty part below the last row: they are painted over
    private sealed class BareEnd : NativeWindow
    {
        private readonly ListView _lv;
        public BareEnd(ListView lv) { _lv = lv; if (lv.IsHandleCreated) AssignHandle(lv.Handle); lv.HandleCreated += (_, _) => AssignHandle(lv.Handle); lv.HandleDestroyed += (_, _) => ReleaseHandle(); }
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m); if (m.Msg != 0xF /* WM_PAINT */) return;
            int top = HeaderSkin.RowsEnd(_lv); if (top >= _lv.ClientSize.Height) return;
            using var g = Graphics.FromHwnd(Handle); using var b = new SolidBrush(Ink); g.FillRectangle(b, 0, top, _lv.ClientSize.Width, _lv.ClientSize.Height - top);
        }
    }

    // the height of a list's rows is that of its small pictures: the icons' own list is made that tall, and each icon stands in the middle of its picture (AddIcon)
    private static void Tall(ListView lv, int height) => (lv.SmallImageList ??= new ImageList { ColorDepth = ColorDepth.Depth32Bit }).ImageSize = new Size(lv.LogicalToDeviceUnits(16), lv.LogicalToDeviceUnits(height));

    public static void AddIcon(ImageList list, string key, Bitmap icon)
    {
        using (icon) using (var tall = new Bitmap(list.ImageSize.Width, list.ImageSize.Height))
        {
            using (var g = Graphics.FromImage(tall)) g.DrawImage(icon, 0, (tall.Height - tall.Width) / 2, tall.Width, tall.Width);
            _ = list.Handle; list.Images.Add(key, tall);   // with its handle made the list copies the picture at once, rather than keeping one that is gone
        }
    }

    // one cell's part of its row: the field of the chosen row is one shape across all cells
    private static void Row(Graphics g, ListViewItem item, Rectangle cell)
    {
        using (var b = new SolidBrush(Ink)) g.FillRectangle(b, cell);
        if (!item.Selected) return;
        var all = item.Bounds; var old = g.Clip; g.SetClip(cell, CombineMode.Intersect); g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var path = RoundRect(new Rectangle(all.X + 5, all.Y + 1, Math.Max(20, all.Width - 11), all.Height - 3), 10)) using (var b = new SolidBrush(Select)) g.FillPath(b, path);
        g.SmoothingMode = SmoothingMode.Default; g.Clip = old;
    }

    /// <summary>Paints over the system's flat drop-down after it has drawn itself: a border all round (it had none at the arrow side) and an arrow button in the theme's greys.</summary>
    /// <summary>
    /// The list's header painted here, whole (columns, the stretch after the last one, the line under it): the list view's own owner-draw call for the header
    /// came only for virtual lists, and the others showed the system's white header.
    /// </summary>
    private sealed class HeaderSkin : NativeWindow
    {
        private readonly ListView _lv; private readonly Func<(int Column, bool Ascending)?>? _sort; private static readonly Font Head = Theme.Reg(9f);
        private HeaderSkin(ListView lv, nint header, Func<(int Column, bool Ascending)?>? sort)
        {
            _lv = lv; _sort = sort; AssignHandle(header);
            lv.ColumnClick += (_, _) => { try { lv.BeginInvoke(() => InvalidateRect(Handle, 0, true)); } catch (InvalidOperationException) { } };
            lv.HandleDestroyed += (_, _) => ReleaseHandle();
        }
        public static void Attach(ListView lv, Func<(int Column, bool Ascending)?>? sort)
        {
            void Go() { nint h = SendMessage(lv.Handle, 0x101F /* LVM_GETHEADER */, 0, 0); if (h != 0) _ = new HeaderSkin(lv, h, sort); }
            lv.HandleCreated += (_, _) => Go(); if (lv.IsHandleCreated) Go();
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x14 /* WM_ERASEBKGND */) { m.Result = 1; return; }
            if (m.Msg == 0xF /* WM_PAINT */) { Paint(); ValidateRect(Handle, 0); m.Result = 0; return; }
            base.WndProc(ref m);
        }
        private void Paint()
        {
            GetClientRect(Handle, out var rc); if (rc.Right < 2 || rc.Bottom < 2) return;
            using var bmp = new Bitmap(rc.Right, rc.Bottom);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Ink);
                using (var p = new Pen(Theme.Line)) g.DrawLine(p, 0, rc.Bottom - 1, rc.Right, rc.Bottom - 1);
                var s = _sort?.Invoke();
                for (int i = 0; i < _lv.Columns.Count; i++)
                {
                    var r = new Rc(); if (SendMessage(Handle, 0x1207 /* HDM_GETITEMRECT */, i, ref r) == 0) continue;
                    var col = _lv.Columns[i]; bool on = s is { } x && x.Column == i;
                    string text = col.Text + (on ? (s!.Value.Ascending ? "  ▲" : "  ▼") : "");
                    TextRenderer.DrawText(g, text, Head, Rectangle.Inflate(Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom - 2), -8, 0), on ? Yellow : Paper2,
                        (col.TextAlign == HorizontalAlignment.Right ? TextFormatFlags.Right : TextFormatFlags.Left) | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                }
            }
            using var wg = Graphics.FromHwnd(Handle); wg.DrawImageUnscaled(bmp, 0, 0);
        }
        /// <summary>Where a list's last row ends, or its header while it has none.</summary>
        public static int RowsEnd(ListView lv)
        {
            int count = lv.VirtualMode ? lv.VirtualListSize : lv.Items.Count; var r = new Rc();
            if (count > 0) return SendMessage(lv.Handle, 0x100E /* LVM_GETITEMRECT */, count - 1, ref r) == 0 ? int.MaxValue : r.Bottom;
            nint head = lv.HeaderStyle == ColumnHeaderStyle.None ? 0 : SendMessage(lv.Handle, 0x101F /* LVM_GETHEADER */, 0, 0);
            return head != 0 && SendMessage(head, 0x1207 /* HDM_GETITEMRECT */, 0, ref r) != 0 ? r.Bottom : 0;
        }

        [StructLayout(LayoutKind.Sequential)] private struct Rc { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")] private static extern nint SendMessage(nint w, int msg, nint wp, nint lp);
        [DllImport("user32.dll")] private static extern nint SendMessage(nint w, int msg, nint wp, ref Rc lp);
        [DllImport("user32.dll")] private static extern bool GetClientRect(nint w, out Rc r);
        [DllImport("user32.dll")] private static extern bool ValidateRect(nint w, nint r);
        [DllImport("user32.dll")] private static extern bool InvalidateRect(nint w, nint r, bool erase);
    }

    private sealed class ComboSkin : NativeWindow
    {
        private readonly ComboBox _c;
        public ComboSkin(ComboBox c)
        {
            _c = c; c.HandleCreated += (_, _) => AssignHandle(c.Handle); c.HandleDestroyed += (_, _) => ReleaseHandle();
            if (c.IsHandleCreated) AssignHandle(c.Handle);
            c.GotFocus += (_, _) => c.Invalidate(); c.LostFocus += (_, _) => c.Invalidate(); c.DropDown += (_, _) => c.Invalidate(); c.DropDownClosed += (_, _) => c.Invalidate();
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0xF /* WM_PAINT */ && _c.DropDownStyle == ComboBoxStyle.DropDownList) { Draw(); m.Result = 0; return; }
            base.WndProc(ref m);
        }
        // the whole control drawn here: the system's flat one has a white arrow button and no border at that side
        private void Draw()
        {
            nint hdc = BeginPaint(_c.Handle, out var ps);
            try
            {
                var info = new ComboInfo { Size = Marshal.SizeOf<ComboInfo>() }; GetComboBoxInfo(_c.Handle, ref info);
                using var g = Graphics.FromHdc(hdc); g.SmoothingMode = SmoothingMode.AntiAlias; var all = new Rectangle(0, 0, _c.Width, _c.Height);
                g.Clear(_c.Parent?.BackColor ?? Ink);   // the corners outside the rounded face take the window's colour
                var b = Rectangle.FromLTRB(info.Button.Left, info.Button.Top, info.Button.Right, info.Button.Bottom);
                if (b.Width < 4) b = _c.RightToLeft == RightToLeft.Yes ? new Rectangle(0, 0, 28, _c.Height) : new Rectangle(_c.Width - 28, 0, 28, _c.Height);
                using var face = RoundRect(new Rectangle(0, 0, _c.Width - 1, _c.Height - 1), 11);
                using (var fill = new SolidBrush(_c.Enabled ? Ink3 : Ink)) g.FillPath(fill, face);
                int cx = b.X + b.Width / 2, cy = b.Y + b.Height / 2;
                using (var chev = new Pen(_c.Enabled ? Paper2 : Paper3, 1.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round }) g.DrawLines(chev, [new Point(cx - 4, cy - 2), new Point(cx, cy + 2), new Point(cx + 4, cy - 2)]);
                bool rtl = _c.RightToLeft == RightToLeft.Yes; var text = rtl ? Rectangle.FromLTRB(b.Right + 2, 0, _c.Width - 6, _c.Height) : Rectangle.FromLTRB(6, 0, b.Left - 2, _c.Height);
                TextRenderer.DrawText(g, _c.Text, _c.Font, text, _c.Enabled ? Paper : Paper3, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | Side(_c, _c.Text));
                using var edge = new Pen(_c.Focused || _c.DroppedDown ? Yellow : Rule);
                g.DrawPath(edge, face);
            }
            finally { EndPaint(_c.Handle, ref ps); }
        }
        [StructLayout(LayoutKind.Sequential)] private struct Ps { public nint Dc; public bool Erase; public Rc Paint; public bool Restore, Update; [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)] public byte[] Reserved; }
        [DllImport("user32.dll")] private static extern nint BeginPaint(nint window, out Ps ps);
        [DllImport("user32.dll")] private static extern bool EndPaint(nint window, ref Ps ps);
        [StructLayout(LayoutKind.Sequential)] private struct Rc { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] private struct ComboInfo { public int Size; public Rc Item, Button; public int State; public nint Combo, Edit, List; }
        [DllImport("user32.dll")] private static extern bool GetComboBoxInfo(nint window, ref ComboInfo info);
    }

    /// <summary>The scroll bars dark too (Windows' own dark theme for them).</summary>
    public static void DarkScroll(Control c) => c.HandleCreated += (_, _) => SetWindowTheme(c.Handle, "DarkMode_Explorer", null);

    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] private static extern int SetWindowTheme(nint window, string app, string? id);
}
