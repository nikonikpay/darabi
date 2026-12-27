using System.Runtime.InteropServices; using Mazesta.Core.Cooler; using Microsoft.Win32.SafeHandles;
namespace Mazesta.Hardware.Cooler;

/// <summary>
/// The screen of a DeepCool MYSTIQUE cooler, through the WinUSB driver Windows gives it by itself. One program at a time can hold it: while the maker's program
/// runs, opening it is refused (see <see cref="MakerApp"/>). Commands go in on the first pipe pair, the status question on the second.
/// </summary>
public sealed class MystiqueDevice : ICoolerScreen, ICoolerWire, IDisposable
{
    private const string HardwareId = "vid_3633&pid_0009";
    private const byte SettingsOut = 0x01, SettingsIn = 0x81, StatusOut = 0x02, StatusIn = 0x82;
    private static readonly Guid UsbDevices = new("a5dcbf10-6530-11d2-901f-00c04fb951ed");
    private readonly SafeFileHandle _file; private nint _usb;

    private MystiqueDevice(SafeFileHandle file, nint usb) { _file = file; _usb = usb; }

    /// <summary>The path of the first such cooler plugged in, or null when there is none.</summary>
    public static string? Find() => UsbPaths.Find(UsbDevices, p => p.Contains(HardwareId, StringComparison.OrdinalIgnoreCase));

    /// <exception cref="IOException">The cooler could not be opened: another program holds it, or it is gone.</exception>
    public static MystiqueDevice Open(string path)
    {
        var file = CreateFileW(path, 0xC0000000 /* read and write */, 3 /* shared */, 0, 3 /* open existing */, 0x40000000 /* overlapped: WinUSB needs it */, 0);
        if (file.IsInvalid) { int code = Marshal.GetLastWin32Error(); file.Dispose(); throw new IOException($"The cooler's screen could not be opened (Windows error {code}{(code == 5 ? ": another program holds it" : "")})."); }
        if (!WinUsb_Initialize(file, out nint usb)) { int code = Marshal.GetLastWin32Error(); file.Dispose(); throw new IOException($"The cooler's screen could not be opened (WinUSB error {code})."); }
        var device = new MystiqueDevice(file, usb);
        try { foreach (byte pipe in new[] { SettingsOut, SettingsIn, StatusOut, StatusIn }) device.Limit(pipe, AnswerMs); }
        catch (IOException) { device.Dispose(); throw; }
        return device;
    }

    private const uint AnswerMs = 1500, PictureMs = 10_000;

    // without a limit an unanswered transfer waits for ever, and keeps the maker's program out
    private void Limit(byte pipe, uint milliseconds)
    {
        if (!WinUsb_SetPipePolicy(_usb, pipe, 3 /* transfer timeout */, 4, ref milliseconds)) throw new IOException($"The cooler's screen did not take its settings (WinUSB error {Marshal.GetLastWin32Error()}).");
    }

    public void Ask(byte[] packet, bool statusPipe)
    {
        Limit(SettingsOut, AnswerMs);
        Exchange(statusPipe ? StatusOut : SettingsOut, statusPipe ? StatusIn : SettingsIn, packet);
    }

    public void Write(byte[] bytes)
    {
        ObjectDisposedException.ThrowIf(_usb == 0, this);
        Limit(SettingsOut, PictureMs);   // the cooler may take its time storing a piece
        if (!WinUsb_WritePipe(_usb, SettingsOut, bytes, bytes.Length, out int sent, 0) || sent != bytes.Length) throw new IOException($"The cooler did not take the picture (WinUSB error {Marshal.GetLastWin32Error()}).");
    }

    public void Apply(ScreenSetting setting) => Exchange(SettingsOut, SettingsIn, MystiqueProtocol.DisplayRequest(setting));

    public int? ReadRotation() => MystiqueProtocol.Rotation(Exchange(StatusOut, StatusIn, MystiqueProtocol.StatusRequest()));

    private byte[] Exchange(byte send, byte receive, byte[] request)
    {
        ObjectDisposedException.ThrowIf(_usb == 0, this);
        if (!WinUsb_WritePipe(_usb, send, request, request.Length, out int sent, 0) || sent != request.Length) throw new IOException($"The cooler did not take a command (WinUSB error {Marshal.GetLastWin32Error()}).");
        var reply = new byte[64];
        if (!WinUsb_ReadPipe(_usb, receive, reply, reply.Length, out int got, 0)) throw new IOException($"The cooler did not answer (WinUSB error {Marshal.GetLastWin32Error()}).");
        if (!MystiqueProtocol.IsReply(reply.AsSpan(0, got), request[2])) throw new IOException("The cooler answered with something else than expected.");
        return reply[..got];
    }

    public void Dispose()
    {
        if (_usb != 0) { WinUsb_Free(_usb); _usb = 0; }
        _file.Dispose();
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, nint security, uint disposition, uint flags, nint template);
    [DllImport("winusb.dll", SetLastError = true)] private static extern bool WinUsb_Initialize(SafeFileHandle device, out nint handle);
    [DllImport("winusb.dll")] private static extern bool WinUsb_Free(nint handle);
    [DllImport("winusb.dll", SetLastError = true)] private static extern bool WinUsb_SetPipePolicy(nint handle, byte pipe, uint policy, uint length, ref uint value);
    [DllImport("winusb.dll", SetLastError = true)] private static extern bool WinUsb_WritePipe(nint handle, byte pipe, byte[] buffer, int length, out int transferred, nint overlapped);
    [DllImport("winusb.dll", SetLastError = true)] private static extern bool WinUsb_ReadPipe(nint handle, byte pipe, byte[] buffer, int length, out int transferred, nint overlapped);
}
