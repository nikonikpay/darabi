using System.Diagnostics; using System.Drawing.Drawing2D; using System.Drawing.Imaging; using System.Runtime.InteropServices; using ComTypes = System.Runtime.InteropServices.ComTypes;
using Mazesta.Core.Pictures; using Mazesta.Diagnostics.Windows; using Mazesta.Hardware.Pictures; using Microsoft.Win32;
namespace Mazesta.Tray.FileSearch;

/// <summary>
/// A picture of what is in a file, from the first of these that has one: the file's own first page or merged picture (PDF, Illustrator, Photoshop), Windows' thumbnail, the picture a design
/// program keeps inside its file (<see cref="FileThumbs"/>), and last what Explorer shows for it. That last one runs other makers' code on a file of any origin, and what is installed for one
/// user only is not given to an elevated program, so it is made by this same exe started with the desktop's ordinary rights (<see cref="Helper"/>), which also takes any crash of theirs.
/// </summary>
internal static class FilePicture
{
    public const string Argument = "--file-picture"; private const int HelperMs = 15_000, SettleMs = 250;
    private const string ThumbNew = "{e357fccd-a995-4576-b01f-234630154e96}", ThumbOld = "{BB2E617C-0920-11D1-9A0B-00C04FC2D6C1}", PreviewKind = "{8895b1c6-b41f-4c1c-a562-0d564250836f}";

    /// <param name="stale">true once another file was chosen: a slow one is then given up</param>
    public static Bitmap? Of(string path, int size, Func<bool> stale)
    {
        string ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext is ".pdf" or ".ai" or ".ait" && Try(() => Pdf(path, size)) is { } page)
        {
            // the PDF part of an Illustrator file can be an empty page to Windows, or Adobe's note that it was saved without one: the program's own small picture is then what is in the file
            if (ext == ".pdf" || Try(() => Inside(path, ext, size)) is not { } kept) return page;
            if (Alike(page, kept)) { kept.Dispose(); return page; }
            page.Dispose(); return kept;
        }
        if (ext == ".stl") return Try(() => Model(path, size, stale));
        if (ext is ".psd" or ".psb" && Try(() => Photoshop(path, size)) is { } merged) return merged;
        if (Try(() => ShellApps.Picture(path, size, size, 0x8 /* SIIGBF_THUMBNAILONLY */)) is { } known) return known;
        if (Try(() => Inside(path, ext, size)) is { } inside) return inside;
        if (!Helped(ext)) return null;
        for (int i = 0; i < SettleMs; i += 50) { if (stale()) return null; Thread.Sleep(50); }   // arrowing down the list starts no program for each file passed
        return Try(() => Helper(path, size, stale));
    }

    private static Bitmap? Try(Func<Bitmap?> read)
    {
        try { return read(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidCastException or ExternalException or NotSupportedException or InvalidDataException or InvalidOperationException or OutOfMemoryException or OverflowException or TimeoutException) { return null; }   // the next way is tried, or the file's icon shows
    }

    private static Bitmap? Pdf(string path, int size)
    {
        using (var s = Open(path)) { var head = new byte[4]; if (s.ReadAtLeast(head, 4, false) < 4 || !head.AsSpan().SequenceEqual("%PDF"u8)) return null; }   // an Illustrator file holds a PDF only when it was saved so
        using var pdf = new PdfPages(path); return pdf.Count == 0 ? null : Fit(new MemoryStream(pdf.Render(0, 200, size).Picture), size);
    }

    private static bool Alike(Bitmap a, Bitmap b)
    {
        const int n = 16; using Bitmap x = Tiny(a), y = Tiny(b);
        for (int i = 0; i < n * n; i++) if (Math.Abs(x.GetPixel(i % n, i / n).GetBrightness() - y.GetPixel(i % n, i / n).GetBrightness()) > 0.25f) return false;
        return true;
        static Bitmap Tiny(Bitmap from) { var t = new Bitmap(n, n, PixelFormat.Format24bppRgb); using var g = Graphics.FromImage(t); g.Clear(Color.White); g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(from, 0, 0, n, n); return t; }
    }

    private static Bitmap? Photoshop(string path, int size) { using var full = Shell.PictureConverter.Photoshop(path, keepAlpha: true, mostPixels: 40_000_000); return Fit(full, size); }

    private static Bitmap? Inside(string path, string ext, int size)
    {
        byte[]? found; if (ext == ".max") found = Summary(path) is { } s ? FileThumbs.Summary(s) : null; else using (var file = Open(path)) using (var plain = ext == ".blend" ? Unpacked(file) : null) found = FileThumbs.Read(plain is null ? file : plain, ext);
        return found is null ? null : Fit(new MemoryStream(found), size);
    }

    // drawn twice as large and made smaller, for smooth edges
    private static Bitmap? Model(string path, int size, Func<bool> stale)
    {
        using var file = Open(path); if (StlPicture.Draw(file, 2 * size, stale) is not { } points) return null;
        var held = GCHandle.Alloc(points, GCHandleType.Pinned);
        try { using var big = new Bitmap(2 * size, 2 * size, 8 * size, PixelFormat.Format32bppArgb, held.AddrOfPinnedObject()); return Fit(big, size); }
        finally { held.Free(); }
    }

    // the first 2 MB of a Blender file packed with zstd (what version 3 and later save), by the unpacker Windows has for its own archives; an older Windows, whose copy lacks zstd, gives nothing
    private static MemoryStream? Unpacked(FileStream file)
    {
        var b = new byte[(int)Math.Min(4 << 20, file.Length)]; file.ReadExactly(b); file.Position = 0; if (!b.AsSpan().StartsWith((byte[])[0x28, 0xB5, 0x2F, 0xFD])) return null;
        try
        {
            nint a = archive_read_new(); if (a == 0) return null;
            try
            {
                if (archive_read_support_filter_zstd(a) != 0 || archive_read_support_format_raw(a) != 0 || archive_read_open_memory(a, b, b.Length) != 0 || archive_read_next_header(a, out _) != 0) return null;
                var plain = new byte[2 << 20]; int have = 0; while (have < plain.Length && archive_read_data(a, ref plain[have], plain.Length - have) is > 0 and var n) have += (int)n;   // the piece ends inside a packed part: what came before that is good
                return new(plain, 0, have);
            }
            finally { _ = archive_read_free(a); }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { return null; }
    }

    private static FileStream Open(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
    private static Bitmap Fit(MemoryStream file, int size) { using (file) using (var image = Image.FromStream(file)) return Fit(image, size); }
    private static Bitmap Fit(Image image, int size)
    {
        double k = (double)size / Math.Max(image.Width, image.Height); if (image is not Metafile) k = Math.Min(1, k);
        var b = new Bitmap(Math.Max(1, (int)(image.Width * k)), Math.Max(1, (int)(image.Height * k)), PixelFormat.Format32bppPArgb); using var g = Graphics.FromImage(b);
        if (image is Metafile) g.Clear(Color.White); g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.Half; g.DrawImage(image, 0, 0, b.Width, b.Height); return b;
    }

    // whether Explorer has something for this kind that this elevated process cannot be given: a thumbnail of the user's own programs, or a program's preview
    private static bool Helped(string ext)
    {
        if (ext.Length < 2) return false;
        using var kind = Registry.ClassesRoot.OpenSubKey(ext); string? type = kind?.GetValue("") as string;
        foreach (string? at in (string?[])[ext, type, @"SystemFileAssociations\" + ext]) if (at is { Length: > 0 })
        {
            foreach (string what in (string[])[ThumbNew, ThumbOld]) { using var k = Registry.CurrentUser.OpenSubKey($@"Software\Classes\{at}\shellex\{what}"); if (k is not null) return true; }
            using var p = Registry.ClassesRoot.OpenSubKey($@"{at}\shellex\{PreviewKind}"); if (p is not null) return true;
        }
        return false;
    }

    private static Bitmap? Helper(string path, int size, Func<bool> stale)
    {
        string made = Path.Combine(Path.GetTempPath(), $"mazesta-{Guid.NewGuid():N}.png");
        try
        {
            using var p = Unelevated.Start(Environment.ProcessPath!, $"{Argument} \"{path}\" \"{made}\" {size}");
            for (int waited = 0; p is not null && !p.WaitForExit(50); waited += 50) if (stale() || waited > HelperMs) { p.Kill(); p.WaitForExit(1000); return null; }
            return File.Exists(made) ? Fit(new MemoryStream(File.ReadAllBytes(made)), size) : null;
        }
        finally { File.Delete(made); }
    }

    /// <summary>The helper's own run: one file in, one PNG out, or none.</summary>
    public static void Run(string path, string made, int size)
    {
        using var picture = Try(() => ShellApps.Picture(path, size, size, 0x8)) ?? Try(() => ShellPreview.Capture(path, size));
        if (picture is null) return;
        string part = made + ".part"; picture.Save(part, ImageFormat.Png); File.Move(part, made);   // whole or not there
    }

    // a compound file's summary information, read by Windows without loading the file (a scene can be gigabytes)
    private static byte[]? Summary(string path)
    {
        Guid g = typeof(IStorage).GUID; if (StgOpenStorageEx(path, 0x40 /* read, shared */, 5 /* any */, 0, 0, 0, ref g, out var storage) != 0 && StgOpenStorageEx(path, 0x20, 5, 0, 0, 0, ref g, out storage) != 0 || storage is null) return null;
        ComTypes.IStream? s = null;
        try
        {
            if (storage.OpenStream("\u0005SummaryInformation", 0, 0x10, 0, out s) != 0) return null;
            s.Stat(out var st, 1); if (st.cbSize is < 48 or > 16 << 20) return null; var b = new byte[st.cbSize]; s.Read(b, b.Length, 0); return b;
        }
        finally { if (s is not null) Marshal.FinalReleaseComObject(s); Marshal.FinalReleaseComObject(storage); }
    }

    [ComImport, Guid("0000000b-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IStorage { void CreateStream(); [PreserveSig] int OpenStream([MarshalAs(UnmanagedType.LPWStr)] string name, nint reserved, int mode, int reserved2, out ComTypes.IStream stream); }
    [DllImport("archiveint.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern nint archive_read_new();
    [DllImport("archiveint.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern int archive_read_free(nint a);
    [DllImport("archiveint.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern int archive_read_support_filter_zstd(nint a);
    [DllImport("archiveint.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern int archive_read_support_format_raw(nint a);
    [DllImport("archiveint.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern int archive_read_open_memory(nint a, byte[] from, nint size);
    [DllImport("archiveint.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern int archive_read_next_header(nint a, out nint entry);
    [DllImport("archiveint.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern nint archive_read_data(nint a, ref byte to, nint size);
    [DllImport("ole32.dll", CharSet = CharSet.Unicode)] private static extern int StgOpenStorageEx(string path, int mode, int format, int attributes, nint options, nint security, ref Guid iid, out IStorage? storage);
}
