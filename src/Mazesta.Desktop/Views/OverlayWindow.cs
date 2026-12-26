using System.Drawing; using System.Drawing.Imaging; using System.Runtime.InteropServices; using System.Windows.Forms;
using Mazesta.Desktop.ViewModels;
namespace Mazesta.Desktop.Views;

/// <summary>
/// The overlay's window: a layered window holding the picture <see cref="OverlayRenderer"/> draws (its own alpha, no window chrome). It never takes
/// focus and the mouse goes through it to the game or program underneath (a transparent tool window, always on top), and it sits in the chosen
/// corner of the primary screen's work area. It is drawn again only when the view model has new readings (once per monitor poll) while shown.
/// </summary>
public sealed class OverlayWindow : Form
{
    private const int WsExLayered = 0x80000, WsExTransparent = 0x20, WsExToolWindow = 0x80, WsExNoActivate = 0x08000000, WsExTopmost = 0x8;
    private OverlayViewModel _vm; private readonly bool _rtl;
    private string _corner = "TopLeft";
    private int? _x, _y; private bool _editing, _resizing; private Point _grab; private double _startScale; private int _startWidth, _width, _height; private long _lastResize;
    private const int GripSize = 28;
    /// <summary>The overlay was put down somewhere with the mouse (screen pixels).</summary>
    public event Action<int, int>? Placed;
    /// <summary>The mouse asks for another size (the wheel, or the corner pulled): the scale it would have.</summary>
    public event Action<double>? Resized;
    public bool Editing => _editing;
    /// <summary>The "save position" button drawn beside the overlay in the moving mode was pressed.</summary>
    public event Action? SaveRequested;
    // The button sits under the overlay (above it when the screen has no room below), so the window is taller than the overlay's own picture by this much while it is there.
    private int _panelOff; private Rectangle _btn; private bool _btnDown;
    // Beside it: a handle that always moves the whole overlay, and the "+" that opens the menu of the readings.
    private Rectangle _add, _handle; private bool _addDown;
    /// <summary>The "+" of the moving mode was pressed.</summary>
    public event Action? AddRequested;
    /// <summary>A reading's × was pressed in the moving mode.</summary>
    public event Action<string>? Removed;
    /// <summary>A reading or a part (by its first reading) was dropped on another one.</summary>
    public event Action<string, string>? Moved;
    // What the picture holds and where (dips), the pixels per dip it was drawn at, and the picture itself before the mode's marks: a hover only paints the marks again.
    private readonly List<OverlayRenderer.Spot> _spots = []; private float _size = 1; private Bitmap? _panel; private Point _at;
    private OverlayRenderer.Spot? _hot, _held, _target; private Point _downAt, _dragAt; private bool _dragging, _cross;

    public OverlayWindow(OverlayViewModel vm, bool rtl)
    {
        _vm = vm; _rtl = rtl;
        // Topmost by its style only (CreateParams): the TopMost property activates the window on its first show and would take the keyboard from a game.
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; Text = "Mazesta Overlay";
        vm.Updated += OnUpdated;
        // Another topmost window (a game, the test's full-screen window) that was raised after this one sits above it: "topmost" is an order among the topmost
        // windows, and the last one raised is the front one. So while shown the overlay raises itself again, without taking focus.
        _raise = new System.Windows.Forms.Timer { Interval = 400 }; _raise.Tick += (_, _) => Raise();
    }
    private readonly System.Windows.Forms.Timer _raise;
    /// <summary>The overlay's own menu while it is open: the overlay raises itself to just under it, never over it.</summary>
    public nint Under;
    private void Raise() { if (IsHandleCreated && Visible) SetWindowPos(Handle, Under != 0 ? Under : HwndTopmost, 0, 0, 0, 0, SwpNoSize | SwpNoMove | SwpNoActivate | SwpNoOwnerZOrder); }
    protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); _raise.Enabled = Visible; if (Visible) Raise(); }

    protected override CreateParams CreateParams
    {
        get { var p = base.CreateParams; p.ExStyle |= WsExLayered | WsExTransparent | WsExToolWindow | WsExNoActivate | WsExTopmost; return p; }
    }
    protected override bool ShowWithoutActivation => true;

    /// <summary>A new view model (the items, size or layout changed): drawn at once.</summary>
    public void SetModel(OverlayViewModel vm) { _vm.Updated -= OnUpdated; _vm = vm; vm.Updated += OnUpdated; Redraw(); }

    /// <summary>TopLeft, TopRight, BottomLeft or BottomRight of the primary screen, a little in from its edges.</summary>
    public void SetCorner(string corner) { _corner = corner; Redraw(); }

    /// <summary>A place chosen with the mouse, or null to sit in the corner again.</summary>
    public void SetPlace(int? x, int? y) { _x = x; _y = y; Redraw(); }

    /// <summary>In this mode the mouse reaches the overlay: drag it to move it, the wheel or the corner grip sets its size. Out of it the mouse goes through again.</summary>
    public void SetEditing(bool on)
    {
        if (_editing == on || !IsHandleCreated) return;
        _editing = on; _resizing = false; _hot = _held = _target = null; _dragging = _cross = false;
        if (on && (_x is null || _y is null)) { _x = Left; _y = Top; }   // it stays where it is: the mode does not move it
        int style = GetWindowLong(Handle, GwlExStyle);
        SetWindowLong(Handle, GwlExStyle, on ? style & ~WsExTransparent : style | WsExTransparent);
        Cursor = on ? Cursors.SizeAll : Cursors.Default;
        Redraw();
    }

    private bool InBar(Point p) => _btn.Contains(p) || _add.Contains(p) || _handle.Contains(p);
    private bool InGrip(Point p) => !InBar(p) && p.X >= _width - GripSize && p.Y - _panelOff >= _height - GripSize && p.Y - _panelOff <= _height;

    private Rectangle Pixels(RectangleF r) => Rectangle.Round(new RectangleF(r.X * _size, r.Y * _size, r.Width * _size, r.Height * _size));
    /// <summary>The reading under the pointer (the smallest, where two overlap), else the part.</summary>
    private OverlayRenderer.Spot? SpotAt(Point p, bool parts = false)
    {
        if (InBar(p)) return null;
        var at = new Point(p.X, p.Y - _panelOff);
        return _spots.Where(s => (s.IsPart || !parts) && Pixels(s.Area).Contains(at)).OrderBy(s => s.IsPart).ThenBy(s => s.Area.Width * s.Area.Height).Select(s => (OverlayRenderer.Spot?)s).FirstOrDefault();
    }
    /// <summary>The × of a reading: at its upper corner, inside its own area, so the way to it never leaves the reading.</summary>
    private Rectangle Cross(OverlayRenderer.Spot s)
    {
        var r = Pixels(s.Area); int d = Math.Min((int)Math.Round(18 * DeviceDpi / 96f), Math.Max(12, Math.Min(r.Width, r.Height)));
        return new Rectangle(r.Right - d, r.Y, d, d);
    }
    private bool OnCross(Point p) => _hot is { IsPart: false } h && Cross(h).Contains(p.X, p.Y - _panelOff);
    /// <summary>What can be put in another place: the parts and their readings in a look that follows the order; the frame rate leads every look, and its area moves the whole overlay.</summary>
    private bool Movable(OverlayRenderer.Spot s) => OverlayViewModel.OrdersParts(_vm.Layout) && s.Id != "fps" && !(s.IsPart && PartOf(s.Id) == Core.Overlay.OverlayPart.Gaming)
        && !(s.Id == "frametime" && _vm.Layout is "case-dark" or "case-light");
    private static Core.Overlay.OverlayPart? PartOf(string id) => Core.Overlay.OverlayCatalog.Find(id)?.Part;

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (!_editing || e.Button != MouseButtons.Left) return;
        Capture = true; _downAt = e.Location; Hover(e.Location);
        if (_btn.Contains(e.Location)) { _btnDown = true; return; }
        if (_add.Contains(e.Location)) { _addDown = true; return; }
        if (InGrip(e.Location)) { _resizing = true; _startScale = _vm.Scale; _startWidth = Math.Max(1, _width); return; }
        if (OnCross(e.Location)) { _cross = true; return; }
        _held = SpotAt(e.Location) is { } s && Movable(s) ? s : null;
        if (_held is null) _grab = new Point(e.X, e.Y - _panelOff);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!_editing) return;
        if (!Capture)
        {
            Hover(e.Location);
            Cursor = _btn.Contains(e.Location) || _add.Contains(e.Location) || OnCross(e.Location) ? Cursors.Hand : InGrip(e.Location) ? Cursors.SizeNWSE : Cursors.SizeAll; return;
        }
        if (_btnDown || _addDown || _cross) return;
        if (_resizing)
        {
            // Pulled by the corner: the width follows the pointer; the picture is made again at most a dozen times a second.
            long now = Environment.TickCount64; if (now - _lastResize < 80) return; _lastResize = now;
            Resized?.Invoke(Math.Clamp(_startScale * (MousePosition.X - Left) / _startWidth, 0.7, 1.6));
            return;
        }
        if (_held is { } held)
        {
            if (!_dragging && Math.Abs(e.X - _downAt.X) + Math.Abs(e.Y - _downAt.Y) < 6) return;
            // Every step is drawn (Windows itself joins the moves that come while one is being drawn): the box follows the pointer.
            _dragging = true; _dragAt = e.Location; _target = DropOn(held, e.Location); Compose(); return;
        }
        _x = MousePosition.X - _grab.X; _y = MousePosition.Y - _grab.Y; _at = new Point(_x.Value, _y.Value);
        SetWindowPos(Handle, 0, _x.Value, _y.Value - _panelOff, 0, 0, SwpNoSize | SwpNoActivate | SwpNoOwnerZOrder);
    }

    /// <summary>Where a drop would go: a reading of the same part, or else the other part as a whole (its box takes that place). The frame-rate part always leads, so nothing changes place with it.</summary>
    private OverlayRenderer.Spot? DropOn(OverlayRenderer.Spot held, Point p)
    {
        var part = PartOf(held.Id);
        if (!held.IsPart && SpotAt(p) is { IsPart: false } near && PartOf(near.Id) == part) return near.Id != held.Id && Movable(near) ? near : null;
        if (part == Core.Overlay.OverlayPart.Gaming) return null;
        if (SpotAt(p, parts: true) is { } box) return PartOf(box.Id) is { } other && other != part && other != Core.Overlay.OverlayPart.Gaming ? box : null;
        // Between the boxes, under a short column or a little outside the panel: the nearest one, so the pointer need not be exactly on it.
        var at = new Point(p.X, p.Y - _panelOff); float reach = 60 * DeviceDpi / 96f;
        float Far(OverlayRenderer.Spot s) { var r = Pixels(s.Area); return Math.Max(0, Math.Max(r.X - at.X, at.X - r.Right)) + Math.Max(0, Math.Max(r.Y - at.Y, at.Y - r.Bottom)); }
        return _spots.Where(s => s.IsPart && Far(s) <= reach).OrderBy(Far).Select(s => (OverlayRenderer.Spot?)s).FirstOrDefault() is { } near2 && PartOf(near2.Id) is { } to && to != part && to != Core.Overlay.OverlayPart.Gaming ? near2 : null;
    }

    /// <summary>What is being dragged, as it looks on the panel, under the pointer where it was taken hold of; its own place is left dim behind it.</summary>
    private void Ghost(Graphics g, OverlayRenderer.Spot box, Size room, float dpi, Color yellow, Color ink)
    {
        var from = Rectangle.Intersect(Pixels(box.Area), new Rectangle(Point.Empty, room)); if (from.Width < 1 || from.Height < 1 || _panel is null) return;
        int radius = (int)Math.Round(8 * dpi);
        using (var path = Round(from, radius)) using (var dim = new SolidBrush(Color.FromArgb(170, ink))) using (var pen = new Pen(yellow, 1.5f * dpi) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash }) { g.FillPath(dim, path); g.DrawPath(pen, path); }
        var to = new Rectangle(Math.Clamp(from.X + _dragAt.X - _downAt.X, 0, room.Width - from.Width), Math.Clamp(from.Y + _dragAt.Y - _downAt.Y, 0, room.Height - from.Height), from.Width, from.Height);
        for (int i = 5; i > 0; i--)
        {
            var s = to; s.Inflate((int)(i * 2 * dpi), (int)(i * 2 * dpi)); s.Offset(0, (int)(4 * dpi)); using var path = Round(s, radius + (int)(i * 2 * dpi)); using var shade = new SolidBrush(Color.FromArgb(28, 0, 0, 0)); g.FillPath(shade, path);
        }
        using var shape = Round(to, radius); using (var plate = new SolidBrush(Color.FromArgb(200, ink))) g.FillPath(plate, shape);
        var saved = g.Save(); g.SetClip(shape); g.DrawImage(_panel, to, from, GraphicsUnit.Pixel); g.Restore(saved);
        using var edge = new Pen(yellow, 2 * dpi); g.DrawPath(edge, shape);
    }

    private void Hover(Point p) { var hot = SpotAt(p); if (hot == _hot) return; _hot = hot; Compose(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (_editing && !Capture && _hot is not null) { _hot = null; Compose(); } }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (!_editing || !Capture || e.Button != MouseButtons.Left) return;
        Capture = false;
        if (_btnDown) { _btnDown = false; if (_btn.Contains(e.Location)) SaveRequested?.Invoke(); return; }
        if (_addDown) { _addDown = false; if (_add.Contains(e.Location)) AddRequested?.Invoke(); return; }
        if (_cross) { _cross = false; if (OnCross(e.Location) && _hot is { } gone) { _hot = null; Removed?.Invoke(gone.Id); } return; }
        if (_resizing) { _resizing = false; Resized?.Invoke(Math.Clamp(_startScale * (MousePosition.X - Left) / _startWidth, 0.7, 1.6)); return; }
        if (_held is { } held)
        {
            var target = _dragging ? _target : null; _held = _target = null; _dragging = false; _hot = null;
            if (target is { } t) Moved?.Invoke(held.Id, t.Id); else Compose();
            return;
        }
        if (_x is { } x && _y is { } y) Placed?.Invoke(x, y);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (_editing) Resized?.Invoke(Math.Clamp(Math.Round(_vm.Scale + Math.Sign(e.Delta) * 0.05, 2), 0.7, 1.6));
    }

    public new void Show() { if (!Visible) base.Show(); Redraw(); }

    private void OnUpdated() { if (Visible) Redraw(); }

    private void Redraw()
    {
        if (!IsHandleCreated) return;
        float dpi = DeviceDpi / 96f;
        var area = Screen.PrimaryScreen?.WorkingArea ?? Screen.GetWorkingArea(Point.Empty);
        int margin = (int)Math.Round(14 * dpi), across = Math.Max(100, area.Width - 2 * margin);
        // A profile that shows every figure is taller than the screen at the chosen size: it is drawn smaller until it fits, never cut off below.
        float size = dpi * (float)_vm.Scale; int room = Math.Max(100, area.Height - 2 * margin);
        _spots.Clear(); var spots = _editing ? _spots : null;
        var bmp = OverlayRenderer.Render(_vm, !_vm.English, size, spots);
        for (int pass = 0; pass < 3 && (bmp.Height > room || bmp.Width > across) && size > dpi * 0.3f; pass++)
        {
            size = Math.Max(dpi * 0.3f, size * Math.Min((float)room / bmp.Height, (float)across / bmp.Width) * 0.99f); bmp.Dispose();
            _spots.Clear(); bmp = OverlayRenderer.Render(_vm, !_vm.English, size, spots);
        }
        _size = size;
        int x = _corner.EndsWith("Right", StringComparison.Ordinal) ? area.Right - bmp.Width - margin : area.Left + margin;
        int y = _corner.StartsWith("Bottom", StringComparison.Ordinal) ? area.Bottom - bmp.Height - margin : area.Top + margin;
        if (_x is { } px && _y is { } py)
        {
            // Where the mouse put it, kept on the screens there are now (a monitor that was unplugged must not leave it out of reach).
            var all = SystemInformation.VirtualScreen;
            x = Math.Clamp(px, all.Left, Math.Max(all.Left, all.Right - bmp.Width)); y = Math.Clamp(py, all.Top, Math.Max(all.Top, all.Bottom - bmp.Height));
        }
        _width = bmp.Width; _height = bmp.Height; _at = new Point(x, y); _panel?.Dispose(); _panel = null;
        if (_editing)
        {
            _panel = bmp;
            // The same readings may stand elsewhere now, or be gone: what is hovered or held is found again by its name.
            OverlayRenderer.Spot? Again(OverlayRenderer.Spot? old) => old is { } o ? _spots.Where(s => s.Id == o.Id && s.IsPart == o.IsPart).Select(s => (OverlayRenderer.Spot?)s).FirstOrDefault() : null;
            _hot = Again(_hot); _held = _held is { } h ? Again(_held) ?? h : null; _target = Again(_target);
            Compose(); return;
        }
        _panelOff = 0; _btn = _add = _handle = Rectangle.Empty;
        using (bmp) Present(bmp, x, y);
    }

    /// <summary>The moving mode over the last picture: a faint wash (so the mouse reaches all of it, not just the letters), a dashed edge and the size grip,
    /// the reading under the pointer with its ×, and while something is dragged, what it is and whose place it would take.</summary>
    private void Compose()
    {
        if (_panel is null || !_editing || !IsHandleCreated) return;
        float dpi = DeviceDpi / 96f; var yellow = Color.FromArgb(0xFD, 0xD4, 0x00); var ink = Color.FromArgb(0x17, 0x19, 0x1E);
        using var bmp = _panel.Clone(new Rectangle(0, 0, _panel.Width, _panel.Height), PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            using (var wash = new SolidBrush(Color.FromArgb(40, yellow))) g.FillRectangle(wash, 0, 0, bmp.Width, bmp.Height);
            using (var edge = new Pen(yellow, 2) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash }) g.DrawRectangle(edge, 1, 1, bmp.Width - 3, bmp.Height - 3);
            using (var grip = new SolidBrush(yellow)) g.FillPolygon(grip, [new Point(bmp.Width - 2, bmp.Height - GripSize + 8), new Point(bmp.Width - 2, bmp.Height - 2), new Point(bmp.Width - GripSize + 8, bmp.Height - 2)]);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            void Mark(OverlayRenderer.Spot s, int fill)
            {
                var r = Pixels(s.Area); r.Inflate((int)(2 * dpi), (int)(1 * dpi)); r.Intersect(new Rectangle(1, 1, bmp.Width - 3, bmp.Height - 3));
                using var path = Round(r, (int)Math.Round(5 * dpi)); using var tint = new SolidBrush(Color.FromArgb(fill, yellow)); using var pen = new Pen(yellow, 1.5f * dpi);
                g.FillPath(tint, path); g.DrawPath(pen, path);
            }
            if (_dragging && _held is { } held)
            {
                // Over another part it is the whole box that goes there, so the whole box is marked.
                var box = held.IsPart || _target is { IsPart: true } ? _spots.FirstOrDefault(s => s.IsPart && PartOf(s.Id) == PartOf(held.Id), held) : held;
                if (_target is { } t) Mark(t, 90);
                Ghost(g, box, bmp.Size, dpi, yellow, ink);
            }
            else if (_hot is { } hot && (Movable(hot) || !hot.IsPart))
            {
                Mark(hot, 30);
                if (!hot.IsPart)
                {
                    var x = Cross(hot); using var plate = new SolidBrush(ink); g.FillEllipse(plate, x);
                    using var pen = new Pen(yellow, 1.8f * dpi) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round }; float d = x.Width * 0.32f;
                    g.DrawLine(pen, x.X + d, x.Y + d, x.Right - d, x.Bottom - d); g.DrawLine(pen, x.Right - d, x.Y + d, x.X + d, x.Bottom - d);
                }
            }
        }
        _panelOff = 0; _btn = _add = _handle = Rectangle.Empty;
        using var shown = WithBar(bmp, _at.X, _at.Y, dpi);
        Present(shown, _at.X, _at.Y - _panelOff);
    }

    private static System.Drawing.Drawing2D.GraphicsPath Round(Rectangle r, int radius)
    {
        int d = Math.Max(2, Math.Min(radius * 2, Math.Min(r.Width, r.Height))); var path = new System.Drawing.Drawing2D.GraphicsPath();
        path.AddArc(r.X, r.Y, d, d, 180, 90); path.AddArc(r.Right - d, r.Y, d, d, 270, 90); path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); path.AddArc(r.X, r.Bottom - d, d, d, 90, 90); path.CloseFigure(); return path;
    }

    /// <summary>The picture with the "save position" button, the "+" and the moving handle under it, or over it when the screen has no room below, so the mode ends by a click and not only by its shortcut.
    /// With room neither way the button sits inside the picture's lower edge.</summary>
    private Bitmap WithBar(Bitmap panel, int x, int y, float dpi)
    {
        var screen = Screen.FromPoint(new Point(x + panel.Width / 2, y + panel.Height / 2)).WorkingArea;
        int gap = (int)Math.Round(6 * dpi), bh = (int)Math.Round(34 * dpi);
        string label = _vm.T("Overlay_Word_SavePlace");
        using var font = new Font(!_vm.English && OverlayRenderer.PersianFace is { } fa ? fa : new FontFamily("Segoe UI"), 14 * dpi, FontStyle.Bold, GraphicsUnit.Pixel);
        using var format = new StringFormat(StringFormatFlags.NoWrap) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter };
        if (!_vm.English) format.FormatFlags |= StringFormatFlags.DirectionRightToLeft;
        int bw;
        using (var probe = Graphics.FromHwnd(0)) bw = (int)Math.Ceiling(probe.MeasureString(label, font).Width + 20 * dpi);
        bw = Math.Min(Math.Max(bw, (int)Math.Round(110 * dpi)), panel.Width - 2 * (bh + gap));
        bool below = y + panel.Height + gap + bh <= screen.Bottom, above = !below && y - gap - bh >= screen.Top, inside = !below && !above;
        int extra = inside ? 0 : gap + bh; _panelOff = above ? extra : 0;
        var canvas = new Bitmap(panel.Width, panel.Height + extra, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(canvas);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        g.DrawImageUnscaled(panel, 0, _panelOff);
        int by = inside ? panel.Height - bh - gap : above ? 0 : panel.Height + gap;
        int bx = (panel.Width - (bw + 2 * (bh + gap))) / 2, r = (int)Math.Round(8 * dpi); var yellow = Color.FromArgb(0xFD, 0xD4, 0x00);
        _handle = new Rectangle(bx, by, bh, bh); _btn = new Rectangle(bx + bh + gap, by, bw, bh); _add = new Rectangle(_btn.Right + gap, by, bh, bh);
        using (var path = Round(_btn, r)) using (var fill = new SolidBrush(yellow)) g.FillPath(fill, path);
        using (var plate = new SolidBrush(Color.FromArgb(0x17, 0x19, 0x1E))) foreach (var k in new[] { _handle, _add }) { using var path = Round(k, r); g.FillPath(plate, path); }
        using (var pen = new Pen(yellow, 2 * dpi) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round })
        {
            float a = 7 * dpi, t = 3 * dpi, ax = _add.X + bh / 2f, hx = _handle.X + bh / 2f, cy = by + bh / 2f;
            g.DrawLine(pen, ax - a, cy, ax + a, cy); g.DrawLine(pen, ax, cy - a, ax, cy + a);
            a += 2 * dpi; g.DrawLine(pen, hx - a, cy, hx + a, cy); g.DrawLine(pen, hx, cy - a, hx, cy + a);
            foreach (int k in new[] { -1, 1 })
            {
                g.DrawLines(pen, [new PointF(hx + k * (a - t), cy - t), new PointF(hx + k * a, cy), new PointF(hx + k * (a - t), cy + t)]);
                g.DrawLines(pen, [new PointF(hx - t, cy + k * (a - t)), new PointF(hx, cy + k * a), new PointF(hx + t, cy + k * (a - t))]);
            }
        }
        using (var ink = new SolidBrush(Color.FromArgb(0x17, 0x19, 0x1E))) g.DrawString(label, font, ink, _btn, format);
        return canvas;
    }

    /// <summary>Hands the picture to Windows with its per-pixel alpha (UpdateLayeredWindow), at its place on screen.</summary>
    private void Present(Bitmap bmp, int x, int y)
    {
        nint screen = GetDC(0), mem = CreateCompatibleDC(screen), hbmp = bmp.GetHbitmap(Color.FromArgb(0)), old = SelectObject(mem, hbmp);
        try
        {
            var size = new SIZE(bmp.Width, bmp.Height); var src = new POINT(0, 0); var dst = new POINT(x, y);
            var blend = new BLENDFUNCTION { BlendOp = 0, SourceConstantAlpha = 255, AlphaFormat = 1 };
            UpdateLayeredWindow(Handle, screen, ref dst, ref size, mem, ref src, 0, ref blend, 2);
        }
        finally { SelectObject(mem, old); DeleteObject(hbmp); DeleteDC(mem); _ = ReleaseDC(0, screen); }
    }

    protected override void Dispose(bool disposing) { if (disposing) { _vm.Updated -= OnUpdated; _raise.Dispose(); _panel?.Dispose(); } base.Dispose(disposing); }

    [StructLayout(LayoutKind.Sequential)] private struct POINT(int x, int y) { public int X = x, Y = y; }
    [StructLayout(LayoutKind.Sequential)] private struct SIZE(int cx, int cy) { public int Cx = cx, Cy = cy; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] private struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }
    [DllImport("user32.dll", SetLastError = true)] private static extern bool UpdateLayeredWindow(nint hwnd, nint hdcDst, ref POINT pptDst, ref SIZE psize, nint hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);
    private static readonly nint HwndTopmost = -1; private const uint SwpNoSize = 0x1, SwpNoMove = 0x2, SwpNoActivate = 0x10, SwpNoOwnerZOrder = 0x200;
    [DllImport("user32.dll", SetLastError = true)] private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int cx, int cy, uint flags);
    private const int GwlExStyle = -20;
    [DllImport("user32.dll")] private static extern int GetWindowLong(nint hwnd, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(nint hwnd, int index, int value);
    [DllImport("user32.dll")] private static extern nint GetDC(nint hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint hwnd, nint hdc);
    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleDC(nint hdc);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(nint hdc);
    [DllImport("gdi32.dll")] private static extern nint SelectObject(nint hdc, nint obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint obj);
}
