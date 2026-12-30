using System.Drawing; using System.Drawing.Drawing2D; using System.IO; using System.Windows.Forms;
namespace Mazesta.App;

/// <summary>What is shown natively while there is no page: Mazesta's mark, its name, a line of text and the app's ruler ticks with a light running along them.
/// In the app's own theme. The window has it until its page has drawn, and <see cref="UpdatingWindow"/> while an update is put in place.</summary>
internal sealed class LoadingPanel : Control
{
    private const int Ticks = 40;
    private readonly System.Windows.Forms.Timer _tick = new() { Interval = 30 };
    private readonly Color _ink, _paper, _muted, _on, _off; private string _text; private readonly Image? _logo; private float _phase;
    public static Color Ink(bool light) => light ? Color.FromArgb(0xD8, 0xD6, 0xCC) : Color.FromArgb(0x14, 0x14, 0x13);
    public LoadingPanel(bool light, string text)
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        (_ink, _paper, _muted, _on, _off) = light ? (Ink(true), Color.FromArgb(0x1C, 0x20, 0x24), Color.FromArgb(0x3B, 0x40, 0x46), Color.FromArgb(0x76, 0x50, 0x00), Color.FromArgb(0xB5, 0xB1, 0xA2))
            : (Ink(false), Color.FromArgb(0xF2, 0xF0, 0xE9), Color.FromArgb(0xC0, 0xBD, 0xB3), Color.FromArgb(0xFD, 0xD4, 0x00), Color.FromArgb(0x45, 0x45, 0x3F));
        BackColor = _ink; _text = text; Dock = DockStyle.Fill;
        // Copied into memory: an update moves the file away while it is shown.
        try { using var file = Image.FromFile(Path.Combine(AppContext.BaseDirectory, "wwwroot", "img", "logo.png")); _logo = new Bitmap(file); } catch (Exception e) when (e is IOException or OutOfMemoryException or ArgumentException) { }
        _tick.Tick += (_, _) => { _phase = (_phase + 0.7f) % (Ticks * 1.4f); Invalidate(); }; _tick.Start();
    }
    public void Stop() => _tick.Stop();
    public void Say(string text) { _text = text; Invalidate(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit; g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        float k = DeviceDpi / 96f, cx = Width / 2f, cy = Height / 2f; bool rtl = Desktop.Localization.Loc.IsRtl;
        using var other = new FontFamily("Segoe UI"); var face = Desktop.Views.OverlayRenderer.PersianFace ?? other;
        using var title = new Font(face, 22 * k, FontStyle.Bold, GraphicsUnit.Pixel); using var body = new Font(face, 13.5f * k, GraphicsUnit.Pixel);
        using var paper = new SolidBrush(_paper); using var muted = new SolidBrush(_muted); using var on = new SolidBrush(_on); using var off = new SolidBrush(_off);
        using var center = new StringFormat { Alignment = StringAlignment.Center }; if (rtl) center.FormatFlags |= StringFormatFlags.DirectionRightToLeft;
        if (_logo is not null) g.DrawImage(_logo, cx - 32 * k, cy - 104 * k, 64 * k, 64 * k);
        g.DrawString("Mazesta Test", title, paper, cx, cy - 28 * k, center);
        g.DrawString(_text, body, muted, new RectangleF(0, cy + 14 * k, Width, 26 * k), center);
        float x = cx - Ticks * 3 * k, y = cy + 54 * k;
        for (int i = 0; i < Ticks; i++) { float behind = _phase - i; g.FillRectangle(behind is >= 0 and < Ticks * 0.3f ? on : off, x + (rtl ? Ticks - 1 - i : i) * 6 * k, y, 2 * k, 14 * k); }
    }
    protected override void Dispose(bool disposing) { if (disposing) { _tick.Dispose(); _logo?.Dispose(); } base.Dispose(disposing); }
}

/// <summary>The small window that says an update is being put in place: between the old app closing and the new one opening there was nothing on the screen.
/// It runs on a thread of its own, as the work holds the process's first one.</summary>
internal sealed class UpdatingWindow : Form
{
    private UpdatingWindow(bool light, string text)
    {
        AutoScaleMode = AutoScaleMode.None; float k = DeviceDpi / 96f; ClientSize = new Size((int)(460 * k), (int)(270 * k)); StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.None; TopMost = true; Text = "Mazesta Test"; BackColor = LoadingPanel.Ink(light); Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!);
        Controls.Add(new LoadingPanel(light, text));
        using var round = new GraphicsPath(); float d = 40 * k, w = ClientSize.Width, h = ClientSize.Height;
        round.AddArc(0, 0, d, d, 180, 90); round.AddArc(w - d, 0, d, d, 270, 90); round.AddArc(w - d, h - d, d, d, 0, 90); round.AddArc(0, h - d, d, d, 90, 90); round.CloseFigure(); Region = new Region(round);
    }
    /// <summary>Shows it; the returned action takes it away. An update never fails for want of its window.</summary>
    public static Action Show(bool light, string text)
    {
        UpdatingWindow? form = null; using var up = new ManualResetEventSlim();
        var thread = new Thread(() =>
        {
            try { form = new UpdatingWindow(light, text); form.Shown += (_, _) => up.Set(); Application.Run(form); }
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or ArgumentException or System.Runtime.InteropServices.ExternalException) { form = null; }
            finally { try { up.Set(); } catch (ObjectDisposedException) { } }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); up.Wait(5000);
        return () => { try { form?.BeginInvoke(form.Close); thread.Join(2000); } catch (InvalidOperationException) { } };
    }
}
