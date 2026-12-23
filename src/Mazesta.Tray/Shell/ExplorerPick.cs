using System.Runtime.InteropServices; using System.Runtime.InteropServices.ComTypes; using IDataObject = System.Runtime.InteropServices.ComTypes.IDataObject;
namespace Mazesta.Tray.Shell;

/// <summary>
/// The files and folders chosen in the Explorer window (its tab in front) or on the desktop the user is in now, for the search and the round menu; asked before either comes to the front.
/// Empty when another program is in front, nothing is chosen, or what is chosen is not on a disk (a phone, a file inside a ZIP). Explorer hands the whole selection over in one call.
/// </summary>
internal static class ExplorerPick
{
    private static readonly Guid TopBrowser = new("4C96BE40-915C-11CF-99D3-00AA004AE837"), DataObject = new("0000010E-0000-0000-C000-000000000046");

    public static string[] Read()
    {
        nint front = GetForegroundWindow(); string kind = Class(front); bool desktop = kind is "Progman" or "WorkerW";
        if (!desktop && kind != "CabinetWClass" || IsHungAppWindow(front)) return [];
        try { return Browser(front, desktop) is { } b ? Chosen(b) : []; }
        catch (Exception e) when (e is COMException or InvalidCastException or ArgumentException or NullReferenceException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or UnauthorizedAccessException) { return []; }   // Explorer closed or restarted meanwhile
    }

    private static IShellBrowser? Browser(nint front, bool desktop)
    {
        dynamic windows = ((dynamic)Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!)!).Windows();
        if (desktop) { object at = 0, root = 0; int handle = 0; return Of((object?)windows.FindWindowSW(ref at, ref root, 8 /* SWC_DESKTOP */, ref handle, 1 /* SWFO_NEEDDISPATCH */)); }
        // Windows 11 gives each tab a window; the one in front is the first of its kind in the frame. Windows 10 has none, and one browser a frame
        nint tab = FindWindowEx(front, 0, "ShellTabWindowClass", null); int count = windows.Count;
        for (int i = 0; i < count; i++)
        {
            object? w = windows.Item(i); if (w is null) continue;
            try { if ((nint)(long)((dynamic)w).HWND != front || Of(w) is not { } b) continue; if (tab == 0) return b; b.GetWindow(out nint own); if (own == tab) return b; }
            catch (Exception e) when (e is COMException or InvalidCastException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { }   // a window that is closing
        }
        return null;
        static IShellBrowser? Of(object? w) { if (w is not IServiceProvider s) return null; Guid service = TopBrowser, id = typeof(IShellBrowser).GUID; return s.QueryService(ref service, ref id) as IShellBrowser; }
    }

    private static string[] Chosen(IShellBrowser browser)
    {
        browser.QueryActiveShellView(out var view); if (view is not IFolderView folder) return [];
        folder.ItemCount(1 /* SVGIO_SELECTION */, out int count); if (count == 0) return [];
        var id = DataObject; folder.Items(1 | unchecked((int)0x80000000) /* in the order shown */, ref id, out var data);
        var ask = new FORMATETC { cfFormat = 15 /* CF_HDROP */, dwAspect = DVASPECT.DVASPECT_CONTENT, lindex = -1, tymed = TYMED.TYMED_HGLOBAL }; ((IDataObject)data).GetData(ref ask, out var medium);
        try
        {
            var files = new string[DragQueryFile(medium.unionmember, -1, null, 0)];
            for (int i = 0; i < files.Length; i++) { var name = new char[DragQueryFile(medium.unionmember, i, null, 0) + 1]; files[i] = new string(name, 0, DragQueryFile(medium.unionmember, i, name, name.Length)); }
            return files;
        }
        finally { ReleaseStgMedium(ref medium); }
    }

    private static string Class(nint window) { var s = new char[64]; return new string(s, 0, GetClassName(window, s, s.Length)); }

    [ComImport, Guid("6D5140C1-7436-11CE-8034-00AA006009FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IServiceProvider { [return: MarshalAs(UnmanagedType.IUnknown)] object QueryService(ref Guid service, ref Guid id); }

    [ComImport, Guid("000214E2-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellBrowser
    {
        void GetWindow(out nint window); void ContextSensitiveHelp(); void InsertMenus(); void SetMenu(); void RemoveMenus(); void SetStatusText(); void EnableModeless(); void TranslateAccelerator(); void BrowseObject(); void GetViewStateStream(); void GetControlWindow(); void SendControlMsg();
        void QueryActiveShellView([MarshalAs(UnmanagedType.IUnknown)] out object view);
    }

    [ComImport, Guid("CDE725B0-CCC9-4519-917E-325D72FAB4CE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFolderView
    {
        void GetCurrentViewMode(); void SetCurrentViewMode(); void GetFolder(); void Item(); void ItemCount(int flags, out int count); void Items(int flags, ref Guid id, [MarshalAs(UnmanagedType.IUnknown)] out object items);
    }

    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("shell32.dll", EntryPoint = "DragQueryFileW", CharSet = CharSet.Unicode)] private static extern int DragQueryFile(nint drop, int file, [Out] char[]? name, int length);
    [DllImport("ole32.dll")] private static extern void ReleaseStgMedium(ref STGMEDIUM medium);
    [DllImport("user32.dll")] private static extern bool IsHungAppWindow(nint window);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(nint window, [Out] char[] name, int length);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint FindWindowEx(nint parent, nint after, string kind, string? title);
}
