namespace Mazesta.Core.Health;

public enum LatencyVerdict { Good, Fair, Bad }

/// <summary>What one driver held a processor for: the longest single time, how often it was long, and all of it together.</summary>
public sealed record DriverHold(string File, double MaxMs, int Over1Ms, int Over2Ms, long Count, double TotalMs)
{
    /// <summary>
    /// While a driver's interrupt work runs, nothing else can on that processor. Windows plays sound in 10 ms pieces, and programs that ask for low delay use about 3 ms;
    /// a fast mouse reports every 1 ms. So under 1 ms is not noticed, one of 4 ms or several of 2 ms are heard or felt, and between them it may be.
    /// </summary>
    public LatencyVerdict Verdict => MaxMs >= 4 || Over2Ms >= 3 ? LatencyVerdict.Bad : MaxMs >= 1 ? LatencyVerdict.Fair : LatencyVerdict.Good;
}

/// <summary>Adds up the holds as they arrive, by driver. Not thread-safe: the trace delivers on one thread.</summary>
public sealed class DriverHolds
{
    private sealed class Sum { public double Max, Total; public int Over1, Over2; public long Count; }
    private readonly Dictionary<string, Sum> _by = new(StringComparer.OrdinalIgnoreCase);

    public void Add(string file, double ms)
    {
        if (!(ms >= 0) || ms > 10_000) return;   // a clock that jumped, not a driver
        if (!_by.TryGetValue(file, out var s)) _by[file] = s = new();
        s.Count++; s.Total += ms; if (ms > s.Max) s.Max = ms; if (ms >= 1) s.Over1++; if (ms >= 2) s.Over2++;
    }

    /// <summary>Worst first: by verdict, then by the longest hold.</summary>
    public IReadOnlyList<DriverHold> Read() => [.. _by.Select(kv => new DriverHold(kv.Key, kv.Value.Max, kv.Value.Over1, kv.Value.Over2, kv.Value.Count, kv.Value.Total)).OrderByDescending(h => h.Verdict).ThenByDescending(h => h.MaxMs)];
}

/// <summary>Which part a kernel driver works for. Windows' own host drivers run the work of others (ndis.sys that of any network card), so they stand for the part, not for a culprit.</summary>
public static class DriverArea
{
    private static readonly Dictionary<string, string> Files = new(StringComparer.OrdinalIgnoreCase)
    {
        ["dxgkrnl.sys"] = "gpu", ["dxgmms2.sys"] = "gpu", ["ndis.sys"] = "net", ["tcpip.sys"] = "net", ["netio.sys"] = "net", ["afd.sys"] = "net", ["nwifi.sys"] = "net", ["portcls.sys"] = "audio", ["hdaudbus.sys"] = "audio", ["hdaudio.sys"] = "audio", ["usbaudio.sys"] = "audio", ["usbaudio2.sys"] = "audio",
        ["storport.sys"] = "storage", ["stornvme.sys"] = "storage", ["storahci.sys"] = "storage", ["usbxhci.sys"] = "usb", ["usbport.sys"] = "usb", ["ucx01000.sys"] = "usb", ["usbhub3.sys"] = "usb", ["usbvideo.sys"] = "camera", ["bthport.sys"] = "bluetooth", ["acpi.sys"] = "bios",
        ["ntoskrnl.exe"] = "windows", ["hal.dll"] = "windows", ["wdf01000.sys"] = "windows",
    };
    private static readonly HashSet<string> Hosts = new(StringComparer.OrdinalIgnoreCase) { "ntoskrnl.exe", "hal.dll", "wdf01000.sys", "wpprecorder.sys", "ndis.sys", "portcls.sys", "storport.sys", "dxgkrnl.sys", "dxgmms2.sys", "ks.sys", "usbport.sys", "bthport.sys", "hidclass.sys" };
    /// <summary>One of Windows' own that calls other makers' drivers: time spent in it may be theirs.</summary>
    public static bool IsHost(string file) => Hosts.Contains(file);
    /// <summary>gpu, net, audio, storage, usb, camera, bluetooth, bios or windows; from the file, else from the device class its own INF states; null when neither says.</summary>
    public static string? Of(string file, string? infClass) => Files.TryGetValue(file, out var a) ? a : infClass?.ToLowerInvariant() switch
    {
        "display" => "gpu", "net" => "net", "media" or "audioprocessingobject" => "audio", "scsiadapter" or "hdc" or "diskdrive" => "storage", "usb" => "usb", "bluetooth" => "bluetooth", "camera" or "image" => "camera", _ => null,
    };
}
