using System.Drawing.Drawing2D; using System.Runtime.InteropServices;
namespace Mazesta.Tray;

/// <summary>
/// The frame of every window of the tray, the one the quick search came with: no title bar of Windows', a panel of dark glass with a thin edge and round corners,
/// moved by its header (<see cref="Theme.Banner"/>) and sized by the margin round the content. What a click elsewhere, Esc or closing does stays each window's own.
/// </summary>
internal class Popup : Form
{
    private bool _sizable = true;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)] protected bool Sizable { get => _sizable; init => _sizable = value; }
    /// <summary>Off for the windows full of text boxes: Windows paints those itself, and on glass they show as patches inside their frames.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)] protected bool Glassy { get; init; } = true;
    protected int U(int px) => LogicalToDeviceUnits(px);

    public Popup()
    {
        AutoScaleMode = AutoScaleMode.Dpi; Font = Theme.Reg(10f); BackColor = Theme.Ink; ForeColor = Theme.Paper; FormBorderStyle = FormBorderStyle.None; Padding = new Padding(U(4));
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application;
    }

    // without a frame Windows forgets that a window can be minimised from its taskbar button and has a system menu (Alt+Space)
    protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ClassStyle |= 0x20000 /* CS_DROPSHADOW */; if (ShowInTaskbar) p.Style |= 0x80000 /* WS_SYSMENU */ | 0x20000 /* WS_MINIMIZEBOX */ | (MaximizeBox ? 0x10000 : 0); return p; } }
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.RoundCorners(Handle); Glass(); }

    // The window is dark glass: Windows blurs what is behind it under this tint, and what GDI paints lies on top. Where Windows cannot (an older one, transparency switched off) the window is plain dark as before.
    private unsafe void Glass()
    {
        if (!Glassy || SystemInformation.HighContrast) return;
        var look = new Accent { State = 4 /* acrylic */, Flags = 2, Tint = 0xC8000000 /* ABGR */ }; var data = new Composition { Attribute = 19 /* WCA_ACCENT_POLICY */, Data = (nint)(&look), Size = sizeof(Accent) }; SetWindowCompositionAttribute(Handle, ref data);
    }
    private struct Accent { public int State, Flags; public uint Tint; public int Animation; }
    private struct Composition { public int Attribute; public nint Data; public int Size; }
    [DllImport("user32.dll")] private static extern int SetWindowCompositionAttribute(nint window, ref Composition data);
    protected override void OnLayout(LayoutEventArgs e) { base.OnLayout(e); Invalidate(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e); using var edge = new Pen(Theme.Line); e.Graphics.DrawRectangle(edge, 0, 0, Width - 1, Height - 1);
        foreach (Control c in Controls) if (c is HairLine { Visible: true }) e.Graphics.DrawLine(edge, 0, c.Top, Width, c.Top);   // the lines reach the window's edge across the sizing margin
    }

    /// <summary>Moves the window with the mouse, from whatever part of it stands for a title bar.</summary>
    internal void Drag() { if (WindowState == FormWindowState.Maximized) return; ReleaseCapture(); SendMessage(Handle, 0xA1 /* WM_NCLBUTTONDOWN */, 2 /* HTCAPTION */, 0); }

    internal void ToggleMax() { if (!MaximizeBox || !_sizable) return; Room(); WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized; }

    // a window without a frame would cover the taskbar when maximised
    private void Room() { var s = Screen.FromControl(this); MaximizedBounds = new Rectangle(s.WorkingArea.X - s.Bounds.X, s.WorkingArea.Y - s.Bounds.Y, s.WorkingArea.Width, s.WorkingArea.Height); }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x112 /* WM_SYSCOMMAND */ && (m.WParam & 0xFFF0) == 0xF030 /* SC_MAXIMIZE */) { if (!MaximizeBox || !_sizable) return; Room(); }
        base.WndProc(ref m);
        if (m.Msg != 0x84 /* WM_NCHITTEST */ || !_sizable || WindowState != FormWindowState.Normal) return;
        var p = PointToClient(new Point((short)(m.LParam & 0xFFFF), (short)((m.LParam >> 16) & 0xFFFF))); int b = Padding.Left, x = p.X < b ? 1 : p.X >= Width - b ? 2 : 0, y = p.Y < b ? 3 : p.Y >= Height - b ? 6 : 0;
        if (x + y > 0) m.Result = 9 + x + y;   // HTLEFT 10, HTRIGHT 11, HTTOP 12 (its corners 13 and 14), HTBOTTOM 15 (16 and 17)
    }

    /// <summary>Opened by a shortcut, a menu or Explorer while another program is in front: Windows lets a background window come forward only when it joins that program's input for a moment.</summary>
    internal static void Front(Form f)
    {
        uint front = GetWindowThreadProcessId(GetForegroundWindow(), out _), me = GetCurrentThreadId();
        bool joined = front != 0 && front != me && AttachThreadInput(me, front, true), top = f.TopMost;
        try { SetForegroundWindow(f.Handle); f.Activate(); } finally { if (joined) AttachThreadInput(me, front, false); }
        // raised too: behind a full-screen window the foreground call can give this one the keyboard and leave it unseen
        f.TopMost = true; f.TopMost = top;
    }

    /// <summary>
    /// Hides the window when the user goes to another one. Asked of Windows while it is open, not the Deactivate event: on the way to the front Windows can take the focus back for a moment
    /// and return it without a word, and the window then closed unseen, or never heard again that it was left.
    /// </summary>
    protected void HideWhenLeft(Func<bool>? stay = null)
    {
        var look = new System.Windows.Forms.Timer { Interval = 100 }; long shown = 0; bool came = false;
        VisibleChanged += (_, _) => { shown = Environment.TickCount64; came = false; look.Enabled = Visible; }; Disposed += (_, _) => look.Dispose();
        look.Tick += (_, _) =>
        {
            nint front = GetForegroundWindow(); if (front == Handle) { came = true; return; }
            if (front == 0 || stay?.Invoke() == true) return;
            if (Environment.TickCount64 - shown < 700) Front(this); else if (came) Hide();
        };
    }

    /// <summary>A question (or, without <paramref name="yes"/>, a message) in the same look; "no" is what Enter and Esc choose.</summary>
    /// <param name="owner">Null when no window of ours is open (the round menu has closed): in the middle of the screen, in front.</param>
    public static bool Ask(IWin32Window? owner, string glyph, string title, string text, string? yes, string no)
    {
        using var f = new Popup { Sizable = false, Text = title, ShowInTaskbar = false, StartPosition = owner is null ? FormStartPosition.CenterScreen : FormStartPosition.CenterParent, ClientSize = new Size(440, 200) };
        var refuse = Theme.Button(no); refuse.DialogResult = DialogResult.Cancel; var bar = Foot(); bar.Controls.Add(refuse); f.AcceptButton = f.CancelButton = refuse;
        if (yes is not null) { var go = Theme.Button(yes, true); go.DialogResult = DialogResult.OK; bar.Controls.Add(go); }
        var body = new Label { Dock = DockStyle.Fill, Text = text, RightToLeft = TrayText.Dir, Padding = new Padding(f.U(16), f.U(14), f.U(16), f.U(8)) };
        f.Controls.Add(body); f.Controls.Add(new HairLine(DockStyle.Bottom)); f.Controls.Add(bar); f.Controls.Add(new HairLine(DockStyle.Top)); f.Controls.Add(Theme.Banner(glyph, title));
        int wide = f.ClientSize.Width - f.U(40), high = TextRenderer.MeasureText(text, f.Font, new Size(wide, 0), TextFormatFlags.WordBreak | (TrayText.Rtl ? TextFormatFlags.RightToLeft : 0)).Height;
        f.ClientSize = new Size(f.ClientSize.Width, high + f.U(28 + 44 + 52 + 10)); f.Shown += (_, _) => { if (owner is null) Front(f); refuse.Focus(); };
        return f.ShowDialog(owner) == DialogResult.OK;
    }

    /// <summary>The bar of buttons along a window's foot.</summary>
    public static FlowLayoutPanel Foot() => new() { Dock = DockStyle.Bottom, Height = 52, Padding = new Padding(8, 5, 8, 5), RightToLeft = TrayText.Dir };

    [DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [DllImport("user32.dll")] private static extern nint SendMessage(nint window, int msg, nint wp, nint lp);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint process);
    [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint attach, uint to, bool on);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint window);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
}

/// <summary>The thin line between two parts of a <see cref="Popup"/>.</summary>
internal sealed class HairLine : Panel { public HairLine(DockStyle side) { Dock = side; Height = 1; BackColor = Theme.Line; } }

/// <summary>The menus (the tray's, a list's right-click, the round menu's) in the windows' look, set once for all of them at the start.</summary>
internal sealed class MenuLook : ToolStripProfessionalRenderer
{
    private static readonly Font Text = Theme.Reg(9.5f), Tick = new("Segoe MDL2 Assets", 9f);

    protected override void Initialize(ToolStrip strip)
    {
        base.Initialize(strip); if (strip is not ToolStripDropDown menu) return;
        strip.BackColor = Theme.Ink; strip.ForeColor = Theme.Paper; if (strip is ToolStripDropDownMenu) { strip.Font = Text; strip.Padding = new Padding(2, 5, 2, 5); }
        if (menu.IsHandleCreated) Theme.RoundCorners(menu.Handle); else menu.HandleCreated += (_, _) => Theme.RoundCorners(menu.Handle);
    }
    protected override void InitializeItem(ToolStripItem item) { base.InitializeItem(item); if (item is ToolStripMenuItem) item.Padding = new Padding(2, 4, 2, 4); }
    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) => e.Graphics.Clear(Theme.Ink);
    protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) { }
    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e) { using var pen = new Pen(Theme.Line); e.Graphics.DrawRectangle(pen, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1); }
    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        if (!e.Item.Selected || !e.Item.Enabled) return;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias; using var path = Theme.RoundRect(new Rectangle(4, 1, e.Item.Width - 9, e.Item.Height - 3), 9); using var b = new SolidBrush(Theme.Select); e.Graphics.FillPath(b, path); e.Graphics.SmoothingMode = SmoothingMode.Default;
    }
    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e) { e.TextColor = !e.Item.Enabled ? Theme.Paper2 : e.Item is ToolStripMenuItem { Checked: true } ? Theme.Yellow : Theme.Paper; base.OnRenderItemText(e); }
    protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e) => TextRenderer.DrawText(e.Graphics, "\uE73E", Tick, e.ImageRectangle, Theme.Yellow, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e) { e.ArrowColor = Theme.Paper2; base.OnRenderArrow(e); }
    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e) { using var pen = new Pen(Theme.Line); int y = e.Item.Height / 2; e.Graphics.DrawLine(pen, 10, y, e.Item.Width - 10, y); }
}
