using System.Diagnostics; using System.IO; using System.Text.Json; using Mazesta.Core.Rgb; using Mazesta.Core.Tray; using Mazesta.Desktop.Localization; using Mazesta.Hardware.Rgb; using Mazesta.Persistence; using Microsoft.Extensions.Logging;
using Mazesta.Monitoring; using Microsoft.Extensions.DependencyInjection; using Microsoft.Win32;
namespace Mazesta.App;

public sealed partial class WebBridge
{
    /// <summary>
    /// Light colours of the memory, graphics card, board and what plugs into it, through OpenRGB (a separate program, run hidden as its server; see
    /// <see cref="RgbSession"/>). The page can only ask for a colour (as "#rrggbb", or none for off), a mode by its name or number, a speed and brightness
    /// in percent, and the number of LEDs of a zone; the program's place is found here. What is set is kept as the <see cref="RgbScene"/>: the next start of
    /// the app (or of the tray) puts it back, with no search and no question. The makers' own lighting programs are stopped while the lights are ours and
    /// put back when the page lets go (the button, or the app closing without the tray to hold the scene).
    /// </summary>
    /// <summary>The most LEDs a device's card draws one by one (and lets be coloured one by one): a long strip is still a strip on the card.</summary>
    private const int MostLedsShown = 512;   // a full keyboard with its underglow is some 200

    private void RegisterRgb()
    {
        var session = new RgbSession(AppContext.BaseDirectory, Path.Combine(_paths.DataRoot, "openrgb"), _log); var client = session.Client; var conflicts = session.Conflicts;
        var scene = RgbSceneStore.Read(_paths); int busy = 0, starting = 0; object? report = null, scan = null;   // busy: a call is being served; starting: the server is being brought up (not the same: a state call is busy too)
        void Save() { try { RgbSceneStore.Write(_paths, scene); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _log.LogWarning(e, "Could not keep the lights' scene"); } }
        static bool TrayRuns() => OverlaySignals.TrayIsRunning();
        _cleanup.Add(() => session.Release(leaveRunning: scene.Enabled && TrayRuns()));
        // Who runs the effects the devices lack: while this window is open the app (it writes its pid to rgb-owner.pid); once it is closed the tray takes over, even though the process may live on
        // in the background. A choice made in the tray's menu puts rgb-tray-owns.flag down, so the app stands aside until the page is used again.
        string ownerFile = Path.Combine(_paths.ConfigDir, "rgb-owner.pid"), trayFlag = Path.Combine(_paths.ConfigDir, "rgb-tray-owns.flag");
        // With the tray running it always runs the effects the devices lack (they then go on when this window closes, and nothing changes hands at that moment); without it the app runs them itself.
        void Own() { try { if (TrayRuns()) File.WriteAllText(trayFlag, "1"); else File.Delete(trayFlag); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
        try { Directory.CreateDirectory(_paths.ConfigDir); File.WriteAllText(ownerFile, Environment.ProcessId.ToString()); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        Own(); session.Runner.Yield = () => File.Exists(trayFlag);
        // While a header is being looked at or counted the tray must not send its frames over it: the app takes the lights, and the tray (which looks once a second) is given time to see it.
        async Task TakeFromTray() { if (!File.Exists(trayFlag)) return; try { File.Delete(trayFlag); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } await Task.Delay(1100).ConfigureAwait(true); }
        _cleanup.Add(() => { try { File.Delete(ownerFile); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } });

        // Parts whose lights controller Windows lists but no driver of the app drives (an ASUS "NEO" board): the page shows them as found, and nothing is sent to them. What Windows lists is read once
        // (a search from the beginning reads it again); which of them the lighting server lists as well is worked out at each state.
        IReadOnlyList<string> usbIds = []; string? boardModel = null; bool probed = false;
        IReadOnlyList<RgbFoundOnly> FoundOnly()
        {
            if (!probed) { usbIds = RgbSession.AsusUsbIds(); boardModel = RgbSession.BoardModel(); probed = true; }
            return RgbUnlisted.Find(usbIds, boardModel, client.Devices.Select(d => d.Location));
        }

        object State(string? error = null) => new
        {
            unsupported = FoundOnly().Select(f => new { kind = f.Kind, name = f.Name, controller = f.Controller }),
            note = client.Connected && session.Skipped is { Count: > 0 } off ? Loc.Format("Rgb_Skipped", string.Join(" · ", off)) : null,
            found = session.Exe is not null, laptop = RgbAutoStart.IsLaptop, laptopAuto = scene.LaptopAuto, connected = client.Connected, enabled = scene.Enabled, dark = scene.Dark, powerEnd = RgbScene.NormalPowerEnd(scene.PowerEnd), error,
            connecting = Volatile.Read(ref starting) != 0,   // also while the devices are still being scanned after the socket is up
            makers = conflicts.StoppedNow,   // the makers' programs stopped for now, to be put back by "let go"
            running = client.Connected ? Array.Empty<string>() : conflicts.Running(),
            modeNames = client.Devices.SelectMany(d => d.Modes.Select(m => m.Name)).Where(n => !RgbEffects.Covered(n)).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
            scene = new { all = scene.All, devices = scene.Devices }, effects = RgbEffects.All, palettes = RgbPalettes.All.Select(p => new { id = p.Id, colors = p.Colors }), report = Interlocked.Exchange(ref report, null), scan = Interlocked.Exchange(ref scan, null), simulated = session.Runner.Count,
            devices = client.Devices.Select(d => new
            {
                index = d.Index, key = RgbScene.DeviceKey(d.Vendor, d.Name, d.Location), kind = d.Kind.ToString(), builtIn = d.BuiltIn, name = d.Name, vendor = d.Vendor, location = d.Location, leds = d.LedCount, active = d.ActiveMode,
                color = d.Colors.Count > 0 ? d.Colors[0].Hex : null, colors = d.Colors.Take(MostLedsShown).Select(c => c.Hex), perLed = d.LedCount > 0 && d.LedCount <= MostLedsShown && d.Modes.Any(m => m.PerLed),
                zones = d.Zones.Select(z => new { index = z.Index, name = z.Name, leds = z.LedsCount, counted = !z.Resizable || scene.Counted.Contains(RgbScene.ZoneKey(d.Vendor, d.Name, d.Location, z.Name)), min = z.LedsMin, max = z.LedsMax, resizable = z.Resizable, width = z.MatrixWidth, matrix = z.Matrix }),
                ledNames = d.Kind == RgbKind.Keyboard ? d.LedNames : null,   // the keys' legends for the drawing
                shown = RgbShown.Of(d, scene),   // what the 3D computer plays on this part
                modes = d.Modes.Select((m, i) => new
                {
                    index = i, name = m.Name, color = m.PerLed || m.ModeColors, speed = m.Flags.HasFlag(RgbModeFlags.Speed), brightness = m.Flags.HasFlag(RgbModeFlags.Brightness),
                    speedNow = Percent(m.SpeedMin, m.SpeedMax, m.Speed), brightnessNow = Percent(m.BrightnessMin, m.BrightnessMax, m.Brightness),
                }),
            }),
        };
        static int Percent(uint min, uint max, uint v) => max == min ? 100 : (int)Math.Round(100.0 * ((double)Math.Clamp(v, Math.Min(min, max), Math.Max(min, max)) - min) / ((double)max - min));

        async Task<object?> Connect(bool start, bool stopMakers)
        {
            RgbConnect result;
            if (start) Volatile.Write(ref starting, 1);
            try
            {
                // The lights' server scans the memory bus as it starts. Started while the sensors were still looking for the memory modules on it, one module's
                // temperature went missing for the whole run (3950X, the first start after an update), so the sensors finish first.
                if (start) await _sp.GetRequiredService<PollingEngine>().SettledAsync().ConfigureAwait(true);
                result = await session.ConnectAsync(start, stopMakers, scene, CancellationToken.None).ConfigureAwait(true);
                if (result == RgbConnect.Connected && start)
                {
                    if (session.ZonesDefaulted) Save();
                    await session.ApplyAsync(scene, CancellationToken.None).ConfigureAwait(true);   // what the user set before, back on
                }
            }
            finally { Volatile.Write(ref starting, 0); }   // before the state is read: it must not say "connecting" about its own call
            if (start && result != RgbConnect.Connected) _log.LogWarning("The lights were not connected: {Result}", result);
            if (result == RgbConnect.NotFound) return State(Loc.Get("Rgb_NotFound"));
            if (result == RgbConnect.NoServer) return State(Loc.Get("Rgb_NoServer"));
            if (result == RgbConnect.Died) return State(Loc.Get("Rgb_Died"));
            return State();
        }

        async Task<object?> Guard(Func<Task<object?>> run, bool shareBusy = false)
        {
            if (Interlocked.CompareExchange(ref busy, 1, 0) != 0) return shareBusy ? State() : throw new InvalidOperationException(Loc.Get("Tweaks_Busy"));
            try { return await run().ConfigureAwait(true); }
            catch (Exception e) when (e is System.Net.Sockets.SocketException or IOException or InvalidDataException or FormatException or OperationCanceledException)
            {
                _log.LogWarning(e, "OpenRGB call failed"); client.Disconnect();
                // A broken connection is the server gone: Windows' wording of that tells the user nothing.
                return State(e is System.Net.Sockets.SocketException or IOException ? Loc.Get("Rgb_Died") : Loc.Format("Rgb_Failed", e.Message));
            }
            finally { Volatile.Write(ref busy, 0); }
        }

        // Once per run of the app: a scene the user left switched on is put back without the page being opened. The tray does the same at sign-in; the two
        // find each other's server by its port.
        if (scene.Enabled)   // every time the window opens: the effects the tray ran are the app's again (never by itself on a laptop)
        {
            _ = Task.Run(async () =>
            {
                if (!RgbAutoStart.Allowed(scene) || Interlocked.CompareExchange(ref busy, 1, 0) != 0) return;
                try { await Connect(true, scene.StopMakers).ConfigureAwait(false); }
                catch (Exception e) when (e is System.Net.Sockets.SocketException or IOException or InvalidDataException or FormatException or OperationCanceledException) { _log.LogWarning(e, "The lights' scene was not put back"); client.Disconnect(); }
                finally { Volatile.Write(ref busy, 0); }
            });
        }
        // The lights forget their colours when the PC sleeps, and the server's handles into them go dead: when it wakes the lights' server is started afresh (the tray does that when it
        // runs: this side then only connects to its new one) and the scene is put on again, once more a while later in case a device was still coming up.
        long resumedAt = long.MinValue / 2;
        PowerModeChangedEventHandler wake = (_, e) =>
        {
            if (e.Mode == PowerModes.Resume) Volatile.Write(ref resumedAt, Environment.TickCount64);
            if (e.Mode != PowerModes.Resume ||!scene.Enabled || !(client.Connected || RgbAutoStart.Allowed(scene))) return;
            _ = Task.Run(async () =>
            {
                for (int pass = 0; pass < 2; pass++)
                {
                    await Task.Delay(pass == 0 ? (TrayRuns() ? 20000 : 8000) : 25000).ConfigureAwait(false);
                    if (Interlocked.CompareExchange(ref busy, 1, 0) != 0) continue;
                    try
                    {
                        RgbConnect r;
                        if (pass == 0 && !TrayRuns()) r = await session.RecoverAsync(scene, CancellationToken.None).ConfigureAwait(false);
                        else { if (pass == 0) client.Disconnect(); r = await session.ConnectAsync(true, scene.StopMakers, scene, CancellationToken.None).ConfigureAwait(false); }
                        if (r == RgbConnect.Connected) await session.ApplyAsync(scene, CancellationToken.None).ConfigureAwait(false);
                        _log.LogInformation("The lights after waking (pass {Pass}): {Result}, {Count} effect(s) run by the app", pass, r, session.Runner.Count);
                    }
                    catch (Exception ex) when (ex is System.Net.Sockets.SocketException or IOException or InvalidDataException or OperationCanceledException or InvalidOperationException) { _log.LogWarning(ex, "The lights after waking: failed"); client.Disconnect(); }
                    finally { Volatile.Write(ref busy, 0); }
                }
            });
        };
        SystemEvents.PowerModeChanged += wake; _cleanup.Add(() => SystemEvents.PowerModeChanged -= wake);

        // A Modern Standby laptop says nothing of its sleep or its wake: the screen coming back is what is heard, and the scene is sent again then.
        var screen = new ScreenWakeSignal(); int screenPending = 0;
        screen.Woke += () =>
        {
            // With the tray running this is its work: it reads the scene afresh, while the copy here may be older than a choice made in the tray's menu.
            if (TrayRuns() || !scene.Enabled || !(client.Connected || RgbAutoStart.Allowed(scene)) || Interlocked.Exchange(ref screenPending, 1) == 1) return;
            _ = Task.Run(async () =>
            {
                await Task.Delay(3500).ConfigureAwait(false); Volatile.Write(ref screenPending, 0);
                if (Environment.TickCount64 - Volatile.Read(ref resumedAt) < 90_000) return;   // an announced wake: the handler above has it
                if (Interlocked.CompareExchange(ref busy, 1, 0) != 0) return;
                try
                {
                    var r = client.Connected ? RgbConnect.Connected : await session.ConnectAsync(true, scene.StopMakers, scene, CancellationToken.None).ConfigureAwait(false);
                    if (r == RgbConnect.Connected) await session.ApplyAsync(scene, CancellationToken.None).ConfigureAwait(false);
                    _log.LogInformation("The lights after the screen came back: {Result}", r);
                }
                catch (Exception ex) when (ex is System.Net.Sockets.SocketException or IOException or InvalidDataException or OperationCanceledException or InvalidOperationException) { _log.LogWarning(ex, "The lights after the screen came back: failed"); client.Disconnect(); }
                finally { Volatile.Write(ref busy, 0); }
            });
        };
        _cleanup.Add(screen.Dispose);

        // The home page's 3D computer: what each part is lit with, and nothing else. It neither connects nor waits for a call in hand; the scene is read again because the tray changes it too.
        Method("rgb.look", _ =>
        {
            var kept = RgbSceneStore.Read(_paths);
            return new
            {
                connected = client.Connected, waiting = !client.Connected && (Volatile.Read(ref starting) != 0 || kept.Enabled && RgbAutoStart.Allowed(kept)),
                devices = client.Devices.Select(d => new
                {
                    key = RgbScene.DeviceKey(d.Vendor, d.Name, d.Location), kind = d.Kind.ToString(), builtIn = d.BuiltIn, leds = d.LedCount, colors = d.Colors.Take(MostLedsShown).Select(c => c.Hex), shown = RgbShown.Of(d, kept),
                    zones = d.Zones.Select(z => new { name = z.Name, leds = z.LedsCount, resizable = z.Resizable }),
                }),
            };
        });
        MethodAsync("rgb.state", _ => Guard(() => Connect(false, false), shareBusy: true));
        MethodAsync("rgb.start", p => Guard(() =>
        {
            Own(); bool keep = p.TryGetProperty("keepMakers", out var k) && k.ValueKind == JsonValueKind.True;
            scene.Enabled = true; scene.StopMakers = !keep; Save();
            return Connect(true, !keep);
        }));
        // A search from the beginning: the server is ended and started again (it scans the buses afresh), the makers' programs are stopped as for any start, and, when the user asked,
        // the monitoring programs that read the same chips are closed. What was found, what is missing and what stood in the way is kept for the page's report.
        MethodAsync("rgb.rescan", p => Guard(async () =>
        {
            Own(); bool keep = p.TryGetProperty("keepMakers", out var k) && k.ValueKind == JsonValueKind.True, close = p.TryGetProperty("closeMonitors", out var c) && c.ValueKind == JsonValueKind.True;
            scene.Enabled = true; scene.StopMakers = !keep; Save();
            var makersBefore = conflicts.Running(); var monitorsBefore = conflicts.RunningMonitors(); var closed = close ? await Task.Run(conflicts.CloseMonitors).ConfigureAwait(true) : [];
            RgbConnect result; Volatile.Write(ref starting, 1);
            try
            {
                session.ForgetSkipped();   // "from the beginning": a search switched off before gets another try
                result = await session.RecoverAsync(scene, CancellationToken.None).ConfigureAwait(true);
                if (result == RgbConnect.Connected) { if (session.ZonesDefaulted) Save(); await session.ApplyAsync(scene, CancellationToken.None).ConfigureAwait(true); }
            }
            finally { Volatile.Write(ref starting, 0); }
            _log.LogInformation("RGB search from the beginning: {Result}; makers before {Makers}, monitors before {Monitors}, closed {Closed}", result, string.Join(", ", makersBefore), string.Join(", ", monitorsBefore), string.Join(", ", closed));
            if (result == RgbConnect.NotFound) return State(Loc.Get("Rgb_NotFound"));
            if (result == RgbConnect.NoServer) return State(Loc.Get("Rgb_NoServer"));
            if (result == RgbConnect.Died) return State(Loc.Get("Rgb_Died"));
            var cards = RgbSession.VideoCardNames(); probed = false;
            scan = new
            {
                at = DateTime.Now.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture),
                found = client.Devices.Select(d => new { kind = d.Kind.ToString(), name = d.Name, vendor = d.Vendor, leds = d.LedCount }), cards,
                missing = RgbScan.Missing(client.Devices.Select(d => d.Kind.ToString()).Concat(FoundOnly().Select(f => f.Kind)), cards),   // a part found but not drivable is not "not found"
                makersStopped = conflicts.StoppedNow, makersRunning = conflicts.Running(), monitors = conflicts.RunningMonitors(), monitorsClosed = closed,
            };
            return State();
        }));
        Method("rgb.laptopAuto", p => { scene.LaptopAuto = p.TryGetProperty("on", out var v) && v.ValueKind == JsonValueKind.True; Save(); return State(); });
        Method("rgb.release", _ => { scene.Enabled = false; Save(); session.Release(); return State(); });
        MethodAsync("rgb.set", p => Guard(async () =>
        {
            if (!client.Connected) return State(Loc.Get("Rgb_NotConnected"));
            Own();
            int device = p.TryGetProperty("device", out var dv) && dv.TryGetInt32(out var di) ? di : -1;
            int? mode = p.TryGetProperty("mode", out var mv) && mv.TryGetInt32(out var mi) ? mi : null;
            string modeName = Str(p, "modeName");
            int? speed = p.TryGetProperty("speed", out var sv) && sv.TryGetInt32(out var si) ? si : null, bright = p.TryGetProperty("brightness", out var bv) && bv.TryGetInt32(out var bi) ? bi : null;
            string hex = Str(p, "color"); var color = RgbColor.Parse(hex);
            if (hex.Length > 0 && color is null) throw new ArgumentException("color");
            string direction = Str(p, "direction"); if (direction.Length > 0 && !RgbEffects.Directions.Contains(direction)) throw new ArgumentException("direction");
            string palette = Str(p, "palette"); if (palette.Length > 0 && RgbPalettes.Find(palette) is null) throw new ArgumentException("palette");
            var targets = device < 0 ? client.Devices.ToList() : client.Devices.Where(d => d.Index == device).ToList(); var failed = new List<string>(); var skipped = new List<string>(); int native = 0, simulated = 0, still = 0;
            string asked = modeName;
            foreach (var d in targets)
            {
                try
                {
                    // For everything at once the effect is named (its number differs by device); one that has not got it is driven by the app, or left as it is when it cannot be.
                    string name = modeName.Length > 0 ? modeName : mode is { } index && index >= 0 && index < d.Modes.Count ? d.Modes[index].Name : "";
                    if (asked.Length == 0) asked = name;
                    var look = new RgbLook(hex.Length > 0 ? hex : null, name.Length > 0 ? name : null, speed, bright, Off: hex.Length == 0 && name.Length == 0 && palette.Length == 0, Palette: palette.Length > 0 ? palette : null, Direction: direction.Length > 0 ? direction : null);
                    switch (await session.ApplyLookAsync(d.Index, look, CancellationToken.None).ConfigureAwait(true))
                    {
                        case RgbHow.Skipped: skipped.Add(d.Name); continue;
                        case RgbHow.Native: native++; break;
                        case RgbHow.Simulated: simulated++; break;
                        default: still++; break;
                    }
                    if (device >= 0) scene.Devices[RgbScene.DeviceKey(d.Vendor, d.Name, d.Location)] = look;
                }
                catch (NotSupportedException e) { failed.Add(e.Message); }
            }
            if (device < 0 && skipped.Count < targets.Count) { scene.All = new RgbLook(hex.Length > 0 ? hex : null, modeName.Length > 0 ? modeName : null, speed, bright, Off: hex.Length == 0 && modeName.Length == 0 && palette.Length == 0, Palette: palette.Length > 0 ? palette : null, Direction: direction.Length > 0 ? direction : null); scene.Devices.Clear(); }
            scene.Dark = false; Save();
            session.Runner.Start();
            report = new { effect = asked, native, simulated, still, skipped };
            _log.LogInformation("RGB set: device {Device}, mode {Mode}{Name}, colour {Color}, palette {Palette}, direction {Direction}; own effect: {Native}, run by the app: {Simulated}, refused: {Refused}, left as they were: {Skipped}", device, mode, modeName, hex.Length > 0 ? hex : "off", palette, direction, native, simulated, failed.Count, string.Join(", ", skipped));
            await client.RefreshAsync(CancellationToken.None).ConfigureAwait(true);
            return State(failed.Count > 0 ? string.Join(" ", failed) : null);
        }));
        // One LED's colour, the others as they are: the device goes to the mode with a colour for each LED, and the whole set is kept as its look.
        MethodAsync("rgb.led", p => Guard(async () =>
        {
            if (!client.Connected) return State(Loc.Get("Rgb_NotConnected"));
            int device = p.TryGetProperty("device", out var dv) && dv.TryGetInt32(out var di) ? di : -1, led = p.TryGetProperty("led", out var lv) && lv.TryGetInt32(out var li) ? li : -1;
            var color = RgbColor.Parse(Str(p, "color")) ?? throw new ArgumentException("color");
            var d = client.Devices.FirstOrDefault(x => x.Index == device) ?? throw new ArgumentException("device");
            if (led < 0 || led >= d.LedCount) throw new ArgumentException("led");
            var look = new RgbLook(Leds: [.. Enumerable.Range(0, d.LedCount).Select(i => i == led ? color.Hex : i < d.Colors.Count ? d.Colors[i].Hex : "#000000")]);
            try { await session.ApplyLookAsync(d.Index, look, CancellationToken.None).ConfigureAwait(true); }
            catch (NotSupportedException e) { return State(e.Message); }
            scene.Devices[RgbScene.DeviceKey(d.Vendor, d.Name, d.Location)] = look; scene.Dark = false; Save();
            _log.LogInformation("RGB set: device {Device}, LED {Led}, colour {Color}", device, led, color.Hex);
            await client.RefreshAsync(CancellationToken.None).ConfigureAwait(true);
            return State();
        }));
        // What the lights do when the PC sleeps or shuts down; the tray carries it out (it is the one process that is always there).
        MethodAsync("rgb.powerEnd", p => Guard(() => { scene.PowerEnd = RgbScene.NormalPowerEnd(p.TryGetProperty("value", out var v) ? v.GetString() : null); Save(); return Task.FromResult<object?>(State()); }));
        MethodAsync("rgb.dark", p => Guard(async () =>
        {
            if (!client.Connected) return State(Loc.Get("Rgb_NotConnected"));
            Own(); scene.Dark = p.TryGetProperty("on", out var o) && o.ValueKind == JsonValueKind.True; Save();
            await session.ApplyAsync(scene, CancellationToken.None).ConfigureAwait(true);
            return State();
        }));
        MethodAsync("rgb.zone", p => Guard(async () =>
        {
            if (!client.Connected) return State(Loc.Get("Rgb_NotConnected"));
            int device = p.TryGetProperty("device", out var dv) && dv.TryGetInt32(out var di) ? di : -1, zone = p.TryGetProperty("zone", out var zv) && zv.TryGetInt32(out var zi) ? zi : -1;
            int leds = p.TryGetProperty("leds", out var lv) && lv.TryGetInt32(out var li) ? li : -1;
            var d = client.Devices.FirstOrDefault(x => x.Index == device); var z = d?.Zones.FirstOrDefault(x => x.Index == zone);
            if (d is null || z is null) throw new ArgumentException("zone");
            try { await client.ResizeZoneAsync(device, zone, leds, CancellationToken.None).ConfigureAwait(true); }
            catch (Exception e) when (e is NotSupportedException or ArgumentOutOfRangeException) { return State(e.Message); }
            string key = RgbScene.ZoneKey(d.Vendor, d.Name, d.Location, z.Name);
            scene.Zones[key] = leds; if (!(p.TryGetProperty("undo", out var u) && u.ValueKind == JsonValueKind.True)) scene.Counted.Add(key); Save(); _log.LogInformation("RGB zone {Device}/{Zone} set to {Leds} LEDs", d.Name, z.Name, leds);
            await client.RefreshAsync(CancellationToken.None).ConfigureAwait(true);
            if (scene.Enabled) { Own(); await session.ApplyAsync(scene, CancellationToken.None).ConfigureAwait(true); }   // the effects running here were made for the old length
            return State();
        }));
        // Which socket a header is: its own lights go white and every other light of the board goes out. A header that was given no lights gets the default for the
        // time being. "stop" puts the scene back.
        MethodAsync("rgb.identify", p => Guard(async () =>
        {
            if (!client.Connected) return State(Loc.Get("Rgb_NotConnected"));
            if (p.TryGetProperty("stop", out var s) && s.ValueKind == JsonValueKind.True)
            {
                await session.SizeZonesAsync(scene, CancellationToken.None).ConfigureAwait(true);
                Own(); Save(); await session.ApplyAsync(scene, CancellationToken.None).ConfigureAwait(true);
                return State();
            }
            int device = p.TryGetProperty("device", out var dv) && dv.TryGetInt32(out var di) ? di : -1, zone = p.TryGetProperty("zone", out var zv) && zv.TryGetInt32(out var zi) ? zi : -1;
            var d = client.Devices.FirstOrDefault(x => x.Index == device); var z = d?.Zones.FirstOrDefault(x => x.Index == zone);
            if (d is null || z is null || !z.Resizable) throw new ArgumentException("zone");
            await TakeFromTray().ConfigureAwait(true); session.Runner.Remove(device);
            await session.SizeZonesAsync(scene, CancellationToken.None).ConfigureAwait(true);   // a header looked at before gets its own length back
            if (client.Device(device)!.Zones.First(x => x.Index == zone).LedsCount == 0)
                await client.ResizeZoneAsync(device, zone, (int)Math.Min(RgbScene.DefaultLeds, z.LedsMax), CancellationToken.None).ConfigureAwait(true);
            await client.RefreshAsync(CancellationToken.None).ConfigureAwait(true);
            d = client.Devices.First(x => x.Index == device); int at = d.Zones.TakeWhile(x => x.Index != zone).Sum(x => (int)x.LedsCount), n = (int)d.Zones.First(x => x.Index == zone).LedsCount;
            try { await client.SetLedsAsync(device, [.. Enumerable.Range(0, d.LedCount).Select(i => i >= at && i < at + n ? new RgbColor(255, 255, 255) : default)], CancellationToken.None).ConfigureAwait(true); }
            catch (NotSupportedException e) { return State(e.Message); }
            await client.RefreshAsync(CancellationToken.None).ConfigureAwait(true);
            return State();
        }));
        // Finding a header's length: the header is given n LEDs, the first n-1 green and the last one red, and the user says whether the red one is lit at the end of the strip (a strip cannot say how long it is).
        MethodAsync("rgb.probe", p => Guard(async () =>
        {
            if (!client.Connected) return State(Loc.Get("Rgb_NotConnected"));
            int device = p.TryGetProperty("device", out var dv) && dv.TryGetInt32(out var di) ? di : -1, zone = p.TryGetProperty("zone", out var zv) && zv.TryGetInt32(out var zi) ? zi : -1;
            int leds = p.TryGetProperty("leds", out var lv) && lv.TryGetInt32(out var li) ? li : -1;
            var d = client.Devices.FirstOrDefault(x => x.Index == device); var z = d?.Zones.FirstOrDefault(x => x.Index == zone);
            if (d is null || z is null || !z.Resizable || leds < Math.Max(z.LedsMin, 1) || leds > z.LedsMax) throw new ArgumentException("zone");
            await TakeFromTray().ConfigureAwait(true); session.Runner.Remove(device);
            try { await client.ResizeZoneAsync(device, zone, leds, CancellationToken.None).ConfigureAwait(true); }
            catch (Exception e) when (e is NotSupportedException or ArgumentOutOfRangeException) { return State(e.Message); }
            await client.RefreshAsync(CancellationToken.None).ConfigureAwait(true);
            d = client.Devices.First(x => x.Index == device); int at = 0; foreach (var other in d.Zones.OrderBy(x => x.Index)) { if (other.Index == zone) break; at += (int)other.LedsCount; }
            var look = new RgbLook(Leds: [.. Enumerable.Range(0, d.LedCount).Select(i => i < at || i >= at + leds ? "#000000" : i == at + leds - 1 ? "#ff0000" : "#00ff00")]);
            try { await session.ApplyLookAsync(device, look, CancellationToken.None).ConfigureAwait(true); }
            catch (NotSupportedException e) { return State(e.Message); }
            return State();
        }));
    }
}
