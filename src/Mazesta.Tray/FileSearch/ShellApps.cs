using System.Collections.Concurrent; using System.Drawing.Imaging; using System.Runtime.InteropServices; using Mazesta.Core.Search;
namespace Mazesta.Tray.FileSearch;

/// <summary>
/// The programs installed on this PC, as Windows' own Apps folder lists them (desktop programs and Store apps alike), with their icons. Read on a
/// background thread when the search opens and the list is old, and kept: reading it takes about a second.
/// </summary>
internal sealed class ShellApps(Action<string>? log) : IDisposable
{
    private static readonly TimeSpan Age = TimeSpan.FromMinutes(5);
    private readonly ConcurrentDictionary<string, Bitmap> _icons = new(); private int _busy; private DateTime _read; private volatile bool _closed;
    public IReadOnlyList<QuickItem> Items { get; private set; } = [];
    /// <summary>The list or its icons are new (raised on the background thread).</summary>
    public event Action? Changed;
    public Bitmap? Icon(string id) => _icons.GetValueOrDefault(id);

    public void Refresh()
    {
        if (DateTime.UtcNow - _read < Age || Interlocked.Exchange(ref _busy, 1) == 1) return;
        var t = new Thread(() =>
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                Items = Read(); _read = DateTime.UtcNow; long names = clock.ElapsedMilliseconds; Changed?.Invoke();
                int size = 32 * Math.Max(96, GetDpiForSystem()) / 96;
                foreach (var a in Items) { if (_closed) return; if (!_icons.ContainsKey(a.Target) && Picture(@"shell:AppsFolder\" + a.Target, size, size, 0x4 /* SIIGBF_ICONONLY */) is { } b) _icons[a.Target] = b; }
                log?.Invoke($"{Items.Count} programs in {names} ms, {_icons.Count} icons in {clock.ElapsedMilliseconds} ms"); Changed?.Invoke();
            }
            catch (Exception e) when (e is InvalidCastException or ExternalException) { log?.Invoke($"the programs were not read: {e.Message}"); }   // the files and the settings are still found
            finally { Volatile.Write(ref _busy, 0); }
        }) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "Mazesta programs" };
        t.SetApartmentState(ApartmentState.STA); t.Start();
    }

    private static List<QuickItem> Read()
    {
        var found = new List<QuickItem>(); Guid item = typeof(IShellItem).GUID, list = typeof(IEnumShellItems).GUID, asList = new("94f60519-2850-4924-aa5a-d15e84868039") /* BHID_EnumItems */;
        Marshal.ThrowExceptionForHR(SHCreateItemFromParsingName("shell:AppsFolder", 0, ref item, out var o)); var folder = (IShellItem)o;
        Marshal.ThrowExceptionForHR(folder.BindToHandler(0, ref asList, ref list, out var e)); var all = (IEnumShellItems)e;
        while (all.Next(1, out var app, out uint n) == 0 && n == 1)
        {
            if (Name(app, 0) is { Length: > 0 } title && Name(app, 0x80018001) /* SIGDN_PARENTRELATIVEPARSING: the program's id */ is { Length: > 0 } id) found.Add(new(QuickKind.App, title, "", id));
            Marshal.FinalReleaseComObject(app);
        }
        Marshal.FinalReleaseComObject(all); Marshal.FinalReleaseComObject(folder);
        return [.. found.DistinctBy(a => a.Target)];
    }

    private static string? Name(IShellItem i, uint form)
    {
        if (i.GetDisplayName(form, out nint p) != 0) return null;
        try { return Marshal.PtrToStringUni(p); } finally { Marshal.FreeCoTaskMem(p); }
    }

    /// <summary>Windows' picture of an item of the shell (a program's id in the Apps folder, or a file), at most this large and in its own shape; null when it has none.</summary>
    internal static Bitmap? Picture(string item, int width, int height, int flags)
    {
        Guid g = typeof(IShellItemImageFactory).GUID;
        if (SHCreateItemFromParsingName(item, 0, ref g, out var o) != 0) return null;
        try
        {
            if (((IShellItemImageFactory)o).GetImage(new Size(width, height), flags, out nint h) != 0) return null;
            // read top row first, with its transparency (Image.FromHbitmap drops it)
            var info = new BitmapHeader { Size = 40 }; byte[] px; int w, hh; nint dc = GetDC(0);
            try
            {
                if (GetDIBits(dc, h, 0, 0, null, ref info, 0) == 0) return null;   // its real size: a thumbnail keeps the shape of the picture
                w = info.Width; hh = Math.Abs(info.Height); if (w is < 1 or > 4096 || hh is < 1 or > 4096) return null;
                info = new BitmapHeader { Size = 40, Width = w, Height = -hh, Planes = 1, Bits = 32 }; px = new byte[w * hh * 4];
                if (GetDIBits(dc, h, 0, (uint)hh, px, ref info, 0) == 0) return null;
            }
            finally { _ = ReleaseDC(0, dc); DeleteObject(h); }
            bool clear = true; for (int i = 3; i < px.Length && clear; i += 4) clear = px[i] == 0; if (clear) for (int i = 3; i < px.Length; i += 4) px[i] = 255;   // a picture with no transparency at all may come with that byte unset
            var bmp = new Bitmap(w, hh, PixelFormat.Format32bppPArgb); var d = bmp.LockBits(new(0, 0, w, hh), ImageLockMode.WriteOnly, bmp.PixelFormat);
            Marshal.Copy(px, 0, d.Scan0, px.Length); bmp.UnlockBits(d); return bmp;
        }
        finally { Marshal.FinalReleaseComObject(o); }
    }

    // the pictures are left to the collector: the background thread may still be adding one
    public void Dispose() { _closed = true; Changed = null; Items = []; _icons.Clear(); }

    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem
    {
        [PreserveSig] int BindToHandler(nint context, ref Guid handler, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object found);
        [PreserveSig] int GetParent(out IShellItem parent);
        [PreserveSig] int GetDisplayName(uint form, out nint name);
    }
    [ComImport, Guid("70629033-e363-4a28-a567-0db78006e6d7"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IEnumShellItems { [PreserveSig] int Next(uint count, out IShellItem item, out uint got); }
    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory { [PreserveSig] int GetImage(Size size, int flags, out nint bitmap); }

    [StructLayout(LayoutKind.Sequential)] private struct BitmapHeader { public int Size, Width, Height; public short Planes, Bits; public int Compression, ImageSize, X, Y, Used, Important, Mask0, Mask1, Mask2; }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SHCreateItemFromParsingName(string path, nint context, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object item);
    [DllImport("user32.dll")] private static extern int GetDpiForSystem();
    [DllImport("user32.dll")] private static extern nint GetDC(nint w);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint w, nint dc);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint o);
    [DllImport("gdi32.dll")] private static extern int GetDIBits(nint dc, nint bitmap, uint start, uint lines, byte[]? bits, ref BitmapHeader info, uint usage);
}
