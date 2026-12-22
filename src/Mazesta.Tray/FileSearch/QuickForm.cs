using System.Diagnostics; using System.Drawing.Drawing2D; using System.Globalization; using System.Runtime.InteropServices; using Mazesta.Core.Search;
namespace Mazesta.Tray.FileSearch;

/// <summary>
/// The search for everything (Ctrl+Space): one box in the middle of the screen; the best match, programs, pages of Windows and Mazesta's own tools first, then
/// every matching file with its folder, size and date, as <see cref="SearchForm"/> lists them (both read the same index). It hides when another
/// window is clicked. The keyboard stays in the box; the list is only moved and drawn, its headings are rows no key or click can choose. Tab opens the filters:
/// with one set, only files are listed, also with nothing typed.
/// </summary>
internal sealed class QuickForm : Form
{
    private const int Max = 5000;
    private static readonly Font Glyphs = new("Segoe MDL2 Assets", 12f), Head = Theme.Semi(9f), Row1 = Theme.Reg(10.5f), Row2 = Theme.Reg(9.5f);
    private readonly DriveSet _drives; private readonly ShellApps _apps; private readonly IReadOnlyList<(QuickItem Item, Action Run)> _tools; private readonly IReadOnlyList<QuickItem> _pages = QuickPages.Items(TrayText.Fa);
    private readonly TextBox _box; private readonly Rows _list; private readonly Label _status, _notice, _filter; private readonly Panel _filters; private readonly Action _changed;
    // the rows: headings (text) and items first, then the files' heading and the files
    private List<object> _top = []; private List<(FileIndex Index, int Entry)> _hits = []; private int _sel = -1, _total; private long _ms; private string _shown = "";
    private readonly Dictionary<int, FileRow> _rows = []; private readonly Dictionary<string, Bitmap?> _icons = new(StringComparer.OrdinalIgnoreCase);
    private CancellationTokenSource? _cts; private bool _pending, _dialog; private bool? _go;   // _go: Enter was pressed before the matches of the last letter came (true: the folder)
    private int _sortCol = -1; private bool _sortUp;
    private bool? _dirs; private HashSet<string>? _exts; private string? _scope; private (ScopeState State, string Path)? _problem; private readonly List<List<CheckBox>> _groups = [];
    private readonly CheckBox _whole; private readonly ComboBox _drive; private readonly TextBox _path; private readonly string[] _roots;

    private sealed record FileRow(string Path, string Name, string Folder, string Size, string Date, bool Dir, Bitmap? Icon);
    private sealed class Rows : ListView
    {
        public Rows() { DoubleBuffered = true; }
        // one column as wide as the list: never a bar to scroll sideways, which came for a moment with the vertical one
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x83 /* WM_NCCALCSIZE */ && GetWindowLong(Handle, -16) is var style && (style & 0x100000 /* WS_HSCROLL */) != 0) _ = SetWindowLong(Handle, -16, style & ~0x100000);
            base.WndProc(ref m);
        }
        [DllImport("user32.dll")] private static extern int GetWindowLong(nint window, int index);
        [DllImport("user32.dll")] private static extern int SetWindowLong(nint window, int index, int value);
    }
    private int U(int px) => LogicalToDeviceUnits(px);
    private int Files => _hits.Count > 0 ? _top.Count : -1;   // the files' heading
    private int Count => _top.Count + (_hits.Count > 0 ? _hits.Count + 1 : 0);
    private bool Filtered => _scope is not null || _dirs is not null || _exts is not null;

    public QuickForm(DriveSet drives, ShellApps apps, IReadOnlyList<(QuickItem Item, Action Run)> tools)
    {
        _drives = drives; _apps = apps; _tools = tools;
        Theme.Window(this); Text = TrayText.Quick; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; KeyPreview = true; Padding = new Padding(U(6)); MinimumSize = new Size(U(640), U(360));
        _box = new TextBox { Dock = DockStyle.Fill, Font = Theme.Reg(16f), AccessibleName = TrayText.Quick, BorderStyle = BorderStyle.None, BackColor = Theme.Ink, ForeColor = Theme.Paper, RightToLeft = TrayText.Dir };
        var top = new Panel { Dock = DockStyle.Top, Height = U(58) }; top.Padding = new Padding(U(4), (top.Height - _box.PreferredHeight) / 2, U(4), (top.Height - _box.PreferredHeight) / 2);
        _box.HandleCreated += (_, _) => SendMessage(_box.Handle, 0x1501 /* EM_SETCUEBANNER */, 1, TrayText.QuickHint);   // WinForms' own placeholder goes away with the focus, which this box always has
        var lens = Side(Theme.Search, true); _filter = Side("\uE71C", false); _filter.Cursor = Cursors.Hand; _filter.AccessibleName = TrayText.QuickFilters; _filter.Click += (_, _) => ToggleFilters();
        top.Controls.Add(_box); top.Controls.Add(lens); top.Controls.Add(_filter);

        // the filters: the place searched, files or folders, and the kind of file
        var where = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 4, RowCount = 1, Padding = new Padding(U(8), 0, U(8), 0), RightToLeft = TrayText.Dir };
        foreach (var style in new[] { SizeType.AutoSize, SizeType.AutoSize, SizeType.Percent, SizeType.AutoSize }) where.ColumnStyles.Add(new ColumnStyle(style, 100));
        _whole = Theme.Chip(TrayText.SearchWhole); _whole.Checked = true; _whole.Click += (_, _) => { SetScope(null); _box.Focus(); };
        _drive = new ComboBox { Width = U(170), Margin = new Padding(4, 4, 4, 0), RightToLeft = RightToLeft.No, AccessibleName = TrayText.SearchDrive }; Theme.Combo(_drive);
        _roots = _drives.Roots; _drive.Items.Add(TrayText.SearchDrive); foreach (var r in _roots) _drive.Items.Add($"{r}  {SearchForm.Label(r)}"); _drive.SelectedIndex = 0;
        _drive.SelectionChangeCommitted += (_, _) => SetScope(_drive.SelectedIndex > 0 ? _roots[_drive.SelectedIndex - 1] : _scope);
        _path = new TextBox { PlaceholderText = TrayText.SearchPathHint, RightToLeft = RightToLeft.No, AccessibleName = TrayText.SearchWhere };
        var pathBox = Theme.Boxed(_path, 200, 32); pathBox.Anchor = AnchorStyles.Left | AnchorStyles.Right; pathBox.Margin = new Padding(4, 3, 4, 3);
        _path.Leave += (_, _) => { if (_path.Text.Trim() != (_scope ?? "")) SetScope(_path.Text); };
        var pick = Theme.Button(TrayText.SearchPick, false, "\uF12B"); pick.Margin = new Padding(0, 1, 0, 1); pick.Click += (_, _) => PickFolder();
        where.Controls.Add(_whole, 0, 0); where.Controls.Add(_drive, 1, 0); where.Controls.Add(pathBox, 2, 0); where.Controls.Add(pick, 3, 0);
        var chips = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(U(8), 0, U(8), U(6)), RightToLeft = TrayText.Dir };
        Group<bool?>(chips, [(TrayText.SearchAll, null), (TrayText.SearchFiles, false), (TrayText.SearchFolders, true)], v => _dirs = v);
        chips.Controls.Add(new Panel { Width = U(14), Height = 1, Margin = Padding.Empty });
        var k = SearchForm.Kinds;
        Group<HashSet<string>?>(chips, [(TrayText.SearchAnyKind, null), (TrayText.SearchDocs, k[0]), (TrayText.SearchImages, k[1]), (TrayText.SearchVideo, k[2]), (TrayText.SearchAudio, k[3]), (TrayText.SearchArchives, k[4]), (TrayText.SearchPrograms, k[5]), (TrayText.SearchCode, k[6])], v => _exts = v);
        _filters = new Panel { Dock = DockStyle.Top, Visible = false }; chips.Layout += (_, _) => _filters.Height = chips.Bottom; chips.LocationChanged += (_, _) => _filters.Height = chips.Bottom;   // an auto-sized panel does not count the chips that wrapped to a second line
        _filters.Controls.Add(chips); _filters.Controls.Add(where); where.TabIndex = 0; chips.TabIndex = 1;

        _list = new Rows { Dock = DockStyle.Fill, View = View.Details, HeaderStyle = ColumnHeaderStyle.None, VirtualMode = true, OwnerDraw = true, MultiSelect = false, FullRowSelect = true, HideSelection = false, BorderStyle = BorderStyle.None, BackColor = Theme.Ink, ForeColor = Theme.Paper, TabStop = false, AccessibleName = TrayText.Quick,
            SmallImageList = new ImageList { ImageSize = new Size(1, U(32)) } };   // the picture only sets the rows' height
        _list.Columns.Add(""); _list.ClientSizeChanged += (_, _) => _list.Columns[0].Width = _list.ClientSize.Width + 2;   // Windows draws a line at the column's end, kept out of sight
        Theme.DarkScroll(_list);
        _list.RetrieveVirtualItem += (_, e) => e.Item = new ListViewItem(NameOf(e.ItemIndex));
        _list.DrawItem += (_, _) => { }; _list.DrawSubItem += (_, e) => Draw(e.Graphics, e.ItemIndex, e.Bounds);
        _list.MouseDown += (_, e) => { if (_list.HitTest(e.Location).Item is { } at) Select(at.Index); };
        _list.MouseUp += (_, e) => { _box.Focus(); if (e.Button == MouseButtons.Left && _list.HitTest(e.Location).Item is { } at) { if (at.Index == Files) SortAt(e.X); else if (at.Index == _sel && _sel < _top.Count) Open(false); } };
        _list.MouseDoubleClick += (_, e) => { if (e.Button == MouseButtons.Left && _list.HitTest(e.Location).Item is { } at && at.Index == _sel && _sel > Files) Open(false); };
        var menu = new ContextMenuStrip { RightToLeft = TrayText.Dir, ShowImageMargin = false };
        menu.Items.Add(TrayText.SearchOpen, null, (_, _) => Open(false)); var folder = menu.Items.Add(TrayText.SearchOpenFolder, null, (_, _) => Open(true)); var copy = menu.Items.Add(TrayText.SearchCopyPath, null, (_, _) => CopyPath());
        menu.Opening += (_, e) => { folder.Visible = copy.Visible = Selected is FileRow; e.Cancel = Selected is null; }; _list.ContextMenuStrip = menu;
        _notice = new Label { Dock = DockStyle.Fill, Visible = false, ForeColor = Theme.Paper2, Font = Theme.Reg(11f), TextAlign = ContentAlignment.MiddleCenter, RightToLeft = TrayText.Dir, Padding = new Padding(U(24)) };

        var foot = new Panel { Dock = DockStyle.Bottom, Height = U(30) };
        Label Foot(DockStyle side, string text) => new() { Dock = side, Text = text, AutoEllipsis = true, ForeColor = Theme.Paper3, Font = Row2, RightToLeft = TrayText.Dir, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(U(10), 0, U(10), 0) };
        _status = Foot(DockStyle.Fill, ""); var keys = Foot(TrayText.Rtl ? DockStyle.Left : DockStyle.Right, TrayText.QuickKeys); keys.Width = TextRenderer.MeasureText(keys.Text, Row2).Width + U(30);
        foot.Controls.Add(_status); foot.Controls.Add(keys);
        foreach (var c in new[] { _status, keys, lens }) c.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) { ReleaseCapture(); SendMessage(Handle, 0xA1 /* WM_NCLBUTTONDOWN */, 2 /* HTCAPTION */, 0); } };   // no title bar: these move the window
        Panel Rule(DockStyle side) => new() { Dock = side, Height = 1, BackColor = Theme.Rule };
        Controls.Add(_list); Controls.Add(_notice); Controls.Add(Rule(DockStyle.Bottom)); Controls.Add(foot); Controls.Add(Rule(DockStyle.Top)); Controls.Add(_filters); Controls.Add(top);
        top.TabIndex = 0; _filters.TabIndex = 1;

        _box.TextChanged += (_, _) => Find();
        _changed = () => { try { BeginInvoke(() => { if (Visible) Find(); }); } catch (InvalidOperationException) { } };
        _drives.Changed += _changed; _apps.Changed += _changed;
    }

    private Label Side(string glyph, bool start) => new() { Dock = start == TrayText.Rtl ? DockStyle.Right : DockStyle.Left, Width = U(46), Text = glyph, Font = new Font(Glyphs.FontFamily, 14f), ForeColor = Theme.Paper3, TextAlign = ContentAlignment.MiddleCenter };

    // chips that act as one choice, the first one being "all"
    private void Group<T>(FlowLayoutPanel host, (string Text, T Value)[] options, Action<T> set)
    {
        var chips = new List<CheckBox>(); _groups.Add(chips);
        foreach (var (text, value) in options)
        {
            var c = Theme.Chip(text); c.Checked = chips.Count == 0; chips.Add(c); host.Controls.Add(c);
            c.Click += (_, _) => { foreach (var o in chips) o.Checked = o == c; set(value); Find(); };
        }
    }

    /// <summary>The shortcut: opened in the middle of the screen the mouse is on, with the last text chosen (typing replaces it) and no filter; hidden again when it is already in front.</summary>
    public void Toggle()
    {
        if (Visible && ActiveForm == this) { Hide(); return; }
        if (!Visible)
        {
            var s = Screen.FromPoint(Cursor.Position).WorkingArea; var size = new Size(Math.Min(s.Width - U(40), Math.Max(Width, U(960))), Math.Min(s.Height - U(40), Math.Max(Height, U(600))));
            Bounds = new Rectangle(s.X + (s.Width - size.Width) / 2, s.Y + (s.Height - size.Height) / 3, size.Width, size.Height);
            _filters.Visible = false; _filter.ForeColor = Theme.Paper3; ClearFilters();
        }
        Show(); SearchForm.Front(this); _box.Focus(); _box.SelectAll(); Find();
        _apps.Refresh(); Task.Run(() => { _drives.Refresh(); _changed(); });
    }

    private void ClearFilters() { _dirs = null; _exts = null; foreach (var g in _groups) for (int i = 0; i < g.Count; i++) g[i].Checked = i == 0; SetScope(null); }

    private void ToggleFilters()
    {
        if (_filters.Visible) { _filters.Visible = false; if (Filtered) ClearFilters(); _box.Focus(); }
        else { _filters.Visible = true; _whole.Focus(); }
        _filter.ForeColor = _filters.Visible ? Theme.Yellow : Theme.Paper3;
    }

    private void SetScope(string? text)
    {
        _scope = string.IsNullOrWhiteSpace(text) ? null : SearchScope.Normalize(text) ?? text.Trim();
        _whole.Checked = _scope is null; _path.Text = _scope ?? ""; _path.Select(_path.TextLength, 0);
        _drive.SelectedIndex = Array.FindIndex(_roots, r => r.Equals(_scope, StringComparison.OrdinalIgnoreCase)) + 1;
        Find();
    }

    private void PickFolder()
    {
        using var d = new FolderBrowserDialog { Description = TrayText.SearchPick, UseDescriptionForTitle = true, ShowNewFolderButton = false };
        if (_scope is { } s && Directory.Exists(s)) d.InitialDirectory = s;
        _dialog = true; try { if (d.ShowDialog(this) == DialogResult.OK) SetScope(d.SelectedPath); } finally { _dialog = false; }
        _box.Focus();
    }

    private void Find()
    {
        _cts?.Cancel(); var cts = _cts = new CancellationTokenSource(); _go = null;
        string text = _box.Text; var scope = _scope; int col = _sortCol; bool up = _sortUp;
        var top = Filtered ? [] : Items(text); var query = FileQuery.Parse(text) ?? (Filtered ? FileQuery.Parse("*") : null);
        if (query is null) { _problem = null; Fill(top, [], 0, 0); return; }
        query.Dirs = _dirs; query.Extensions = _exts; _pending = true;
        Task.Run(() =>
        {
            var clock = Stopwatch.StartNew();
            try
            {
                (ScopeState State, string Path, FileIndex? Index, int Entry)? place = scope is null ? null : _drives.Locate(scope);
                (ScopeState, string)? problem = place is { State: not ScopeState.Ready } p ? (p.State, p.Path) : null;
                var (hits, total) = problem is not null ? ([], 0) : _drives.Search(query, Max, cts.Token, place is { Index: { } x } found ? (x, found.Entry) : null);
                hits = SearchForm.Sorted(hits, col, up); long ms = clock.ElapsedMilliseconds;
                BeginInvoke(() => { if (!cts.IsCancellationRequested) { _problem = problem; Fill(top, hits, total, ms); } });
            }
            catch (OperationCanceledException) { }
            catch (InvalidOperationException) { }   // the window closed meanwhile
        });
    }

    // what is not a file: the closest one alone at the top (when the text begins its title or a word of it), then a few of each kind
    private List<object> Items(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return [TrayText.QuickTools, .. _tools.Select(t => t.Item)];
        var apps = QuickMatch.Find(_apps.Items, text); var pages = QuickMatch.Find(_pages, text); var tools = QuickMatch.Find(_tools.Select(t => t.Item), text);
        var best = new[] { apps, pages, tools }.Where(l => l.Count > 0).Select(l => l[0]).Where(x => x.Rank <= 2).OrderBy(x => x.Rank).FirstOrDefault().Item;
        List<object> rows = best is null ? [] : [TrayText.QuickBest, best];
        foreach (var (head, found, most) in new[] { (TrayText.QuickApps, apps, 5), (TrayText.QuickSettings, pages, 4), (TrayText.QuickTools, tools, 3) })
            if (found.Where(x => !ReferenceEquals(x.Item, best)).Take(most).Select(x => x.Item).ToList() is { Count: > 0 } some) { rows.Add(head); rows.AddRange(some); }
        return rows;
    }

    private void Fill(List<object> top, List<(FileIndex Index, int Entry)> hits, int total, long ms)
    {
        string asked = $"{_box.Text}|{_scope}|{_dirs}|{_groups[1].FindIndex(c => c.Checked)}|{_sortCol}{_sortUp}"; bool same = asked == _shown; object? was = same ? Selected : null; _shown = asked;
        _top = top; _hits = hits; _total = total; _ms = ms; _rows.Clear(); _pending = false;
        _list.VirtualListSize = Count; _sel = -1;
        // the same question answered again (a drive or the programs were read): the row chosen stays chosen
        int keep = was is QuickItem q ? _top.IndexOf(q) : was is FileRow f && _hits.FindIndex(h => h.Index.PathOf(h.Entry) == f.Path) is >= 0 and var at ? Files + 1 + at : -1;
        if (keep >= 0) Select(keep); else if (Count > 1) Select(1);
        _list.Invalidate();
        var (ready, all, names) = _drives.State; string index = ready < all ? TrayText.SearchReading(ready, all) : TrayText.SearchIndexed(names, all);
        string? problem = _problem is { } p ? TrayText.SearchScopeProblem(p.State, p.Path) : null;
        _notice.Text = problem ?? (ready < all ? index : TrayText.QuickNone); _notice.ForeColor = problem is null ? Theme.Paper2 : Theme.Warn; _notice.Visible = Count == 0; _list.Visible = Count > 0;
        _status.Text = _box.Text.Trim().Length == 0 && !Filtered ? index : ready < all ? $"{TrayText.SearchFound(total, hits.Count, ms)} · {index}" : TrayText.SearchFound(total, hits.Count, ms);
        if (_go is { } folder) { _go = null; Open(folder); }
    }

    private bool IsHead(int i) => i == Files || i < _top.Count && _top[i] is string;
    private object? Selected => At(_sel);
    private object? At(int i) => i < 0 || i >= Count || IsHead(i) ? null : i < _top.Count ? _top[i] : File(i);
    private string NameOf(int i) => i < _top.Count ? _top[i] as string ?? ((QuickItem)_top[i]).Title : i == Files ? TrayText.QuickFiles : i < Count ? _hits[i - Files - 1].Index.Name(_hits[i - Files - 1].Entry) : "";

    private void Select(int i)
    {
        if (i < 0 || i >= Count || IsHead(i)) return;
        _sel = i; _list.SelectedIndices.Clear(); _list.SelectedIndices.Add(i);   // told to Windows too, for a screen reader
        _list.EnsureVisible(i == 1 ? 0 : i); _list.Invalidate();
    }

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
        var (x, e) = _hits[i - Files - 1]; string path = x.PathOf(e), name = x.Name(e); bool dir = x.IsDir(e); var (size, ticks) = SearchForm.Stat(x, e);
        string ext = dir ? "" : Path.GetExtension(name).ToLowerInvariant(); bool own = ext is ".exe" or ".lnk" or ".ico" or ".scr"; string key = dir ? @"\dir" : own ? path : ext.Length is > 1 and < 16 ? ext : @"\file";
        if (_icons.Count > 3000) _icons.Clear();
        if (!_icons.TryGetValue(key, out var icon)) _icons[key] = icon = SearchForm.ShellIcon(path, ext, dir, own);
        if (_rows.Count > 2000) _rows.Clear();
        return _rows[i] = new(path, name, Path.GetDirectoryName(path) ?? x.Root, size < 0 ? "" : SearchForm.Bytes(size), ticks == 0 ? "" : new DateTime(ticks, DateTimeKind.Utc).ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture), dir, icon);
    }

    // name, folder, size and date across a row, from the side the language starts at
    private Rectangle[] Cells(Rectangle row)
    {
        int lead = U(46), date = U(124), size = U(84), rest = row.Width - lead - U(12) - date - size, name = rest * 45 / 100; int x = lead; var cells = new Rectangle[4];
        foreach (var (i, w) in new[] { (0, name), (1, rest - name), (2, size), (3, date) }) { cells[i] = Mirror(row, x, w - U(10)); x += w; }
        return cells;
    }
    private static Rectangle Mirror(Rectangle row, int x, int width) => new(TrayText.Rtl ? row.Right - x - width : row.X + x, row.Y, width, row.Height);

    private void SortAt(int x)
    {
        int col = Array.FindIndex(Cells(new Rectangle(0, 0, _list.ClientSize.Width, 1)), c => x >= c.X - U(5) && x < c.Right + U(5)); if (col < 0) return;
        bool first = col < 2;   // names from A, but the largest and the newest first; the third click brings the best matches back
        if (_sortCol != col) { _sortCol = col; _sortUp = first; } else if (_sortUp == first) _sortUp = !first; else _sortCol = -1;
        Find();
    }

    private void Draw(Graphics g, int i, Rectangle r)
    {
        using (var back = new SolidBrush(Theme.Ink)) g.FillRectangle(back, r);
        if (i >= Count) return;
        var side = TrayText.Rtl ? TextFormatFlags.Right : TextFormatFlags.Left; const TextFormatFlags Line = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
        var fa = side | Line | TextFormatFlags.EndEllipsis | (TrayText.Rtl ? TextFormatFlags.RightToLeft : 0);
        if (IsHead(i))
        {
            var cells = Cells(r);
            if (i != Files) { TextRenderer.DrawText(g, NameOf(i), Head, Mirror(r, U(12), r.Width - U(24)), Theme.Paper3, fa); return; }
            string[] names = [TrayText.QuickFiles, TrayText.SearchFolder, TrayText.SearchSize, TrayText.SearchDate]; cells[0] = Rectangle.Union(cells[0], Mirror(r, U(12), U(34)));
            for (int c = 0; c < 4; c++) TextRenderer.DrawText(g, names[c] + (_sortCol != c ? "" : _sortUp ? "  ▲" : "  ▼"), Head, cells[c], _sortCol == c ? Theme.Yellow : Theme.Paper3, fa);
            using var rule = new Pen(Theme.Rule); g.DrawLine(rule, r.X + U(12), r.Bottom - 1, r.Right - U(12), r.Bottom - 1); return;
        }
        if (i == _sel)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias; using var path = Theme.RoundRect(new Rectangle(r.X + U(4), r.Y + 1, r.Width - U(8) - 1, r.Height - 3), U(6)); using var fill = new SolidBrush(Theme.Select); g.FillPath(fill, path); g.SmoothingMode = SmoothingMode.Default;
        }
        void Picture(Bitmap? b, int px) { if (b is null) return; var at = Mirror(r, U(12) + (U(24) - px) / 2, px); g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(b, at.X, r.Y + (r.Height - px) / 2, px, px); }
        if (i < _top.Count)
        {
            var it = (QuickItem)_top[i]; string kind = it.Kind switch { QuickKind.App => TrayText.SearchPrograms, QuickKind.Setting => TrayText.QuickSettings, _ => TrayText.QuickTools };
            if (it.Kind == QuickKind.App) Picture(_apps.Icon(it.Target), U(24)); else TextRenderer.DrawText(g, it.Glyph, Glyphs, Mirror(r, U(12), U(24)), it.Kind == QuickKind.Tool ? Theme.Yellow : Theme.Cpu, Line | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);
            int end = U(150); TextRenderer.DrawText(g, it.Title, Row1, Mirror(r, U(46), r.Width - U(58) - end), Theme.Paper, fa);
            TextRenderer.DrawText(g, kind, Row2, Mirror(r, r.Width - end - U(12), end), Theme.Paper3, Line | TextFormatFlags.EndEllipsis | (TrayText.Rtl ? TextFormatFlags.Left | TextFormatFlags.RightToLeft : TextFormatFlags.Right));
            return;
        }
        // names and paths keep their own left-to-right order at either side
        var f = File(i); var cell = Cells(r); Picture(f.Icon, U(16));
        TextRenderer.DrawText(g, f.Name, Row1, cell[0], f.Dir ? Theme.Yellow : Theme.Paper, side | Line | TextFormatFlags.EndEllipsis); TextRenderer.DrawText(g, f.Folder, Row2, cell[1], Theme.Paper3, side | Line | TextFormatFlags.PathEllipsis | TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(g, f.Size, Row2, cell[2], Theme.Paper2, side | Line); TextRenderer.DrawText(g, f.Date, Row2, cell[3], Theme.Paper2, side | Line);
    }

    // programs and files through Explorer, so they run as the signed-in user and not with the tray's administrator rights
    private void Open(bool folder)
    {
        if (_pending) { _go = folder; return; }
        var chosen = Selected; if (chosen is null || folder && chosen is not FileRow) return;
        AllowSetForegroundWindow(-1); Hide();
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
            case Keys.Escape when !_drive.DroppedDown: if (_filters.ContainsFocus) _box.Focus(); else Hide(); return true;
            case Keys.Tab when _box.Focused && !_filters.Visible: ToggleFilters(); return true;
            case Keys.Control | Keys.L: if (!_filters.Visible) ToggleFilters(); _path.Focus(); _path.SelectAll(); return true;
            case Keys.Enter when _path.Focused: SetScope(_path.Text); _box.Focus(); return true;
            case Keys.Enter when _box.Focused: Open(false); return true;   // on a button, a chip or the drive list Enter is theirs
            case Keys.Control | Keys.Enter: Open(true); return true;
            case Keys.Down or Keys.Up or Keys.PageDown or Keys.PageUp when _box.Focused && Count > 0:
                Step((keys is Keys.Down or Keys.PageDown ? 1 : -1) * (page ? Math.Max(1, _list.ClientSize.Height / U(32) - 1) : 1)); return true;
            case Keys.Control | Keys.C when _box.Focused && _box.SelectionLength == 0: CopyPath(); return true;
        }
        return base.ProcessCmdKey(ref msg, keys);
    }

    protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); if (!_dialog) Hide(); }
    protected override void OnFormClosing(FormClosingEventArgs e) { if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); } base.OnFormClosing(e); }
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); int round = 2; _ = DwmSetWindowAttribute(Handle, 33 /* DWMWA_WINDOW_CORNER_PREFERENCE */, ref round, 4); }   // Windows 11; square on 10
    protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ClassStyle |= 0x20000 /* CS_DROPSHADOW */; return p; } }
    protected override void OnPaint(PaintEventArgs e) { base.OnPaint(e); using var edge = new Pen(Theme.Rule); e.Graphics.DrawRectangle(edge, 0, 0, Width - 1, Height - 1); }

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
