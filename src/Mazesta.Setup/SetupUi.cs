using System.Drawing.Drawing2D; using System.Drawing.Text; using System.Runtime.InteropServices;
namespace System.Runtime.CompilerServices { internal static class IsExternalInit; }   // .NET Framework has no such type; the record needs it
namespace Mazesta.Setup
{

/// <summary>The app's own colours (skin.css and app.css) in its two themes; the one picked on the first page is the installer's look and then the app's.</summary>
internal sealed record Look(Color Ink, Color Ink2, Color Ink3, Color Ink4, Color Well, Color Rule, Color Paper, Color Paper2, Color Paper3, Color Accent, Color Fail)
{
    public static readonly Color Yellow = Hex(0xFDD400), OnYellow = Hex(0x191815);
    private static readonly Look Dark = new(Hex(0x141413), Hex(0x1D1D1B), Hex(0x282825), Hex(0x373733), Hex(0x10100F), Hex(0x45453F), Hex(0xF2F0E9), Hex(0xC0BDB3), Hex(0x969388), Yellow, Hex(0xFF8D80)),
        Cream = new(Hex(0xD8D6CC), Hex(0xF1EFE6), Hex(0xE6E3D8), Hex(0xD3D0C4), Hex(0xF6F4EC), Hex(0xB5B1A2), Hex(0x1C2024), Hex(0x3B4046), Hex(0x595E63), Hex(0x765000), Hex(0xB3361A));
    public static bool Light;
    public static Look Now => Of(Light);
    public static Look Of(bool light) => light ? Cream : Dark;
    private static Color Hex(int rgb) => Color.FromArgb(0xFF, rgb >> 16 & 0xFF, rgb >> 8 & 0xFF, rgb & 0xFF);
}

/// <summary>The pieces of the window: the app's font, round keys, cards, switch and ruler-tick progress.</summary>
internal static class Ui
{
    private static readonly PrivateFontCollection s_fonts = new();
    private static readonly List<IntPtr> s_kept = [];   // the collection reads the font from this memory for as long as it lives
    static Ui()
    {
        foreach (var name in new[] { "Vazirmatn-Regular.ttf", "Vazirmatn-Bold.ttf" })
        {
            using var s = typeof(Ui).Assembly.GetManifestResourceStream(name); if (s is null) continue;
            var bytes = new byte[s.Length]; int at = 0; while (at < bytes.Length && s.Read(bytes, at, bytes.Length - at) is > 0 and var n) at += n;
            var mem = Marshal.AllocCoTaskMem(bytes.Length); Marshal.Copy(bytes, 0, mem, bytes.Length); s_kept.Add(mem);
            s_fonts.AddMemoryFont(mem, bytes.Length); uint one = 0; AddFontMemResourceEx(mem, (uint)bytes.Length, IntPtr.Zero, ref one);   // the labels and boxes are drawn by GDI, which does not see the collection
        }
    }
    /// <summary>The screen's scale. Every size and font is multiplied by it here; WinForms' own scaling is off, as it only scaled what was in the window at first.</summary>
    public static float K = 1;
    public static int Px(float v) => (int)Math.Round(v * K);
    public static Font Font(float size, bool bold = false)
    {
        var style = bold ? FontStyle.Bold : FontStyle.Regular; float px = size * 96 / 72 * K;
        return s_fonts.Families.Length > 0 ? new Font(s_fonts.Families[0], px, style, GraphicsUnit.Pixel) : new Font("Segoe UI", px, style, GraphicsUnit.Pixel);
    }
    /// <summary>Mazesta's own mark (the icon taken from the exe comes only small, and .NET Framework cannot turn its PNG frames into a picture).</summary>
    public static Image Logo() { using var s = typeof(Ui).Assembly.GetManifestResourceStream("mazesta-logo.png"); using var i = Image.FromStream(s!); return new Bitmap(i); }

    public static GraphicsPath Round(RectangleF r, float radius)
    {
        float d = Math.Max(1, Math.Min(radius * 2, Math.Min(r.Width, r.Height))); var p = new GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90); p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90); p.CloseFigure(); return p;
    }
    public static void Fill(Graphics g, RectangleF r, float radius, Color color) { using var p = Round(r, radius); using var b = new SolidBrush(color); g.FillPath(b, p); }
    public static void Edge(Graphics g, RectangleF r, float radius, Color color, float width) { r.Inflate(-width / 2, -width / 2); using var p = Round(r, radius); using var pen = new Pen(color, width); g.DrawPath(pen, p); }
    public static void Clear(Control c, Graphics g) { g.Clear(c.Parent?.BackColor ?? Look.Now.Ink); g.SmoothingMode = SmoothingMode.AntiAlias; }

    /// <summary>The window's own title bar in the look's colour (Windows 11; the older ones only take dark or light).</summary>
    public static void TitleBar(Form form)
    {
        if (!form.IsHandleCreated) return;
        int dark = Look.Light ? 0 : 1, ink = ColorTranslator.ToWin32(Look.Now.Ink), text = ColorTranslator.ToWin32(Look.Now.Paper);
        _ = DwmSetWindowAttribute(form.Handle, 20, ref dark, 4); _ = DwmSetWindowAttribute(form.Handle, 35, ref ink, 4); _ = DwmSetWindowAttribute(form.Handle, 36, ref text, 4);
    }
    /// <summary>A text box's scroll bar in the look (Windows draws it light otherwise).</summary>
    public static void ScrollBar(Control box) => box.HandleCreated += (_, _) => _ = SetWindowTheme(box.Handle, Look.Light ? "Explorer" : "DarkMode_Explorer", null);
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] private static extern int SetWindowTheme(IntPtr hwnd, string app, string? id);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    [DllImport("gdi32.dll")] private static extern IntPtr AddFontMemResourceEx(IntPtr font, uint size, IntPtr reserved, ref uint count);
}

/// <summary>A round key: yellow for the step ahead, quiet for the others.</summary>
internal sealed class Key : Button
{
    private readonly bool _primary; private bool _over;
    public Key(string text, bool primary, EventHandler click)
    {
        _primary = primary; Text = text; Font = Ui.Font(10f, true); Cursor = Cursors.Hand; Margin = new Padding(Ui.Px(8), 0, 0, 0); AutoSize = true; Click += click;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }
    public override Size GetPreferredSize(Size proposed) { float k = Ui.K; return new(Math.Max((int)(112 * k), TextRenderer.MeasureText(Text, Font).Width + (int)(38 * k)), (int)(40 * k)); }
    protected override void OnMouseEnter(EventArgs e) { _over = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _over = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var c = Look.Now; var g = e.Graphics; Ui.Clear(this, g); var r = new RectangleF(1, 1, Width - 2, Height - 2);
        var fill = !Enabled ? c.Ink3 : _primary ? _over ? Color.FromArgb(0xFF, 0xE1, 0x4D) : Look.Yellow : _over ? c.Ink4 : c.Ink3;
        Ui.Fill(g, r, Height / 2f, fill); if (!_primary || !Enabled) Ui.Edge(g, r, Height / 2f, c.Rule, 1);
        if (Focused && ShowFocusCues) Ui.Edge(g, r, Height / 2f, _primary ? c.Paper : c.Accent, 2);
        TextRenderer.DrawText(g, Text, Font, ClientRectangle, !Enabled ? c.Paper3 : _primary ? Look.OnYellow : c.Paper, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | (RightToLeft == RightToLeft.Yes ? TextFormatFlags.RightToLeft : 0));
    }
}

/// <summary>The app's switch with its words beside it; a check box for the keyboard and a screen reader.</summary>
internal sealed class Switch : CheckBox
{
    public Switch(string text, bool on, Action<bool> changed)
    {
        Text = text; Checked = on; Font = Ui.Font(10f); Cursor = Cursors.Hand; AutoSize = false; Dock = DockStyle.Top; CheckedChanged += (_, _) => changed(Checked);
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var c = Look.Now; var g = e.Graphics; Ui.Clear(this, g); float k = Ui.K, w = 42 * k, h = 24 * k, d = 18 * k, y = (Height - h) / 2; bool rtl = RightToLeft == RightToLeft.Yes; float x = rtl ? Width - w - 2 : 2;
        Ui.Fill(g, new RectangleF(x, y, w, h), h / 2, Checked ? Look.Yellow : c.Ink4);
        using (var dot = new SolidBrush(Checked ? Look.OnYellow : Color.White)) g.FillEllipse(dot, Checked != rtl ? x + w - d - 3 * k : x + 3 * k, y + 3 * k, d, d);
        if (Focused && ShowFocusCues) Ui.Edge(g, new RectangleF(x - 1, y - 1, w + 2, h + 2), h / 2 + 1, c.Accent, 2);
        int gap = (int)(w + 14 * k); var room = rtl ? new Rectangle(0, 0, Width - gap, Height) : new Rectangle(gap, 0, Width - gap, Height);
        TextRenderer.DrawText(g, Text, Font, room, c.Paper, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | (rtl ? TextFormatFlags.Right | TextFormatFlags.RightToLeft : TextFormatFlags.Left));
    }
}

/// <summary>One of two or more choices as a tile: the app's language, or its theme with a small picture of the app in it.</summary>
internal sealed class Tile : RadioButton
{
    private readonly bool? _light; private bool _over;
    public Tile(string text, bool on, bool? light, Action picked)
    {
        Text = text; Checked = on; _light = light; Font = Ui.Font(11.5f, true); Cursor = Cursors.Hand; AutoSize = false; Dock = DockStyle.Fill; Margin = new Padding(Ui.Px(6)); CheckedChanged += (_, _) => { Invalidate(); if (Checked) picked(); };
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }
    protected override void OnMouseEnter(EventArgs e) { _over = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _over = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var c = Look.Now; var g = e.Graphics; Ui.Clear(this, g); float k = Ui.K, radius = 16 * k; var r = new RectangleF(1, 1, Width - 2, Height - 2); bool rtl = RightToLeft == RightToLeft.Yes;
        Ui.Fill(g, r, radius, _over || Checked ? c.Ink4 : c.Ink3); Ui.Edge(g, r, radius, Checked ? c.Accent : c.Rule, Checked ? 2 * k : 1);
        if (Focused && ShowFocusCues) Ui.Edge(g, RectangleF.Inflate(r, -4 * k, -4 * k), radius - 4 * k, c.Paper3, 1);
        float words = 52 * k, d = 20 * k, pad = 18 * k, top = Height - words; float mx = rtl ? Width - pad - d : pad;
        if (_light is { } light) Picture(g, Look.Of(light), new RectangleF(12 * k, 12 * k, Width - 24 * k, top - 12 * k), k, rtl);
        var mark = new RectangleF(mx, top + (words - d) / 2, d, d);
        if (Checked)
        {
            using (var b = new SolidBrush(Look.Yellow)) g.FillEllipse(b, mark);
            using var pen = new Pen(Look.OnYellow, 2 * k) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            g.DrawLines(pen, [new PointF(mark.X + d * .28f, mark.Y + d * .52f), new PointF(mark.X + d * .44f, mark.Y + d * .68f), new PointF(mark.X + d * .74f, mark.Y + d * .34f)]);
        }
        else { using var pen = new Pen(c.Paper3, 1.5f * k); g.DrawEllipse(pen, mark); }
        int gap = (int)(pad + d + 12 * k); var room = new Rectangle(rtl ? 0 : gap, (int)top, Width - gap, (int)words);
        TextRenderer.DrawText(g, Text, Font, room, c.Paper, TextFormatFlags.VerticalCenter | (rtl ? TextFormatFlags.Right | TextFormatFlags.RightToLeft : TextFormatFlags.Left));
    }

    /// <summary>The app as it looks in that theme, in small: its side menu, three cards with their meters and the yellow key.</summary>
    private static void Picture(Graphics g, Look c, RectangleF r, float k, bool rtl)
    {
        Ui.Fill(g, r, 10 * k, c.Ink); Ui.Edge(g, r, 10 * k, c.Rule, 1);
        // The app's menu is on the right in both languages.
        float side = r.Width * .22f, p = 8 * k; var menu = new RectangleF(r.Right - side - p, r.Y + p, side, r.Height - 2 * p); Ui.Fill(g, menu, 7 * k, c.Ink2);
        for (int i = 0; i < 4; i++) Ui.Fill(g, new RectangleF(menu.X + p, menu.Y + p + i * 11 * k, menu.Width - 2 * p, 5 * k), 2.5f * k, i == 0 ? Look.Yellow : c.Ink4);
        float w = (r.Width - side - 5 * p) / 3, h = r.Height - 2 * p;
        for (int i = 0; i < 3; i++)
        {
            var card = new RectangleF(r.X + p + i * (w + p), r.Y + p, w, h); Ui.Fill(g, card, 7 * k, c.Ink2);
            Ui.Fill(g, new RectangleF(card.X + p, card.Y + p, w * .4f, 5 * k), 2.5f * k, c.Paper3); Ui.Fill(g, new RectangleF(card.X + p, card.Y + p + 11 * k, w * .55f, 9 * k), 3 * k, c.Paper);
            Ticks.Draw(g, new RectangleF(card.X + p, card.Bottom - p - 9 * k, w - 2 * p, 9 * k), .35f + i * .2f, k * .7f, rtl, c);
        }
    }
}

/// <summary>The app's progress: ruler ticks, filled from the reading edge.</summary>
internal sealed class Ticks : Control
{
    private int _percent;
    public Ticks() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); Dock = DockStyle.Top; TabStop = false; AccessibleRole = AccessibleRole.ProgressBar; }
    public int Percent { set { _percent = Math.Max(0, Math.Min(100, value)); AccessibleDescription = _percent + "%"; Invalidate(); } }
    protected override void OnPaint(PaintEventArgs e) { e.Graphics.Clear(Parent?.BackColor ?? Look.Now.Ink); Draw(e.Graphics, ClientRectangle, _percent / 100f, Ui.K, RightToLeft == RightToLeft.Yes, Look.Now); }
    public static void Draw(Graphics g, RectangleF r, float share, float k, bool rtl, Look c)
    {
        using var on = new SolidBrush(c.Accent); using var off = new SolidBrush(c.Rule); int n = Math.Max(1, (int)(r.Width / (6 * k)));
        for (int i = 0; i < n; i++) g.FillRectangle(i < share * n ? on : off, rtl ? r.Right - i * 6 * k - 2 * k : r.X + i * 6 * k, r.Y, 2 * k, r.Height);
    }
}

/// <summary>A panel of the app: round, a step lighter than the window.</summary>
internal sealed class Card : Panel
{
    public Card() { DoubleBuffered = true; ResizeRedraw = true; BackColor = Look.Now.Ink2; Dock = DockStyle.Fill; }
    protected override void OnPaintBackground(PaintEventArgs e) { Ui.Clear(this, e.Graphics); Ui.Fill(e.Graphics, new RectangleF(0, 0, Width - 1, Height - 1), 20 * Ui.K, BackColor); }
}
}
