using System.Runtime.InteropServices; using Microsoft.Win32.SafeHandles;
namespace Mazesta.Hardware.Rgb;

/// <summary>
/// The three addressable (ARGB) headers of an ASUS "NEO" board (B850 and X870 refreshes), whose Aura controller (USB 0B05:1CD2) OpenRGB has no driver for. The controller takes
/// 64-byte control reports on its HID interface 1 (usage page FF0A, report id 0x41): byte 1 = 5, the header in byte 4, the first LED of the report in byte 14, the number of LEDs in
/// byte 16 (at most 15 a report), then green, red, blue for each LED from byte 18. Only this one report is ever sent; the board's own lights, its setup and anything that is saved
/// to it are not touched. Seen on a TUF GAMING X870-PRO WIFI7 W NEO: header 1, 2 and 3 are the controller's zones 0, 1 and 2 (the zones past them also lit header 1 or 3 and are never
/// written), colours go out green-red-blue, and nothing was needed to set it up after the board was powered on; see <c>docs/ASUS-AURA-NEO.md</c>. Another "NEO" board with the same
/// controller is driven the same way and is said to be tested on that one board only. The device is added to the lights' list with <see cref="Base"/> as its index, which the server never uses.
/// </summary>
public sealed class AsusAuraNeo : IDisposable
{
    /// <summary>The index the board's headers get in the device list (the server's own are 0, 1, 2 ...).</summary>
    public const int Base = 100_000;
    public const int Headers = 3, MostLeds = 255, ReportSize = 64, PerReport = 15;
    /// <summary>Part of a Windows device path that names the controller.</summary>
    public const string Id = "VID_0B05&PID_1CD2";
    public const string Tested = "TUF GAMING X870-PRO WIFI7 W NEO";
    private const string HidInterface = @"HID\VID_0B05&PID_1CD2&MI_01";
    private readonly object _gate = new(); private SafeFileHandle? _handle;

    /// <summary>The reports that give a header's LEDs these colours: none for no LEDs, one for each 15 LEDs.</summary>
    public static IReadOnlyList<byte[]> Reports(int header, IReadOnlyList<RgbColor> colors)
    {
        if (header is < 0 or >= Headers) throw new ArgumentOutOfRangeException(nameof(header));
        int count = Math.Min(colors.Count, MostLeds); var list = new List<byte[]>();
        for (int first = 0; first < count; first += PerReport)
        {
            int n = Math.Min(PerReport, count - first); var r = new byte[ReportSize];
            r[0] = 0x41; r[1] = 0x05; r[4] = (byte)header; r[14] = (byte)first; r[16] = (byte)n;
            for (int i = 0; i < n; i++) { var c = colors[first + i]; r[18 + i * 3] = c.G; r[19 + i * 3] = c.R; r[20 + i * 3] = c.B; }
            list.Add(r);
        }
        return list;
    }

    /// <summary>The path of the controller's HID interface 1 when Windows lists it and it is what was seen (usage page FF0A, reports of 64 bytes), else null: any other shape is not written to.</summary>
    public static string? FindPath()
    {
        string? id;
        try
        {
            using var q = new System.Management.ManagementObjectSearcher(@"SELECT PNPDeviceID FROM Win32_PnPEntity WHERE PNPDeviceID LIKE 'HID\\VID_0B05&PID_1CD2&MI_01%'");
            id = q.Get().Cast<System.Management.ManagementBaseObject>().Select(o => o["PNPDeviceID"]?.ToString()).FirstOrDefault(n => !string.IsNullOrEmpty(n) && n.StartsWith(HidInterface, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception e) when (e is System.Management.ManagementException or COMException or UnauthorizedAccessException) { return null; }
        if (id is null) return null;
        string path = @"\\?\" + id.Replace('\\', '#') + "#{4d1e55b2-f16f-11cf-88cb-001111000030}";
        using var handle = CreateFileW(path, 0, 3, 0, 3, 0, 0);
        if (handle.IsInvalid || !HidD_GetPreparsedData(handle, out nint data)) return null;
        try { return HidP_GetCaps(data, out var caps) >= 0 && caps.UsagePage == 0xFF0A && caps.OutputReportByteLength == ReportSize ? path : null; }
        finally { HidD_FreePreparsedData(data); }
    }

    /// <summary>The headers as a device of the lights' list (sizes: the LEDs the user says each header's strip has; colours: what was last written).</summary>
    public static RgbDevice Device(string path, string? board, IReadOnlyList<int> sizes, IReadOnlyList<RgbColor[]> last)
    {
        var mode = new RgbMode("Direct", 0xFFFF, RgbModeFlags.PerLedColor, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, []);
        var zones = Enumerable.Range(0, Headers).Select(h => new RgbZone(h, $"ADD_GEN2_{h + 1}", 1, 0, MostLeds, (uint)sizes[h])).ToList();
        var colors = Enumerable.Range(0, Headers).SelectMany(h => Enumerable.Range(0, sizes[h]).Select(i => last[h].Length > i ? last[h][i] : default)).ToList();
        string name = string.IsNullOrWhiteSpace(board) ? "ASUS board (ARGB headers)" : board.Trim() + " (ARGB headers)";
        return new RgbDevice(Base, RgbKind.Motherboard, name, "ASUS", $"ASUS Aura NEO controller, USB 0B05:1CD2; tested on the {Tested} only", "HID: " + path, [mode], 0, colors.Count, colors, zones);
    }

    /// <summary>Gives a header's LEDs these colours. False when the controller could not be written to (the handle is opened again once before giving up).</summary>
    public bool Paint(string path, int header, IReadOnlyList<RgbColor> colors)
    {
        lock (_gate)
        {
            for (int attempt = 0; attempt < 2; attempt++)
            {
                if (_handle is null || _handle.IsInvalid || _handle.IsClosed) { _handle?.Dispose(); _handle = CreateFileW(path, 0xC0000000 /* read and write */, 3 /* shared */, 0, 3 /* open existing */, 0, 0); }
                if (_handle.IsInvalid) { _handle.Dispose(); _handle = null; continue; }
                bool all = true;
                foreach (var r in Reports(header, colors)) all &= HidD_SetOutputReport(_handle, r, r.Length);
                if (all) return true;
                _handle.Dispose(); _handle = null;
            }
            return false;
        }
    }

    public void Dispose() { lock (_gate) { _handle?.Dispose(); _handle = null; } }

    [StructLayout(LayoutKind.Sequential)] private struct Caps { public ushort Usage, UsagePage, InputReportByteLength, OutputReportByteLength, FeatureReportByteLength; [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)] public ushort[] Reserved; public ushort NumberLinkCollectionNodes, NumberInputButtonCaps, NumberInputValueCaps, NumberInputDataIndices, NumberOutputButtonCaps, NumberOutputValueCaps, NumberOutputDataIndices, NumberFeatureButtonCaps, NumberFeatureValueCaps, NumberFeatureDataIndices; }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, nint security, uint disposition, uint flags, nint template);
    [DllImport("hid.dll", SetLastError = true)] private static extern bool HidD_SetOutputReport(SafeFileHandle file, byte[] report, int length);
    [DllImport("hid.dll")] private static extern bool HidD_GetPreparsedData(SafeFileHandle file, out nint data);
    [DllImport("hid.dll")] private static extern bool HidD_FreePreparsedData(nint data);
    [DllImport("hid.dll")] private static extern int HidP_GetCaps(nint data, out Caps caps);
}
