using System.Collections.Concurrent; using System.Runtime.InteropServices;
using Mazesta.Core.Cooler; using Microsoft.Win32; using Microsoft.Win32.SafeHandles;
namespace Mazesta.Hardware.Cooler;

/// <summary>
/// An ASUS ROG Ryujin or Strix LC III LCD: its messages go over a HID interface, which several programs can hold at once, and the file itself over a second
/// interface that Windows gives its WinUSB driver. Run by us on a Strix LC III LCD, not on a Ryujin.
/// </summary>
public sealed class RyujinDevice : IRyujinWire, IDisposable
{
    private const string UsbKey = @"SYSTEM\CurrentControlSet\Enum\USB\";
    private const int Pending = 997;
    private readonly RyujinModel _model; private readonly FileStream _hid; private readonly BlockingCollection<byte[]> _reports = []; private readonly CancellationTokenSource _stop = new(); private readonly Task _reader;
    private SafeFileHandle? _file; private nint _usb; private byte _pipe;

    private RyujinDevice(RyujinModel model, FileStream hid) { _model = model; _hid = hid; _reader = Task.Run(ReadAll); }

    /// <summary>The Ryujin plugged in and the path of its message interface, or null when there is none.</summary>
    public static (RyujinModel Model, string Path)? Find()
    {
        RyujinModel? model = null;
        var path = UsbPaths.Find(UsbPaths.Hid, p => (model = RyujinProtocol.Models.FirstOrDefault(m => p.Contains($"vid_{RyujinProtocol.VendorId:x4}&pid_{m.ProductId:x4}", StringComparison.OrdinalIgnoreCase)
            && (m.Screen == RyujinScreen.None || p.Contains("&mi_01", StringComparison.OrdinalIgnoreCase)))) is not null);
        return path is null ? null : (model!, path);
    }

    /// <exception cref="IOException">The cooler could not be opened.</exception>
    public static RyujinDevice Open(RyujinModel model, string path)
    {
        var handle = CreateFileW(path, 0xC0000000 /* read and write */, 3 /* shared */, 0, 3 /* open existing */, 0x40000000 /* overlapped */, 0);
        if (handle.IsInvalid) { int code = Marshal.GetLastWin32Error(); handle.Dispose(); throw new IOException($"The cooler could not be opened (Windows error {code})."); }
        return new(model, new FileStream(handle, FileAccess.ReadWrite, 0, true));
    }

    public void Send(byte[] report)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        try { _hid.WriteAsync(report, limit.Token).AsTask().GetAwaiter().GetResult(); }
        catch (OperationCanceledException) { throw new IOException("The cooler did not take a message in time."); }
    }

    public byte[]? Read(TimeSpan wait) => _reports.TryTake(out var report, wait) ? report : null;

    private async Task ReadAll()
    {
        var buffer = new byte[RyujinProtocol.ReportLength];
        try { while (await _hid.ReadAsync(buffer, _stop.Token).ConfigureAwait(false) is > 0 and var got) _reports.Add(buffer[..got]); }
        catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException) { }   // the cooler is gone or this is closing: the next wait finds nothing
    }

    public void Bulk(byte[] chunk)
    {
        if (_usb == 0) OpenBulk();
        // a transfer of this size needs its own completion record: without one Windows was seen to break it off
        using var done = new ManualResetEvent(false); nint record = Marshal.AllocHGlobal(Marshal.SizeOf<NativeOverlapped>()), data = Marshal.AllocHGlobal(chunk.Length);
        try
        {
            Marshal.Copy(chunk, 0, data, chunk.Length);
            Marshal.StructureToPtr(new NativeOverlapped { EventHandle = done.SafeWaitHandle.DangerousGetHandle() }, record, false);
            // the time limit set on the pipe ends a transfer the cooler does not take, so this wait ends too and the memory is free again
            bool ok = WinUsb_WritePipe(_usb, _pipe, data, chunk.Length, 0, record) || Marshal.GetLastWin32Error() == Pending;
            if (!ok || !WinUsb_GetOverlappedResult(_usb, record, out int sent, true) || sent != chunk.Length) throw new IOException($"The cooler did not take the file (WinUSB error {Marshal.GetLastWin32Error()}).");
        }
        finally { Marshal.FreeHGlobal(record); Marshal.FreeHGlobal(data); }
    }

    /// <summary>Opens the interface for the file. Called before anything is erased, so that a cooler whose driver is missing keeps what it shows.</summary>
    public void OpenBulk()
    {
        string path = BulkPath() ?? throw new IOException("The cooler's file interface was not found.");
        var file = CreateFileW(path, 0xC0000000, 3, 0, 3, 0x40000000, 0);
        if (file.IsInvalid) { int code = Marshal.GetLastWin32Error(); file.Dispose(); throw new IOException($"The cooler's file interface could not be opened (Windows error {code})."); }
        if (!WinUsb_Initialize(file, out nint usb)) { int code = Marshal.GetLastWin32Error(); file.Dispose(); throw new IOException($"The cooler's file interface could not be opened (WinUSB error {code})."); }
        // the pipe to the cooler is asked for: 01 on a Ryujin, 02 on a Strix
        byte pipe = 0;
        for (byte i = 0; pipe == 0 && WinUsb_QueryPipe(usb, 0, i, out var found); i++) if (found.Type == 2 /* bulk */ && (found.Id & 0x80) == 0 /* out */) pipe = found.Id;
        if (pipe == 0) { WinUsb_Free(usb); file.Dispose(); throw new IOException("The cooler's file interface has no channel to it."); }
        uint limit = 8000;
        if (!WinUsb_SetPipePolicy(usb, pipe, 3 /* transfer timeout */, 4, ref limit)) { int code = Marshal.GetLastWin32Error(); WinUsb_Free(usb); file.Dispose(); throw new IOException($"The cooler's file interface did not take its settings (WinUSB error {code})."); }
        _file = file; _usb = usb; _pipe = pipe;
    }

    /// <summary>Windows names the interface by an id kept in the registry; where there is none, the name of the device object is used instead. Each was
    /// reported to work on one Windows machine.</summary>
    private string? BulkPath()
    {
        string id = $"VID_{RyujinProtocol.VendorId:X4}&PID_{_model.ProductId:X4}&MI_00";
        using var devices = Registry.LocalMachine.OpenSubKey(UsbKey + id);
        foreach (string instance in devices?.GetSubKeyNames() ?? [])
        {
            using var settings = devices!.OpenSubKey(instance + @"\Device Parameters");
            var known = settings?.GetValue("DeviceInterfaceGUIDs") as string[] ?? (settings?.GetValue("DeviceInterfaceGUID") is string one ? [one] : []);
            foreach (string text in known) if (Guid.TryParse(text, out var kind) && UsbPaths.Find(kind, p => p.Contains(id, StringComparison.OrdinalIgnoreCase)) is { } path) return path;
        }
        foreach (string instance in devices?.GetSubKeyNames() ?? [])
        {
            if (CM_Locate_DevNodeW(out int node, $@"USB\{id}\{instance}", 0 /* only when plugged in */) != 0) continue;
            var key = new PropertyKey { Set = new("a45c254e-df1c-4efd-8020-67d146a850e0"), Id = 16 /* device object name */ }; var name = new char[256]; int size = name.Length * 2;
            if (CM_Get_DevNode_PropertyW(node, ref key, out _, name, ref size, 0) == 0) return @"\\?\GLOBALROOT" + new string(name, 0, Math.Max(0, size / 2 - 1));
        }
        return null;
    }

    public void Dispose()
    {
        _stop.Cancel(); try { _reader.Wait(1000); } catch (AggregateException) { }
        if (_usb != 0) { WinUsb_Free(_usb); _usb = 0; }
        _file?.Dispose(); _hid.Dispose(); _reports.Dispose(); _stop.Dispose();
    }

    [StructLayout(LayoutKind.Sequential)] private struct PipeInfo { public int Type; public byte Id; public ushort MaxPacket; public byte Interval; }
    [DllImport("winusb.dll", SetLastError = true)] private static extern bool WinUsb_QueryPipe(nint handle, byte setting, byte index, out PipeInfo pipe);
    [StructLayout(LayoutKind.Sequential)] private struct PropertyKey { public Guid Set; public uint Id; }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, nint security, uint disposition, uint flags, nint template);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] private static extern int CM_Locate_DevNodeW(out int node, string id, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] private static extern int CM_Get_DevNode_PropertyW(int node, ref PropertyKey key, out uint type, [Out] char[] buffer, ref int size, uint flags);
    [DllImport("winusb.dll", SetLastError = true)] private static extern bool WinUsb_Initialize(SafeFileHandle device, out nint handle);
    [DllImport("winusb.dll")] private static extern bool WinUsb_Free(nint handle);
    [DllImport("winusb.dll", SetLastError = true)] private static extern bool WinUsb_SetPipePolicy(nint handle, byte pipe, uint policy, uint length, ref uint value);
    [DllImport("winusb.dll", SetLastError = true)] private static extern bool WinUsb_WritePipe(nint handle, byte pipe, nint buffer, int length, nint transferred, nint overlapped);
    [DllImport("winusb.dll", SetLastError = true)] private static extern bool WinUsb_GetOverlappedResult(nint handle, nint overlapped, out int transferred, bool wait);
}
