using System.Diagnostics; using Mazesta.Core.Rgb; using Microsoft.Extensions.Logging;
namespace Mazesta.Hardware.Rgb;

/// <summary><see cref="Died"/>: the lights' server went away while the lights were being brought up, again after every restart.</summary>
public enum RgbConnect { Connected, NotConnected, NotFound, NoServer, Died }

/// <summary>How a look reached a device: by its own mode (Native), driven by the app frame by frame (Simulated), as a still colour or gradient (Static), or not at all (Skipped).</summary>
public enum RgbHow { Skipped, Native, Simulated, Static }

/// <summary>
/// The lights as the app and the tray use them: the OpenRGB server (found beside the app, started hidden when nothing listens yet), the client of its SDK, and
/// the makers' lighting programs that are kept stopped while the lights are ours. The scene the user set (<see cref="RgbScene"/>) is put back by
/// <see cref="ApplyAsync"/>; a header whose strip length nobody has given gets <see cref="RgbScene.DefaultLeds"/> LEDs, so nothing ever has to be asked.
/// </summary>
public sealed class RgbSession : IDisposable
{
    private readonly string _appFolder, _configDir; private readonly ILogger _log;
    private Process? _server;
    private readonly RgbQuarantine _quarantine;
    /// <summary>How often a server that went away while being brought up is started again, and how many device searches that crash it are switched off.</summary>
    private const int MostRestarts = 4, MostSkipped = 3;

    public RgbSession(string appFolder, string configDir, ILogger log) { _appFolder = appFolder; _configDir = configDir; _log = log; Client = new() { DriveNeoHeaders = true, DriveLampArray = true }; Runner = new(Client, log);
        _quarantine = new(configDir, Exe);
        Conflicts = new(Path.Combine(configDir, "rgb-makers-stopped.txt")); Conflicts.RestoreStale(); }   // a service a crashed run left disabled is put back first

    /// <summary>The port the server is on (after a connect).</summary>
    public int Port { get; private set; } = OpenRgbClient.DefaultPort;
    public OpenRgbClient Client { get; }
    /// <summary>Runs the effects the devices have not themselves (see <see cref="RgbEffects"/>).</summary>
    public RgbEffectRunner Runner { get; }
    public RgbConflicts Conflicts { get; }
    /// <summary>The device searches switched off because they crashed the server on this machine (see <see cref="RgbQuarantine"/>).</summary>
    public IReadOnlyList<string> Skipped => _quarantine.Skipped;
    public void ForgetSkipped() => _quarantine.Restore(onlyIfBuildChanged: false);
    public string? Exe => OpenRgbHost.Find(_appFolder);
    /// <summary>True after a connect that gave a header its default length: the scene has changed and is to be saved.</summary>
    public bool ZonesDefaulted { get; set; }   // the saver clears it: a connect that was skipped (already connected) must not make it save again and again

    /// <summary>Connects to the server, starting it first when <paramref name="start"/> (and stopping the makers' programs when <paramref name="stopMakers"/>), waits until
    /// its device scan has settled and gives the headers their lengths (the scene's, else the default). A server that goes away on the way is started again; a device search
    /// that crashed it twice in a row is switched off first (<paramref name="deaths"/> and <paramref name="suspect"/> carry that from one start to the next).</summary>
    public async Task<RgbConnect> ConnectAsync(bool start, bool stopMakers, RgbScene scene, CancellationToken ct)
    {
        using var turn = start ? await StartTurn.TakeAsync(ct).ConfigureAwait(false) : null;
        return await BringUpAsync(start, stopMakers, scene, ct).ConfigureAwait(false);
    }

    private async Task<RgbConnect> BringUpAsync(bool start, bool stopMakers, RgbScene scene, CancellationToken ct, bool retried = false, int deaths = 0, string? suspect = null)
    {
        bool fresh = false; if (deaths == 0) ZonesDefaulted = false;
        try
        {
            if (!Client.Connected)
            {
                if (await OpenRgbHost.FindListeningAsync(ct).ConfigureAwait(false) is { } found) Port = found;
                else
                {
                    if (!start) return RgbConnect.NotConnected;
                    if (Exe is not { } exe) { _log.LogWarning("Lights: OpenRGB.exe was not found beside the app ({Folder}); nothing can be detected", _appFolder); return RgbConnect.NotFound; }
                    if (stopMakers)
                    {
                        var stopped = await Task.Run(Conflicts.StopAll, ct).ConfigureAwait(false);
                        if (stopped.Count > 0) _log.LogInformation("Stopped for the lights: {Makers}", string.Join(", ", stopped));
                    }
                    // Nothing listens, so an OpenRGB of this folder that still runs is a leftover (a crashed run, a scan that hung): it holds the SMBus lock, and a second server then
                    // finds no motherboard (the "found once, not the next time" report). It is ended before a new one starts.
                    await Task.Run(StopBundledServer, ct).ConfigureAwait(false);
                    // The server opens the memory bus through the PawnIO driver as it starts, and keeps going without it: started while the driver was being put in
                    // again, it found no memory's lights. So the driver is seen to first (this waits for a setup that is running).
                    // Only after the leftover is gone: the setup takes the driver out and puts it back, and that is not to be done while a process holds it open.
                    await Task.Run(() => Lhm.PawnIoDriver.EnsureInstalled(IsElevated(), _log), ct).ConfigureAwait(false);
                    _quarantine.Restore(onlyIfBuildChanged: true);   // a new build of the server is given every search again
                    _server?.Dispose(); _server = null;
                    foreach (int port in OpenRgbHost.Ports.Where(OpenRgbHost.CanBind).Take(3))
                    {
                        string state = "";
                        _server = await OpenRgbHost.StartAsync(exe, port, _configDir, ct, s => state = s).ConfigureAwait(false);
                        if (_server is null) { _log.LogWarning("The lights' server did not come up on port {Port} ({State})", port, state); continue; }
                        Port = port; fresh = true; break;
                    }
                    if (_server is null) { NoteDriver(); _log.LogWarning("Lights: the server could not be started on any free port ({Ports}); OpenRGB's own log: {Tail}", string.Join(", ", OpenRgbHost.Ports), ServerLogTail()); Conflicts.RestoreAll(); return RgbConnect.NoServer; }
                }
                if (fresh) { await ScanDoneAsync(ct).ConfigureAwait(false); NoteDriver(); }
                await Client.ConnectAsync(Port, ct).ConfigureAwait(false);
            }
            await WaitForDevicesAsync(fresh, ct).ConfigureAwait(false);
            // A server found already running that lists nothing is a stale scan: ours is ended and started again, once.
            if (start && !fresh && !retried && Client.Devices.Count == 0 && Exe is not null) { _log.LogWarning("Lights: the server found running lists no device; starting it afresh"); return await RestartAsync(scene, ct, true).ConfigureAwait(false); }
            if (start) await SizeZonesAsync(scene, ct).ConfigureAwait(false);
            _log.LogInformation("OpenRGB devices: {Devices}", string.Join(" | ", Client.Devices.Select(d => $"{d.Kind} {d.Vendor} {d.Name} [{string.Join(", ", d.Zones.Select(z => $"{z.Name}:{z.LedsCount}/{z.LedsMax}"))}]")));
            // OpenRGB lists a graphics card by vendor + subsystem id (an ASUS Astral/Strix is found only when its exact id is in OpenRGB's table), so the ids go in the log.
            if (!Client.Devices.Any(d => d.Kind.ToString().Contains("Graphics", StringComparison.OrdinalIgnoreCase))) _log.LogWarning("Lights: no graphics card among the devices; the cards here are {Cards}", VideoCards());
            // Where it stuck: the server's own scan log says which buses and devices it tried and what each answered.
            if (Client.Devices.Count == 0) _log.LogWarning("Lights: the server answered but found no device (elevated: {Elevated}); OpenRGB's own log: {Tail}", IsElevated(), ServerLogTail());
            return RgbConnect.Connected;
        }
        catch (Exception e) when (start && (e is IOException or System.Net.Sockets.SocketException))
        {
            // The connection broke. Only a server that is gone is dealt with here; one that still listens had some other trouble, which the caller hears of.
            int? exit = fresh ? await Task.Run(() => ExitCode(_server), ct).ConfigureAwait(false) : null;
            if (exit is null && await OpenRgbHost.ListeningAsync(Port, ct).ConfigureAwait(false)) throw;
            Client.Disconnect();
            // Crashed, not ended: Windows' own failure codes (0xC0000409 is an abort). One this app or the tray ended gives -1, and its search is not to blame.
            bool crashed = exit is { } code && code != -1 && (uint)code >= 0xC0000000;
            string? culprit = crashed ? RgbScanLog.Culprit(_quarantine.NewestLogLines()) : null;
            _log.LogWarning(e, "Lights: the server went away while starting (exit code {Exit}, device search running: {Culprit}, restart {Restart}); its log: {Tail}", exit is { } x ? $"0x{x:X8}" : "unknown", culprit ?? "none", deaths + 1, ServerLogTail());
            // Once can be chance (a busy bus); the same search twice running is the one. It is switched off and the rest of the lights are brought up.
            if (culprit is not null && culprit == suspect && _quarantine.Skipped.Count < MostSkipped && _quarantine.Skip(culprit)) _log.LogWarning("Lights: the search for {Device} crashed the server twice; it is switched off", culprit);
            if (deaths >= MostRestarts) { Conflicts.RestoreAll(); return RgbConnect.Died; }
            return await BringUpAsync(true, stopMakers, scene, ct, retried, deaths + 1, culprit).ConfigureAwait(false);
        }
    }

    /// <summary>Waits until the server just started has finished its search, sending it nothing meanwhile: a crash before then is the search's own, not an answer to a request of
    /// ours, so the search it is read to be in can be named. A server that ends on the way throws, as a broken connection does; one whose log stops growing is gone on with.</summary>
    private async Task ScanDoneAsync(CancellationToken ct)
    {
        for (int i = 0; i < 120; i++)
        {
            if (_server is { HasExited: true }) throw new IOException("The lights' server ended while it was searching.");
            if (RgbScanLog.Completed(_quarantine.NewestLogLines()) || (i > 20 && !_quarantine.Scanning())) return;
            await Task.Delay(500, ct).ConfigureAwait(false);
        }
    }

    private static int? ExitCode(Process? p)
    {
        try { return p is not null && p.WaitForExit(5000) ? p.ExitCode : null; }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { return null; }
    }

    /// <summary>The graphics adapters Windows lists, by name (empty when Windows does not answer).</summary>
    public static IReadOnlyList<string> VideoCardNames()
    {
        try { using var q = new System.Management.ManagementObjectSearcher("SELECT Name FROM Win32_VideoController"); return [.. q.Get().Cast<System.Management.ManagementBaseObject>().Select(o => o["Name"]?.ToString() ?? "").Where(n => n.Length > 0)]; }
        catch (Exception e) when (e is System.Management.ManagementException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException) { return []; }
    }

    /// <summary>The ids of the ASUS USB devices Windows lists as present (the lights controllers of its boards among them), empty when Windows does not answer.</summary>
    public static IReadOnlyList<string> AsusUsbIds()
    {
        try { using var q = new System.Management.ManagementObjectSearcher(@"SELECT PNPDeviceID FROM Win32_PnPEntity WHERE PNPDeviceID LIKE 'USB\\VID_0B05%'"); return [.. q.Get().Cast<System.Management.ManagementBaseObject>().Select(o => o["PNPDeviceID"]?.ToString() ?? "").Where(n => n.Length > 0)]; }
        catch (Exception e) when (e is System.Management.ManagementException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException) { return []; }
    }

    /// <summary>The board's model as Windows reports it (null when it does not answer).</summary>
    public static string? BoardModel()
    {
        try { using var q = new System.Management.ManagementObjectSearcher("SELECT Product FROM Win32_BaseBoard"); return q.Get().Cast<System.Management.ManagementBaseObject>().Select(o => o["Product"]?.ToString()).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n)); }
        catch (Exception e) when (e is System.Management.ManagementException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException) { return null; }
    }

    private static string VideoCards()
    {
        try { using var q = new System.Management.ManagementObjectSearcher("SELECT Name, PNPDeviceID FROM Win32_VideoController"); return string.Join(" | ", q.Get().Cast<System.Management.ManagementBaseObject>().Select(o => $"{o["Name"]} {o["PNPDeviceID"]}")); }
        catch (Exception e) { return "unknown: " + e.Message; }
    }
    private static bool IsElevated() { try { using var id = System.Security.Principal.WindowsIdentity.GetCurrent(); return new System.Security.Principal.WindowsPrincipal(id).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator); } catch (Exception e) when (e is System.Security.SecurityException or InvalidOperationException) { return false; } }

    /// <summary>A server that could not open the sensor driver goes on without the memory's lights: the driver's state at that moment goes in the log, beside the server's line.</summary>
    private void NoteDriver()
    {
        if (RgbScanLog.DriverRefused(_quarantine.NewestLogLines()) is { } line) _log.LogWarning("Lights: the server could not open the sensor driver ({Line}); {Driver}", line, Lhm.PawnIoDriver.Describe());
    }

    /// <summary>The last lines of the newest log OpenRGB wrote in its config folder (what it found on SMBus, I2C and USB, and what failed), for the app's own log.</summary>
    private string ServerLogTail()
    {
        var lines = _quarantine.NewestLogLines().Where(l => !l.Contains("[Trace", StringComparison.Ordinal)).TakeLast(40).ToList();
        return lines.Count > 0 ? string.Join(" / ", lines) : "(no log to read in " + _configDir + ")";
    }

    /// <summary>The server listens before its first scan has finished: the devices are read again until their number has stayed the same for two reads and the server's log no longer
    /// says it is searching (nothing is written to a device while it is).</summary>
    private async Task WaitForDevicesAsync(bool fresh, CancellationToken ct)
    {
        if (fresh) await Task.Delay(2500, ct).ConfigureAwait(false);
        int last = -1;
        for (int i = 0; i < (fresh ? 24 : 4) || (i < 40 && _quarantine.Scanning()); i++)
        {
            await Client.RefreshAsync(ct).ConfigureAwait(false);
            if (Client.Devices.Count > 0 && Client.Devices.Count == last && !_quarantine.Scanning()) return;
            last = Client.Devices.Count;
            await Task.Delay(1500, ct).ConfigureAwait(false);
        }
    }

    public async Task SizeZonesAsync(RgbScene scene, CancellationToken ct)
    {
        bool resized = false;
        foreach (var d in Client.Devices.ToList())
            foreach (var z in d.Zones.Where(z => z.Resizable))
            {
                string key = RgbScene.ZoneKey(d.Vendor, d.Name, d.Location, z.Name);
                int want;
                if (scene.Zones.TryGetValue(key, out int saved)) want = saved;
                else if (z.LedsCount == 0) { want = (int)Math.Min(RgbScene.DefaultLeds, z.LedsMax); scene.Zones[key] = want; ZonesDefaulted = true; }
                else continue;
                if (want == z.LedsCount || want < z.LedsMin || want > z.LedsMax) continue;
                try { await Client.ResizeZoneAsync(d.Index, z.Index, want, ct).ConfigureAwait(false); resized = true; }
                catch (Exception e) when (e is NotSupportedException or ArgumentOutOfRangeException) { _log.LogInformation("{Device}/{Zone} not resized: {Message}", d.Name, z.Name, e.Message); }
            }
        if (resized) await Client.RefreshAsync(ct).ConfigureAwait(false);
    }


    /// <summary>Gives every device the look the scene has for it: its own, else the one for all. A device that refuses (no mode takes a colour) or has not the effect is left as it is.
    /// The effects some devices only get from the app run from here on, until the next call.</summary>
    public async Task ApplyAsync(RgbScene scene, CancellationToken ct)
    {
        if (!Client.Connected) return;
        Runner.Clear();
        // The devices are read again first: the other process (the app or the tray) may have given a header another length since this one looked, and colours laid out
        // for the old length go over what the other has just put there.
        await Client.RefreshAsync(ct).ConfigureAwait(false);
        foreach (var d in Client.Devices.ToList())
        {
            var look = scene.Dark ? new RgbLook(Off: true) : scene.Devices.TryGetValue(RgbScene.DeviceKey(d.Vendor, d.Name, d.Location), out var own) ? own : scene.All ?? Unlit(d);
            if (look is null) continue;
            try { await ApplyLookAsync(d.Index, look, ct).ConfigureAwait(false); }
            catch (NotSupportedException e) { _log.LogInformation("{Device}: {Message}", d.Name, e.Message); }
        }
        await Client.RefreshAsync(ct).ConfigureAwait(false);
        Runner.Start();
    }

    /// <summary>A device nobody has set yet that shows black (the server starts per-LED controllers dark) gets white, so a new part is not mistaken for a broken one.</summary>
    private static RgbLook? Unlit(RgbDevice d) => d.Colors.Count > 0 && d.Colors.All(c => c == default) ? new RgbLook("#ffffff") : null;

    /// <summary>One look on one device, and how it was done. An effect by one of the universal names (<see cref="RgbEffects"/>) is the device's own when it has it, else
    /// run by the app when the device takes a colour for each LED; an effect by a device's own name is sent as is. <see cref="RgbHow.Skipped"/>: nothing was sent.</summary>
    public async Task<RgbHow> ApplyLookAsync(int device, RgbLook look, CancellationToken ct)
    {
        Runner.Remove(device);
        var d = Client.Device(device) ?? throw new InvalidOperationException("That device is not in the list; refresh it.");
        var color = RgbColor.Parse(look.Color);
        var palette = RgbPalettes.Find(look.Palette) is { } p ? p.Colors.Select(RgbColor.Parse).OfType<RgbColor>().ToList() : null;
        if (look.Off) { await Client.SetColorAsync(device, null, ct).ConfigureAwait(false); return RgbHow.Static; }
        string? name = look.Mode is { Length: > 0 } m ? m : palette is not null && look.Leds is null ? RgbEffects.Static : null;
        if (name is not null)
        {
            if (RgbEffects.Universal(name) is not { } fx)
            {
                int own = Client.ModeIndex(device, name);   // a device's own effect, by its name
                if (own < 0) return RgbHow.Skipped;
                await Client.SetModeAsync(device, own, color, ct, look.Speed, look.Brightness).ConfigureAwait(false); return RgbHow.Native;
            }
            string? native = fx == RgbEffects.Static ? null : RgbEffects.NativeName(d.Modes.Select(x => x.Name), fx);
            uint? way = null;
            // A direction was chosen for an effect that travels: the device's own mode only when it can be told which way, else the app runs it (a mode with no direction would silently run its own way).
            if (fx == RgbEffects.Rainbow && look.Direction is { } wanted)
            {
                var directed = RgbEffects.NativeNames(d.Modes.Select(x => x.Name), fx).Select(n => (Name: n, Way: ModeDirection(d.Modes.First(x => x.Name == n).Flags, wanted))).FirstOrDefault(x => x.Way is not null);
                if (directed.Way is not null) (native, way) = (directed.Name, directed.Way);
                else if (Client.HasPerLed(device)) native = null;
            }
            if (fx == RgbEffects.Flow && palette is not { Count: > 1 }) fx = RgbEffects.Static;   // one colour has nothing to flow through
            // A device that is one light here cannot lay colours side by side: a still look of several would show only the first, so they take turns.
            bool turns = fx == RgbEffects.Static && palette is { Count: > 1 } && d.Colors.Count == 1 && Client.HasPerLed(device);
            if (turns) fx = RgbEffects.Flow;
            var tint = color ?? palette?.FirstOrDefault() ?? new RgbColor(255, 255, 255);
            if (native is not null)
            {
                await Client.SetModeAsync(device, Client.ModeIndex(device, native), color ?? palette?.FirstOrDefault(), ct, look.Speed, look.Brightness, way).ConfigureAwait(false); return RgbHow.Native;
            }
            if (fx == RgbEffects.Static)
            {
                if (palette is { Count: > 1 } && Client.HasPerLed(device)) { await Client.SetLedsAsync(device, RgbFrames.Gradient(palette, d.Runs(), look.Direction), ct).ConfigureAwait(false); return RgbHow.Static; }
                if (color is null && palette is null) return RgbHow.Skipped;
                await Client.SetColorAsync(device, tint, ct).ConfigureAwait(false); return RgbHow.Static;
            }
            if (!Client.HasPerLed(device)) return RgbHow.Skipped;
            Runner.Set(new RgbJob(device, fx, tint, palette, look.Speed ?? 50, look.Brightness ?? 100, d.Runs(), look.Direction)); Runner.Start();
            return turns ? RgbHow.Static : RgbHow.Simulated;   // the user asked for still colours: reported as applied, not as an effect
        }
        if (look.Leds is { Count: > 0 } leds) { await Client.SetLedsAsync(device, [.. leds.Select(h => RgbColor.Parse(h) ?? new RgbColor(0, 0, 0))], ct).ConfigureAwait(false); return RgbHow.Static; }
        if (color is null) return RgbHow.Skipped;
        await Client.SetColorAsync(device, color, ct).ConfigureAwait(false); return RgbHow.Static;
    }

    /// <summary>OpenRGB's number for the chosen direction on a mode with these flags (0 left, 1 right, 2 up, 3 down), or null when the mode takes none. A mode that takes up
    /// and down is told those (a memory stick stands upright); left to right and top to bottom are the same way along a line, as in <see cref="RgbEffects.Reverse"/>.</summary>
    internal static uint? ModeDirection(RgbModeFlags flags, string direction)
    {
        bool back = RgbEffects.Reverse(direction);
        if (flags.HasFlag(RgbModeFlags.DirectionUd)) return back ? 2u : 3u;
        if (flags.HasFlag(RgbModeFlags.DirectionLr)) return back ? 0u : 1u;
        return null;
    }

    /// <summary>What the devices are doing now, written down so <see cref="RestoreAsync"/> can put it back (the mode with its own speed and colours, and each LED's colour).</summary>
    public RgbSnapshot Capture()
    {
        var snap = new RgbSnapshot();
        foreach (var d in Client.Devices)
        {
            if (d.ActiveMode < 0 || d.ActiveMode >= d.Modes.Count) continue;
            var m = d.Modes[d.ActiveMode];
            snap.Devices[RgbScene.DeviceKey(d.Vendor, d.Name, d.Location)] = new RgbSnapshotDevice
            {
                Mode = m.Name, Speed = m.Speed, Brightness = m.Brightness, Direction = m.Direction, ModeColors = [.. m.Colors.Select(c => c.Hex)], Leds = [.. d.Colors.Take(512).Select(c => c.Hex)],
            };
        }
        return snap;
    }

    /// <summary>Puts the devices back as <see cref="Capture"/> found them. Returns how many were put back.</summary>
    public async Task<int> RestoreAsync(RgbSnapshot snap, CancellationToken ct)
    {
        if (!Client.Connected) return 0;
        Runner.Clear(); int done = 0;
        foreach (var d in Client.Devices.ToList())
        {
            if (!snap.Devices.TryGetValue(RgbScene.DeviceKey(d.Vendor, d.Name, d.Location), out var was)) continue;
            var mode = d.Modes.FirstOrDefault(m => m.Name == was.Mode); if (mode is null) continue;
            var back = mode with { Speed = was.Speed, Brightness = was.Brightness, Direction = was.Direction, Colors = [.. was.ModeColors.Select(RgbColor.Parse).OfType<RgbColor>()] };
            try { await Client.RestoreModeAsync(d.Index, back, [.. was.Leds.Select(RgbColor.Parse).OfType<RgbColor>()], ct).ConfigureAwait(false); done++; }
            catch (Exception e) when (e is NotSupportedException or ArgumentOutOfRangeException or InvalidOperationException) { _log.LogInformation("{Device}: not put back: {Message}", d.Name, e.Message); }
        }
        await Client.RefreshAsync(ct).ConfigureAwait(false);
        return done;
    }

    /// <summary>After sleep the lights' devices are not what the server found at its start (a controller that lost its power has a new handle, an old one writes into nothing): the
    /// connection is dropped, the bundled server this app starts is ended and started again, and the devices are found afresh. A server somebody else runs (their own
    /// OpenRGB) is not touched: it is only connected to again.</summary>
    public async Task<RgbConnect> RecoverAsync(RgbScene scene, CancellationToken ct)
    {
        using var turn = await StartTurn.TakeAsync(ct).ConfigureAwait(false);
        return await RestartAsync(scene, ct).ConfigureAwait(false);
    }

    private async Task<RgbConnect> RestartAsync(RgbScene scene, CancellationToken ct, bool retried = false)
    {
        Runner.Stop(); Client.Disconnect();
        await Task.Run(StopBundledServer, ct).ConfigureAwait(false);
        try { _server?.Dispose(); } catch (InvalidOperationException) { }
        _server = null; await Task.Delay(500, ct).ConfigureAwait(false);
        return await BringUpAsync(true, scene.StopMakers, scene, ct, retried).ConfigureAwait(false);
    }

    /// <summary>Ends the OpenRGB that sits in this app's own folder (the one started for the lights, by this process or another of the app's); the user's own install is left alone.</summary>
    private void StopBundledServer()
    {
        string own = Path.GetFullPath(_appFolder);
        foreach (var p in Process.GetProcessesByName("OpenRGB"))
        {
            try
            {
                string? file = p.MainModule?.FileName;
                if (file is not null && file.StartsWith(own, StringComparison.OrdinalIgnoreCase)) { p.Kill(true); p.WaitForExit(3000); }
            }
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { }
            finally { p.Dispose(); }
        }
    }

    /// <summary>Lets go of the lights: the client is closed and, unless <paramref name="leaveRunning"/>, the server this object started is ended and the makers' programs it
    /// stopped are started again. Left running, the server and the stopped programs stay as they are (the tray keeps the scene up after the window has closed).</summary>
    public void Release(bool leaveRunning = false)
    {
        Runner.Stop(); Runner.Clear(); Client.Disconnect();
        if (leaveRunning) { _server?.Dispose(); _server = null; return; }
        try { if (_server is { HasExited: false }) { _server.Kill(true); _server.WaitForExit(3000); } } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        _server?.Dispose(); _server = null; Conflicts.RestoreAll();
    }

    public void Dispose() { Release(); Runner.Dispose(); Client.Dispose(); }

    /// <summary>One start of the server at a time between the app and the tray: both react to the same button, and each used to end the server the other had just started, so a
    /// crash of one showed to the other as a plain end. A semaphore, not a mutex: it is let go on another thread than the one that took it.</summary>
    private sealed class StartTurn : IDisposable
    {
        private readonly Semaphore _gate = new(1, 1, @"Local\Mazesta.Lights.Start"); private bool _held;

        // ponytail: after two minutes the start goes on without its turn (a holder that was killed never lets go while another still waits).
        public static async Task<StartTurn> TakeAsync(CancellationToken ct)
        {
            var turn = new StartTurn();
            try { for (int i = 0; i < 480 && !(turn._held = turn._gate.WaitOne(0)); i++) await Task.Delay(250, ct).ConfigureAwait(false); }
            catch { turn.Dispose(); throw; }
            return turn;
        }

        public void Dispose() { if (_held) _gate.Release(); _held = false; _gate.Dispose(); }
    }
}
