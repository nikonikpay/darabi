using System.Diagnostics; using System.Drawing.Drawing2D; using System.Runtime.InteropServices; using Mazesta.Core.Tray;
namespace Mazesta.Tray.Radial;

/// <summary>One option of the round menu: its sign, its short name, and what it does; <paramref name="Menu"/> gives a tray submenu to open in place instead,
/// <paramref name="Row"/> a second row of options outside it, and <paramref name="Next"/> another wheel in place of this one.</summary>
internal sealed record WheelItem(string Glyph, string Title, Action? Run = null, Func<ToolStripDropDown>? Menu = null, IReadOnlyList<WheelItem>? Row = null, Func<IReadOnlyList<WheelItem>>? Next = null, bool Barred = false);

/// <summary>
/// The round menu around the pointer: hold the shortcut, move toward an option, let go. A tap leaves it open for a click, or the arrow keys and Enter; the middle, Esc or a
/// click elsewhere closes it. The options are rounded keys of dark glass (what is behind, blurred once as it opens) with nothing between them; the chosen one is yellow, and the ticks around the middle light toward it. Drawn once per change on a layered window (its corners are clear and clicks there go through); it looks at the pointer and the key only while it is open.
/// </summary>
internal sealed class WheelForm : Form
{
    private const int Outer = 200, Inner = 88, Centre = 78, Labels = 146, Side = 420, Far = 296, FarLabels = 252, FarSide = 612;   // logical pixels
    private static readonly Color Text1 = Theme.Paper, Text2 = Theme.Paper2, Yellow = Theme.Yellow;
    private IReadOnlyList<WheelItem> _items = []; private readonly System.Windows.Forms.Timer _look = new() { Interval = 15 }; private readonly Stopwatch _held = new();
    private float _k = 1; private int? _on, _far; private int _key; private bool _open, _menu, _front; private ToolStripDropDown? _menuNow; private Point _last; private (string Text, string? Time) _temps; private Bitmap? _glass, _rim;

    public WheelForm()
    {
        AccessibleRole = AccessibleRole.MenuPopup;
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true; StartPosition = FormStartPosition.Manual; AutoScaleMode = AutoScaleMode.None;
        _look.Tick += (_, _) => Look();
    }

    protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x80000 | 0x80 /* LAYERED, TOOLWINDOW */; return p; } }

    /// <param name="key">The shortcut's key, watched until it is let go; 0 when the menu was opened from a button and waits for a click.</param>
    public void Open(IReadOnlyList<WheelItem> items, int key, (string, string?) temps)
    {
        if (_open) { Shut(); return; }
        _items = items; Text = AccessibleName = TrayText.Wheel; _open = true; _menu = _front = false; _on = _far = null; _key = key; _temps = temps;
        var at = Cursor.Position; _k = GetDpiForMonitor(MonitorFromPoint(at, 2), 0, out uint dpi, out _) == 0 ? dpi / 96f : 1;
        var s = Screen.FromPoint(at).WorkingArea; int side = (int)((items.Any(i => i.Row is not null) ? FarSide : Side) * _k); var spot = new Rectangle(Math.Clamp(at.X - side / 2, s.Left, Math.Max(s.Left, s.Right - side)), Math.Clamp(at.Y - side / 2, s.Top, Math.Max(s.Top, s.Bottom - side)), side, side);
        Glass(spot); Bounds = spot; Draw(); Show(); Bounds = spot; Draw();   // shown on another monitor Windows may have resized it for that one's scale
        // beside an edge the wheel cannot be around the pointer, so the pointer goes to its middle: every option stays the same move away
        var middle = new Point(spot.X + side / 2, spot.Y + side / 2); if (middle != at) Cursor.Position = middle;
        _last = Cursor.Position; Popup.Front(this); TopMost = true; _held.Restart(); _look.Start();
    }

    /// <summary>The temperatures read after the menu opened.</summary>
    public void Temps((string, string?) temps) { if (_open && !_menu) { _temps = temps; Draw(); } }

    private void Look()
    {
        // Another window came forward: close. Not the Deactivate event: on the way to the front Windows can take the focus back for a moment, and the menu closed unseen.
        if (GetForegroundWindow() == Handle) _front = true; else if (_front || (_key == 0 && _held.ElapsedMilliseconds > 1000)) { Shut(); return; }
        var p = Cursor.Position;
        if (p != _last) { _last = p; At(p.X - Left - Width / 2.0, p.Y - Top - Height / 2.0); }
        if (_key == 0 || (GetAsyncKeyState(_key) & 0x8000) != 0) return;
        _key = 0;
        switch (Wheel.LetGo(_on, _held.ElapsedMilliseconds)) { case WheelEnd.Run: Run(); break; case WheelEnd.Close: Shut(); break; }
    }

    // the open second row first: it reaches over the options beside its own
    private void At(double x, double y)
    {
        int n = _items.Count; int? In(int? i) => i is { } p && _items[p].Row is { } row ? Wheel.ArcAt(x, y, Outer * _k, p, n, row.Count) : null;
        if (In(_on) is { } far) { Choose(_on, far); return; }
        int? on = Wheel.At(x, y, Inner * _k, n); Choose(on, In(on));
    }

    private WheelItem? Chosen => _on is not { } i ? null : _far is { } j ? _items[i].Row![j] : _items[i];
    private void Choose(int? option, int? far = null) { if (option == _on && far == _far) return; _on = option; _far = far; Draw(); if (Chosen is { } c) { AccessibleDescription = c.Title; AccessibilityNotifyClients(AccessibleEvents.DescriptionChange, -1); } }

    private void Run()
    {
        if (Chosen is not { } item) return;
        if (item.Row is not null) return;   // it is open already; the wheel waits for one of its options
        if (item.Next is { } next) { _items = next(); _on = _far = null; _key = 0; _last = Cursor.Position; Draw(); return; }
        if (item.Run is { } run) { Shut(); run(); return; }
        // a submenu opens where the pointer is; this window stays in front behind it, unseen, so that a click elsewhere closes the menu as any other
        _look.Stop(); _menu = true; Clear(); _menuNow?.Dispose(); var menu = _menuNow = item.Menu!(); menu.Closed += Done; menu.Show(Cursor.Position);
        void Done(object? _, ToolStripDropDownClosedEventArgs e) { menu.Closed -= Done; Shut(); }
    }

    /// <summary>A tray submenu's items in a menu of their own (a submenu shown alone opens where its parent would have put it); the submenu is then filled again.</summary>
    public static ToolStripDropDown Alone(ToolStripMenuItem submenu, Action fill)
    {
        fill(); var menu = new ContextMenuStrip { RightToLeft = TrayText.Rtl ? RightToLeft.Yes : RightToLeft.No, Font = submenu.Font }; menu.Items.AddRange([.. submenu.DropDownItems.Cast<ToolStripItem>()]); fill();
        return menu;
    }

    private void Shut() { _look.Stop(); _open = _menu = false; Hide(); _glass?.Dispose(); _rim?.Dispose(); _glass = _rim = null; }
    protected override void OnFormClosing(FormClosingEventArgs e) { if (e.CloseReason is CloseReason.UserClosing or CloseReason.TaskManagerClosing) { e.Cancel = true; Shut(); } base.OnFormClosing(e); }   // Alt+F4, or a close sent by another program (WinForms names it so), puts it away; the one form is kept for the next time

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e); if (!_open || _menu || e.Button != MouseButtons.Left) return;
        At(e.X - Width / 2.0, e.Y - Height / 2.0); if (_on is null) Shut(); else Run();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        int n = _items.Count, step = (keyData & Keys.KeyCode) switch { Keys.Right or Keys.Down => 1, Keys.Left or Keys.Up => -1, _ => 0 };
        if (step != 0 && _far is { } f) { int m = _items[_on!.Value].Row!.Count; Choose(_on, (f + step + m) % m); return true; }
        if (step != 0) { Choose(_on is { } i ? (i + step + n) % n : step > 0 ? 0 : n - 1); return true; }
        switch (keyData & Keys.KeyCode) { case Keys.Escape when _far is not null: Choose(_on); return true; case Keys.Escape: Shut(); return true; case Keys.Enter: if (Chosen?.Row is not null) Choose(_on, 0); else Run(); return true; case Keys.Space: return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    // The screen under the menu, made small and large again (a wide blur for next to nothing), under a dark tint that keeps the words readable over a white page too; the rim is the same, lighter.
    private void Glass(Rectangle spot)
    {
        _glass?.Dispose(); _rim?.Dispose(); int few = Math.Max(8, (int)(spot.Width / (20 * _k)));
        using var seen = new Bitmap(spot.Width, spot.Height); using var small = new Bitmap(few, few); using var edge = new System.Drawing.Imaging.ImageAttributes(); edge.SetWrapMode(WrapMode.TileFlipXY);
        using (var g = Graphics.FromImage(seen)) try { g.CopyFromScreen(spot.Location, Point.Empty, spot.Size); } catch (System.ComponentModel.Win32Exception) { g.Clear(Theme.Ink3); }   // a locked or protected screen: plain dark keys
        void Onto(Bitmap to, Bitmap from) { using var g = Graphics.FromImage(to); g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.DrawImage(from, new Rectangle(Point.Empty, to.Size), 0, 0, from.Width, from.Height, GraphicsUnit.Pixel, edge); }
        Onto(small, seen); Bitmap Tinted(Color tint) { var b = new Bitmap(spot.Width, spot.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb); Onto(b, small); using var g = Graphics.FromImage(b); using var t = new SolidBrush(tint); g.FillRectangle(t, 0, 0, b.Width, b.Height); return b; }
        _glass = Tinted(Color.FromArgb(188, Theme.Ink)); _rim = Tinted(Color.FromArgb(150, Theme.Rule));
    }

    private void Clear() { using var b = new Bitmap(1, 1); Present(b); }

    private void Draw()
    {
        int side = Math.Max(1, Width); float c = side / 2f; using var bmp = new Bitmap(side, side, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            RectangleF Round(float r) => new(c - r * _k, c - r * _k, 2 * r * _k, 2 * r * _k);
            using var glass = new TextureBrush(_glass!); using var rim = new TextureBrush(_rim!); using var lit = new SolidBrush(Yellow);
            using (var unseen = new SolidBrush(Color.FromArgb(1, 0, 0, 0))) g.FillEllipse(unseen, Round(Outer));   // looks empty between the keys, but a click there does not reach the program behind
            float sweep = 360f / _items.Count; using var ink = new SolidBrush(Text1); using var soft = new SolidBrush(Text2); using var dark = new SolidBrush(Theme.KeyInk); 
            using var sign = new Font("Segoe MDL2 Assets", 22 * _k, GraphicsUnit.Pixel); using var name = Theme.Reg(12.5f * _k, GraphicsUnit.Pixel); using var title = Theme.Semi(16 * _k, GraphicsUnit.Pixel); using var small = Theme.Reg(11.5f * _k, GraphicsUnit.Pixel);
            using var middle = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center }; using var words = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Near }; if (TrayText.Rtl) words.FormatFlags |= StringFormatFlags.DirectionRightToLeft;
            for (int i = 0; i < _items.Count; i++)
            {
                float at = -90 + i * sweep; Part(_items[i], at, sweep, Inner, Outer, Labels, _on == i);
                if (_on == i && _items[i].Row is { } row) for (int j = 0; j < row.Count; j++) { float one = (float)Wheel.Arc / row.Count; Part(row[j], at - (float)Wheel.Arc / 2 + (j + 0.5f) * one, one, Outer, Far, FarLabels, _far == j); }
            }
            void Part(WheelItem item, float at, float wide, float near, float far, float label, bool on)
            {
                Key(at, wide, near + 2, far - 2, 12, on ? lit : rim, 0); if (!on) Key(at, wide, near + 2, far - 2, 12, glass, 1);
                double a = at * Math.PI / 180; float x = c + (float)Math.Cos(a) * label * _k, y = c + (float)Math.Sin(a) * label * _k, w = 96 * _k;
                g.DrawString(item.Glyph, sign, on ? dark : ink, new RectangleF(x - w / 2, y - 32 * _k, w, 28 * _k), middle); g.DrawString(item.Title, name, on ? dark : ink, new RectangleF(x - w / 2, y, w, 38 * _k), words);
                if (!item.Barred) return;
                // A "no" sign over the glyph's corner, drawn: MDL2 has no such glyph. Red on a dark spot, so it reads on the lit key too.
                var spot = new RectangleF(x + 2 * _k, y - 21 * _k, 17 * _k, 17 * _k); g.FillEllipse(dark, spot); spot.Inflate(-3 * _k, -3 * _k);
                using var no = new Pen(Color.FromArgb(0xFF, 0x4D, 0x4D), 2 * _k); g.DrawEllipse(no, spot); var cut = spot.Width * 0.15f; g.DrawLine(no, spot.Left + cut, spot.Top + cut, spot.Right - cut, spot.Bottom - cut);
            }
            // A slice with round corners: drawn smaller by the corner and then around with a round pen of that width, its sides parallel to its neighbours'.
            void Key(float at, float wide, float near, float far, float round, Brush fill, float inset)
            {
                float r = round - inset, side = 2.5f + inset + r; float Off(float radius) => (float)(Math.Asin(side / radius) * 180 / Math.PI);
                float a1 = far - inset - r, a2 = near + inset + r, o1 = Off(a1), o2 = Off(a2);
                using var path = new GraphicsPath(); path.AddArc(Round(a1), at - wide / 2 + o1, wide - 2 * o1); path.AddArc(Round(a2), at + wide / 2 - o2, -(wide - 2 * o2)); path.CloseFigure();
                using var pen = new Pen(fill, 2 * r * _k) { LineJoin = LineJoin.Round }; g.FillPath(fill, path); g.DrawPath(pen, path);
            }
            g.FillEllipse(rim, Round(Inner - 3)); g.FillEllipse(glass, Round(Inner - 4));
            for (int t = 0; t < 72; t++)
            {
                double a = (t * 5 - 90) * Math.PI / 180; bool near = _on is { } p && Math.Abs((t * 5 - p * sweep + 540) % 360 - 180) <= sweep / 2 - 2; using var tick = new Pen(near ? Yellow : Theme.Paper3, 1.6f * _k) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                g.DrawLine(tick, c + (float)Math.Cos(a) * (Centre - 3) * _k, c + (float)Math.Sin(a) * (Centre - 3) * _k, c + (float)Math.Cos(a) * (Centre + 3) * _k, c + (float)Math.Sin(a) * (Centre + 3) * _k);
            }
            float top = c - (_on is null ? 26 : 40) * _k; const int wide = 136;
            if (Chosen is { } o) { g.DrawString(o.Title, title, ink, new RectangleF(c - wide / 2f * _k, top, wide * _k, 46 * _k), words); top += 42 * _k; }
            using var figures = new StringFormat { Alignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter };
            g.DrawString(_temps.Text, _on is null ? title : small, _on is null ? ink : soft, new RectangleF(c - wide / 2f * _k, top, wide * _k, 50 * _k), figures); int rows = _temps.Text.Count(ch => ch == '\n') + 1;
            if (_temps.Time is { } time) g.DrawString(time, small, soft, new RectangleF(c - wide / 2f * _k, top + rows * (_on is null ? 25 : 18) * _k, wide * _k, 22 * _k), words);
        }
        Present(bmp);
    }

    private void Present(Bitmap bmp)
    {
        nint screen = GetDC(0), mem = CreateCompatibleDC(screen), h = bmp.GetHbitmap(Color.FromArgb(0)), old = SelectObject(mem, h);
        try { var size = bmp.Size; var from = Point.Empty; var to = Location; var blend = new Blend { Alpha = 255, Format = 1 }; UpdateLayeredWindow(Handle, screen, ref to, ref size, mem, ref from, 0, ref blend, 2); }
        finally { SelectObject(mem, old); DeleteObject(h); DeleteDC(mem); _ = ReleaseDC(0, screen); }
    }

    protected override void WndProc(ref Message m) { if (m.Msg == 0x02E0 /* WM_DPICHANGED: it sizes itself */) return; base.WndProc(ref m); }
    protected override void Dispose(bool disposing) { if (disposing) { _look.Dispose(); _menuNow?.Dispose(); } base.Dispose(disposing); }

    [StructLayout(LayoutKind.Sequential, Pack = 1)] private struct Blend { public byte Op, Flags, Alpha, Format; }
    [DllImport("user32.dll")] private static extern bool UpdateLayeredWindow(nint window, nint screen, ref Point to, ref Size size, nint source, ref Point from, int key, ref Blend blend, int flags);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] private static extern nint MonitorFromPoint(Point at, int flags);
    [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(nint monitor, int kind, out uint x, out uint y);
    [DllImport("user32.dll")] private static extern nint GetDC(nint window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint window, nint dc);
    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(nint dc);
    [DllImport("gdi32.dll")] private static extern nint SelectObject(nint dc, nint o);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint o);
}
