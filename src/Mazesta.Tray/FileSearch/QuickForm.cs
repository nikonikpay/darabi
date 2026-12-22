using System.Diagnostics; using System.Drawing.Drawing2D; using System.Globalization; using System.Runtime.InteropServices; using System.Windows.Forms.Automation; using Mazesta.Core.Search;
namespace Mazesta.Tray.FileSearch;

/// <summary>
/// The search for everything (Ctrl+Space): one box in the middle of the screen; the best match, programs, pages of Windows and Mazesta's own tools first, then
/// every matching file with its folder, size and date (the index is <see cref="SearchForm"/>'s). It hides when another
/// window is clicked. The keyboard stays in the box; the list is only moved and drawn, its headings are rows no key or click can choose. Tab opens the filters:
/// with one set, only files are listed, also with nothing typed. What was opened before comes first among what fits.
/// Ctrl+P shows what is in the chosen file beside the list (<see cref="QuickPreview"/>). It has a look of its own, drawn here: two lines a row, small headings, key caps, no buttons or columns.
/// </summary>
internal sealed class QuickForm : Form
{
    private const int Max = 5000;
    internal static readonly Color Back = Color.FromArgb(0x22, 0x23, 0x27), Line = Color.FromArgb(0x39, 0x3A, 0x40), Text1 = Color.FromArgb(0xF3, 0xF1, 0xEA), Text2 = Color.FromArgb(0xA9, 0xA7, 0x9F), Chosen = Color.FromArgb(0x3A, 0x34, 0x17),
        Cap = Color.FromArgb(0x30, 0x31, 0x38), CapEdge = Color.FromArgb(0x45, 0x46, 0x4D), CapText = Color.FromArgb(0xD8, 0xD6, 0xCE);
    private const int ListWidth = 720, PreviewWidth = 320;
    private static readonly Font Glyphs = new("Segoe MDL2 Assets", 14f), Name1 = Theme.Reg(10.5f), Small = Theme.Reg(9f), Caps = new("Consolas", 8.25f);
    private static readonly string[] KindGlyphs = ["\uE8A5", "\uEB9F", "\uE714", "\uE8D6", "\uF012", "\uECAA", "\uE943"];   // as SearchForm.Kinds
    private const TextFormatFlags OneLine = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
    // asked each time: the language can change while the tray runs
    private static TextFormatFlags Lead => OneLine | (TrayText.Rtl ? TextFormatFlags.Right : TextFormatFlags.Left);
    private static TextFormatFlags Trail => OneLine | (TrayText.Rtl ? TextFormatFlags.Left : TextFormatFlags.Right);
    private static TextFormatFlags Read => TrayText.Rtl ? TextFormatFlags.RightToLeft : 0;
    private readonly DriveSet _drives; private readonly ShellApps _apps; private readonly IReadOnlyList<(QuickItem Item, Action Run)> _tools; private readonly IReadOnlyList<QuickItem> _pages = QuickPages.Items(TrayText.Fa);
    private readonly TextBox _box; private readonly Rows _list; private readonly Label _notice; private readonly Canvas _foot; private readonly Panel _filters; private readonly Control[] _rules; private string _status = ""; private Rectangle _tabHint, _previewHint; private readonly QuickPreview _preview; private readonly Panel _side; private readonly QuickUses _uses; private readonly Action _keep;
    private List<Used> _used = [];   // the files opened before that are still there, most used first
    private readonly Action _changed;
    // the rows: headings (text) and items first, then the files' heading and the files
    private List<object> _top = []; private List<(FileIndex Index, int Entry)> _hits = []; private int _sel = -1, _total; private string _shown = ""; private int[] _tops = [0];   // where each of the first rows starts; the last one is where the files' heading does
    private readonly Dictionary<int, FileRow> _rows = []; private readonly Dictionary<string, Bitmap?> _icons = new(StringComparer.OrdinalIgnoreCase);
    private CancellationTokenSource? _cts; private bool _pending, _dialog; private bool? _go;   // _go: Enter was pressed before the matches of the last letter came (true: the folder)
    private int _sortCol = -1; private bool _sortUp;
    private bool? _dirs; private HashSet<string>? _exts; private string? _scope; private (ScopeState State, string Path)? _problem; private readonly List<List<CheckBox>> _groups = [];
    private readonly CheckBox _whole, _pick; private readonly CheckBox[] _drive; private readonly string[] _roots;

    private sealed record Used(string Path, bool Dir, long Size, long Ticks);
    private sealed record FileRow(string Path, string Name, string Folder, string Size, string Date, string Glyph, Bitmap? Icon, bool Dir);
    private class Canvas : Control { public Canvas() { DoubleBuffered = true; ResizeRedraw = true; SetStyle(ControlStyles.Selectable, false); TabStop = false; } public override Rectangle DisplayRectangle => Rectangle.FromLTRB(Padding.Left, Padding.Top, Width - Padding.Right, Height - Padding.Bottom); }

    /// <summary>The list: only its place, its thin scroll bar and the mouse on that; the form draws the rows, which are not all of one height.</summary>
    private sealed class Rows : Canvas
    {
        private int _extent, _at, _grab = -1;
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)] public int Extent { get => _extent; set { _extent = value; At = _at; Invalidate(); } }
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)] public int At { get => _at; set { int v = Math.Clamp(value, 0, Math.Max(0, _extent - Height)); if (v != _at) { _at = v; Invalidate(); } } }
        private Rectangle Thumb
        {
            get
            {
                if (_extent <= Height || Height == 0) return Rectangle.Empty;
                int w = LogicalToDeviceUnits(5), h = Math.Max(LogicalToDeviceUnits(32), (int)((long)Height * Height / _extent));
                return new(TrayText.Rtl ? 1 : Width - w - 1, (int)((long)(Height - h) * _at / (_extent - Height)), w, h);
            }
        }
        public bool OnBar(int x) => !Thumb.IsEmpty && (TrayText.Rtl ? x < LogicalToDeviceUnits(8) : x >= Width - LogicalToDeviceUnits(8));
        protected override void OnResize(EventArgs e) { base.OnResize(e); At = _at; }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (!OnBar(e.X)) { base.OnMouseDown(e); return; }
            var t = Thumb; _grab = e.Y >= t.Y && e.Y < t.Bottom ? e.Y - t.Y : t.Height / 2; OnMouseMove(e);
        }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (_grab >= 0 && Thumb is { IsEmpty: false } t && Height > t.Height) At = (int)((long)(e.Y - _grab) * (_extent - Height) / (Height - t.Height)); }
        protected override void OnMouseUp(MouseEventArgs e) { if (_grab >= 0) _grab = -1; else base.OnMouseUp(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e); if (Thumb is not { IsEmpty: false } t) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias; using var path = Theme.RoundRect(t, t.Width / 2); using var fill = new SolidBrush(CapEdge); e.Graphics.FillPath(fill, path);
        }
    }
    private int U(int px) => LogicalToDeviceUnits(px);
    private int Files => _hits.Count > 0 ? _top.Count : -1;   // the files' heading
    private int Count => _top.Count + (_hits.Count > 0 ? _hits.Count + 1 : 0);
    private bool Filtered => _scope is not null || _dirs is not null || _exts is not null;

    public QuickForm(DriveSet drives, ShellApps apps, IReadOnlyList<(QuickItem Item, Action Run)> tools, QuickUses uses, Action keep)
    {
        _uses = uses; _keep = keep; _drives = drives; _apps = apps; _tools = tools;
        Theme.Window(this); Text = TrayText.Quick; BackColor = Back; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; KeyPreview = true; Padding = new Padding(U(4)); MinimumSize = new Size(U(520), U(320));
        _box = new TextBox { Dock = DockStyle.Fill, Font = Theme.Reg(13.5f), AccessibleName = TrayText.Quick, BorderStyle = BorderStyle.None, BackColor = Back, ForeColor = Text1, RightToLeft = TrayText.Dir };
        var top = new Canvas { Dock = DockStyle.Top, Height = U(52) }; int space = (top.Height - _box.PreferredHeight) / 2, lead = U(50), trail = U(64); top.Padding = new Padding(TrayText.Rtl ? trail : lead, space, TrayText.Rtl ? lead : trail, space);
        _box.HandleCreated += (_, _) => SendMessage(_box.Handle, 0x1501 /* EM_SETCUEBANNER */, 1, TrayText.QuickHint);   // WinForms' own placeholder goes away with the focus, which this box always has
        top.Controls.Add(_box); var esc = Rectangle.Empty;
        top.Paint += (_, e) =>
        {
            var r = top.ClientRectangle; TextRenderer.DrawText(e.Graphics, Theme.Search, Glyphs, Mirror(r, U(14), U(24)), Theme.Yellow, OneLine | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);
            int w = CapWidth("Esc"); esc = Mirror(r, r.Width - U(14) - w, w); DrawCap(e.Graphics, "Esc", esc);
        };
        top.MouseDown += (_, e) => { if (e.Button != MouseButtons.Left) return; if (esc.Contains(e.Location)) Hide(); else Drag(); };   // no title bar: the margins move the window

        // the filters: the place searched, then files or folders and the kind of file
        FlowLayoutPanel Line1(int above, int below) => new() { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(U(10), U(above), U(10), U(below)), RightToLeft = TrayText.Dir };
        var where = Line1(6, 0); var chips = Line1(0, 6); _roots = _drives.Roots;
        CheckBox Place(string text, string glyph, Action click) { var c = Theme.Chip(text, glyph, true); c.Click += (_, _) => click(); where.Controls.Add(c); return c; }
        _whole = Place(TrayText.SearchWhole, "", () => { SetScope(null); _box.Focus(); }); _whole.Checked = true;
        _drive = [.. _roots.Select(r => { var c = Place(r.TrimEnd('\\') + "\u200E", Theme.Drive, () => { SetScope(r); _box.Focus(); }); c.AccessibleName = $"{r} {SearchForm.Label(r)}"; return c; })];
        _pick = Place(TrayText.SearchPick, "\uF12B", PickFolder);
        Group<bool?>(chips, [(TrayText.SearchAll, null), (TrayText.SearchFiles, false), (TrayText.SearchFolders, true)], v => _dirs = v);
        chips.Controls.Add(new Panel { Width = U(1), Height = U(18), Margin = new Padding(U(6), U(8), U(10), 0), BackColor = Line });
        var k = SearchForm.Kinds;
        Group<HashSet<string>?>(chips, [(TrayText.SearchAnyKind, null), (TrayText.SearchDocs, k[0]), (TrayText.SearchImages, k[1]), (TrayText.SearchVideo, k[2]), (TrayText.SearchAudio, k[3]), (TrayText.SearchArchives, k[4]), (TrayText.SearchPrograms, k[5]), (TrayText.SearchCode, k[6])], v => _exts = v);
        _filters = new Panel { Dock = DockStyle.Top, Visible = false }; chips.Layout += (_, _) => _filters.Height = chips.Bottom; chips.LocationChanged += (_, _) => _filters.Height = chips.Bottom;   // an auto-sized panel does not count the chips that wrapped to a second line
        _filters.Controls.Add(chips); _filters.Controls.Add(where); where.TabIndex = 0; chips.TabIndex = 1;

        _list = new Rows { Dock = DockStyle.Fill, BackColor = Back, AccessibleName = TrayText.Quick };
        _list.Paint += (_, e) => { for (int i = IndexAt(_list.At); i >= 0 && i < Count && TopOf(i) - _list.At < _list.Height; i++) Draw(e.Graphics, i, RowAt(i)); };
        _list.MouseDown += (_, e) => Select(Under(e));
        _list.MouseUp += (_, e) => { _box.Focus(); int i = Under(e); if (e.Button != MouseButtons.Left || i < 0) return; if (i == Files) SortAt(e.Location); else if (i == _sel && Selected is QuickItem) Open(false); };
        _list.MouseDoubleClick += (_, e) => { int i = Under(e); if (e.Button == MouseButtons.Left && i == _sel && Selected is FileRow) Open(false); };
        var menu = new ContextMenuStrip { RightToLeft = TrayText.Dir, ShowImageMargin = false };
        menu.Items.Add(TrayText.SearchOpen, null, (_, _) => Open(false)); var folder = menu.Items.Add(TrayText.SearchOpenFolder, null, (_, _) => Open(true)); var copy = menu.Items.Add(TrayText.SearchCopyPath, null, (_, _) => CopyPath());
        var convert = menu.Items.Add(TrayText.ConvertMenu, null, (_, _) => { if (Selected is FileRow r) { Hide(); Shell.ConvertForm.Open([r.Path]); } });
        var forget = menu.Items.Add(TrayText.QuickForget, null, (_, _) => { if (KeyOf(Selected) is { } k) { _uses.Forget(k); _keep(); _used.RemoveAll(u => u.Path.Equals(k, StringComparison.OrdinalIgnoreCase)); Find(); } });
        menu.Opening += (_, e) => { folder.Visible = copy.Visible = Selected is FileRow; convert.Visible = Selected is FileRow f && Mazesta.Core.Pictures.ConvertFiles.Takes(f.Path); forget.Visible = KeyOf(Selected) is { } k && _uses.Score(k, DateTime.UtcNow) > 0; e.Cancel = Selected is null; }; _list.ContextMenuStrip = menu;
        _notice = new Label { Dock = DockStyle.Fill, Visible = false, ForeColor = Text2, Font = Theme.Reg(10.5f), TextAlign = ContentAlignment.MiddleCenter, RightToLeft = TrayText.Dir, Padding = new Padding(U(24)) };

        _foot = new Canvas { Dock = DockStyle.Bottom, Height = U(38), AccessibleName = TrayText.QuickFilters }; _foot.Paint += (_, e) => DrawFoot(e.Graphics);
        _foot.MouseDown += (_, e) => { if (e.Button != MouseButtons.Left) return; if (_tabHint.Contains(e.Location)) ToggleFilters(); else if (_previewHint.Contains(e.Location)) TogglePreview(); else Drag(); };
        _foot.MouseMove += (_, e) => _foot.Cursor = _tabHint.Contains(e.Location) || _previewHint.Contains(e.Location) ? Cursors.Hand : Cursors.Default;
        Panel Rule(DockStyle side) => new() { Dock = side, Height = 1, BackColor = Line };
        _rules = [Rule(DockStyle.Bottom), Rule(DockStyle.Top)];
        _preview = new QuickPreview { Dock = DockStyle.Fill, BackColor = Back, AccessibleName = TrayText.QuickPreview }; _side = new Panel { Width = U(PreviewWidth), Visible = uses.Preview }; _side.Controls.Add(_preview); _side.Controls.Add(new Panel { Dock = DockStyle.Left, Width = 1, BackColor = Line });
        Controls.Add(_list); Controls.Add(_notice); Controls.Add(_side); Controls.Add(_rules[0]); Controls.Add(_foot); Controls.Add(_rules[1]); Controls.Add(_filters); Controls.Add(top);
        top.TabIndex = 0; _filters.TabIndex = 1;

        _box.TextChanged += (_, _) => Find();
        _changed = () => { try { BeginInvoke(() => { if (Visible) Find(); }); } catch (InvalidOperationException) { } };
        _drives.Changed += _changed; _apps.Changed += _changed;
    }

    private void Drag() { ReleaseCapture(); SendMessage(Handle, 0xA1 /* WM_NCLBUTTONDOWN */, 2 /* HTCAPTION */, 0); }

    // chips that act as one choice, the first one being "all"
    private void Group<T>(FlowLayoutPanel host, (string Text, T Value)[] options, Action<T> set)
    {
        var chips = new List<CheckBox>(); _groups.Add(chips);
        foreach (var (text, value) in options)
        {
            var c = Theme.Chip(text, "", true); c.Checked = chips.Count == 0; chips.Add(c); host.Controls.Add(c);
            c.Click += (_, _) => { foreach (var o in chips) o.Checked = o == c; set(value); Find(); };
        }
    }

    /// <summary>The shortcut: opened in the middle of the screen the mouse is on, with the last text chosen (typing replaces it) and no filter; hidden again when it is already in front.</summary>
    public void Toggle()
    {
        if (Visible && ActiveForm == this) { Hide(); return; }
        if (!Visible)
        {
            var s = Screen.FromPoint(Cursor.Position).WorkingArea; Side(); var size = new Size(Math.Min(s.Width - U(40), Math.Max(Width, U(ListWidth) + (_side.Visible ? _side.Width : 0))), Math.Min(s.Height - U(40), Math.Max(Height, U(640))));
            Bounds = new Rectangle(s.X + (s.Width - size.Width) / 2, s.Y + (s.Height - size.Height) / 3, size.Width, size.Height);
            _filters.Visible = false; ClearFilters();
        }
        Show(); SearchForm.Front(this); _box.Focus(); _box.SelectAll(); Find();
        _apps.Refresh(); Task.Run(() => { _drives.Refresh(); _changed(); }); ReadUsed();
    }

    // the preview is at the far side of the list, whichever way the language reads
    private void Side() { _side.Dock = TrayText.Rtl ? DockStyle.Left : DockStyle.Right; _side.Controls[1].Dock = TrayText.Rtl ? DockStyle.Right : DockStyle.Left; }

    private void TogglePreview()
    {
        bool on = _uses.Preview = !_uses.Preview; _keep(); Side(); var s = Screen.FromControl(this).WorkingArea; int by = on ? _side.Width : -_side.Width;
        SuspendLayout(); _side.Visible = on; int w = Math.Clamp(Width + by, MinimumSize.Width, s.Width); Bounds = new Rectangle(Math.Clamp(Left - (w - Width) / 2, s.Left, Math.Max(s.Left, s.Right - w)), Top, w, Height); ResumeLayout();
        Peek(); _foot.Invalidate(); _box.Focus();
    }

    private void Peek() { if (_uses.Preview) _preview.Show(Selected is FileRow f ? new(f.Path, f.Name, f.Folder, f.Size, f.Date, f.Glyph, f.Dir) : null); }

    // the files opened before, looked up on their disks in the background: one that is gone (or on a drive that is away) is not offered
    private void ReadUsed()
    {
        var files = _uses.Ranked(DateTime.UtcNow).Where(QuickUses.IsFile).ToList(); if (files.Count == 0) { _used = []; return; }
        Task.Run(() =>
        {
            var there = new List<Used>();
            foreach (var path in files)
                try { if (new FileInfo(path) is { Exists: true } f) there.Add(new(path, false, f.Length, f.LastWriteTimeUtc.Ticks)); else if (new DirectoryInfo(path) is { Exists: true } d) there.Add(new(path, true, -1, d.LastWriteTimeUtc.Ticks)); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { }
            try { BeginInvoke(() => { if (_used.SequenceEqual(there)) return; _used = there; if (Visible) Find(); }); } catch (InvalidOperationException) { }
        });
    }

    private static string? KeyOf(object? row) => row switch { QuickItem i => QuickUses.KeyOf(i), FileRow f => f.Path, _ => null };

    private void ClearFilters() { _dirs = null; _exts = null; foreach (var g in _groups) for (int i = 0; i < g.Count; i++) g[i].Checked = i == 0; SetScope(null); }

    private void ToggleFilters()
    {
        if (_filters.Visible) { _filters.Visible = false; if (Filtered) ClearFilters(); _box.Focus(); }
        else { _filters.Visible = true; _whole.Focus(); }
        _foot.Invalidate();
    }

    private void SetScope(string? text)
    {
        _scope = string.IsNullOrWhiteSpace(text) ? null : SearchScope.Normalize(text) ?? text.Trim();
        int root = Array.FindIndex(_roots, r => r.Equals(_scope, StringComparison.OrdinalIgnoreCase)); bool folder = _scope is not null && root < 0;
        _whole.Checked = _scope is null; for (int i = 0; i < _drive.Length; i++) _drive[i].Checked = i == root;
        _pick.Checked = folder; _pick.Text = folder && Path.GetFileName(_scope) is { Length: > 0 } name ? name : TrayText.SearchPick;
        Find();
    }

    private void PickFolder()
    {
        using var d = new FolderBrowserDialog { Description = TrayText.SearchPick, UseDescriptionForTitle = true, ShowNewFolderButton = false };
        if (_scope is { } s && Directory.Exists(s)) d.InitialDirectory = s;
        _dialog = true; try { SetScope(d.ShowDialog(this) == DialogResult.OK ? d.SelectedPath : _scope); } finally { _dialog = false; }
        _box.Focus();
    }

    private void Find()
    {
        _cts?.Cancel(); var cts = _cts = new CancellationTokenSource(); _go = null;
        string text = _box.Text; var scope = _scope; int col = _sortCol; bool up = _sortUp;
        var top = Filtered ? [] : Items(text); var query = FileQuery.Parse(text) ?? (Filtered ? FileQuery.Parse("*") : null);
        if (query is null) { _problem = null; Fill(top, [], 0, 0); return; }
        query.Dirs = _dirs; query.Extensions = _exts; _pending = true; var above = top.OfType<FileRow>().Select(f => f.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Task.Run(() =>
        {
            var clock = Stopwatch.StartNew();
            try
            {
                (ScopeState State, string Path, FileIndex? Index, int Entry)? place = scope is null ? null : _drives.Locate(scope);
                (ScopeState, string)? problem = place is { State: not ScopeState.Ready } p ? (p.State, p.Path) : null;
                var (hits, total) = problem is not null ? ([], 0) : _drives.Search(query, Max, cts.Token, place is { Index: { } x } found ? (x, found.Entry) : null);
                hits = SearchForm.Sorted(hits, col, up); int above0 = above.Count == 0 ? 0 : hits.RemoveAll(h => above.Contains(h.Index.PathOf(h.Entry))); long ms = clock.ElapsedMilliseconds;
                BeginInvoke(() => { if (!cts.IsCancellationRequested) { _problem = problem; Fill(top, hits, total, ms, above0); } });
            }
            catch (OperationCanceledException) { }
            catch (InvalidOperationException) { }   // the window closed meanwhile
        });
    }

    // what is not a file: the closest one alone at the top (when the text begins its title or a word of it), then a few of each kind
    private List<object> Items(string text)
    {
        var now = DateTime.UtcNow; double Often(QuickItem i) => _uses.Score(QuickUses.KeyOf(i), now); FileRow Row(Used u) => RowOf(u.Path, Path.GetFileName(u.Path) is { Length: > 0 } n ? n : u.Path, Path.GetDirectoryName(u.Path) ?? "", u.Dir, u.Size, u.Ticks);
        if (string.IsNullOrWhiteSpace(text))
        {
            // nothing typed: what is used most, whatever it is, then Mazesta's tools
            var most = _apps.Items.Concat(_pages).Select(i => (Score: Often(i), Get: (Func<object>)(() => i))).Concat(_used.Select(u => (Score: _uses.Score(u.Path, now), Get: (Func<object>)(() => Row(u)))))
                .Where(x => x.Score > 0).OrderByDescending(x => x.Score).Take(5).Select(x => x.Get()).ToList();
            return [.. most.Count > 0 ? [TrayText.QuickUsed, .. most] : Array.Empty<object>(), TrayText.QuickTools, .. _tools.Select(t => t.Item)];
        }
        var apps = QuickMatch.Find(_apps.Items, text, Often); var pages = QuickMatch.Find(_pages, text, Often); var tools = QuickMatch.Find(_tools.Select(t => t.Item), text, Often);
        var best = QuickMatch.Order(new[] { apps, pages, tools }.Where(l => l.Count > 0).Select(l => l[0]).Where(x => x.Rank <= 2), Often).FirstOrDefault().Item;
        List<object> rows = best is null ? [] : [TrayText.QuickBest, best];
        foreach (var (head, found, most) in new[] { (TrayText.QuickApps, apps, 5), (TrayText.QuickSettings, pages, 4), (TrayText.QuickTools, tools, 3) })
            if (found.Where(x => !ReferenceEquals(x.Item, best)).Take(most).Select(x => x.Item).ToList() is { Count: > 0 } some) { rows.Add(head); rows.AddRange(some); }
        if (FileQuery.Parse(text) is { } query && _used.Where(u => query.Rank(Path.GetFileName(u.Path)) >= 0).Take(3).Select(Row).ToList() is { Count: > 0 } files) { rows.Add(TrayText.QuickUsed); rows.AddRange(files); }
        return rows;
    }

    private void Fill(List<object> top, List<(FileIndex Index, int Entry)> hits, int total, long ms, int above = 0)
    {
        string asked = $"{_box.Text}|{_scope}|{_dirs}|{_groups[1].FindIndex(c => c.Checked)}|{_sortCol}{_sortUp}"; bool same = asked == _shown; object? was = same ? Selected : null; _shown = asked;
        _top = top; _hits = hits; _total = total; _rows.Clear(); _pending = false; _sel = -1;
        _tops = new int[top.Count + 1]; for (int i = 0; i < top.Count; i++) _tops[i + 1] = _tops[i] + (top[i] is string ? HeadHeight : RowHeight);
        if (!same) _list.At = 0;
        _list.Extent = _tops[^1] + (hits.Count > 0 ? HeadHeight + hits.Count * RowHeight : 0) + U(6);
        // the same question answered again (a drive or the programs were read): the row chosen stays chosen
        int keep = was is QuickItem or FileRow && _top.FindIndex(r => KeyOf(r) == KeyOf(was)) is >= 0 and var same1 ? same1 : was is FileRow f && _hits.FindIndex(h => h.Index.PathOf(h.Entry) == f.Path) is >= 0 and var at ? Files + 1 + at : -1;
        if (keep >= 0) Select(keep); else if (Count > 1) Select(1); else Peek();
        var (ready, all, names) = _drives.State; string index = ready < all ? TrayText.SearchReading(ready, all) : TrayText.SearchIndexed(names, all);
        string? problem = _problem is { } p ? TrayText.SearchScopeProblem(p.State, p.Path) : null;
        _notice.Text = problem ?? (ready < all ? index : TrayText.QuickNone); _notice.ForeColor = problem is null ? Text2 : Theme.Warn; _notice.Visible = Count == 0; _list.Visible = Count > 0;
        _status = _box.Text.Trim().Length == 0 && !Filtered ? index : ready < all ? $"{TrayText.SearchFound(total, hits.Count + above, ms)} · {index}" : TrayText.SearchFound(total, hits.Count + above, ms); _foot.Invalidate();
        if (_go is { } folder) { _go = null; Open(folder); }
    }

    private bool IsHead(int i) => i == Files || i < _top.Count && _top[i] is string;
    private object? Selected => At(_sel);
    private object? At(int i) => i < 0 || i >= Count || IsHead(i) ? null : i < _top.Count ? _top[i] : File(i);
    private string NameOf(int i) => i < _top.Count ? _top[i] switch { string s => s, FileRow f => f.Name, var o => ((QuickItem)o).Title } : i == Files ? TrayText.QuickFiles : i < Count ? _hits[i - Files - 1].Index.Name(_hits[i - Files - 1].Entry) : "";

    private void Select(int i)
    {
        if (i < 0 || i >= Count || IsHead(i)) return;
        _sel = i; int y = i == 1 ? 0 : TopOf(i), end = TopOf(i) + RowHeight + U(6);
        if (y < _list.At) _list.At = y; else if (end > _list.At + _list.Height) _list.At = end - _list.Height;
        Peek(); _list.Invalidate(); if (Visible) _list.AccessibilityObject.RaiseAutomationNotification(AutomationNotificationKind.ActionCompleted, AutomationNotificationProcessing.MostRecent, NameOf(i));   // a screen reader says the row
    }

    private int RowHeight => U(54);
    private int HeadHeight => U(32);
    private int TopOf(int i) => i < _tops.Length ? _tops[i] : _tops[^1] + HeadHeight + (i - Files - 1) * RowHeight;
    private Rectangle RowAt(int i) => new(0, TopOf(i) - _list.At, _list.Width, IsHead(i) ? HeadHeight : RowHeight);
    private int IndexAt(int y)
    {
        if (y < _tops[^1]) return Array.FindLastIndex(_tops, t => t <= y);
        if (Files < 0) return -1;
        y -= _tops[^1] + HeadHeight; int i = y < 0 ? Files : Files + 1 + y / RowHeight; return i < Count ? i : -1;
    }
    private int Under(MouseEventArgs e) => _list.OnBar(e.X) ? -1 : IndexAt(e.Y + _list.At);

    private void Step(int by)
    {
        int i = Math.Clamp(_sel + by, 0, Count - 1), step = by < 0 ? -1 : 1;
        while (i >= 0 && i < Count && IsHead(i)) i += step;
        Select(i);
    }

    // only the rows on screen get here: their size and date are read from the disk, and their pictures made
    private FileRow File(int i)
    {
        if (_rows.TryGetValue(i, out var row)) return row;
        var (x, e) = _hits[i - Files - 1]; string path = x.PathOf(e); var (size, ticks) = SearchForm.Stat(x, e);
        if (_rows.Count > 2000) _rows.Clear();
        return _rows[i] = RowOf(path, x.Name(e), Path.GetDirectoryName(path) ?? x.Root, x.IsDir(e), size, ticks);
    }

    private FileRow RowOf(string path, string name, string folder, bool dir, long size, long ticks)
    {
        string ext = dir ? "" : Path.GetExtension(name).ToLowerInvariant(); Bitmap? icon = null;
        if (_icons.Count > 3000) _icons.Clear();
        if (ext is ".exe" or ".lnk" or ".ico" or ".scr" && !_icons.TryGetValue(path, out icon)) _icons[path] = icon = SearchForm.ShellIcon(path, ext, false, true);   // a program's own picture; the rest get a sign of their kind
        int kind = Array.FindIndex(SearchForm.Kinds, k => k.Contains(ext)); string glyph = dir ? "\uF12B" : kind >= 0 ? KindGlyphs[kind] : "\uE7C3";
        return new(path, name, folder, size < 0 ? "" : SearchForm.Bytes(size), ticks == 0 ? "" : new DateTime(ticks, DateTimeKind.Utc).ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture), glyph, icon, dir);
    }

    // x is counted from the side the language starts at
    private static Rectangle Mirror(Rectangle row, int x, int width) => new(TrayText.Rtl ? row.Right - x - width : row.X + x, row.Y, width, row.Height);

    // the files' heading: its name, and at the far end what they can be sorted by
    private (string Text, Rectangle At)[] Sorts(Rectangle head)
    {
        string[] names = [TrayText.SearchName, TrayText.SearchFolder, TrayText.SearchSize, TrayText.SearchDate]; var cells = new (string, Rectangle)[4]; int x = head.Width - U(18);
        for (int c = 3; c >= 0; c--) { string t = names[c] + (_sortCol != c ? "" : _sortUp ? " ▲" : " ▼"); int w = TextRenderer.MeasureText(t, Small).Width + U(6); x -= w; cells[c] = (t, Mirror(head, x, w)); }
        return cells;
    }

    private void SortAt(Point at)
    {
        int col = Array.FindIndex(Sorts(RowAt(Files)), c => c.At.Contains(at)); if (col < 0) return;
        bool first = col < 2;   // names from A, but the largest and the newest first; the third click brings the best matches back
        if (_sortCol != col) { _sortCol = col; _sortUp = first; } else if (_sortUp == first) _sortUp = !first; else _sortCol = -1;
        Find();
    }

    private int CapWidth(string text) => TextRenderer.MeasureText(text, Caps, Size.Empty, TextFormatFlags.NoPadding).Width + U(14);
    private void DrawCap(Graphics g, string text, Rectangle r)
    {
        r = new Rectangle(r.X, r.Y + (r.Height - U(20)) / 2, r.Width - 1, U(20)); g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var path = Theme.RoundRect(r, U(5))) { using var fill = new SolidBrush(Cap); g.FillPath(fill, path); using var edge = new Pen(CapEdge); g.DrawPath(edge, path); }
        g.SmoothingMode = SmoothingMode.Default; TextRenderer.DrawText(g, text, Caps, r, CapText, OneLine | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);
    }

    private void DrawFoot(Graphics g)
    {
        var r = _foot.ClientRectangle; int x = U(14);
        int Hint(string key, string text, Color color)
        {
            int from = x, w = CapWidth(key); DrawCap(g, key, Mirror(r, x, w)); x += w + U(4);
            w = TextRenderer.MeasureText(text, Small).Width + U(4); TextRenderer.DrawText(g, text, Small, Mirror(r, x, w), color, Lead | Read); x += w + U(10); return from;
        }
        int start = Hint("Tab", TrayText.QuickFilters, _filters.Visible ? Theme.Yellow : Text2); _tabHint = Mirror(r, start, x - start);
        start = Hint("Ctrl+P", TrayText.QuickPreview, _uses.Preview ? Theme.Yellow : Text2); _previewHint = Mirror(r, start, x - start);
        Hint("Ctrl+Enter", TrayText.QuickFolder, Text2);
        TextRenderer.DrawText(g, _status, Small, Mirror(r, x, r.Width - x - U(14)), Text2, Trail | Read);
    }

    private void Draw(Graphics g, int i, Rectangle r)
    {
        if (IsHead(i))
        {
            var line = new Rectangle(r.X, r.Y + U(6), r.Width, r.Height - U(6)); TextRenderer.DrawText(g, NameOf(i), Small, Mirror(line, U(14), r.Width / 3), Text2, Lead | Read);
            if (i == Files) foreach (var (c, (text, at)) in Sorts(line).Index()) TextRenderer.DrawText(g, text, Small, at, _sortCol == c ? Theme.Yellow : Text2, OneLine | TextFormatFlags.HorizontalCenter | Read);
            return;
        }
        if (i == _sel)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias; using var path = Theme.RoundRect(new Rectangle(r.X + U(6), r.Y, r.Width - U(12) - 1, r.Height - 1), U(8)); using var fill = new SolidBrush(Chosen); g.FillPath(fill, path); g.SmoothingMode = SmoothingMode.Default;
        }
        var item = At(i) as QuickItem; var file = item is null ? (FileRow)At(i)! : null;
        var icon = item is null ? file!.Icon : item.Kind == QuickKind.App ? _apps.Icon(item.Target) : null; var side = Mirror(r, U(18), U(24));
        if (icon is not null) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(icon, side.X, r.Y + (r.Height - U(24)) / 2, U(24), U(24)); }
        else TextRenderer.DrawText(g, item is null ? file!.Glyph : item.Kind == QuickKind.App ? KindGlyphs[5] : item.Glyph, Glyphs, side, Theme.Yellow, OneLine | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);
        Rectangle first = new(r.X, r.Y + U(6), r.Width, U(23)), second = new(r.X, r.Y + U(28), r.Width, U(19)); int end = r.Width - U(18);
        if (file is not null) { int w = U(126); end -= w; TextRenderer.DrawText(g, file.Size, Small, Mirror(first, end, w), Text2, Trail); TextRenderer.DrawText(g, file.Date, Small, Mirror(second, end, w), Text2, Trail); end -= U(8); }
        if (i == _sel) { int w = CapWidth("Enter"); end -= w; DrawCap(g, "Enter", Mirror(r, end, w)); end -= U(8); }
        // file names and paths keep their own left-to-right order at either side
        int x = U(52); string kind = item?.Kind switch { QuickKind.App => TrayText.SearchPrograms, QuickKind.Setting => TrayText.QuickSettings, _ => TrayText.QuickTools };
        TextRenderer.DrawText(g, item?.Title ?? file!.Name, Name1, Mirror(first, x, end - x), Text1, item is null ? Lead : Lead | Read);
        TextRenderer.DrawText(g, item is null ? file!.Folder : kind, Small, Mirror(second, x, end - x), Text2, item is null ? Lead | TextFormatFlags.PathEllipsis : Lead | Read);
    }

    // programs and files through Explorer, so they run as the signed-in user and not with the tray's administrator rights
    private void Open(bool folder)
    {
        if (_pending) { _go = folder; return; }
        var chosen = Selected; if (chosen is null || folder && chosen is not FileRow) return;
        _uses.Add(KeyOf(chosen)!, DateTime.UtcNow); _keep(); AllowSetForegroundWindow(-1); Hide();
        try
        {
            switch (chosen)
            {
                case FileRow f: SearchForm.Explore(folder ? $"/select,\"{f.Path}\"" : $"\"{f.Path}\""); break;
                case QuickItem { Kind: QuickKind.App } a: SearchForm.Explore($"\"shell:AppsFolder\\{a.Target}\""); break;
                case QuickItem { Kind: QuickKind.Setting } s: Process.Start(new ProcessStartInfo(s.Target, s.Args ?? "") { UseShellExecute = true })?.Dispose(); break;
                case QuickItem t: _tools.First(x => ReferenceEquals(x.Item, t)).Run(); break;
            }
        }
        catch (System.ComponentModel.Win32Exception) { }
    }

    private void CopyPath() { if (Selected is FileRow f) try { Clipboard.SetText(f.Path); } catch (ExternalException) { } }

    protected override bool ProcessCmdKey(ref Message msg, Keys keys)
    {
        bool page = keys is Keys.PageDown or Keys.PageUp;
        switch (keys)
        {
            case Keys.Escape: if (_filters.ContainsFocus) _box.Focus(); else Hide(); return true;
            case Keys.Tab when _box.Focused && !_filters.Visible: ToggleFilters(); return true;
            case Keys.Control | Keys.L: if (!_filters.Visible) ToggleFilters(); PickFolder(); return true;
            case Keys.Enter when _box.Focused: Open(false); return true;   // on a chip Enter is its own
            case Keys.Control | Keys.P: TogglePreview(); return true;
            case Keys.Control | Keys.Enter: Open(true); return true;
            case Keys.Down or Keys.Up or Keys.PageDown or Keys.PageUp when _box.Focused && Count > 0:
                Step((keys is Keys.Down or Keys.PageDown ? 1 : -1) * (page ? Math.Max(1, _list.Height / RowHeight - 1) : 1)); return true;
            case Keys.Control | Keys.C when _box.Focused && _box.SelectionLength == 0: CopyPath(); return true;
        }
        return base.ProcessCmdKey(ref msg, keys);
    }

    // the wheel over the box or the list: what a child leaves comes here
    protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); _list.At -= e.Delta * Math.Max(1, SystemInformation.MouseWheelScrollLines) * U(36) / 120; }
    protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); if (!_dialog) Hide(); }
    protected override void OnFormClosing(FormClosingEventArgs e) { if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); } base.OnFormClosing(e); }
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); int round = 2; _ = DwmSetWindowAttribute(Handle, 33 /* DWMWA_WINDOW_CORNER_PREFERENCE */, ref round, 4); }   // Windows 11; square on 10
    protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ClassStyle |= 0x20000 /* CS_DROPSHADOW */; return p; } }
    protected override void OnPaint(PaintEventArgs e) { base.OnPaint(e); using var edge = new Pen(Line); e.Graphics.DrawRectangle(edge, 0, 0, Width - 1, Height - 1); foreach (var r in _rules) e.Graphics.DrawLine(edge, 0, r.Top, Width, r.Top); }
    protected override void OnLayout(LayoutEventArgs e) { base.OnLayout(e); Invalidate(); }   // the lines reach the window's edge across the sizing margin

    // no frame of Windows' own: the margin round the content sizes the window
    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if (m.Msg != 0x84 /* WM_NCHITTEST */) return;
        var p = PointToClient(new Point((short)(m.LParam & 0xFFFF), (short)((m.LParam >> 16) & 0xFFFF))); int b = Padding.Left, x = p.X < b ? 1 : p.X >= Width - b ? 2 : 0, y = p.Y < b ? 3 : p.Y >= Height - b ? 6 : 0;
        if (x + y > 0) m.Result = 9 + x + y;   // HTLEFT 10, HTRIGHT 11, HTTOP 12 (its corners 13 and 14), HTBOTTOM 15 (16 and 17)
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _cts?.Cancel(); _drives.Changed -= _changed; _apps.Changed -= _changed; _hits = []; _top = []; _rows.Clear(); _icons.Clear(); }
        base.Dispose(disposing);
    }

    [DllImport("user32.dll")] private static extern bool AllowSetForegroundWindow(int process);
    [DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [DllImport("user32.dll")] private static extern nint SendMessage(nint window, int msg, nint wp, nint lp);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint SendMessage(nint window, int msg, nint wp, string text);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);
}
