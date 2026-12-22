using Mazesta.Core.Pictures;
namespace Mazesta.Tray.Shell;

/// <summary>
/// "Convert these", in a window of its own (Explorer's right-click entry, the search's, the tray menu and the app's box): pictures, PDF pages and Photoshop
/// files to JPG, PNG or PDF. Each file's result is listed as it is done (<see cref="PictureConverter"/>); the originals are never touched.
/// </summary>
internal sealed class ConvertForm : Form
{
    private readonly List<string> _paths = []; private readonly ComboBox _to; private readonly ListView _list; private readonly Label _status; private readonly Button _run, _add; private CancellationTokenSource? _stop;

    public static void Open(IEnumerable<string> paths) { var f = new ConvertForm(paths); f.FormClosed += (_, _) => f.Dispose(); f.Show(); FileSearch.SearchForm.Front(f); }

    private ConvertForm(IEnumerable<string> paths)
    {
        Theme.Window(this); Text = TrayText.ConvertTitle; StartPosition = FormStartPosition.CenterScreen; MinimumSize = new Size(760, 480); Size = new Size(940, 580);
        var opts = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 66, Padding = new Padding(12, 10, 12, 0), RightToLeft = TrayText.Dir, BackColor = Theme.Ink2 };
        _to = new ComboBox { Width = 130, Margin = new Padding(4, 4, 12, 0), AccessibleName = TrayText.ConvertTo }; Theme.Combo(_to); _to.Items.AddRange(["JPG", "PNG", "PDF"]); _to.SelectedIndex = 0;
        _run = Theme.Button(TrayText.ConvertRun, true, "\uE8AB"); _run.Click += (_, _) => { if (_stop is null) Run(); else { _stop.Cancel(); _run.Enabled = false; } };
        _add = Theme.Button(TrayText.ConvertAdd, false, "\uE710"); _add.Click += (_, _) => Pick();
        opts.Controls.AddRange([new Label { Text = TrayText.ConvertTo, AutoSize = true, ForeColor = Theme.Paper2, Margin = new Padding(0, 8, 6, 0), RightToLeft = TrayText.Dir }, _to, _run, _add]);
        _list = new ListView { Dock = DockStyle.Fill, View = View.Details, HideSelection = false, AccessibleName = TrayText.ConvertTitle };
        _list.Columns.Add(TrayText.ConvertFile, 300); _list.Columns.Add(TrayText.ResizeResult, 560); Theme.List(_list); Theme.DarkScroll(_list);
        _status = new Label { Dock = DockStyle.Bottom, Height = 36, Padding = new Padding(14, 0, 14, 0), Font = Theme.Semi(10.5f), RightToLeft = TrayText.Dir, TextAlign = ContentAlignment.MiddleLeft, BackColor = Theme.Ink2, ForeColor = Theme.Paper2 };
        Controls.Add(_list); Controls.Add(opts); Controls.Add(Theme.Banner(Theme.Picture, Theme.Ram, TrayText.ConvertTitle, TrayText.ConvertSub)); Controls.Add(_status);
        FormClosing += (_, _) => _stop?.Cancel(); Add(paths);
        if (_paths.Count > 0 && _paths.All(p => ConvertFiles.Already(p, ".jpg"))) _to.SelectedIndex = 1;   // JPG to JPG is nothing to do
    }

    private void Add(IEnumerable<string> paths)
    {
        foreach (var p in paths.Where(ConvertFiles.Takes).Except(_paths, StringComparer.OrdinalIgnoreCase).ToList()) { _paths.Add(p); _list.Items.Add(new ListViewItem([Path.GetFileName(p), ""]) { ForeColor = Theme.Paper }); }
        _run.Enabled = _paths.Count > 0; _status.ForeColor = Theme.Paper2; _status.Text = _paths.Count == 0 ? TrayText.ConvertNone : TrayText.Many(_paths.Count);
    }

    private void Pick()
    {
        using var f = new OpenFileDialog { Title = TrayText.ConvertAdd, CheckFileExists = true, Multiselect = true, Filter = TrayText.ConvertKinds + "|" + string.Join(';', ConvertFiles.Extensions.Select(e => "*" + e)) };
        if (f.ShowDialog(this) == DialogResult.OK) Add(f.FileNames);
    }

    private async void Run()
    {
        string to = "." + _to.Text.ToLowerInvariant(); int done = 0; using var stop = _stop = new CancellationTokenSource(); var token = stop.Token;
        _run.Text = TrayText.ConvertStop; _to.Enabled = _add.Enabled = false; _status.ForeColor = Theme.Paper2;
        for (int i = 0; i < _paths.Count && !token.IsCancellationRequested; i++)
        {
            int at = i; string path = _paths[i]; _status.Text = TrayText.ConvertProgress(at + 1, _paths.Count, 1, 1);
            var pages = new Progress<(int Page, int Of)>(p => { if (!IsDisposed && _stop is not null && p.Of > 1) _status.Text = TrayText.ConvertProgress(at + 1, _paths.Count, p.Page, p.Of); });
            var r = await Task.Run(() => PictureConverter.Convert(path, to, (p, n) => ((IProgress<(int, int)>)pages).Report((p, n)), token));
            if (IsDisposed) return;
            var row = _list.Items[i];
            if (r.Output is not null) { done++; row.SubItems[1].Text = (r.Pages > 1 ? TrayText.ConvertPages(r.Pages) : $"{r.Width}×{r.Height}") + $" · {Bytes(r.OldBytes)} → {Bytes(r.NewBytes)} · {Path.GetFileName(r.Output)}"; row.ForeColor = Theme.Pass; }
            else { row.SubItems[1].Text = TrayText.ConvertError(r.Error ?? ""); row.ForeColor = Theme.Fail; }
            _list.Invalidate();
        }
        _stop = null; _run.Text = TrayText.ConvertRun; _run.Enabled = _to.Enabled = _add.Enabled = true;
        _status.ForeColor = done == _paths.Count ? Theme.Pass : Theme.Fail; _status.Text = TrayText.ConvertDone(done, _paths.Count);
        Memory.Release();   // a large picture's memory is not kept by a program that is always on
    }

    private static string Bytes(long b) => b < 1024 ? FormattableString.Invariant($"{b} B") : b < 1 << 20 ? FormattableString.Invariant($"{b / 1024.0:0.#} KB") : FormattableString.Invariant($"{b / 1048576.0:0.#} MB");
}
