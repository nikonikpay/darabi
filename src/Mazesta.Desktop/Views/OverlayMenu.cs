using System.Drawing; using System.Drawing.Drawing2D; using System.Runtime.InteropServices; using System.Windows.Forms;
using Mazesta.Core.Overlay; using Mazesta.Desktop.Localization; using Mazesta.Desktop.Services; using Mazesta.Desktop.ViewModels;
namespace Mazesta.Desktop.Views;

/// <summary>
/// The overlay's own menu, opened by its shortcut over a game (borderless or windowed): the look, the set of items and size, and each item
/// on or off with the way its chart is drawn. Every change shows on the overlay at once and is saved. Esc or the shortcut again closes it.
/// Drawn like the side panel of the designed overlays: it places and paints its own controls (Windows' own combo and scroll bar are light and
/// break when mirrored), which stay real buttons and check boxes for the keyboard and screen readers.
/// </summary>
public sealed class OverlayMenu : Form
{
    // the tray's windows' colours (Mazesta.Tray Theme), so every popup is one family
    private static readonly Color Ground = Color.FromArgb(0x22, 0x23, 0x27), Field = Color.FromArgb(0x30, 0x31, 0x38), Edge = Color.FromArgb(0x39, 0x3A, 0x40),
        Ink = Color.FromArgb(0xF3, 0xF1, 0xEA), Muted = Color.FromArgb(0xA9, 0xA7, 0x9F), Yellow = Color.FromArgb(0xFD, 0xD4, 0x00), OnYellow = Color.FromArgb(0x17, 0x19, 0x1E),
        Chosen = Color.FromArgb(0x3A, 0x34, 0x17), ChosenEdge = Color.FromArgb(0x6E, 0x60, 0x1E);
    /// <summary>The sections left open, kept while the program runs so the menu comes back as it was left.</summary>
    private static readonly HashSet<string> s_open = ["look", nameof(OverlayPart.Gaming), nameof(OverlayPart.Gpu)];
    private const int Head = 54, Pad = 14;
    private readonly OverlayService _overlay; private readonly float _k; private readonly bool _rtl;
    private string _name = "";
    private readonly Panel _body = new() { AutoScroll = true };
    private readonly Font _bold, _latin;
    private ContextMenuStrip? _drop;

    public OverlayMenu(OverlayService overlay)
    {
        _overlay = overlay;
        _rtl = overlay.Language == "fa";
        Text = T("Overlay_Menu_Title"); BackColor = Ground; ForeColor = Ink;
        Font = _rtl && OverlayRenderer.PersianFace is { } fa ? new Font(fa, 9.5f) : new Font("Bahnschrift", 10f);   // a family Windows lacks falls back by itself
        _bold = new Font(Font, FontStyle.Bold); _latin = new Font("Bahnschrift", 9.5f);
        KeyPreview = true; DoubleBuffered = true;
        FormBorderStyle = FormBorderStyle.None; TopMost = true; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; AutoScaleMode = AutoScaleMode.None;
        _k = DeviceDpi / 96f;
        var area = Screen.PrimaryScreen?.WorkingArea ?? Screen.GetWorkingArea(Point.Empty);
        ClientSize = new Size(Px(430), Math.Min(Px(820), area.Height - Px(40)));
        Location = new Point(area.Right - Width - Px(16), area.Top + Px(20));

        var close = new Pill(this, Kind.Close, "Esc") { Bounds = new Rectangle(X(ClientSize.Width - Px(52), Px(38), ClientSize.Width), Px(15), Px(38), Px(22)) };
        close.Click += (_, _) => Close();
        _body.Bounds = new Rectangle(1, Px(Head), ClientSize.Width - 2, ClientSize.Height - Px(Head) - Px(8));
        _body.HandleCreated += (_, _) => _ = SetWindowTheme(_body.Handle, "DarkMode_Explorer", null);   // the dark scroll bar
        Controls.Add(_body); Controls.Add(close);
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Close(); };
        Fill();
    }

    private string T(string key) => Loc.GetIn(_overlay.Language, key);
    private int Px(int dips) => (int)Math.Round(dips * _k);
    /// <summary>A place counted from the reading side: from the right in Persian, from the left in English.</summary>
    private int X(int start, int width, int within) => _rtl ? within - start - width : start;
    private sealed record Choice(string Id, string Name);

    private void Apply(Action change)
    {
        change(); _overlay.NotifyChanged();
        BeginInvoke(Fill);
    }

    /// <summary>The controls as the settings are now.</summary>
    private void Fill()
    {
        string? focused = _body.Controls.Cast<Control>().FirstOrDefault(c => c.Focused)?.Name;
        int scroll = -_body.AutoScrollPosition.Y;
        if (_body.IsHandleCreated) SendMessage(_body.Handle, WmSetRedraw, 0, 0);
        _body.SuspendLayout();
        foreach (Control c in _body.Controls.Cast<Control>().ToList()) c.Dispose();
        _body.AutoScrollPosition = Point.Empty;

        int inner = _body.Width - SystemInformation.VerticalScrollBarWidth, wide = inner - 2 * Px(Pad), y = Px(2);
        TControl Put<TControl>(TControl control, string name, int start, int width, int height) where TControl : Control
        {
            control.Name = name; control.Bounds = new Rectangle(X(Px(Pad) + start, width, inner), y, width, height);
            _body.Controls.Add(control); return control;
        }
        bool Section(string key, string title, string count)
        {
            bool open = s_open.Contains(key);
            var head = Put(new Pill(this, Kind.Section, title) { Value = count, On = open }, "s:" + key, 0, wide, Px(32));
            head.Click += (_, _) => { if (!s_open.Remove(key)) s_open.Add(key); BeginInvoke(Fill); };
            y += Px(36); return open;
        }

        var move = Put(new Pill(this, Kind.Chip, T(_overlay.Editing ? "Overlay_Menu_MoveDone" : "Overlay_Menu_Move")) { On = _overlay.Editing }, "move", 0, wide, Px(32));
        // The menu gets out of the way: the overlay is then dragged and sized with the mouse.
        move.Click += (_, _) => BeginInvoke(() => { _overlay.ToggleMove(); _overlay.NotifyChanged(); if (_overlay.Editing) Close(); else Fill(); });
        y += Px(40);

        if (Section("look", T("Overlay_Menu_Look"), T("Overlay_Look_" + _overlay.Layout)))
        {
            int at = 0;
            foreach (var look in OverlayViewModel.Layouts)
            {
                string name = T("Overlay_Look_" + look);
                int width = Math.Min(wide, TextRenderer.MeasureText(name, Font).Width + Px(18));
                if (at + width > wide) { at = 0; y += Px(34); }
                var chip = Put(new Pill(this, Kind.Chip, name) { On = look == _overlay.Layout }, "l:" + look, at, width, Px(30));
                chip.Click += (_, _) => Apply(() => _overlay.SetLayout(look));
                at += width + Px(5);
            }
            y += Px(40);
        }

        if (OverlayViewModel.HasColumns(_overlay.Layout))
        {
            Caption("Web_Overlay_Columns");
            Row("k:", 2, i => (T(i == 0 ? "Web_Overlay_Layout_List" : "Web_Overlay_Layout_Columns"), _overlay.OneColumn == (i == 0), () => Apply(() => _overlay.SetOneColumn(i == 0))));
        }

        void Caption(string key) => Put(new Label { Text = T(key), ForeColor = Muted, TextAlign = _rtl ? ContentAlignment.MiddleRight : ContentAlignment.MiddleLeft, RightToLeft = RightToLeft.No }, "", 0, Px(84), Px(30));
        Caption("Web_Overlay_Size");
        Choice[] sizes = [new("0.85", T("Web_Overlay_Small")), new("1", T("Web_Overlay_Normal")), new("1.2", T("Web_Overlay_Large")), new("1.5", T("Web_Overlay_XLarge"))];
        int part4 = (wide - Px(84) - 3 * Px(4)) / 4; string scale = _overlay.Scale.ToString(System.Globalization.CultureInfo.InvariantCulture);
        for (int i = 0; i < sizes.Length; i++)
        {
            var size = sizes[i];
            var chip = Put(new Pill(this, Kind.Chip, size.Name) { On = size.Id == scale }, "z:" + size.Id, Px(84) + i * (part4 + Px(4)), part4, Px(30));
            chip.Click += (_, _) => Apply(() => _overlay.SetScale(double.Parse(size.Id, System.Globalization.CultureInfo.InvariantCulture)));
        }
        y += Px(36);

        void Row(string id, int count, Func<int, (string Text, bool On, Action Click)> chipAt)
        {
            int width = (wide - Px(84) - (count - 1) * Px(4)) / count;
            for (int i = 0; i < count; i++)
            {
                var (text, on, click) = chipAt(i);
                var chip = Put(new Pill(this, Kind.Chip, text) { On = on }, id + i, Px(84) + i * (width + Px(4)), width, Px(30));
                chip.Click += (_, _) => click();
            }
            y += Px(36);
        }
        Caption("Web_Overlay_Opacity");
        Row("o:", 6, i => { double v = (5 + i) / 10d; return ($"{v * 100:0}%", Math.Abs(_overlay.Opacity - v) < 0.05, () => Apply(() => _overlay.SetOpacity(v))); });
        Caption("Settings_Language");
        Row("g:", 2, i => { var code = i == 0 ? "fa" : "en"; return (i == 0 ? "فارسی" : "English", _overlay.Language == code, () => BeginInvoke(() => { _overlay.SetLanguage(code); _overlay.NotifyChanged(); _overlay.ReopenMenu(); })); });

        Caption("Web_Overlay_Refresh");
        string shownMs = ((int)Math.Round(_overlay.Refresh * 1000)).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var ms = Put(new TextBox { Text = shownMs, MaxLength = 5, BackColor = Field, ForeColor = Ink, BorderStyle = BorderStyle.FixedSingle, TextAlign = HorizontalAlignment.Center, RightToLeft = RightToLeft.No, AccessibleName = T("Web_Overlay_Refresh") }, "ms", Px(84), Px(80), Px(30));
        Put(new Label { Text = "ms", ForeColor = Muted, TextAlign = ContentAlignment.MiddleLeft, RightToLeft = RightToLeft.No }, "", Px(84) + Px(88), Px(40), Px(30));
        void Take() { if (int.TryParse(ms.Text, out int v) && v is >= 50 and <= 10000) { if (v.ToString(System.Globalization.CultureInfo.InvariantCulture) != shownMs) Apply(() => _overlay.SetRefresh(v / 1000d)); } else ms.Text = shownMs; }
        ms.Leave += (_, _) => Take();
        ms.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Take(); } };
        y += Px(36);

        Caption("Overlay_Menu_Set");
        var sets = OverlayCatalog.Presets.Keys.Select(p => new Choice(p, T("Web_Overlay_Preset_" + p))).Concat(_overlay.UserPresets.Select(n => new Choice("user:" + n, n))).ToList();
        if (_overlay.Preset == "custom") sets.Add(new Choice("custom", T("Web_Overlay_Preset_custom")));
        var set = Put(new Pill(this, Kind.Select, sets.FirstOrDefault(s => s.Id == _overlay.Preset)?.Name ?? "") { AccessibleName = T("Overlay_Menu_Set") }, "set", Px(84), wide - Px(84), Px(30));
        set.Click += (_, _) => Drop(set, sets, _overlay.Preset, id => _overlay.UsePreset(id));
        y += Px(36);

        var box = Put(new TextBox { Text = _name, PlaceholderText = (_rtl ? "  " : "") + T("Web_Overlay_Preset_Name"), MaxLength = 40, BackColor = Field, ForeColor = Ink, BorderStyle = BorderStyle.FixedSingle, RightToLeft = _rtl ? RightToLeft.Yes : RightToLeft.No }, "name", 0, wide - Px(90), Px(30));
        box.TextChanged += (_, _) => _name = box.Text;
        var save = Put(new Pill(this, Kind.Chip, T("Overlay_Menu_Save")), "save", wide - Px(84), Px(84), box.Height);
        void Keep() { if (_overlay.SavePreset(_name)) { _name = ""; Apply(() => { }); } else { box.Text = ""; box.PlaceholderText = T("Web_Overlay_Preset_NameBad"); box.Focus(); } }
        save.Click += (_, _) => Keep();
        box.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Keep(); } };
        y += Px(40);

        // A look with places of its own offers only the readings it has a place for, and a graph only where it draws one.
        bool fixedSet = _overlay.FixedLook; var lookCharts = _overlay.LookCharts;
        var chosen = _overlay.ShownItems;
        foreach (var group in _overlay.Available().GroupBy(i => i.Item.Part).OrderBy(g => g.Key))
        {
            string count = $"{group.Count(g => chosen.Any(c => c.Id == g.Item.Id))} / {group.Count()}";
            if (!Section(group.Key.ToString(), T("Overlay_Part_" + group.Key), count)) continue;
            // The chosen ones first, as the overlay draws them (a drive's own together); then the ones that are off.
            var order = chosen.Select(c => c.Id).ToList();
            var rows = group.OrderBy(g => order.IndexOf(g.Item.Id) is var at && at < 0 ? int.MaxValue : at).ToList();
            var shown = rows.Where(g => order.Contains(g.Item.Id)).Select(g => g.Item).ToList();
            foreach (var (item, label) in rows)
            {
                var choice = chosen.FirstOrDefault(c => c.Id == item.Id);
                var styles = new List<Choice> { new("", T("Overlay_Chart_None")), new("line", T("Overlay_Chart_Line")) };
                if (!fixedSet) styles.Add(new("bars", T("Overlay_Chart_Bars")));
                string style = choice is { Chart: true } ? choice.Style ?? "line" : "";
                // Offered where the look draws it; a ring already chosen stays named under another look.
                if (item.FixedMax is not null && (OverlayViewModel.DrawsRing(_overlay.Layout) || style == "ring")) styles.Add(new("ring", T("Overlay_Chart_Ring")));
                bool full = choice is not null && !fixedSet && OverlayViewModel.HasWide(_overlay.Layout, item.Part);
                if (full)
                {
                    var whole = Put(new Pill(this, Kind.Chip, "↔") { AccessibleName = T("Web_Overlay_Wide") + ": " + label, On = choice!.Wide }, "w:" + item.Id, wide - Px(194), Px(27), Px(28));
                    whole.Click += (_, _) => Apply(() => _overlay.SetItem(item.Id, true, choice.Chart, choice.Style, !choice.Wide));
                }
                void Set(bool on, string s) => _overlay.SetItem(item.Id, on, s.Length > 0, s.Length > 0 ? s : null);
                var tick = Put(new Tick(this) { Text = label, Checked = choice is not null }, "i:" + item.Id, 0, wide - Px(fixedSet || choice is null ? 116 : full ? 202 : 172), Px(30));
                if (!fixedSet && choice is not null)
                {
                    var peers = shown.Where(p => p.Device == item.Device).ToList(); int at = peers.FindIndex(p => p.Id == item.Id);
                    void Arrow(string mark, string key, int other, int start)
                    {
                        var arrow = Put(new Pill(this, Kind.Chip, mark) { AccessibleName = T(key) + ": " + label, Enabled = other >= 0 && other < peers.Count }, key + item.Id, start, Px(25), Px(28));
                        arrow.Click += (_, _) => Apply(() => _overlay.Swap(item.Id, peers[other].Id));
                    }
                    Arrow("↑", "Web_Overlay_MoveUp", at - 1, wide - Px(164)); Arrow("↓", "Web_Overlay_MoveDown", at + 1, wide - Px(137));
                }
                tick.CheckedChanged += (_, _) => Apply(() => Set(tick.Checked, style));
                var pick = Put(new Pill(this, Kind.Select, styles.First(s => s.Id == style).Name) { AccessibleName = label, Enabled = choice is not null && (!fixedSet || lookCharts.Contains(item.Id)) }, "c:" + item.Id, wide - Px(108), Px(108), Px(28));
                pick.Click += (_, _) => Drop(pick, styles, style, s => Set(true, s));
                y += Px(32);
            }
            y += Px(4);
        }
        Put(new Label(), "", 0, 1, Px(4));   // room under the last row

        _body.ResumeLayout();
        _body.AutoScrollPosition = new Point(0, scroll);
        if (_body.IsHandleCreated) { SendMessage(_body.Handle, WmSetRedraw, 1, 0); _body.Invalidate(true); }
        if (focused is { Length: > 0 }) _body.Controls.Find(focused, false).FirstOrDefault()?.Focus();
    }

    private void Drop(Control under, IEnumerable<Choice> choices, string current, Action<string> picked)
    {
        _drop?.Dispose();
        _drop = new ContextMenuStrip { Font = Font, BackColor = Ground, ForeColor = Ink, ShowImageMargin = false, Renderer = new DropLook(), RightToLeft = _rtl ? RightToLeft.Yes : RightToLeft.No };
        foreach (var c in choices)
        {
            var row = new ToolStripMenuItem(c.Name) { AutoSize = false, Size = new Size(Math.Max(under.Width, TextRenderer.MeasureText(c.Name, Font).Width + Px(24)), Px(30)), ForeColor = c.Id == current ? Yellow : Ink };
            row.Click += (_, _) => Apply(() => picked(c.Id));
            _drop.Items.Add(row);
        }
        _drop.Show(under, new Point(0, under.Height + 2), _rtl ? ToolStripDropDownDirection.BelowLeft : ToolStripDropDownDirection.BelowRight);
        if (_rtl) _drop.Left = under.PointToScreen(new Point(under.Width, 0)).X - _drop.Width;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        int w = ClientSize.Width, logo = Px(44);
        using (var path = (GraphicsPath)OverlayRenderer.Logo().Clone())
        {
            var box = path.GetBounds(); float k = logo / box.Width;
            using var m = new Matrix(); m.Translate(X(Px(Pad), logo, w), (Px(Head) - box.Height * k) / 2); m.Scale(k, k); m.Translate(-box.X, -box.Y); path.Transform(m);
            using var yellow = new SolidBrush(Yellow); g.FillPath(yellow, path);
        }
        Write(g, Text, _bold, Ink, new Rectangle(X(Px(Pad) + logo + Px(10), w - Px(150), w), 0, w - Px(150), Px(Head)));
        using var line = new Pen(Edge);
        g.DrawLine(line, Px(Pad), Px(Head) - 3, w - Px(Pad), Px(Head) - 3);
        g.DrawRectangle(line, 0, 0, w - 1, ClientSize.Height - 1);
    }

    private void Write(Graphics g, string text, Font font, Color color, Rectangle box, bool centred = false)
    {
        var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix
            | (centred ? TextFormatFlags.HorizontalCenter : _rtl ? TextFormatFlags.Right : TextFormatFlags.Left) | (_rtl ? TextFormatFlags.RightToLeft : 0);
        // A right-to-left run that opens with a Latin figure or word ("1% low") would be drawn back to front.
        if (_rtl && text.Length > 0 && char.IsAsciiLetterOrDigit(text[0])) text = "\u200E" + text;
        TextRenderer.DrawText(g, text, font, box, color, flags);
    }

    private static GraphicsPath Round(Rectangle r, int radius)
    {
        var p = new GraphicsPath(); int d = radius * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90); p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure(); return p;
    }

    private enum Kind { Chip, Select, Section, Close }

    private sealed class Pill : Button
    {
        private readonly OverlayMenu _menu; private readonly Kind _kind; private bool _over;
        /// <summary>The chosen chip, or the open section.</summary>
        public bool On;
        /// <summary>What a section says at its far end.</summary>
        public string Value = "";
        public Pill(OverlayMenu menu, Kind kind, string text) { _menu = menu; _kind = kind; Text = text; Cursor = Cursors.Hand; SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); }
        protected override void OnMouseEnter(EventArgs e) { _over = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _over = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(Ground); g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new Rectangle(0, 0, Width - 1, Height - 1); int pad = _menu.Px(8), arrow = _menu.Px(16);
            bool lit = (_over && Enabled) || (Focused && ShowFocusCues);
            if (_kind != Kind.Section)
            {
                using var path = Round(r, _menu.Px(7));
                using var fill = new SolidBrush(_kind == Kind.Chip && On ? Chosen : Field);
                using var pen = new Pen(lit ? Yellow : _kind == Kind.Chip && On ? ChosenEdge : Edge, lit ? 1.6f : 1f);
                g.FillPath(fill, path); g.DrawPath(pen, path);
            }
            else
            {
                using var pen = new Pen(lit ? Yellow : Edge); g.DrawLine(pen, 0, Height - 1, Width, Height - 1);
            }
            switch (_kind)
            {
                case Kind.Chip: _menu.Write(g, Text, _menu.Font, On ? Yellow : Enabled ? Ink : Muted, r, true); break;
                case Kind.Close: _menu.Write(g, Text, _menu._latin, lit ? Yellow : Muted, r, true); break;
                case Kind.Select:
                    _menu.Write(g, Text, _menu.Font, Enabled ? Ink : Muted, new Rectangle(_menu.X(pad, Width - pad - arrow - pad, Width), 0, Width - pad - arrow - pad, Height));
                    Chevron(g, _menu.X(Width - arrow - pad / 2, arrow, Width) + arrow / 2, Height / 2, false, Enabled ? Muted : Edge);
                    break;
                default:
                    Chevron(g, _menu.X(0, arrow, Width) + arrow / 2, Height / 2, !On, Yellow);
                    int room = Width - arrow - pad - _menu.Px(130);
                    _menu.Write(g, Text, _menu._bold, Ink, new Rectangle(_menu.X(arrow + pad, room, Width), 0, room, Height));
                    bool figures = Value.Length > 0 && char.IsAsciiDigit(Value[0]);   // figures stay in the Latin face and order
                    var end = new Rectangle(_menu.X(Width - _menu.Px(130), _menu.Px(130), Width), 0, _menu.Px(130), Height);
                    TextRenderer.DrawText(g, Value, figures ? _menu._latin : _menu.Font, end, Muted,
                        TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | (_menu._rtl ? TextFormatFlags.Left : TextFormatFlags.Right) | (_menu._rtl && !figures ? TextFormatFlags.RightToLeft : 0));
                    break;
            }
        }
        /// <summary>Down when open, towards the text's end when closed.</summary>
        private void Chevron(Graphics g, int cx, int cy, bool closed, Color color)
        {
            int s = _menu.Px(4), way = _menu._rtl ? -1 : 1;
            using var pen = new Pen(color, 1.7f * _menu._k) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            g.DrawLines(pen, closed ? [new Point(cx - way * s / 2, cy - s), new Point(cx + way * s / 2, cy), new Point(cx - way * s / 2, cy + s)]
                : new[] { new Point(cx - s, cy - s / 2), new Point(cx, cy + s / 2), new Point(cx + s, cy - s / 2) });
        }
    }

    private sealed class Tick : CheckBox
    {
        private readonly OverlayMenu _menu;
        public Tick(OverlayMenu menu) { _menu = menu; Cursor = Cursors.Hand; SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(Ground); g.SmoothingMode = SmoothingMode.AntiAlias;
            int s = _menu.Px(17), gap = _menu.Px(9);
            var box = new Rectangle(_menu.X(1, s, Width), (Height - s) / 2, s, s);
            using (var path = Round(box, _menu.Px(4)))
            {
                using var fill = new SolidBrush(Checked ? (Enabled ? Yellow : Muted) : Field);
                using var pen = new Pen(Focused && ShowFocusCues ? Yellow : Checked ? fill.Color : Edge, Focused && ShowFocusCues ? 2f : 1f);
                g.FillPath(fill, path); g.DrawPath(pen, path);
            }
            if (Checked)
            {
                using var tick = new Pen(OnYellow, 2f * _menu._k) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
                g.DrawLines(tick, new PointF[] { new(box.X + s * .24f, box.Y + s * .52f), new(box.X + s * .43f, box.Y + s * .70f), new(box.X + s * .77f, box.Y + s * .32f) });
            }
            int room = Width - s - gap - 2;
            _menu.Write(g, Text, _menu.Font, !Enabled ? Muted : Checked ? Ink : Color.FromArgb(0xC0, 0xC6, 0xD2), new Rectangle(_menu.X(s + gap, room, Width), 0, room, Height));
        }
    }

    private sealed class DropLook : ToolStripProfessionalRenderer
    {
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) => e.Graphics.Clear(Ground);
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e) { using var pen = new Pen(Edge); e.Graphics.DrawRectangle(pen, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1); }
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e) { if (e.Item.Selected) { e.Graphics.SmoothingMode = SmoothingMode.AntiAlias; using var path = Round(new Rectangle(4, 1, e.Item.Width - 9, e.Item.Height - 3), 6); using var b = new SolidBrush(Chosen); e.Graphics.FillPath(b, path); } }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e) { e.TextColor = e.Item.ForeColor; base.OnRenderItemText(e); }
    }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        // Without a title bar, the header is what the menu is dragged by.
        if (m.Msg == 0x84 && m.Result == 1 && PointToClient(new Point(unchecked((short)(long)m.LParam), unchecked((short)((long)m.LParam >> 16)))).Y < Px(Head)) m.Result = 2;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int round = 2; _ = DwmSetWindowAttribute(Handle, 33, ref round, sizeof(int));   // Windows 11 rounds the corners; Windows 10 leaves them square
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _drop?.Dispose(); _bold.Dispose(); _latin.Dispose(); }
        base.Dispose(disposing);
    }

    private const int WmSetRedraw = 0x0B;
    [DllImport("user32.dll")] private static extern nint SendMessage(nint window, int message, nint w, nint l);
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] private static extern int SetWindowTheme(nint window, string? app, string? ids);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);
}
