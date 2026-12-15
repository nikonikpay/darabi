using System.Drawing; using System.Windows.Forms;
using Mazesta.Core.Overlay; using Mazesta.Desktop.Localization; using Mazesta.Desktop.Services; using Mazesta.Desktop.ViewModels;
namespace Mazesta.Desktop.Views;

/// <summary>
/// The overlay's own menu, opened by its shortcut over a game (borderless or windowed): the look, the set of items, size and solidity, and each item
/// on or off with the way its chart is drawn. Every change shows on the overlay at once and is saved. Esc or the shortcut again closes it.
/// </summary>
public sealed class OverlayMenu : Form
{
    private static readonly Color Ground = Color.FromArgb(0x18, 0x1E, 0x26), Field = Color.FromArgb(0x24, 0x2B, 0x36), Yellow = Color.FromArgb(0xFD, 0xD4, 0x00);
    private readonly OverlayService _overlay; private readonly float _k;
    private readonly ComboBox _look, _set, _size; private readonly FlowLayoutPanel _items; private readonly Label _note;
    private bool _filling;

    public OverlayMenu(OverlayService overlay)
    {
        _overlay = overlay;
        Text = Loc.Get("Overlay_Menu_Title"); BackColor = Ground; ForeColor = Color.White; Font = Loc.IsRtl && OverlayRenderer.PersianFace is { } fa ? new Font(fa, 9.5f) : new Font("Bahnschrift", 9.5f);   // a family Windows lacks falls back by itself
        KeyPreview = true;
        FormBorderStyle = FormBorderStyle.SizableToolWindow; TopMost = true; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
        RightToLeft = Loc.IsRtl ? RightToLeft.Yes : RightToLeft.No; RightToLeftLayout = Loc.IsRtl; AutoScaleMode = AutoScaleMode.None;
        _k = DeviceDpi / 96f;
        var area = Screen.PrimaryScreen?.WorkingArea ?? Screen.GetWorkingArea(Point.Empty);
        ClientSize = new Size(Px(380), Math.Min(Px(700), area.Height - Px(80)));
        Location = new Point(area.Right - Width - Px(16), area.Top + Px(40));

        var head = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, Padding = new Padding(Px(10), Px(8), Px(10), Px(4)) };
        head.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); head.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        ComboBox Row(string key)
        {
            var box = Combo(); box.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            head.Controls.Add(new Label { Text = Loc.Get(key), AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, Px(6), Px(10), 3) });
            head.Controls.Add(box); return box;
        }
        _look = Row("Overlay_Menu_Look"); _set = Row("Overlay_Menu_Set"); _size = Row("Web_Overlay_Size");
        _note = new Label { AutoSize = true, ForeColor = Yellow, MaximumSize = new Size(Px(350), 0), Text = Loc.Get("Overlay_Menu_Fixed"), Margin = new Padding(3, Px(6), 3, 3) };
        head.Controls.Add(_note); head.SetColumnSpan(_note, 2);
        _items = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(Px(10), 0, Px(10), Px(10)) };
        Controls.Add(_items); Controls.Add(head);

        _look.SelectedIndexChanged += (_, _) => Apply(() => _overlay.SetLayout(((Choice)_look.SelectedItem!).Id));
        _set.SelectedIndexChanged += (_, _) => Apply(() => _overlay.UsePreset(((Choice)_set.SelectedItem!).Id));
        _size.SelectedIndexChanged += (_, _) => Apply(() => _overlay.SetScale(double.Parse(((Choice)_size.SelectedItem!).Id, System.Globalization.CultureInfo.InvariantCulture)));
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Close(); };
        Fill();
    }

    private int Px(int dips) => (int)Math.Round(dips * _k);
    private sealed record Choice(string Id, string Name) { public override string ToString() => Name; }
    private static ComboBox Combo() => new() { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, BackColor = Field, ForeColor = Color.White };

    private void Apply(Action change)
    {
        if (_filling) return;
        change(); _overlay.NotifyChanged();
        BeginInvoke(Fill);
    }

    private static void Pick(ComboBox box, IEnumerable<Choice> choices, string current)
    {
        box.Items.Clear();
        foreach (var c in choices) box.Items.Add(c);
        box.SelectedIndex = box.Items.Cast<Choice>().ToList().FindIndex(c => c.Id == current);
    }

    /// <summary>The controls as the settings are now.</summary>
    private void Fill()
    {
        _filling = true;
        Pick(_look, OverlayViewModel.Layouts.Select(l => new Choice(l, Loc.Get("Overlay_Look_" + l))), _overlay.Layout);
        var sets = OverlayCatalog.Presets.Keys.Select(p => new Choice(p, Loc.Get("Web_Overlay_Preset_" + p))).Concat(_overlay.UserPresets.Select(n => new Choice("user:" + n, n)));
        if (_overlay.Preset == "custom") sets = sets.Append(new Choice("custom", Loc.Get("Web_Overlay_Preset_custom")));
        Pick(_set, sets, _overlay.Preset);
        Pick(_size, [new("0.85", Loc.Get("Web_Overlay_Small")), new("1", Loc.Get("Web_Overlay_Normal")), new("1.2", Loc.Get("Web_Overlay_Large")), new("1.5", Loc.Get("Web_Overlay_XLarge"))],
            _overlay.Scale.ToString(System.Globalization.CultureInfo.InvariantCulture));
        bool fixedSet = OverlayViewModel.HasFixedSet(_overlay.Layout);
        _note.Visible = fixedSet;

        int scroll = -_items.AutoScrollPosition.Y;
        _items.SuspendLayout();
        foreach (Control c in _items.Controls.Cast<Control>().ToList()) c.Dispose();
        var chosen = _overlay.Items;
        OverlayPart? part = null;
        foreach (var (item, label) in _overlay.Available().OrderBy(i => i.Item.Part))
        {
            if (item.Part != part) { part = item.Part; _items.Controls.Add(new Label { Text = Loc.Get("Overlay_Part_" + part), AutoSize = true, ForeColor = Yellow, Font = new Font(Font, FontStyle.Bold), Margin = new Padding(3, Px(10), 3, Px(3)) }); }
            var choice = chosen.FirstOrDefault(c => c.Id == item.Id);
            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            var on = new CheckBox { Text = label, Checked = choice is not null, Width = Px(210), AutoEllipsis = true, Margin = new Padding(3, Px(4), 3, 0) };
            var style = Combo(); style.Width = Px(110); style.Enabled = choice is not null;
            var styles = new List<Choice> { new("", Loc.Get("Overlay_Chart_None")), new("line", Loc.Get("Overlay_Chart_Line")), new("bars", Loc.Get("Overlay_Chart_Bars")) };
            if (item.FixedMax is not null) styles.Add(new("ring", Loc.Get("Overlay_Chart_Ring")));
            Pick(style, styles, choice is { Chart: true } ? choice.Style ?? "line" : "");
            void Changed() => Apply(() => { string s = style.SelectedItem is Choice k ? k.Id : ""; _overlay.SetItem(item.Id, on.Checked, s.Length > 0, s.Length > 0 ? s : null); });
            on.CheckedChanged += (_, _) => Changed(); style.SelectedIndexChanged += (_, _) => Changed();
            row.Controls.Add(on); row.Controls.Add(style); row.Enabled = !fixedSet;
            _items.Controls.Add(row);
        }
        _items.ResumeLayout();
        _items.AutoScrollPosition = new Point(0, scroll);
        _filling = false;
    }
}
