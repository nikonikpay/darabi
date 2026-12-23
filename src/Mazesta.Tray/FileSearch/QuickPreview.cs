using System.Text; using Mazesta.Core.Search;
namespace Mazesta.Tray.FileSearch;

/// <summary>
/// What is in the file chosen in the quick search, without opening it: a picture (<see cref="FilePicture"/>: pictures, video, PDF, Photoshop, design and Office files, and whatever else Explorer shows),
/// the first lines of a text, or only its sign, name, size and date. Made on one background thread, the newest choice only, so arrowing down the list never waits.
/// Nothing is read from a file whose content is not on this PC (OneDrive would download it).
/// </summary>
internal sealed class QuickPreview : Control
{
    private const int MostText = 24 * 1024, Lines = 80; private const FileAttributes Away = FileAttributes.Offline | (FileAttributes)0x440000 /* RECALL_ON_OPEN, RECALL_ON_DATA_ACCESS */;
    private static readonly HashSet<string> Texts = new("txt log md csv tsv json jsonc xml yml yaml ini cfg conf inf reg bat cmd ps1 srt ass vtt sub cs js ts py cpp c h hpp java html htm css php sql sh go rs lua toml editorconfig gitignore".Split(' ').Select(e => "." + e), StringComparer.OrdinalIgnoreCase);
    private static readonly Encoding OldPersian = CodePagesEncodingProvider.Instance.GetEncoding(1256)!;   // Latin and Arabic: what old Persian subtitles and notes are saved in
    private static readonly Font Big = new("Segoe MDL2 Assets", 44f), Name1 = Theme.Reg(10.5f), Small = Theme.Reg(9f), Mono = new("Consolas", 8.5f);
    public sealed record File(string Path, string Name, string Folder, string Size, string Date, string Glyph, bool Dir);
    private readonly object _gate = new(); private File? _file, _asked; private Bitmap? _picture; private string[]? _text; private bool _busy, _making;

    public QuickPreview() { DoubleBuffered = true; ResizeRedraw = true; SetStyle(ControlStyles.Selectable, false); TabStop = false; }

    /// <summary>The chosen file, or null when what is chosen is not one.</summary>
    public void Show(File? file)
    {
        if (file == _file) return;
        _file = file; _picture?.Dispose(); _picture = null; _text = null; _making = file is { Dir: false }; Invalidate(); if (!_making) { lock (_gate) _asked = null; return; }
        lock (_gate) { _asked = file; if (_busy) return; _busy = true; }
        var t = new Thread(Work) { IsBackground = true, Name = "Mazesta preview" }; t.SetApartmentState(ApartmentState.STA); t.Start();
    }

    private void Work()
    {
        while (true)
        {
            File f; lock (_gate) { if (_asked is null) { _busy = false; return; } f = _asked; _asked = null; }
            Bitmap? picture = null; string[]? text = null; int w = LogicalToDeviceUnits(480);
            try
            {
                if ((System.IO.File.GetAttributes(f.Path) & Away) == 0) { if (Texts.Contains(Path.GetExtension(f.Path))) text = Read(f.Path); else if (Project(f.Path) is { Length: > 0 } made) text = made; else picture = FilePicture.Of(f.Path, w, () => { lock (_gate) return _asked is not null || _file != f; }); }
                if (picture is null && text is null) picture = ShellApps.Picture(f.Path, w / 4, w / 4, 0x4 /* SIIGBF_ICONONLY */);   // the sign its own program gives it
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidCastException or System.Runtime.InteropServices.ExternalException) { }   // the name, size and date still show
            try { BeginInvoke(() => { if (_file == f) { _picture = picture; _text = text; _making = false; Invalidate(); } else picture?.Dispose(); }); } catch (InvalidOperationException) { picture?.Dispose(); }
        }
    }

    // Premiere and After Effects keep no picture in their projects: what the project is made of is shown instead
    private static string[]? Project(string path)
    {
        string ext = Path.GetExtension(path).ToLowerInvariant(); if (ext is not (".prproj" or ".aep" or ".aet")) return null;
        using var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16); if (Mazesta.Core.Pictures.ProjectList.Read(s, ext) is not { } p) return null;
        string[] Part(string title, IReadOnlyList<string> names) => names.Count == 0 ? [] : [$"{title} ({names.Count})", .. names.Select(n => "   " + n), ""];
        return [.. Part(ext == ".prproj" ? TrayText.ProjectSequences : TrayText.ProjectComps, p.Scenes), .. Part(TrayText.ProjectFiles, p.Files)];
    }

    private static string[]? Read(string path)
    {
        using var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); var b = new byte[MostText]; int n = s.ReadAtLeast(b, MostText, false); var data = b.AsSpan(0, n);
        string text;
        if (data.StartsWith((byte[])[0xFF, 0xFE])) text = Encoding.Unicode.GetString(data[2..]); else if (data.StartsWith((byte[])[0xFE, 0xFF])) text = Encoding.BigEndianUnicode.GetString(data[2..]);
        else if (data.Contains((byte)0)) return null;   // not a text, whatever its name says
        else
        {
            if (n == MostText) { int cut = n; while (cut > n - 4 && (data[cut - 1] & 0xC0) == 0x80) cut--; if (cut > 0 && data[cut - 1] >= 0xC0) data = data[..(cut - 1)]; }   // the last letter may have been cut in the middle
            text = System.Text.Unicode.Utf8.IsValid(data) ? Encoding.UTF8.GetString(data) : OldPersian.GetString(data);
        }
        return [.. text.TrimStart('\uFEFF').Replace("\t", "    ").Split('\n').Take(Lines).Select(l => l.TrimEnd('\r') is { Length: > 200 } l2 ? l2[..200] : l.TrimEnd('\r'))];
    }

    // a line reads from the side its first letter belongs to
    private static bool Rtl(string s) { foreach (char c in s) { if (c is >= '\u0590' and <= '\u08FF' or >= '\uFB1D' and <= '\uFEFC') return true; if (char.IsLetter(c)) return false; } return false; }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e); int U(int v) => LogicalToDeviceUnits(v); var g = e.Graphics; int pad = U(14), foot = U(118); var box = new Rectangle(pad, pad, Width - 2 * pad, Height - pad - foot); if (box.Width < 20 || box.Height < 20) return;
        const TextFormatFlags centre = TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix;
        if (_file is not { } f) { TextRenderer.DrawText(g, TrayText.QuickPreviewNone, Small, new Rectangle(pad, 0, box.Width, Height), QuickForm.Text2, centre | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | (TrayText.Rtl ? TextFormatFlags.RightToLeft : 0)); return; }
        if (_picture is { } p)
        {
            double k = Math.Min(1, Math.Min((double)box.Width / p.Width, (double)box.Height / p.Height)); int w = Math.Max(1, (int)(p.Width * k)), h = Math.Max(1, (int)(p.Height * k));
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic; g.DrawImage(p, box.X + (box.Width - w) / 2, box.Y + (box.Height - h) / 2, w, h);
        }
        else if (_text is { } lines)
        {
            int y = box.Y; g.SetClip(box);
            foreach (var l in lines)
            {
                bool rtl = Rtl(l); var font = rtl ? Small : Mono; if (y > box.Bottom) break;
                TextRenderer.DrawText(g, l, font, new Rectangle(box.X, y, box.Width, font.Height), QuickForm.Text2, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.PreserveGraphicsClipping | (rtl ? TextFormatFlags.RightToLeft | TextFormatFlags.Right : TextFormatFlags.Left)); y += font.Height;
            }
            g.ResetClip();
        }
        else TextRenderer.DrawText(g, f.Glyph, Big, box, _making ? QuickForm.Text2 : Theme.Yellow, centre | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        int at = Height - foot + U(12); var name = new Rectangle(pad, at, box.Width, U(46));
        TextRenderer.DrawText(g, f.Name, Name1, name, QuickForm.Text1, centre | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.TextBoxControl);
        TextRenderer.DrawText(g, f.Size.Length > 0 ? $"{f.Size}   {f.Date}" : f.Date, Small, new Rectangle(pad, at + U(48), box.Width, U(20)), QuickForm.Text2, centre);
        TextRenderer.DrawText(g, f.Folder, Small, new Rectangle(pad, at + U(70), box.Width, U(20)), QuickForm.Text2, centre | TextFormatFlags.PathEllipsis | TextFormatFlags.SingleLine);
    }

    protected override void Dispose(bool disposing) { if (disposing) { lock (_gate) _asked = null; _picture?.Dispose(); _picture = null; } base.Dispose(disposing); }
}
