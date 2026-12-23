using System.Drawing.Imaging; using System.Runtime.InteropServices; using System.Text; using ComTypes = System.Runtime.InteropServices.ComTypes;
namespace Mazesta.Tray.FileSearch;

/// <summary>What Explorer's preview pane shows for a file (Word, Excel, PowerPoint and any program that gives one), drawn into a window off the screen and photographed. Only ever run in the helper process, never elevated.</summary>
internal static class ShellPreview
{
    private const int MostMs = 10_000;

    public static Bitmap? Capture(string path, int size)
    {
        var name = new StringBuilder(64); uint n = 64;
        if (AssocQueryStringW(0, 16 /* ASSOCSTR_SHELLEXTENSION */, Path.GetExtension(path), "{8895b1c6-b41f-4c1c-a562-0d564250836f}", name, ref n) != 0 || !Guid.TryParse(name.ToString(), out var clsid)) return null;
        Guid unknown = new("00000000-0000-0000-C000-000000000046"); if (CoCreateInstance(ref clsid, 0, 4 /* out of process */, ref unknown, out var made) != 0 && CoCreateInstance(ref clsid, 0, 1, ref unknown, out made) != 0) return null;
        try
        {
            if (made is not IPreviewHandler show || !Initialize(made, path)) return null;
            using var window = new Off { FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, BackColor = Color.White, Bounds = new Rectangle(-20_000, -20_000, size * 3 / 2, size * 2) }; window.Show();
            var r = new Rect { Right = window.ClientSize.Width, Bottom = window.ClientSize.Height }; if (show.SetWindow(window.Handle, ref r) != 0) return null;
            try
            {
                show.SetRect(ref r); if (show.DoPreview() != 0) return null;
                // the program draws when it is ready and says nothing about it: its window is looked at until it holds something and has stopped changing
                Bitmap? last = null; long seen = 0;
                for (int waited = 0; waited < MostMs; waited += 200)
                {
                    for (int i = 0; i < 10; i++) { Application.DoEvents(); Thread.Sleep(20); }
                    var now = new Bitmap(window.Width, window.Height, PixelFormat.Format32bppRgb); using (var g = Graphics.FromImage(now)) { nint dc = g.GetHdc(); try { PrintWindow(window.Handle, dc, 2 /* PW_RENDERFULLCONTENT */); } finally { g.ReleaseHdc(dc); } }
                    long sum = Sum(now, out bool plain); last?.Dispose(); last = now; if (!plain && sum == seen) return last; seen = sum;
                }
                last?.Dispose(); return null;
            }
            finally { show.Unload(); }
        }
        finally { Marshal.FinalReleaseComObject(made); }
    }

    private static bool Initialize(object handler, string path)
    {
        if (handler is IInitializeWithStream s && SHCreateStreamOnFileEx(path, 0x40, 0, false, 0, out var stream) == 0) return s.Initialize(stream, 0) == 0;
        return handler is IInitializeWithFile f && f.Initialize(path, 0) == 0;
    }

    // a sum of the points, and whether there is only an empty page or a "loading" line: hardly any point differs from its neighbour
    private static long Sum(Bitmap b, out bool plain)
    {
        var d = b.LockBits(new(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb); var px = new int[b.Width * b.Height]; try { Marshal.Copy(d.Scan0, px, 0, px.Length); } finally { b.UnlockBits(d); }
        long sum = 17; int edges = 0; for (int i = 1; i < px.Length; i++) { sum = unchecked(sum * 31 + px[i]); if (px[i] != px[i - 1]) edges++; }
        plain = edges < px.Length / 200; return sum;
    }

    private sealed class Off : Form { protected override bool ShowWithoutActivation => true; protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x08000080; /* no activation, not in Alt+Tab */ return p; } } }
    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [ComImport, Guid("8895b1c6-b41f-4c1c-a562-0d564250836f"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPreviewHandler { [PreserveSig] int SetWindow(nint window, ref Rect r); [PreserveSig] int SetRect(ref Rect r); [PreserveSig] int DoPreview(); [PreserveSig] int Unload(); }
    [ComImport, Guid("b824b49d-22ac-4161-ac8a-9916e8fa3f7f"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IInitializeWithStream { [PreserveSig] int Initialize(ComTypes.IStream stream, int mode); }
    [ComImport, Guid("b7d14566-0509-4cce-a71f-0a554233bd9b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IInitializeWithFile { [PreserveSig] int Initialize([MarshalAs(UnmanagedType.LPWStr)] string path, int mode); }
    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] private static extern int AssocQueryStringW(int flags, int what, string ext, string extra, StringBuilder found, ref uint length);
    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] private static extern int SHCreateStreamOnFileEx(string path, int mode, int attributes, bool create, nint template, out ComTypes.IStream stream);
    [DllImport("ole32.dll")] private static extern int CoCreateInstance(ref Guid clsid, nint outer, int context, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object made);
    [DllImport("user32.dll")] private static extern bool PrintWindow(nint window, nint dc, uint flags);
}
