using System.Diagnostics; using System.Management; using System.Runtime.InteropServices; using Mazesta.Core.Rgb;
namespace Mazesta.Hardware.Rgb;

/// <summary>
/// A laptop's keyboard lights through Windows' own lighting standard (Dynamic Lighting, a HID "LampArray"): one colour for each lamp, sent through Windows, so no report of the maker is
/// built here. Only what <see cref="LampArrayAdmission"/> admits is opened, and only a keyboard-kind array of 1 to 512 lamps that can show RGB.
/// The WinRT classes are called by hand (the vtable slots were read from Windows.winmd, 10.0.26100) so that the app does not carry the 23 MB WinRT projection. The device joins the lights' list
/// with <see cref="Base"/> as its index (see <see cref="OpenRgbClient"/>). Verified on this PC only as far as there is to verify with no LampArray device here: the factory, the device search
/// and its empty answer; nothing has been painted on a real laptop yet, and the device's description says so.
/// </summary>
public sealed unsafe class LampArrayKeyboard : IDisposable
{
    public const int Base = 200_000;
    public sealed record Found(string Id, LampFamily Family, ushort Vid, ushort Pid);
    private const int MostLamps = 512, WaitMs = 2500, KeyboardKind = 1;
    private readonly object _gate = new(); private nint _array; private int[] _indices = []; private int _periodMs = 34; private bool _on; private long _nextAt; private Timer? _flush; private RgbColor[]? _pending;

    /// <summary>The maker and the model text Windows has for this machine (product and family joined), for <see cref="LampArrayAdmission.Match"/>.</summary>
    public static (string Maker, string Model) Machine()
    {
        try
        {
            using var s = new ManagementObjectSearcher("SELECT Manufacturer, Model, SystemFamily FROM Win32_ComputerSystem"); using var all = s.Get();
            foreach (ManagementBaseObject o in all) using (o) return ((o["Manufacturer"] as string ?? "").Trim(), $"{o["Model"]} {o["SystemFamily"]}".Trim());
        }
        catch (Exception e) when (e is ManagementException or COMException or UnauthorizedAccessException) { }
        return ("", "");
    }

    /// <summary>The keyboard Windows lists as a LampArray when it is one the app drives (a second one that matches is not guessed between: none is taken), else null.</summary>
    public static Found? Find(string maker, string model)
    {
        if (maker.Length == 0) return null;
        var ids = Listed(); if (ids is null) return null;
        var hits = ids.Select(id => (id, family: LampArrayAdmission.Match(id, maker, model), pid: LampArrayAdmission.ParseIds(id))).Where(h => h.family is not null && h.pid is not null).ToList();
        return hits.Count == 1 ? new Found(hits[0].id, hits[0].family!.Value, hits[0].pid!.Value.Vid, hits[0].pid!.Value.Pid) : null;
    }

    /// <summary>The device paths of every enabled LampArray Windows lists (an empty list on a PC with none), or null when Windows could not be asked.</summary>
    internal static List<string>? Listed()
    {
        nint statics = 0, info = 0, selector = 0, op = 0, list = 0; var found = new List<string>();
        try
        {
            statics = WinRt.Factory("Windows.Devices.Lights.LampArray", WinRt.IidLampArrayStatics); info = WinRt.Factory("Windows.Devices.Enumeration.DeviceInformation", WinRt.IidDeviceInformationStatics);
            WinRt.Check(((delegate* unmanaged[Stdcall]<nint, nint*, int>)WinRt.At(statics, 6))(statics, &selector));   // GetDeviceSelector
            WinRt.Check(((delegate* unmanaged[Stdcall]<nint, nint, nint*, int>)WinRt.At(info, 10))(info, selector, &op));   // FindAllAsync(aqsFilter)
            list = WinRt.Await(op, WaitMs); uint size; WinRt.Check(((delegate* unmanaged[Stdcall]<nint, uint*, int>)WinRt.At(list, 7))(list, &size));
            for (uint i = 0; i < size && i < 64; i++)
            {
                nint item = 0; WinRt.Check(((delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)WinRt.At(list, 6))(list, i, &item));
                try
                {
                    nint idText = 0; byte enabled = 0;
                    WinRt.Check(((delegate* unmanaged[Stdcall]<nint, nint*, int>)WinRt.At(item, 6))(item, &idText)); string id = WinRt.Text(idText); WinRt.Delete(idText);   // get_Id
                    WinRt.Check(((delegate* unmanaged[Stdcall]<nint, byte*, int>)WinRt.At(item, 8))(item, &enabled));   // get_IsEnabled
                    if (enabled != 0) found.Add(id);
                }
                finally { WinRt.Release(item); }
            }
            return found;
        }
        catch (Exception e) when (e is COMException or InvalidOperationException or TimeoutException or DllNotFoundException or EntryPointNotFoundException) { return null; }
        finally { WinRt.Delete(selector); WinRt.Release(op); WinRt.Release(list); WinRt.Release(statics); WinRt.Release(info); }
    }

    /// <summary>Opens the keyboard: false when Windows gives none, it is not a keyboard, has no RGB lamps or more than <see cref="MostLamps"/>.</summary>
    public bool Open(Found found)
    {
        nint statics = 0, op = 0, id = 0;
        try
        {
            statics = WinRt.Factory("Windows.Devices.Lights.LampArray", WinRt.IidLampArrayStatics); id = WinRt.Create(found.Id);
            WinRt.Check(((delegate* unmanaged[Stdcall]<nint, nint, nint*, int>)WinRt.At(statics, 7))(statics, id, &op));   // FromIdAsync
            nint array = WinRt.Await(op, WaitMs); if (array == 0) return false;
            int kind = 0, count = 0; long minTicks = 0;
            WinRt.Check(((delegate* unmanaged[Stdcall]<nint, int*, int>)WinRt.At(array, 10))(array, &kind));   // get_LampArrayKind
            WinRt.Check(((delegate* unmanaged[Stdcall]<nint, int*, int>)WinRt.At(array, 11))(array, &count));   // get_LampCount
            WinRt.Check(((delegate* unmanaged[Stdcall]<nint, long*, int>)WinRt.At(array, 12))(array, &minTicks));   // get_MinUpdateInterval (100 ns)
            if (kind != KeyboardKind || count < 1 || count > MostLamps) { WinRt.Release(array); return false; }
            var rgb = new List<int>();
            for (int i = 0; i < count; i++)
            {
                nint lamp = 0; WinRt.Check(((delegate* unmanaged[Stdcall]<nint, int, nint*, int>)WinRt.At(array, 20))(array, i, &lamp));   // GetLampInfo
                try
                {
                    nint fixedColour = 0; int r = 0, g = 0, b = 0;
                    WinRt.Check(((delegate* unmanaged[Stdcall]<nint, nint*, int>)WinRt.At(lamp, 13))(lamp, &fixedColour)); WinRt.Release(fixedColour);   // get_FixedColor: a lamp with one colour only
                    WinRt.Check(((delegate* unmanaged[Stdcall]<nint, int*, int>)WinRt.At(lamp, 9))(lamp, &r)); WinRt.Check(((delegate* unmanaged[Stdcall]<nint, int*, int>)WinRt.At(lamp, 10))(lamp, &g)); WinRt.Check(((delegate* unmanaged[Stdcall]<nint, int*, int>)WinRt.At(lamp, 11))(lamp, &b));
                    if (fixedColour == 0 && r > 1 && g > 1 && b > 1) rgb.Add(i);
                }
                finally { WinRt.Release(lamp); }
            }
            if (rgb.Count == 0) { WinRt.Release(array); return false; }
            lock (_gate) { WinRt.Release(_array); _array = array; _indices = [.. rgb]; _periodMs = LampArrayAdmission.PeriodMs(minTicks / 10_000.0); _on = false; }
            return true;
        }
        catch (Exception e) when (e is COMException or InvalidOperationException or TimeoutException) { return false; }
        finally { WinRt.Delete(id); WinRt.Release(op); WinRt.Release(statics); }
    }

    /// <summary>How many RGB lamps the keyboard has (0 until <see cref="Open"/> worked).</summary>
    public int Lamps { get { lock (_gate) return _indices.Length; } }

    /// <summary>Gives the lamps these colours (one each, in the keyboard's order; fewer than there are leaves the rest dark). Updates faster than the keyboard takes are folded into the last one, which is sent when its time comes.</summary>
    public bool Paint(IReadOnlyList<RgbColor> colors)
    {
        lock (_gate)
        {
            if (_array == 0) return false;
            long now = Stopwatch.GetTimestamp();
            if (now < _nextAt) { _pending = [.. colors]; _flush ??= new Timer(_ => Flush(), null, Timeout.Infinite, Timeout.Infinite); _flush.Change((int)((_nextAt - now) * 1000 / Stopwatch.Frequency) + 1, Timeout.Infinite); return true; }
            return Send(colors);
        }
    }

    private void Flush() { lock (_gate) { if (_pending is { } p) { _pending = null; if (_array != 0) Send(p); } } }

    private bool Send(IReadOnlyList<RgbColor> colors)   // called under _gate
    {
        try
        {
            if (!_on) { WinRt.Check(((delegate* unmanaged[Stdcall]<nint, byte, int>)WinRt.At(_array, 15))(_array, 1)); _on = true; }   // put_IsEnabled
            int n = _indices.Length; var bytes = stackalloc byte[n * 4];   // Windows.UI.Color: A, R, G, B
            for (int i = 0; i < n; i++) { var c = i < colors.Count ? colors[i] : default; bytes[i * 4] = 255; bytes[i * 4 + 1] = c.R; bytes[i * 4 + 2] = c.G; bytes[i * 4 + 3] = c.B; }
            fixed (int* indices = _indices) WinRt.Check(((delegate* unmanaged[Stdcall]<nint, uint, byte*, uint, int*, int>)WinRt.At(_array, 26))(_array, (uint)n, bytes, (uint)n, indices));   // SetColorsForIndices
            _nextAt = Stopwatch.GetTimestamp() + _periodMs * Stopwatch.Frequency / 1000; return true;
        }
        catch (COMException) { return false; }
    }

    /// <summary>Gives the keyboard back to Windows and the maker's program (its lamps are no longer ours).</summary>
    public void Yield()
    {
        lock (_gate)
        {
            _pending = null;
            if (_array != 0 && _on) { try { WinRt.Check(((delegate* unmanaged[Stdcall]<nint, byte, int>)WinRt.At(_array, 15))(_array, 0)); } catch (COMException) { } }
            _on = false;
        }
    }

    /// <summary>The keyboard as a device of the lights' list.</summary>
    public static RgbDevice Device(Found f, int lamps, IReadOnlyList<RgbColor> last)
    {
        var mode = new RgbMode("Direct", 0xFFFF, RgbModeFlags.PerLedColor, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, []);
        var colors = Enumerable.Range(0, lamps).Select(i => last.Count > i ? last[i] : default).ToList();
        string maker = f.Family == LampFamily.Lenovo ? "Lenovo" : "ASUS";
        return new RgbDevice(Base, RgbKind.Keyboard, $"{maker} laptop keyboard", maker, $"Windows Dynamic Lighting (LampArray), USB {f.Vid:X4}:{f.Pid:X4}; not yet tested on a real laptop", "LampArray: " + f.Id, [mode], 0, lamps, colors, [new RgbZone(0, "Keyboard", 1, (uint)lamps, (uint)lamps, (uint)lamps)]) { BuiltIn = true };
    }

    public void Dispose() { lock (_gate) { Yield(); _flush?.Dispose(); _flush = null; WinRt.Release(_array); _array = 0; } }
}

/// <summary>The few calls of the Windows Runtime the lamp array needs, made through the objects' vtables (slot numbers come from Windows.winmd: 6 is the first method after IInspectable's).</summary>
internal static unsafe class WinRt
{
    public static readonly Guid IidLampArrayStatics = new("7bb8c98d-5fc1-452d-bb1f-4ad410d398ff"), IidDeviceInformationStatics = new("c17f100e-3a46-4a78-8013-769dc9b97390"), IidAsyncInfo = new("00000036-0000-0000-c000-000000000046");
    [DllImport("combase.dll")] private static extern int RoActivateInstance(nint classId, out nint instance);
    [DllImport("combase.dll")] private static extern int RoGetActivationFactory(nint classId, in Guid iid, out nint factory);
    [DllImport("combase.dll", CharSet = CharSet.Unicode)] private static extern int WindowsCreateString(string s, int length, out nint hstring);
    [DllImport("combase.dll")] private static extern int WindowsDeleteString(nint hstring);
    [DllImport("combase.dll")] private static extern char* WindowsGetStringRawBuffer(nint hstring, out uint length);

    public static nint At(nint obj, int slot) => ((nint*)*(nint*)obj)[slot];
    public static void Check(int hr) { if (hr < 0) throw new COMException("WinRT call failed", hr); }
    public static void Release(nint o) { if (o != 0) ((delegate* unmanaged[Stdcall]<nint, uint>)At(o, 2))(o); }
    public static nint Create(string s) { Check(WindowsCreateString(s, s.Length, out var h)); return h; }
    public static void Delete(nint h) { if (h != 0) WindowsDeleteString(h); }
    public static string Text(nint h) { var p = WindowsGetStringRawBuffer(h, out uint n); return p == null ? "" : new string(p, 0, (int)n); }

    public static nint Factory(string className, Guid iid)
    {
        nint name = Create(className);
        try { Check(RoGetActivationFactory(name, in iid, out var f)); return f; } finally { Delete(name); }
    }

    /// <summary>A new object of a class that needs nothing to be made, as the interface asked for.</summary>
    public static nint Activate(string className, Guid iid)
    {
        nint name = Create(className), o = 0;
        try { Check(RoActivateInstance(name, out o)); nint asked; Check(((delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)At(o, 0))(o, &iid, &asked)); return asked; } finally { Release(o); Delete(name); }
    }

    /// <summary>Waits for an IAsyncOperation (<see cref="Wait"/>) and returns its result (an interface pointer the caller releases).</summary>
    public static nint Await(nint op, int ms) { Wait(op, ms); nint result; Check(((delegate* unmanaged[Stdcall]<nint, nint*, int>)At(op, 8))(op, &result)); return result; }   // GetResults

    /// <summary>Waits (polling, at most <paramref name="ms"/>) until an asynchronous call is done; one that failed throws, with its own error as the HResult.</summary>
    public static void Wait(nint op, int ms)
    {
        nint info; var iid = IidAsyncInfo; Check(((delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)At(op, 0))(op, &iid, &info));
        try
        {
            var clock = Stopwatch.StartNew();
            while (true)
            {
                int status; Check(((delegate* unmanaged[Stdcall]<nint, int*, int>)At(info, 7))(info, &status));   // 0 started, 1 completed, 2 cancelled, 3 failed
                if (status == 1) break;
                if (status != 0) { int error = 0; ((delegate* unmanaged[Stdcall]<nint, int*, int>)At(info, 8))(info, &error); throw new InvalidOperationException($"A WinRT call ended with status {status} (0x{error:X8})") { HResult = error }; }
                if (clock.ElapsedMilliseconds > ms) { ((delegate* unmanaged[Stdcall]<nint, int>)At(info, 9))(info); throw new TimeoutException(); }
                Thread.Sleep(5);
            }
        }
        finally { Release(info); }
    }
}
