using System.Diagnostics; using System.Runtime.InteropServices;
namespace Mazesta.Hardware.Rgb;

/// <summary>What the "Music" and "Screen" effects follow: how loud the default sound output is, and the colours across the main screen. Read only while one of those
/// effects runs. One per effect runner, called from its loop only. Nothing is recorded or kept: the loudness is Windows' own peak meter, the screen a 64×36 sample.</summary>
internal sealed class RgbLive : IDisposable
{
    private const int Wide = 64, High = 36;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private IAudioMeterInformation? _meter; private double _meterAt = -10, _level, _loud, _levelAt;
    private RgbColor[] _columns = []; private double _screenAt = -10;

    /// <summary>The sound's loudness, 0 to 1, against the loudest of the last seconds (so a quiet volume still moves the lights); falls off softly. 0 when nothing plays.</summary>
    public double Level()
    {
        double now = _clock.Elapsed.TotalSeconds, passed = now - _levelAt;
        if (passed < 0.03) return _level;
        _levelAt = now; float peak = 0;
        try
        {
            if (_meter is null || now - _meterAt > 3) { Free(); _meter = Meter(); _meterAt = now; }   // asked again now and then: the default output can change
            _meter?.GetPeakValue(out peak);
        }
        catch (Exception e) when (e is COMException or InvalidCastException) { Free(); }   // no sound device, or it went away
        _loud = Math.Max(peak, Math.Max(0.05, _loud * Math.Exp(-passed / 4)));
        return _level = Math.Max(peak / _loud, _level * Math.Exp(-passed * 6));
    }

    /// <summary>The average colour of each of 64 upright slices of the main screen, left to right; empty when the screen cannot be read (locked, or a protected picture).</summary>
    public IReadOnlyList<RgbColor> Columns()
    {
        double now = _clock.Elapsed.TotalSeconds;
        if (now - _screenAt < 0.08) return _columns;
        _screenAt = now; return _columns = Capture();
    }

    private static RgbColor[] Capture()
    {
        nint screen = GetDC(0), memory = 0, bitmap = 0, old = 0;
        if (screen == 0) return [];
        try
        {
            memory = CreateCompatibleDC(screen);
            var info = new BitmapInfoHeader { Size = Marshal.SizeOf<BitmapInfoHeader>(), Width = Wide, Height = -High, Planes = 1, Bits = 32 };   // negative: top row first
            bitmap = CreateDIBSection(screen, ref info, 0, out nint bits, 0, 0);
            if (memory == 0 || bitmap == 0) return [];
            old = SelectObject(memory, bitmap);
            SetStretchBltMode(memory, 3 /* drop pixels: cheap, and the slices are averaged below */);
            if (!StretchBlt(memory, 0, 0, Wide, High, screen, 0, 0, GetDeviceCaps(screen, 118 /* real width */), GetDeviceCaps(screen, 117 /* real height */), 0x00CC0020 /* copy */)) return [];
            var pixels = new int[Wide * High]; Marshal.Copy(bits, pixels, 0, pixels.Length);
            var columns = new RgbColor[Wide];
            for (int x = 0; x < Wide; x++)
            {
                int r = 0, g = 0, b = 0;
                for (int y = 0; y < High; y++) { int p = pixels[y * Wide + x]; r += (p >> 16) & 255; g += (p >> 8) & 255; b += p & 255; }
                columns[x] = new RgbColor((byte)(r / High), (byte)(g / High), (byte)(b / High));
            }
            return columns;
        }
        finally
        {
            if (old != 0) SelectObject(memory, old);
            if (bitmap != 0) DeleteObject(bitmap);
            if (memory != 0) DeleteDC(memory);
            ReleaseDC(0, screen);
        }
    }

    private static IAudioMeterInformation? Meter()
    {
        var devices = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        try
        {
            if (devices.GetDefaultAudioEndpoint(0 /* output */, 1 /* multimedia */, out var device) != 0) return null;
            try { var id = typeof(IAudioMeterInformation).GUID; return device.Activate(ref id, 23 /* any context */, 0, out object meter) == 0 ? (IAudioMeterInformation)meter : null; }
            finally { Marshal.ReleaseComObject(device); }
        }
        finally { Marshal.ReleaseComObject(devices); }
    }

    private void Free() { if (_meter is not null) Marshal.ReleaseComObject(_meter); _meter = null; }
    public void Dispose() => Free();

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] private class MMDeviceEnumerator { }
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator { [PreserveSig] int EnumAudioEndpoints(int flow, int states, out nint devices); [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device); }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice { [PreserveSig] int Activate(ref Guid id, int context, nint parameters, [MarshalAs(UnmanagedType.IUnknown)] out object instance); }
    [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioMeterInformation { [PreserveSig] int GetPeakValue(out float peak); }

    [StructLayout(LayoutKind.Sequential)] private struct BitmapInfoHeader { public int Size, Width, Height; public short Planes, Bits; public int Compression, ImageSize, XPerMeter, YPerMeter, Used, Important; }
    [DllImport("user32.dll")] private static extern nint GetDC(nint window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint window, nint dc);
    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] private static extern nint CreateDIBSection(nint dc, ref BitmapInfoHeader info, uint usage, out nint bits, nint section, uint offset);
    [DllImport("gdi32.dll")] private static extern nint SelectObject(nint dc, nint item);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint item);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(nint dc);
    [DllImport("gdi32.dll")] private static extern int SetStretchBltMode(nint dc, int mode);
    [DllImport("gdi32.dll")] private static extern int GetDeviceCaps(nint dc, int index);
    [DllImport("gdi32.dll")] private static extern bool StretchBlt(nint to, int x, int y, int w, int h, nint from, int sx, int sy, int sw, int sh, uint operation);
}
