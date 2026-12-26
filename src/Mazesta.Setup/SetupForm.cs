using System.Diagnostics;
namespace Mazesta.Setup;

/// <summary>The installer's window, in the app's own look (its colours, font, round keys and cards): language and theme, agreement, folder, progress and finish.
/// Persian by default. A change of language or theme rebuilds the whole window, so the layout direction and every colour follow it.</summary>
internal sealed class SetupForm : Form
{
    private int _page = -1;   // -1 language and theme, 0 agreement, 1 folder, 2 progress / finish
    private bool _busy, _done, _accepted, _desktop = true, _launch = true;
    private string _folder = Installer.DefaultFolder, _status = "", _statusKind = "";
    private int _percent;
    private string? _earlier; private bool _earlierPerUser;
    private Label? _statusLabel, _percentLabel; private Ticks? _bar;

    public SetupForm()
    {
        AutoScaleMode = AutoScaleMode.None; Ui.K = DeviceDpi / 96f;
        ClientSize = new Size(Px(760), Px(580)); StartPosition = FormStartPosition.CenterScreen; FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; DoubleBuffered = true;
        Font = Ui.Font(10f);
        Icon = Icon.ExtractAssociatedIcon(typeof(SetupForm).Assembly.Location);
        _earlier = Installer.InstalledFolder(out _earlierPerUser);
        if (_earlier is not null && !_earlierPerUser) _folder = _earlier;
        Look.Light = Installer.EarlierLight();
        FormClosing += (_, e) => { if (_busy) e.Cancel = true; };
        Rebuild();
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Ui.TitleBar(this); }

    private static int Px(float v) => Ui.Px(v);
    private static Panel Space(int height) => new() { Dock = DockStyle.Top, Height = height, BackColor = Color.Transparent };
    private Label Words(string text, Font? font = null, Color? color = null, int below = 8)
    {
        font ??= Font;
        return new() { Text = text, AutoSize = false, Dock = DockStyle.Top, ForeColor = color ?? Look.Now.Paper, Font = font, Padding = new Padding(0, 0, 0, Px(below)), BackColor = Look.Now.Ink2,
            Height = TextRenderer.MeasureText(text, font, new Size(ClientSize.Width - Px(108), 0), TextFormatFlags.WordBreak).Height + Px(below + 4) };
    }

    /// <summary>Rebuilds the window for the current page, language and theme. Nothing is positioned by pixel: docked panels, and rows as tall as their text.</summary>
    private void Rebuild()
    {
        SuspendLayout();
        foreach (Control c in Controls.Cast<Control>().ToList()) { Controls.Remove(c); c.Dispose(); }
        _statusLabel = _percentLabel = null; _bar = null;
        bool rtl = !SetupText.English;
        RightToLeft = rtl ? RightToLeft.Yes : RightToLeft.No; RightToLeftLayout = rtl;
        Text = SetupText.Title; BackColor = Look.Now.Ink; ForeColor = Look.Now.Paper; Ui.TitleBar(this);

        var footer = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Px(72), BackColor = Look.Now.Ink, Padding = new Padding(Px(16), Px(14), Px(16), 0), FlowDirection = FlowDirection.LeftToRight, WrapContents = false };
        var frame = new Panel { Dock = DockStyle.Fill, Padding = new Padding(Px(24), 0, Px(24), 0), BackColor = Look.Now.Ink };
        var body = new Card { Padding = new Padding(Px(26), Px(22), Px(26), Px(20)) }; frame.Controls.Add(body);
        Controls.Add(frame); Controls.Add(footer); Controls.Add(BuildHeader());

        // Keys sit in reading order: the primary one at the end (left in Persian, right in English). FlowDirection LeftToRight with RightToLeft=Yes mirrors by itself.
        void Foot(string text, bool primary, Action click, bool enabled = true) => footer.Controls.Add(new Key(text, primary, (_, _) => click()) { Enabled = enabled });
        if (_page < 0)
        {
            Foot(SetupText.Cancel, false, Close); Foot(SetupText.Next, true, () => Go(0));
            BuildWelcome(body);
        }
        else if (_page == 0)
        {
            Foot(SetupText.Cancel, false, Close); Foot(SetupText.Back, false, () => Go(-1)); Foot(SetupText.Next, true, () => Go(1), _accepted);
            BuildLicense(body, footer.Controls[2]);
        }
        else if (_page == 1)
        {
            Foot(SetupText.Cancel, false, Close); Foot(SetupText.Back, false, () => Go(0)); Foot(_earlier is null ? SetupText.Install : SetupText.Update, true, async () => await RunAsync());
            BuildOptions(body);
        }
        else
        {
            if (_done) Foot(SetupText.Finish, true, Finish);
            else if (!_busy) { Foot(SetupText.Close, false, Close); Foot(SetupText.Back, true, () => Go(1)); }
            BuildProgress(body);
        }
        ResumeLayout(true);
        if (footer.Controls.Count > 0) ActiveControl = footer.Controls[footer.Controls.Count - 1];
    }
    private void Go(int page) { _page = page; Rebuild(); }

    private Control BuildHeader()
    {
        var c = Look.Now;
        var row = new TableLayoutPanel { Dock = DockStyle.Top, Height = Px(92), ColumnCount = 3, RowCount = 1, Padding = new Padding(Px(26), 0, Px(26), 0), BackColor = c.Ink };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var logo = new PictureBox { Size = new Size(Px(48), Px(48)), SizeMode = PictureBoxSizeMode.Zoom, Image = Ui.Logo(), Anchor = AnchorStyles.None, BackColor = c.Ink };
        var title = new Label { Text = "Mazesta Test", Font = Ui.Font(17f, true), ForeColor = c.Paper, AutoSize = true, BackColor = c.Ink, Anchor = AnchorStyles.Left, Margin = new Padding(Px(10), 0, Px(10), 0) };
        if (!SetupText.English) title.Anchor = AnchorStyles.Right;
        var steps = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Anchor = AnchorStyles.None, BackColor = c.Ink };
        string[] names = [SetupText.StepLook, SetupText.StepLicense, SetupText.StepOptions, SetupText.StepFinish];
        for (int i = 0; i < names.Length; i++)
        {
            bool now = i == _page + 1;
            steps.Controls.Add(new Label { Text = names[i], AutoSize = true, Font = Ui.Font(9f, now), ForeColor = now ? c.Accent : i <= _page ? c.Paper2 : c.Paper3, BackColor = c.Ink, Margin = new Padding(Px(8), 0, Px(8), 0) });
        }
        row.Controls.Add(logo, 0, 0); row.Controls.Add(title, 1, 0); row.Controls.Add(steps, 2, 0);
        return row;
    }

    /// <summary>The first page: the installer's language and look, which are the ones the app then opens in (Installer.LanguageFile).</summary>
    private void BuildWelcome(Panel body)
    {
        TableLayoutPanel Pair(int height, Tile first, Tile second)
        {
            var t = new TableLayoutPanel { Dock = DockStyle.Top, Height = Px(height), ColumnCount = 2, RowCount = 1, BackColor = Look.Now.Ink2 };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50)); t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50)); t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            t.Controls.Add(first, 0, 0); t.Controls.Add(second, 1, 0); return t;
        }
        // Rebuilt after the click is over: the tile that was clicked goes with the old page.
        void Then(Action set) => BeginInvoke(() => { set(); Rebuild(); });
        body.Controls.Add(Pair(206, new Tile(SetupText.ThemeDark, !Look.Light, false, () => Then(() => Look.Light = false)), new Tile(SetupText.ThemeLight, Look.Light, true, () => Then(() => Look.Light = true))));
        body.Controls.Add(Words(SetupText.ThemeHead, Ui.Font(13f, true), below: 6));
        body.Controls.Add(Space(Px(16)));
        body.Controls.Add(Pair(66, new Tile("فارسی", !SetupText.English, null, () => Then(() => SetupText.English = false)), new Tile("English", SetupText.English, null, () => Then(() => SetupText.English = true))));
        body.Controls.Add(Words(SetupText.LanguageHead, Ui.Font(13f, true), below: 6));
    }

    private void BuildLicense(Panel body, Control next)
    {
        var c = Look.Now;
        var accept = new Switch(SetupText.Accept, _accepted, on => { _accepted = on; next.Enabled = on; }) { Dock = DockStyle.Bottom, Height = Px(44), BackColor = c.Ink2 };
        var well = new Panel { Dock = DockStyle.Fill, BackColor = c.Well, Padding = new Padding(Px(14), Px(10), Px(4), Px(10)) };
        var text = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, BackColor = c.Well, ForeColor = c.Paper, BorderStyle = BorderStyle.None, Text = SetupText.License.Replace("\r\n", "\n").Replace("\n", "\r\n"),
            Font = Ui.Font(9.5f), RightToLeft = SetupText.English ? RightToLeft.No : RightToLeft.Yes, TabStop = true };
        Ui.ScrollBar(text); well.Controls.Add(text);
        body.Controls.Add(well); body.Controls.Add(accept); body.Controls.Add(Words(SetupText.LicenseLede, color: c.Paper2)); body.Controls.Add(Words(SetupText.LicenseHead, Ui.Font(13f, true), below: 4));
    }

    private void BuildOptions(Panel body)
    {
        var c = Look.Now;
        var folder = new TextBox { Text = _folder, BackColor = c.Well, ForeColor = c.Paper, BorderStyle = BorderStyle.FixedSingle, RightToLeft = RightToLeft.No, Margin = new Padding(Px(8), Px(3), Px(8), Px(3)), Anchor = AnchorStyles.Left | AnchorStyles.Right };
        folder.TextChanged += (_, _) => _folder = folder.Text;
        var browse = new Key(SetupText.Browse, false, (_, _) =>
        {
            using var d = new FolderBrowserDialog { SelectedPath = _folder, ShowNewFolderButton = true };
            if (d.ShowDialog(this) == DialogResult.OK) folder.Text = d.SelectedPath;
        }) { Margin = new Padding(0), Anchor = AnchorStyles.None };
        var rowFolder = new TableLayoutPanel { Dock = DockStyle.Top, Height = Px(48), ColumnCount = 3, RowCount = 1, BackColor = c.Ink2 };
        rowFolder.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); rowFolder.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); rowFolder.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        rowFolder.Controls.Add(new Label { Text = SetupText.Folder, AutoSize = true, Anchor = AnchorStyles.None, ForeColor = c.Paper2, Margin = new Padding(0) }, 0, 0); rowFolder.Controls.Add(folder, 1, 0); rowFolder.Controls.Add(browse, 2, 0);

        // Added bottom-up: Dock=Top stacks in the reverse order of adding.
        body.Controls.Add(Words(_status, color: _statusKind == "error" ? c.Fail : c.Paper2, below: 4));
        body.Controls.Add(Words(SetupText.Admin, color: c.Paper3, below: 4));
        body.Controls.Add(Space(Px(6)));
        body.Controls.Add(new Switch(SetupText.Launch, _launch, on => _launch = on) { Height = Px(38), BackColor = c.Ink2 });
        body.Controls.Add(new Switch(SetupText.Desktop, _desktop, on => _desktop = on) { Height = Px(38), BackColor = c.Ink2 });
        body.Controls.Add(Space(Px(8)));
        if (_earlier is not null) body.Controls.Add(Words(_earlierPerUser ? SetupText.MovedNote : SetupText.UpdateNote, color: c.Accent));
        body.Controls.Add(rowFolder);
        body.Controls.Add(Words(SetupText.Lede, color: c.Paper2, below: 12));
        body.Controls.Add(Words(SetupText.OptionsHead, Ui.Font(13f, true), below: 6));
    }

    private void BuildProgress(Panel body)
    {
        var c = Look.Now;
        _statusLabel = Words(_status, color: _statusKind == "error" ? c.Fail : c.Paper2, below: 4); _statusLabel.Height = Math.Max(_statusLabel.Height, Px(96));   // room for a longer line that comes later
        _bar = new Ticks { Height = Px(18), Percent = _percent, BackColor = c.Ink2 };
        _percentLabel = new Label { Text = _percent + "%", Dock = DockStyle.Top, Height = Px(72), Font = Ui.Font(30f, true), ForeColor = c.Paper, BackColor = c.Ink2, TextAlign = ContentAlignment.MiddleLeft };
        body.Controls.Add(_statusLabel); body.Controls.Add(Space(Px(14))); body.Controls.Add(_bar); body.Controls.Add(_percentLabel); body.Controls.Add(Space(Px(40)));
        body.Controls.Add(Words(_earlier is null ? SetupText.Title : SetupText.UpdateTitle, Ui.Font(13f, true), below: 6));
    }

    private void Progress((int Percent, string Text) p)
    {
        _percent = p.Percent; _status = p.Text; _statusKind = "";
        if (_statusLabel is not null) _statusLabel.Text = _status;
        if (_percentLabel is not null) _percentLabel.Text = _percent + "%";
        if (_bar is not null) _bar.Percent = _percent;
    }

    private async Task RunAsync()
    {
        if (!Installer.HasPayload) { Fail_(SetupText.NoPayload); return; }
        var state = Installer.Check(_folder);
        if (state == Installer.FolderState.Bad) { Fail_(SetupText.BadFolder); return; }
        // Always, not only when the app or tray runs: the lights' server can be left on its own.
        string target = _folder;
        if (!await Task.Run(() => Installer.CloseRunning(target))) { Fail_(SetupText.Running); return; }
        bool foreign = state == Installer.FolderState.Foreign;
        if (foreign && MessageBox.Show(this, SetupText.NotEmptyAsk, SetupText.Title, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2,
                SetupText.English ? 0 : MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign) != DialogResult.Yes) return;
        _busy = true; _done = false; _page = 2; _percent = 0; _status = SetupText.Preparing; _statusKind = ""; Rebuild();
        string folder = _folder; bool desktop = _desktop;
        var progress = new Progress<(int Percent, string Text)>(Progress);
        Progress((1, SetupText.Restore));
        if (!await Task.Run(RestorePoint.Create) && MessageBox.Show(this, SetupText.RestoreFailedAsk, SetupText.Title, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2,
                SetupText.English ? 0 : MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign) != DialogResult.Yes)
        { _busy = false; _page = 1; Fail_(SetupText.RestoreStopped); return; }
        try
        {
            bool web = await Task.Run(() => Installer.Install(folder, desktop, foreign, progress));
            _done = true; _busy = false; _percent = 100; _status = web ? SetupText.Done : SetupText.DoneNoWebView; _statusKind = web ? "" : "error";
            Rebuild();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException or PlatformNotSupportedException or System.Runtime.InteropServices.COMException or System.Security.SecurityException)
        {
            _busy = false; _status = SetupText.Failed(e.Message); _statusKind = "error"; Rebuild();
        }
    }

    private void Fail_(string text) { _status = text; _statusKind = "error"; Rebuild(); }

    private void Finish()
    {
        if (_launch)
        {
            try { Process.Start(new ProcessStartInfo(Path.Combine(Path.GetFullPath(_folder), Installer.AppExe)) { UseShellExecute = true, WorkingDirectory = Path.GetFullPath(_folder) }); }
            catch (System.ComponentModel.Win32Exception) { }
        }
        Close();
    }
}
