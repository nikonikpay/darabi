using System.Management; using System.Runtime.InteropServices; using Microsoft.Win32.SafeHandles; using Mazesta.Core.Rgb;
using Hid = Mazesta.Hardware.Rgb.LegionFourZoneKeyboard;
namespace Mazesta.Hardware.Rgb;

/// <summary>
/// The keyboard (and light bar) of an ASUS ROG laptop that says it has four zones (see <see cref="AsusFourZone"/>). Found through Windows' list of HID parts; only an ASUS laptop, only the lighting
/// collection, and only after the keyboard's own answer is it written to. The app drives it itself, so the lights' server's entry for the same keyboard (which takes it for one with a colour per key,
/// and leaves half of it dark) is left out of the list (<see cref="Owns"/>). Joins the lights' list with <see cref="Base"/> as its index.
/// </summary>
public sealed class AsusFourZoneKeyboard : IDisposable
{
    public const int Base = 500_000, PauseMs = 30;
    /// <summary>After this long without a frame (a still colour, or a sleep that took the keyboard's power) direct colours are announced again.</summary>
    private const long StaleMs = 2000;
    private readonly string _path; private readonly bool _bar; private readonly object _gate = new(); private readonly PaintThrottle _throttle;
    private SafeFileHandle? _handle; private bool _direct; private long _sentAt;
    private RgbColor[] _last; private int _mode = -1; private RgbColor _modeColor = new(255, 0, 0); private uint _speed = AsusFourZone.SpeedNormal;

    private static readonly (string Name, byte Value, RgbModeFlags Flags)[] Own =
    [
        ("Static", AsusFourZone.Static, RgbModeFlags.ModeColors), ("Breathing", AsusFourZone.Breathing, RgbModeFlags.Speed | RgbModeFlags.ModeColors), ("Spectrum Cycle", AsusFourZone.Cycle, RgbModeFlags.Speed),
        ("Rainbow Wave", AsusFourZone.Rainbow, RgbModeFlags.Speed), ("Flashing", AsusFourZone.Flashing, RgbModeFlags.Speed | RgbModeFlags.ModeColors),
    ];

    private AsusFourZoneKeyboard(string path, bool bar) { _path = path; _bar = bar; _last = new RgbColor[Leds]; _throttle = new PaintThrottle(PauseMs, Send); }

    private int Leds => AsusFourZone.Zones + (_bar ? AsusFourZone.LightbarLeds : 0);

    /// <summary>Whether this is the keyboard at that location (the lights' server names a HID device by its path).</summary>
    public bool Owns(string location) => location.Contains(_path, StringComparison.OrdinalIgnoreCase);

    /// <summary>The keyboard when this is an ASUS laptop whose keyboard answers that it has four zones, else null.</summary>
    public static AsusFourZoneKeyboard? Open(string maker)
    {
        if (!(maker.StartsWith("ASUSTEK", StringComparison.OrdinalIgnoreCase) || maker.Equals("ASUS", StringComparison.OrdinalIgnoreCase)) || !RgbAutoStart.IsLaptop) return null;
        try
        {
            using var q = new ManagementObjectSearcher(@"SELECT PNPDeviceID FROM Win32_PnPEntity WHERE PNPDeviceID LIKE 'HID\\VID_0B05&%'"); using var all = q.Get();
            foreach (ManagementBaseObject o in all)
                using (o)
                {
                    if (o["PNPDeviceID"] as string is not { Length: > 0 } id) continue;
                    string path = @"\\?\" + id.Replace('\\', '#') + "#{4d1e55b2-f16f-11cf-88cb-001111000030}";
                    if (Lightbar(path) is { } bar) return new AsusFourZoneKeyboard(path, bar);
                }
        }
        catch (Exception e) when (e is ManagementException or COMException or UnauthorizedAccessException) { }
        return null;
    }

    /// <summary>Asks the collection at this path: null when it is not the lighting one or the keyboard is not four-zone, else whether it has a light bar.</summary>
    private static bool? Lightbar(string path)
    {
        using (var look = Hid.CreateFileW(path, 0, 3, 0, 3, 0, 0))
        {
            if (look.IsInvalid || !Hid.HidD_GetPreparsedData(look, out nint data)) return null;
            try { if (Hid.HidP_GetCaps(data, out var caps) < 0 || !AsusFourZone.IsCollection(caps.UsagePage, caps.Usage, caps.FeatureReportByteLength)) return null; }
            finally { Hid.HidD_FreePreparsedData(data); }
        }
        using var h = Hid.CreateFileW(path, 0xC0000000, 3, 0, 3, 0, 0);
        if (h.IsInvalid) return null;
        foreach (var report in AsusFourZone.Questions()) if (!Hid.HidD_SetFeature(h, report, report.Length)) return null;
        var reply = new byte[AsusFourZone.ReportSize]; reply[0] = 0x5D;
        return HidD_GetFeature(h, reply, reply.Length) ? AsusFourZone.FourZoneReply(reply) : null;
    }

    /// <summary>Writes through the open handle; one that went stale (sleep, a driver restart) is opened again once. <paramref name="write"/> starts from a fresh state when the handle is new.</summary>
    private bool Write(Func<SafeFileHandle, bool> write)
    {
        for (int attempt = 0; attempt < 2; attempt++)
        {
            if (_handle is null || _handle.IsInvalid || _handle.IsClosed) { _handle?.Dispose(); _handle = Hid.CreateFileW(_path, 0xC0000000, 3, 0, 3, 0, 0); _direct = false; }
            if (!_handle.IsInvalid && write(_handle)) return true;
            _handle.Dispose(); _handle = null;
        }
        return false;
    }

    private static bool Put(SafeFileHandle h, byte[] report) => Hid.HidD_SetFeature(h, report, report.Length);

    private bool Send(RgbColor[] colors)
    {
        var rgb = new byte[3 * Leds]; for (int i = 0; i < Leds; i++) { var c = i < colors.Length ? colors[i] : default; rgb[i * 3] = c.R; rgb[i * 3 + 1] = c.G; rgb[i * 3 + 2] = c.B; }
        var frame = AsusFourZone.Frame(rgb.AsSpan(0, 3 * AsusFourZone.Zones), rgb.AsSpan(3 * AsusFourZone.Zones));
        lock (_gate)
        {
            bool sent = Write(h =>
            {
                if (!_direct || Environment.TickCount64 - _sentAt > StaleMs)
                {
                    if (!Put(h, AsusFourZone.Direct())) return false;
                    Thread.Sleep(50);
                    if (!Put(h, AsusFourZone.FullBrightness())) return false;
                    _direct = true;
                }
                return Put(h, frame);
            });
            if (sent) { _sentAt = Environment.TickCount64; _mode = 0; _last = [.. Enumerable.Range(0, Leds).Select(i => i < colors.Length ? colors[i] : default)]; }
            return sent;
        }
    }

    /// <summary>One colour for each light: the four zones, then the light bar.</summary>
    public bool Paint(IReadOnlyList<RgbColor> colors) => _throttle.Submit(colors);

    /// <summary>Starts one of the keyboard's own effects (<paramref name="mode"/> from <see cref="Device"/>'s list); it keeps running by itself.</summary>
    public bool Run(RgbMode mode)
    {
        _throttle.Drop();
        var color = mode.Colors.Count > 0 ? mode.Colors[0] : _modeColor; byte speed = (byte)Math.Clamp(mode.Speed, AsusFourZone.SpeedSlow, AsusFourZone.SpeedFast);
        lock (_gate)
        {
            bool sent = Write(h => Put(h, AsusFourZone.FullBrightness()) && Put(h, AsusFourZone.Mode((byte)mode.Value, color.R, color.G, color.B, speed)) && Put(h, AsusFourZone.Set()) && Put(h, AsusFourZone.Apply()));
            if (sent) { _direct = false; _mode = 1 + Array.FindIndex(Own, m => m.Value == mode.Value); _modeColor = color; _speed = speed; }
            return sent;
        }
    }

    /// <summary>The device as the lights' list shows it. Its mode is unknown (-1) until something has been sent, so nothing that was never read is "put back" later.</summary>
    public RgbDevice Device()
    {
        var modes = new List<RgbMode> { new("Direct", 0xFFFF, RgbModeFlags.PerLedColor, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, []) };
        foreach (var (name, value, flags) in Own)
        {
            bool speed = flags.HasFlag(RgbModeFlags.Speed), color = flags.HasFlag(RgbModeFlags.ModeColors); uint n = color ? 1u : 0u;
            modes.Add(new RgbMode(name, value, flags, speed ? AsusFourZone.SpeedSlow : 0u, speed ? AsusFourZone.SpeedFast : 0u, 0, 0, n, n, speed ? _speed : 0u, 0, 0, color ? 2u : 0u, color ? [_modeColor] : []));
        }
        var zones = new List<RgbZone> { new(0, "Keyboard", 1, AsusFourZone.Zones, AsusFourZone.Zones, AsusFourZone.Zones) };
        if (_bar) zones.Add(new RgbZone(1, "Lightbar", 1, AsusFourZone.LightbarLeds, AsusFourZone.LightbarLeds, AsusFourZone.LightbarLeds));
        return new RgbDevice(Base, RgbKind.Keyboard, "ASUS laptop keyboard (4 zones)", "ASUS", "ASUS ROG keyboard controller, four zones; tested on a ROG Strix G713RW", "HID: " + _path, modes, _mode, Leds, _last, zones) { BuiltIn = true };
    }

    public void Dispose() { _throttle.Dispose(); lock (_gate) { _handle?.Dispose(); _handle = null; } }

    [DllImport("hid.dll", SetLastError = true)] private static extern bool HidD_GetFeature(SafeFileHandle file, byte[] report, int length);
}
