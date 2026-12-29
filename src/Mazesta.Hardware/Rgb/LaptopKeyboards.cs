using System.Diagnostics; using System.Management; using System.Runtime.InteropServices; using Microsoft.Win32.SafeHandles; using Mazesta.Core.Rgb;
namespace Mazesta.Hardware.Rgb;

/// <summary>Sends the latest colours no faster than a device takes them: an update inside the pause is kept and sent when the pause is over (only the newest one).</summary>
internal sealed class PaintThrottle(int periodMs, Func<RgbColor[], bool> send) : IDisposable
{
    private readonly object _gate = new(); private long _nextAt; private RgbColor[]? _pending; private Timer? _timer; private bool _disposed;

    public bool Submit(IReadOnlyList<RgbColor> colors)
    {
        lock (_gate)
        {
            if (_disposed) return false; long now = Stopwatch.GetTimestamp();
            if (now < _nextAt) { _pending = [.. colors]; _timer ??= new Timer(_ => Flush(), null, Timeout.Infinite, Timeout.Infinite); _timer.Change((int)((_nextAt - now) * 1000 / Stopwatch.Frequency) + 1, Timeout.Infinite); return true; }
            return Send([.. colors]);
        }
    }

    private bool Send(RgbColor[] colors) { bool ok = send(colors); _nextAt = Stopwatch.GetTimestamp() + periodMs * Stopwatch.Frequency / 1000; return ok; }
    private void Flush() { lock (_gate) { if (_pending is { } p && !_disposed) { _pending = null; Send(p); } } }
    /// <summary>Forgets colours still waiting: something newer than them is about to be sent another way.</summary>
    public void Drop() { lock (_gate) _pending = null; }
    public void Dispose() { lock (_gate) { _disposed = true; _pending = null; _timer?.Dispose(); _timer = null; } }
}

/// <summary>
/// The colour of an ASUS TUF laptop's keyboard, through the BIOS' ACPI interface (see <see cref="AsusTufAcpi"/>): one colour for the whole keyboard, sent to the "ATKACPI" device with an
/// overlapped IOCTL that is waited for at most half a second (and cancelled; a call that will not come back marks the device dead for this run and its buffers are left alone, as the driver may still write to them).
/// Opened only on a laptop made by ASUS whose BIOS answers that the device exists. Joins the lights' list with <see cref="Base"/> as its index. Not yet tried on a real laptop here.
/// </summary>
public sealed unsafe class AsusTufKeyboard : IDisposable
{
    public const int Base = 300_000;
    private const int BufferSize = 1024, WaitMs = 500, CancelMs = 1000, PauseMs = 250;
    private readonly object _io = new(); private SafeFileHandle? _handle; private byte* _buffer; private NativeOverlapped* _overlapped; private ManualResetEvent? _event;
    private uint _device; private bool _stuck, _sent; private RgbColor _last; private PaintThrottle? _throttle;

    /// <summary>The keyboard when this is an ASUS laptop whose BIOS has the colour device, else null.</summary>
    public static AsusTufKeyboard? Open(string maker)
    {
        if (!(maker.StartsWith("ASUSTEK", StringComparison.OrdinalIgnoreCase) || maker.Equals("ASUS", StringComparison.OrdinalIgnoreCase)) || !RgbAutoStart.IsLaptop) return null;
        var k = new AsusTufKeyboard(); if (k.Init()) return k; k.Dispose(); return null;
    }

    private bool OpenHandle()
    {
        var h = CreateFileW(@"\\.\ATKACPI", 0xC0000000, 3, 0, 3, 0x40000000 /* overlapped */, 0);
        if (h.IsInvalid) { h.Dispose(); return false; }
        _handle = h; _buffer = (byte*)NativeMemory.AllocZeroed(BufferSize); _overlapped = (NativeOverlapped*)NativeMemory.AllocZeroed((nuint)sizeof(NativeOverlapped)); _event = new ManualResetEvent(false);
        return true;
    }

    /// <summary>Asks the BIOS whether a colour device exists (read-only; a desktop answers that it does not). False when the interface is not there or does not answer.</summary>
    internal static bool TryQuery(uint device, out uint answer)
    {
        answer = 0; using var k = new AsusTufKeyboard();
        return k.OpenHandle() && k.Exchange(AsusTufAcpi.Query(device), out answer);
    }

    private bool Init()
    {
        if (!OpenHandle()) return false;
        foreach (uint device in new[] { AsusTufAcpi.DeviceMode, AsusTufAcpi.DeviceMode2 })
            if (Exchange(AsusTufAcpi.Query(device), out uint answer) && AsusTufAcpi.Present(answer)) { _device = device; _throttle = new PaintThrottle(PauseMs, Send); return true; }
        return false;
    }

    private bool Exchange(byte[] frame, out uint answer)
    {
        answer = 0;
        lock (_io)
        {
            if (_stuck || _handle is null || frame.Length > BufferSize) return false;
            new Span<byte>(_buffer, BufferSize).Clear(); frame.CopyTo(new Span<byte>(_buffer, BufferSize));
            *_overlapped = default; _overlapped->EventHandle = _event!.SafeWaitHandle.DangerousGetHandle(); _event.Reset();
            if (!DeviceIoControl(_handle, AsusTufAcpi.Ioctl, _buffer, frame.Length, _buffer, BufferSize, out _, _overlapped))
            {
                if (Marshal.GetLastWin32Error() != 997 /* io pending */) return false;
                if (!_event.WaitOne(WaitMs)) { CancelIoEx(_handle, _overlapped); if (!_event.WaitOne(CancelMs)) { _stuck = true; return false; } }
            }
            if (!GetOverlappedResult(_handle, _overlapped, out int got, false) || got < 4) return false;
            answer = *(uint*)_buffer; return true;
        }
    }

    private bool Send(RgbColor[] colors)
    {
        var c = colors.Length > 0 ? colors[0] : default; if (_sent && c == _last) return true;
        if (!Exchange(AsusTufAcpi.SetColor(_device, c.R, c.G, c.B), out uint answer) || !AsusTufAcpi.Took(answer)) return false;
        _last = c; _sent = true; return true;
    }

    /// <summary>Gives the whole keyboard the first colour (a colour that was sent a moment ago is folded into the newest).</summary>
    public bool Paint(IReadOnlyList<RgbColor> colors) => _throttle?.Submit(colors) ?? false;

    public static RgbDevice Device(RgbColor last)
    {
        var mode = new RgbMode("Direct", 0xFFFF, RgbModeFlags.PerLedColor, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, []);
        return new RgbDevice(Base, RgbKind.Keyboard, "ASUS TUF laptop keyboard", "ASUS", "ASUS ACPI (ATKACPI); one colour for the whole keyboard; not yet tested on a real laptop", "ATKACPI", [mode], 0, 1, [last], [new RgbZone(0, "Keyboard", 0, 1, 1, 1)]) { BuiltIn = true };
    }

    public void Dispose()
    {
        _throttle?.Dispose(); _throttle = null;
        lock (_io)
        {
            if (_stuck) return;   // the driver may still own the buffers
            _handle?.Dispose(); _handle = null; _event?.Dispose(); _event = null;
            if (_buffer != null) { NativeMemory.Free(_buffer); _buffer = null; } if (_overlapped != null) { NativeMemory.Free(_overlapped); _overlapped = null; }
        }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, nint security, uint disposition, uint flags, nint template);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool DeviceIoControl(SafeFileHandle h, uint code, byte* input, int inputLength, byte* output, int outputLength, out int returned, NativeOverlapped* overlapped);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GetOverlappedResult(SafeFileHandle h, NativeOverlapped* overlapped, out int transferred, bool wait);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool CancelIoEx(SafeFileHandle h, NativeOverlapped* overlapped);
}

/// <summary>
/// The four zones of a Lenovo Legion or LOQ laptop keyboard (see <see cref="LegionFourZone"/>): one 33-byte HID feature report. Found through Windows' list of HID parts: only the collection with usage page
/// 0xFF89, usage 0xCC and a 33-byte feature report, of a listed product id, on a Lenovo that calls itself Legion or LOQ, is ever written to. Joins the lights' list with <see cref="Base"/> as its index.
/// The keyboard keeps the last colour when the app lets go (Lenovo's own program takes it back when it next runs). Not yet tried on a real laptop here.
/// </summary>
public sealed class LegionFourZoneKeyboard : IDisposable
{
    public const int Base = 400_000, PauseMs = 50;
    private readonly string _path; private readonly object _gate = new(); private SafeFileHandle? _handle; private readonly PaintThrottle _throttle; private RgbColor[] _last = new RgbColor[LegionFourZone.Zones];

    private LegionFourZoneKeyboard(string path) { _path = path; _throttle = new PaintThrottle(PauseMs, Send); }

    /// <summary>The keyboard when it is there on a Legion or LOQ, else null.</summary>
    public static LegionFourZoneKeyboard? Open(string maker, string model)
    {
        if (!LegionFourZone.IsLegion(maker, model) || !RgbAutoStart.IsLaptop) return null;
        try
        {
            using var q = new ManagementObjectSearcher(@"SELECT PNPDeviceID FROM Win32_PnPEntity WHERE PNPDeviceID LIKE 'HID\\VID_048D&PID_C9%'"); using var all = q.Get();
            foreach (ManagementBaseObject o in all)
                using (o)
                {
                    if (o["PNPDeviceID"] as string is not { Length: > 0 } id) continue;
                    string path = @"\\?\" + id.Replace('\\', '#') + "#{4d1e55b2-f16f-11cf-88cb-001111000030}";
                    if (LampArrayAdmission.ParseIds(path) is not { } ids || !LegionFourZone.Matches(ids.Vid, ids.Pid) || !Fits(path)) continue;
                    return new LegionFourZoneKeyboard(path);
                }
        }
        catch (Exception e) when (e is ManagementException or COMException or UnauthorizedAccessException) { }
        return null;
    }

    private static bool Fits(string path)
    {
        using var h = CreateFileW(path, 0, 3, 0, 3, 0, 0);
        if (h.IsInvalid || !HidD_GetPreparsedData(h, out nint data)) return false;
        try { return HidP_GetCaps(data, out var caps) >= 0 && LegionFourZone.IsCollection(caps.UsagePage, caps.Usage, caps.FeatureReportByteLength); }
        finally { HidD_FreePreparsedData(data); }
    }

    private bool Send(RgbColor[] colors)
    {
        var rgb = new byte[3 * LegionFourZone.Zones]; for (int i = 0; i < LegionFourZone.Zones; i++) { var c = i < colors.Length ? colors[i] : default; rgb[i * 3] = c.R; rgb[i * 3 + 1] = c.G; rgb[i * 3 + 2] = c.B; }
        var report = LegionFourZone.Report(rgb);
        lock (_gate)
            for (int attempt = 0; attempt < 2; attempt++)   // a handle that went stale (sleep, replug) is opened again once
            {
                if (_handle is null || _handle.IsInvalid || _handle.IsClosed) { _handle?.Dispose(); _handle = CreateFileW(_path, 0xC0000000, 3, 0, 3, 0, 0); }
                if (!_handle.IsInvalid && HidD_SetFeature(_handle, report, report.Length)) { _last = [.. colors.Take(LegionFourZone.Zones)]; return true; }
                _handle.Dispose(); _handle = null;
            }
        return false;
    }

    public bool Paint(IReadOnlyList<RgbColor> colors) => _throttle.Submit(colors);

    public RgbDevice Device()
    {
        var mode = new RgbMode("Direct", 0xFFFF, RgbModeFlags.PerLedColor, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, []);
        var colors = Enumerable.Range(0, LegionFourZone.Zones).Select(i => i < _last.Length ? _last[i] : default).ToList();
        return new RgbDevice(Base, RgbKind.Keyboard, "Lenovo Legion keyboard (4 zones)", "Lenovo", "Lenovo ITE keyboard controller, four zones; not yet tested on a real laptop", "HID: " + _path, [mode], 0, LegionFourZone.Zones, colors, [new RgbZone(0, "Keyboard", 1, LegionFourZone.Zones, LegionFourZone.Zones, LegionFourZone.Zones)]) { BuiltIn = true };
    }

    public void Dispose() { _throttle.Dispose(); lock (_gate) { _handle?.Dispose(); _handle = null; } }

    [StructLayout(LayoutKind.Sequential)] internal struct Caps { public ushort Usage, UsagePage, InputReportByteLength, OutputReportByteLength, FeatureReportByteLength; [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)] public ushort[] Reserved; public ushort NumberLinkCollectionNodes, NumberInputButtonCaps, NumberInputValueCaps, NumberInputDataIndices, NumberOutputButtonCaps, NumberOutputValueCaps, NumberOutputDataIndices, NumberFeatureButtonCaps, NumberFeatureValueCaps, NumberFeatureDataIndices; }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] internal static extern SafeFileHandle CreateFileW(string name, uint access, uint share, nint security, uint disposition, uint flags, nint template);
    [DllImport("hid.dll", SetLastError = true)] internal static extern bool HidD_SetFeature(SafeFileHandle file, byte[] report, int length);
    [DllImport("hid.dll")] internal static extern bool HidD_GetPreparsedData(SafeFileHandle file, out nint data);
    [DllImport("hid.dll")] internal static extern bool HidD_FreePreparsedData(nint data);
    [DllImport("hid.dll")] internal static extern int HidP_GetCaps(nint data, out Caps caps);
}
