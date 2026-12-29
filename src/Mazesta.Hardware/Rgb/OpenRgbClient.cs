using System.Buffers.Binary; using System.Net.Sockets;
namespace Mazesta.Hardware.Rgb;

/// <summary>
/// A client of OpenRGB's SDK server (the program's "--server" mode, local port 6742 unless told otherwise). OpenRGB is a separate program that
/// speaks to the lights of Corsair, ASUS Aura, Gigabyte RGB Fusion, MSI Mystic Light and many other makers' memory, graphics cards, boards,
/// fans and strips; this app only talks to it over the socket, so none of its (GPL) code is part of this one. Calls are one at a time.
/// </summary>
public sealed class OpenRgbClient : IDisposable
{
    public const int DefaultPort = 6742;
    private TcpClient? _tcp; private NetworkStream? _stream; private uint _version; private readonly SemaphoreSlim _gate = new(1, 1);
    private IReadOnlyList<RgbDevice> _devices = [];
    // The ARGB headers of an ASUS "NEO" board, which the server has no driver for: a device of our own beside the server's (see AsusAuraNeo); every write to it is caught before it is sent to the server.
    private readonly AsusAuraNeo _neo = new(); private string? _neoPath, _neoBoard; private bool _neoProbed;
    private readonly int[] _neoSizes = new int[AsusAuraNeo.Headers]; private readonly RgbColor[][] _neoLast = [[], [], []];
    // A laptop's keyboard through Windows' lighting standard (see LampArrayKeyboard): likewise a device of our own, and its writes never reach the server.
    private readonly LampArrayKeyboard _lamp = new(); private LampArrayKeyboard.Found? _lampFound; private bool _lampProbed; private RgbColor[] _lampLast = [];
    // The laptop keyboards that Windows does not light through LampArray: a ROG's or a Legion's four zones (HID) or a TUF's one colour (ACPI); at most one of the four is ever found.
    private AsusFourZoneKeyboard? _asus;
    private LegionFourZoneKeyboard? _legion; private AsusTufKeyboard? _tuf; private RgbColor _tufLast;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, RgbColor[]> _onboard = new();   // what was last written to the lights the server does not know, by controller

    /// <summary>Whether this client looks for the ARGB headers of an ASUS "NEO" board and drives them itself. The app turns it on; it is off by default so that a client made to talk to a test server does not find this PC's board.</summary>
    public bool DriveNeoHeaders { get; init; }

    /// <summary>Whether this client looks for a laptop keyboard that Windows lights through LampArray (only on a laptop, only the families <see cref="Mazesta.Core.Rgb.LampArrayAdmission"/> admits) and drives it itself. Off by default, like <see cref="DriveNeoHeaders"/>.</summary>
    public bool DriveLampArray { get; init; }

    public bool Connected => _tcp?.Connected == true;
    public IReadOnlyList<RgbDevice> Devices => _devices;

    public async Task ConnectAsync(int port, CancellationToken ct)
    {
        Close(); _neoProbed = false; _lampProbed = false; var tcp = new TcpClient { NoDelay = true };
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct); timeout.CancelAfter(TimeSpan.FromSeconds(5));
            await tcp.ConnectAsync("127.0.0.1", port, timeout.Token).ConfigureAwait(false);
        }
        catch { tcp.Dispose(); throw; }
        _tcp = tcp; _stream = tcp.GetStream();
        await SendAsync(0, OpenRgbProtocol.SetClientName, "Mazesta\0"u8.ToArray(), ct).ConfigureAwait(false);
        var ask = new byte[4]; BinaryPrimitives.WriteUInt32LittleEndian(ask, OpenRgbProtocol.ClientVersion);
        var answer = await RequestAsync(0, OpenRgbProtocol.RequestProtocolVersion, ask, ct).ConfigureAwait(false);
        _version = answer.Length >= 4 ? Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(answer), OpenRgbProtocol.ClientVersion) : 0;   // an old server never answers with more than it knows
    }

    /// <summary>Reads the devices the server knows now (a server that has just started may still be detecting: ask again a little later).</summary>
    public async Task<IReadOnlyList<RgbDevice>> RefreshAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var count = await RequestAsync(0, OpenRgbProtocol.RequestControllerCount, [], ct).ConfigureAwait(false);
            int n = count.Length >= 4 ? (int)BinaryPrimitives.ReadUInt32LittleEndian(count) : 0; var list = new List<RgbDevice>(n);
            var ask = new byte[4]; BinaryPrimitives.WriteUInt32LittleEndian(ask, _version);
            for (int i = 0; i < n; i++) list.Add(AsusAuraOnboard.Extend(OpenRgbProtocol.Device(i, await RequestAsync(i, OpenRgbProtocol.RequestControllerData, ask, ct).ConfigureAwait(false), _version), _onboard.GetValueOrDefault));
            if (DriveNeoHeaders && !_neoProbed) { (_neoPath, _neoBoard) = await Task.Run(() => (AsusAuraNeo.FindPath(), RgbSession.BoardModel())).ConfigureAwait(false); _neoProbed = true; }
            // A controller the server lists itself is its own to drive; otherwise the headers are ours.
            if (_neoPath is not null && !list.Any(d => d.Location.Contains(AsusAuraNeo.Id, StringComparison.OrdinalIgnoreCase))) list.Add(AsusAuraNeo.Device(_neoPath, _neoBoard, _neoSizes, _neoLast));
            if (DriveLampArray && !_lampProbed)
            {
                await Task.Run(() =>
                {
                    if (!RgbAutoStart.IsLaptop) return;
                    var (maker, model) = LampArrayKeyboard.Machine(); var f = LampArrayKeyboard.Find(maker, model);
                    if (f is not null && _lamp.Open(f)) { _lampFound = f; return; }
                    _asus = AsusFourZoneKeyboard.Open(maker);
                    if (_asus is not null) return;
                    _legion = LegionFourZoneKeyboard.Open(maker, model);
                    if (_legion is null) _tuf = AsusTufKeyboard.Open(maker);
                }).ConfigureAwait(false); _lampProbed = true;
            }
            if (_lampFound is not null) list.Add(LampArrayKeyboard.Device(_lampFound, _lamp.Lamps, _lampLast));
            // The server takes a four-zone ROG keyboard for one with a colour per key and leaves half of it dark: its entry is left out, ours takes its place.
            if (_asus is not null) { list.RemoveAll(d => d.Index < AsusAuraNeo.Base && _asus.Owns(d.Location)); list.Add(_asus.Device()); }
            if (_legion is not null) list.Add(_legion.Device());
            if (_tuf is not null) list.Add(AsusTufKeyboard.Device(_tufLast));
            return _devices = list;
        }
        finally { _gate.Release(); }
    }

    /// <summary>Paints a device one colour, or switches it off (<paramref name="color"/> null): in its "Direct" mode (a colour for each LED) when it has one, else
    /// "Static" (the mode's own colour), else the mode it is in. A device whose modes take no colour at all is refused, not guessed at.</summary>
    public async Task SetColorAsync(int device, RgbColor? color, CancellationToken ct)
    {
        var d = Find(device);
        if (color is null && d.Modes.FirstOrDefault(m => m.Name.Equals("Off", StringComparison.OrdinalIgnoreCase)) is { } off) { await SendModeAsync(d, off, null, ct).ConfigureAwait(false); return; }
        var mode = Named(d, "Direct") ?? Named(d, "Static") ?? Named(d, "Custom") ?? (d.ActiveMode >= 0 && d.ActiveMode < d.Modes.Count ? d.Modes[d.ActiveMode] : null);
        if (mode is null || !(mode.PerLed || mode.ModeColors)) throw new NotSupportedException($"{d.Name} has no mode that takes a colour.");
        await SendModeAsync(d, mode, color ?? new RgbColor(0, 0, 0), ct).ConfigureAwait(false);
    }

    /// <summary>Gives each LED of a device its own colour (<paramref name="colors"/> in the device's LED order; an LED past its end is left dark), in the
    /// device's "Direct" mode. A device that has no mode with a colour for each LED is refused: one colour for all is the most it can show.</summary>
    public async Task SetLedsAsync(int device, IReadOnlyList<RgbColor> colors, CancellationToken ct)
    {
        var d = Find(device);
        var mode = Named(d, "Direct") is { PerLed: true } direct ? direct : d.Modes.FirstOrDefault(m => m.PerLed);
        if (mode is null || d.LedCount <= 0) throw new NotSupportedException($"{d.Name} cannot colour its LEDs one by one.");
        var all = Enumerable.Range(0, d.LedCount).Select(i => i < colors.Count ? colors[i] : new RgbColor(0, 0, 0)).ToList();
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await SendAsync(d.Index, OpenRgbProtocol.UpdateMode, OpenRgbProtocol.Mode(d.Modes.ToList().IndexOf(mode), mode, _version), ct).ConfigureAwait(false);
            await Task.Delay(SettleMs, ct).ConfigureAwait(false);
            await SendLedsAsync(d, all, ct).ConfigureAwait(false);
            await Task.Delay(SettleMs, ct).ConfigureAwait(false);   // sent once more: a controller still taking the mode change (a memory stick coming out of its own effect) kept the colours it had
            await SendLedsAsync(d, all, ct).ConfigureAwait(false);
        }
        finally { _gate.Release(); }
    }

    /// <summary>Puts a device in one of its modes (an index into <see cref="RgbDevice.Modes"/>); a colour is used only if the mode takes one.</summary>
    public async Task SetModeAsync(int device, int mode, RgbColor? color, CancellationToken ct, int? speedPercent = null, int? brightnessPercent = null, uint? direction = null)
    {
        var d = Find(device);
        if (mode < 0 || mode >= d.Modes.Count) throw new ArgumentOutOfRangeException(nameof(mode));
        await SendModeAsync(d, d.Modes[mode], color, ct, speedPercent, brightnessPercent, direction).ConfigureAwait(false);
    }

    /// <summary>The index of the mode with this name (case does not matter) on a device, or -1: the same effect (Rainbow, Breathing...) has a different index on each device.</summary>
    public int ModeIndex(int device, string name) => Find(device).Modes.ToList().FindIndex(m => m.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>Gives a zone this many LEDs (within what the device allows), for the strip plugged into an addressable header. Read the devices again afterwards.</summary>
    public async Task ResizeZoneAsync(int device, int zone, int leds, CancellationToken ct)
    {
        var d = Find(device); var z = d.Zones.FirstOrDefault(x => x.Index == zone) ?? throw new ArgumentOutOfRangeException(nameof(zone));
        if (!z.Resizable) throw new NotSupportedException($"{d.Name}: {z.Name} has a fixed number of LEDs.");
        if (leds < z.LedsMin || leds > z.LedsMax) throw new ArgumentOutOfRangeException(nameof(leds), $"{z.Name} takes {z.LedsMin} to {z.LedsMax} LEDs.");
        if (d.Index == AsusAuraNeo.Base)   // no server holds the size: a header that gets shorter has its LEDs that are left out put out
        {
            int was = _neoSizes[zone]; _neoSizes[zone] = leds;
            if (leds < was && _neoPath is not null) { _neo.Paint(_neoPath, zone, new RgbColor[was]); _neoLast[zone] = [.. _neoLast[zone].Take(leds)]; }
            return;
        }
        // A light left past the header's new end keeps its last colour on the strip, and nothing can be written to it afterwards: it is put out first.
        if (leds < z.LedsCount && d.Modes.Any(m => m.PerLed))
        {
            int at = d.Zones.TakeWhile(x => x.Index != zone).Sum(x => (int)x.LedsCount);
            await SetLedsAsync(device, [.. d.Colors.Select((c, i) => i >= at + leds && i < at + z.LedsCount ? default : c)], ct).ConfigureAwait(false);
            await SyncAsync(ct).ConfigureAwait(false); await Task.Delay(SettleMs, ct).ConfigureAwait(false);
        }
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try { await SendAsync(d.Index, OpenRgbProtocol.ResizeZone, OpenRgbProtocol.Resize(zone, leds), ct).ConfigureAwait(false); }
        finally { _gate.Release(); }
    }


    /// <summary>The device with this index, or null.</summary>
    public RgbDevice? Device(int device) => _devices.FirstOrDefault(d => d.Index == device);

    /// <summary>Whether the device has a mode that takes a colour for each LED (what an effect driven by the app needs).</summary>
    public bool HasPerLed(int device) => Device(device) is { LedCount: > 0 } d && d.Modes.Any(m => m.PerLed);

    /// <summary>Puts a device in its mode with a colour for each LED ("Direct" when it has one), so the frames that follow show as sent. False when it has none.</summary>
    public async Task<bool> EnterDirectAsync(int device, CancellationToken ct)
    {
        var d = Device(device); if (d is null) return false;
        var mode = Named(d, "Direct") is { PerLed: true } direct ? direct : d.Modes.FirstOrDefault(m => m.PerLed);
        if (mode is null || d.LedCount <= 0) return false;
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try { await SendAsync(d.Index, OpenRgbProtocol.UpdateMode, OpenRgbProtocol.Mode(d.Modes.ToList().IndexOf(mode), mode, _version), ct).ConfigureAwait(false); }
        finally { _gate.Release(); }
        return true;
    }

    /// <summary>One frame: the colours of the LEDs, in the mode the device is in (see <see cref="EnterDirectAsync"/>). Short lists are filled with the last colour, long ones cut.</summary>
    public async Task PushLedsAsync(int device, IReadOnlyList<RgbColor> colors, CancellationToken ct)
    {
        var d = Device(device); if (d is null || colors.Count == 0) return;
        var all = Enumerable.Range(0, d.LedCount).Select(i => colors[Math.Min(i, colors.Count - 1)]).ToList();
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try { await SendLedsAsync(d, all, ct).ConfigureAwait(false); }
        finally { _gate.Release(); }
    }

    /// <summary>Waits until the server has dealt with everything sent so far (it answers in order): the frames of an effect are never sent faster than a slow device (memory on the
    /// SMBus, a graphics card on I2C) takes them, so no queue grows in the server and nothing else is starved.</summary>
    public async Task SyncAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try { await RequestAsync(0, OpenRgbProtocol.RequestControllerCount, [], ct).ConfigureAwait(false); }
        finally { _gate.Release(); }
    }

    /// <summary>Sends a mode exactly as given (its own speed, brightness, direction and colours), and the LEDs' colours after it when the mode takes one for each.</summary>
    public async Task RestoreModeAsync(int device, RgbMode mode, IReadOnlyList<RgbColor>? leds, CancellationToken ct)
    {
        var d = Find(device); int index = d.Modes.ToList().FindIndex(m => m.Name == mode.Name); if (index < 0) throw new ArgumentOutOfRangeException(nameof(mode));
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await SendAsync(d.Index, OpenRgbProtocol.UpdateMode, OpenRgbProtocol.Mode(index, mode, _version), ct).ConfigureAwait(false);
            if (mode.PerLed && leds is { Count: > 0 }) await SendLedsAsync(d, Enumerable.Range(0, d.LedCount).Select(i => leds[Math.Min(i, leds.Count - 1)]).ToList(), ct).ConfigureAwait(false);
            else if (d.Index == AsusFourZoneKeyboard.Base && !mode.PerLed) _asus?.Run(mode);
        }
        finally { _gate.Release(); }
    }

    private RgbDevice Find(int device) => _devices.FirstOrDefault(d => d.Index == device) ?? throw new InvalidOperationException("That device is not in the list; refresh it.");
    private static RgbMode? Named(RgbDevice d, string name) => d.Modes.FirstOrDefault(m => m.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    // Some modes run from slow to fast with a "min" above the "max" (PNY's speeds): the percentage goes from the one to the other either way.
    private static uint Scale(uint min, uint max, int percent) => (uint)Math.Round(min + ((double)max - min) * Math.Clamp(percent, 0, 100) / 100.0);

    /// <summary>The wait between a device's mode change and the colours after it, and before they are sent again.</summary>
    private const int SettleMs = 100;

    private async Task SendModeAsync(RgbDevice d, RgbMode mode, RgbColor? color, CancellationToken ct, int? speedPercent = null, int? brightnessPercent = null, uint? direction = null)
    {
        var send = direction is { } way ? mode with { Direction = way } : mode;
        // The speed and brightness are percentages of what the mode reports (a mode that has none keeps what it has).
        if (speedPercent is { } sp && mode.Flags.HasFlag(RgbModeFlags.Speed)) send = send with { Speed = Scale(mode.SpeedMin, mode.SpeedMax, sp) };
        if (brightnessPercent is { } bp && mode.Flags.HasFlag(RgbModeFlags.Brightness)) send = send with { Brightness = Scale(mode.BrightnessMin, mode.BrightnessMax, bp) };
        if (color is { } c && mode.ModeColors)
        {
            int n = Math.Max(1, (int)Math.Clamp(1u, mode.ColorsMin, Math.Max(mode.ColorsMin, mode.ColorsMax))); send = send with { Colors = Enumerable.Repeat(c, n).ToList() };
        }
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (d.Index == AsusFourZoneKeyboard.Base)   // ours: its own effects are started on the keyboard, colours are painted
            {
                if (!mode.PerLed) _asus?.Run(send); else if (color is { } all4) _asus?.Paint([.. Enumerable.Repeat(all4, d.LedCount)]);
                return;
            }
            var packet = OpenRgbProtocol.Mode(d.Modes.ToList().IndexOf(mode), send, _version);
            await SendAsync(d.Index, OpenRgbProtocol.UpdateMode, packet, ct).ConfigureAwait(false);
            if (color is { } leds && mode.PerLed)
            {
                var all = Enumerable.Repeat(leds, Math.Max(d.LedCount, 1)).ToList();
                for (int k = 0; k < 2; k++) { await Task.Delay(SettleMs, ct).ConfigureAwait(false); await SendLedsAsync(d, all, ct).ConfigureAwait(false); }
            }
            else { await Task.Delay(SettleMs, ct).ConfigureAwait(false); await SendAsync(d.Index, OpenRgbProtocol.UpdateMode, packet, ct).ConfigureAwait(false); }
        }
        finally { _gate.Release(); }
    }

    /// <summary>A colour for each of a device's LEDs: the server gets the ones it knows, and the lights the board's controller does not count (the last ones, see <see cref="AsusAuraOnboard"/>) are written to the controller.</summary>
    private async Task SendLedsAsync(RgbDevice d, IReadOnlyList<RgbColor> colors, CancellationToken ct)
    {
        if (d.Index == AsusAuraNeo.Base) { PaintNeo(d, colors); return; }
        if (d.Index == LampArrayKeyboard.Base) { _lampLast = [.. colors]; _lamp.Paint(colors); return; }
        if (d.Index == AsusFourZoneKeyboard.Base) { _asus?.Paint(colors); return; }
        if (d.Index == LegionFourZoneKeyboard.Base) { _legion?.Paint(colors); return; }
        if (d.Index == AsusTufKeyboard.Base) { if (colors.Count > 0) _tufLast = colors[0]; _tuf?.Paint(colors); return; }
        int own = d.Onboard?.Leds ?? 0;
        await SendAsync(d.Index, OpenRgbProtocol.UpdateLeds, OpenRgbProtocol.Leds(own == 0 ? colors : [.. colors.SkipLast(own)]), ct).ConfigureAwait(false);
        if (d.Onboard is { } lights) { RgbColor[] last = [.. colors.TakeLast(own)]; _onboard[lights.Path] = last; AsusAuraOnboard.Paint(lights, last); }
    }

    /// <summary>Colours the ARGB headers of a "NEO" board (the device's LEDs in order, header after header); a header with no LEDs is not written to.</summary>
    private void PaintNeo(RgbDevice d, IReadOnlyList<RgbColor> colors)
    {
        if (_neoPath is null) return; int at = 0;
        for (int h = 0; h < AsusAuraNeo.Headers; h++)
        {
            int n = (int)d.Zones[h].LedsCount; if (n == 0) continue;
            var part = Enumerable.Range(at, n).Select(i => i < colors.Count ? colors[i] : default).ToArray(); at += n;
            _neoLast[h] = part; _neo.Paint(_neoPath, h, part);
        }
    }

    private async Task SendAsync(int device, int id, byte[] payload, CancellationToken ct)
    {
        if (device >= AsusAuraNeo.Base) return;   // the board's headers and a laptop's keyboard are not the server's: their mode and size packets go nowhere
        var stream = _stream ?? throw new InvalidOperationException("Not connected to OpenRGB.");
        await stream.WriteAsync(OpenRgbProtocol.Packet(device, id, payload), ct).ConfigureAwait(false);
    }

    private async Task<byte[]> RequestAsync(int device, int id, byte[] payload, CancellationToken ct)
    {
        await SendAsync(device, id, payload, ct).ConfigureAwait(false);
        var stream = _stream!; var header = new byte[OpenRgbProtocol.HeaderSize];
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct); timeout.CancelAfter(TimeSpan.FromSeconds(10));
        while (true)   // the server may push other packets (a device list that changed) before the answer
        {
            await stream.ReadExactlyAsync(header, timeout.Token).ConfigureAwait(false);
            if (!OpenRgbProtocol.ReadHeader(header, out _, out int got, out int size) || size > 1 << 24) throw new InvalidDataException("OpenRGB sent something that is not its protocol.");
            var body = new byte[size]; await stream.ReadExactlyAsync(body, timeout.Token).ConfigureAwait(false);
            if (got == id) return body;
        }
    }

    public void Disconnect() => Close();
    private void Close() { _lamp.Yield(); _asus?.Dispose(); _asus = null; _legion?.Dispose(); _legion = null; _tuf?.Dispose(); _tuf = null; _stream?.Dispose(); _tcp?.Dispose(); _stream = null; _tcp = null; _devices = []; }
    public void Dispose() { Close(); _neo.Dispose(); _lamp.Dispose(); _gate.Dispose(); }
}
