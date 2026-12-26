using Mazesta.Core.Hardware; using Mazesta.Core.Overlay; using Mazesta.Desktop.Localization; using Mazesta.Desktop.Services; using Mazesta.Monitoring;
using Microsoft.Extensions.DependencyInjection;
namespace Mazesta.App;

public sealed partial class WebBridge
{
    /// <summary>
    /// The overlay page: what the overlay can show on this machine (the catalog, each item with the sensors it reads here, so the page can show a
    /// live preview from the same snapshots), what it shows now, the presets, and its look. Changes are applied to the overlay at once and saved.
    /// </summary>
    private void RegisterOverlay()
    {
        var overlay = _sp.GetRequiredService<OverlayService>(); var engine = _sp.GetRequiredService<PollingEngine>();
        bool Include(HardwareNode n) => n.Kind != HardwareKind.Network || (!NetworkAdapterFilter.IsVirtualBinding(n.Name) && !n.Name.StartsWith("vEthernet", StringComparison.OrdinalIgnoreCase));
        object State()
        {
            var chosen = overlay.ShownItems; bool lookFixed = overlay.FixedLook;
            return new
            {
                visible = overlay.IsVisible, corner = _config.OverlayCorner, corners = OverlayService.Corners.Select(c => new { value = c, label = Loc.Get("Overlay_Corner_" + c) }),
                opacity = _config.OverlayOpacity, scale = _config.OverlayScale, preset = _config.OverlayPreset, hotkey = overlay.HotkeyText, moveHotkey = overlay.MoveHotkeyText, keys = new { toggle = overlay.Keys.Toggle, move = overlay.Keys.Move, layout = overlay.Keys.Layout, preset = overlay.Keys.Preset, menu = overlay.Keys.Menu }, editing = overlay.Editing, layout = _config.OverlayLayout, lookFixed, lookCharts = overlay.LookCharts, themed = Desktop.ViewModels.OverlayViewModel.Themes.Contains(overlay.Look) || overlay.Across != Desktop.ViewModels.OverlayViewModel.OwnAcross(overlay.Look), looks = Desktop.ViewModels.OverlayViewModel.Layouts.Select(l => new { value = l, label = Loc.Get("Overlay_Look_" + l) }), bare = _config.OverlayBare, across = overlay.Across, rows = overlay.InRows, english = overlay.Language != "fa",
                refresh = _config.OverlayRefresh, refreshMin = MonitoringOptions.MinOverlaySeconds, refreshMax = MonitoringOptions.MaxOverlaySeconds,
                userPresets = (_config.OverlayUserPresets ?? []).OrderBy(p => p.Key).Select(p => new { id = "user:" + p.Key, name = p.Key, count = p.Value.Count }),
                frameProblem = overlay.FrameSource?.Problem, pingTarget = overlay.PingSource?.Target,
                presets = OverlayCatalog.Presets.Select(p => new { id = p.Key, count = p.Value.Count }),
                order = lookFixed ? [] : chosen.Select(c => c.Id),
                items = (lookFixed ? OverlayCatalog.All.Where(i => Desktop.ViewModels.OverlayViewModel.ThemePool(_config.OverlayLayout).Contains(i.Id)) : OverlayCatalog.All.Concat(OverlayCatalog.ForDrives(engine.Hardware)).Concat(OverlayCatalog.ForSensors(engine.Hardware))).Select(i =>
                {
                    var sensors = OverlayCatalog.Resolve(i, engine.Hardware, Include);
                    var choice = chosen.FirstOrDefault(c => c.Id == i.Id);
                    // With two graphics devices (a Ryzen's Radeon iGPU and the card) both list "GPU Core": say which device each sensor is on.
                    string? owner = i.SensorId is not null && i.Part == OverlayPart.Gpu && engine.Hardware.Count(n => n.Kind == HardwareKind.Gpu && n.ParentId is null) > 1
                        ? engine.Hardware.FirstOrDefault(n => n.Sensors.Any(s => s.Id.Value == i.SensorId))?.Name : null;
                    return new
                    {
                        id = i.Id, part = i.Part.ToString(), label = i.SensorId is null ? Loc.Get(i.LabelKey) : (sensors.FirstOrDefault()?.Name ?? i.SensorId) + (owner is null ? "" : " · " + owner), labelEn = i.SensorId is null ? Loc.GetEnglish(i.LabelKey) : (sensors.FirstOrDefault()?.Name ?? i.SensorId) + (owner is null ? "" : " · " + owner), sensor = i.SensorId is not null, frame = i.IsMeasured && !i.IsStatic, fixedText = i.IsStatic ? overlay.StaticText(i.Id) : null, available = i.IsMeasured || sensors.Count > 0,
                        on = choice is not null, chart = choice?.Chart ?? false, style = choice?.Style, wide = choice?.Wide ?? false, canWide = !lookFixed && Desktop.ViewModels.OverlayViewModel.HasWide(_config.OverlayLayout, i.Part), aggregate = i.Of is not null ? "Share" : i.Aggregate.ToString(), max = i.FixedMax, sensors = sensors.Select(s => s.Id.Value),
                        device = i.Device, deviceName = i.Device is null ? null : engine.Hardware.FirstOrDefault(n => n.Id.Value == i.Device)?.Name,
                    };
                }),
            };
        }
        void Save() { _store.Save(_config); PushSoon("overlayState", State); }
        overlay.Saved += Save; _cleanup.Add(() => overlay.Saved -= Save);
        void OnPlaced() => PushSoon("overlayState", State);
        overlay.PlaceChanged += OnPlaced; _cleanup.Add(() => overlay.PlaceChanged -= OnPlaced);

        Method("overlay.state", _ => State());
        Method("overlay.set", p =>
        {
            switch (Str(p, "field"))
            {
                case "visible": overlay.SetVisible(Bool(p, "value")); break;
                case "corner": overlay.SetCorner(Str(p, "value")); break;
                case "opacity": overlay.SetAppearance(Num(p, "value") ?? _config.OverlayOpacity, _config.OverlayScale); break;
                case "scale": overlay.SetAppearance(_config.OverlayOpacity, Num(p, "value") ?? _config.OverlayScale); break;
                case "bare": overlay.SetBare(Bool(p, "value")); break;
                case "across": overlay.SetAcross((int)(Num(p, "value") ?? 1)); break;
                case "english": overlay.SetEnglish(Bool(p, "value")); break;
                case "layout": overlay.SetLayout(Str(p, "value")); break;
                case "refresh": overlay.SetRefresh(Num(p, "value") ?? 0); break;
                // A shortcut chosen on the settings page: refused when it is not usable or another one already has it; the tray (which holds the same keys when the app is shut) restarts to pick it up.
                case "key.toggle" or "key.move" or "key.layout" or "key.preset" or "key.menu":
                    if (!overlay.SetKey(Str(p, "field")[4..], Str(p, "value"))) throw new ArgumentException(Loc.Get("Settings_Keys_Bad"));
                    var tray = _sp.GetRequiredService<ITrayController>(); _ = Task.Run(() => { if (tray.Query().Running) tray.Restart(); });
                    break;
                // The address the ping goes to: an IPv4 address or a name. The echoes restart towards it when the overlay is next shown.
                case "pingTarget":
                    {
                        string target = Str(p, "value").Trim();
                        if (target.Length > 0 && Uri.CheckHostName(target) is not (UriHostNameType.IPv4 or UriHostNameType.Dns)) throw new ArgumentException(Loc.Get("Overlay_PingTarget_Bad"));
                        _config.OverlayPingTarget = target.Length > 0 ? target : PingMonitor.DefaultTarget;
                        if (overlay.IsVisible) { overlay.SetVisible(false); overlay.SetVisible(true); }
                        break;
                    }
                default: throw new ArgumentException("unknown field");
            }
            Save(); return null;
        });
        // One item on or off, or its chart (and how a designed look draws it): the preset becomes "custom".
        Method("overlay.item", p =>
        {
            string? style = p.TryGetProperty("style", out var v) && v.ValueKind == System.Text.Json.JsonValueKind.String ? v.GetString() : null;
            overlay.SetItem(Str(p, "id"), Bool(p, "on"), Bool(p, "chart"), style, p.TryGetProperty("wide", out var w) ? w.ValueKind == System.Text.Json.JsonValueKind.True : null);
            Save(); return null;
        });
        // The order the technician dragged the shown items into (blocks follow their first item). Ids not shown now are ignored; shown ones
        // missing from the list keep their place after the listed ones. Reordering keeps the preset: it is the same set.
        Method("overlay.order", p =>
        {
            var ids = p.TryGetProperty("ids", out var a) && a.ValueKind == System.Text.Json.JsonValueKind.Array ? a.EnumerateArray().Select(e => e.GetString() ?? "").ToList() : [];
            if (overlay.FixedLook) return null;   // a look with places of its own has no order to set
            var current = overlay.Items;
            var ordered = ids.Select(id => current.FirstOrDefault(c => c.Id == id)).OfType<OverlayChoice>().Distinct().ToList();
            ordered.AddRange(current.Where(c => !ordered.Contains(c)));
            overlay.Configure(ordered, _config.OverlayPreset);
            Save(); return null;
        });
        Method("overlay.preset", p =>
        {
            string id = Str(p, "id");
            if (!(id.StartsWith("user:", StringComparison.Ordinal) ? _config.OverlayUserPresets?.ContainsKey(id[5..]) == true : OverlayCatalog.Presets.ContainsKey(id))) throw new ArgumentException("unknown preset");
            overlay.UsePreset(id);
            Save(); return null;
        });
        // The items shown now, kept under a name of the user's own; and taken away again.
        Method("overlay.preset.save", p => { if (!overlay.SavePreset(Str(p, "name"))) throw new ArgumentException(Loc.Get("Web_Overlay_Preset_NameBad")); Save(); return null; });
        Method("overlay.preset.delete", p => { overlay.DeletePreset(Str(p, "name")); Save(); return null; });

        bool watching = false;   // the overlay page is open
        // The frame rate the overlay measured at its last update, for the page's preview (sensor items the page reads from the snapshots itself).
        void OnUpdated(Desktop.ViewModels.OverlayViewModel vm)
        {
            if (watching && vm.AsPicture) PushImage(vm);
            if (!vm.NeedsFrames && !vm.NeedsPing) return;
            var f = vm.Frames; var link = vm.Ping;
            Push("overlayFrames", new { fps = f?.Fps, low1 = f?.Low1Fps, low01 = f?.Low01Fps, appfps = f?.AppFps, fgx = f?.Multiplier, frametime = f?.FrameTimeMs, appft = f?.AppFrameTimeMs, inputlag = f?.InputLagMs, res = f?.OutputResolution, upscaler = f?.Upscaler, fgtech = f?.FrameGenTech, app = f?.App, avg = vm.SessionAverage, min = vm.SessionMin, max = vm.SessionMax,
                ping = link?.PingMs, loss = link?.LossPercent, jitter = link?.JitterMs });
        }
        overlay.Updated += OnUpdated; _cleanup.Add(() => overlay.Updated -= OnUpdated);

        // A designed look is drawn only by the overlay's own painter, so the page's preview is that picture - made only while that page is open,
        // never on each reading behind a game.
        // While the overlay is off nothing feeds that picture, so the page has a view model of its own, let go with the page or once the overlay is on.
        Desktop.ViewModels.OverlayViewModel? idle = null;
        void Idle()
        {
            idle?.Dispose(); idle = null;
            if (!watching || overlay.IsVisible) return;
            var vm = overlay.CreatePreview();
            if (!vm.AsPicture) { vm.Dispose(); return; }
            int listed = engine.Hardware.Count;
            vm.Updated += () => { if (vm != idle) return; if (engine.Hardware.Count != listed) Idle(); else PushImage(vm); };
            idle = vm; vm.SetActive(true); PushImage(vm);
        }
        _cleanup.Add(() => { watching = false; Idle(); });
        Method("overlay.preview", p => { watching = Bool(p, "on"); Idle(); return null; });
        // The page says which theme it is in (when it opens and when that changes): the overlay's default look follows it.
        Method("theme.set", p => { if (overlay.SetAppLight(Bool(p, "light"))) { Save(); Idle(); } return null; });
        void PushImage(Desktop.ViewModels.OverlayViewModel vm)
        {
            using var bmp = Desktop.Views.OverlayRenderer.Render(vm, false, 2);
            using var png = new MemoryStream(); bmp.Save(png, System.Drawing.Imaging.ImageFormat.Png);
            Push("overlayImage", new { src = "data:image/png;base64," + Convert.ToBase64String(png.ToArray()), width = bmp.Width / 2 });
        }
        void OnVisible(bool _) { Idle(); PushSoon("overlayState", State); }
        overlay.VisibilityChanged += OnVisible; _cleanup.Add(() => overlay.VisibilityChanged -= OnVisible);
    }

    private static double? Num(System.Text.Json.JsonElement p, string name)
        => p.ValueKind == System.Text.Json.JsonValueKind.Object && p.TryGetProperty(name, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.Number ? v.GetDouble() : null;
}
