using System.IO; using System.Text.Json; using System.Windows.Forms;
using Mazesta.Core.Wallpaper; using Mazesta.Desktop.Localization; using Mazesta.Persistence;
using Microsoft.Extensions.Logging;
namespace Mazesta.App;

public sealed partial class WebBridge
{
    private readonly Dictionary<string, string?> _wallpaperThumbs = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The live wallpaper page. A file only ever enters the library through Windows' own dialog; the page can choose among those, never name a path of its own.</summary>
    private void RegisterWallpaper()
    {
        WallpaperSettings Load() => WallpaperStore.Load(_paths);
        object State(string? error = null, bool thumbs = true)
        {
            var s = Load(); bool running = WallpaperControl.Running(); var live = running ? WallpaperStore.State(_paths) : null;
            return new
            {
                settings = s, running, conflict = live?.Conflict, error, screens = live?.Screens ?? [],
                monitors = Screen.AllScreens.Select(m => new { id = MonitorIds.Of(m.DeviceName), m.Bounds.X, m.Bounds.Y, m.Bounds.Width, m.Bounds.Height, primary = m.Primary }),
                library = s.Library.Select(p => new { path = p, name = Path.GetFileName(p), kind = WallpaperSettings.KindOf(p).ToString().ToLowerInvariant(), exists = File.Exists(p), thumb = thumbs ? Thumb(p) : null }),
            };
        }
        string? Thumb(string path)
        {
            if (!_wallpaperThumbs.TryGetValue(path, out var t)) _wallpaperThumbs[path] = t = WallpaperControl.Thumbnail(path);
            return t;
        }
        object Change(Action<WallpaperSettings> change)
        {
            if (_paths.Flash) return State(Loc.Get("Wp_Flash"));
            var s = Load(); change(s);
            try { WallpaperStore.Save(_paths, s); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return State(e.Message); }
            return State(WallpaperControl.Apply(_paths, s, _log));
        }

        Method("wallpaper.state", p => State(null, !Bool(p, "noThumbs")));
        Method("wallpaper.add", _ =>
        {
            const string media = "*.mp4;*.m4v;*.mov;*.wmv;*.avi;*.mkv;*.webm;*.gif;*.jpg;*.jpeg;*.png;*.bmp;*.tif;*.tiff";
            using var f = new OpenFileDialog { Title = Loc.Get("Wp_Add"), CheckFileExists = true, Multiselect = true, Filter = Loc.Get("Wp_Filter") + "|" + media };
            if (f.ShowDialog(Desktop.Composition.UiDispatcher.Owner) != DialogResult.OK) return State();
            return Change(s => { s.Library.AddRange(f.FileNames); if (s.Source.Length == 0) s.Source = f.FileNames[0]; });
        });
        Method("wallpaper.remove", p =>
        {
            string path = Str(p, "path");
            return Change(s =>
            {
                s.Library.RemoveAll(x => x.Equals(path, StringComparison.OrdinalIgnoreCase));
                if (s.Source.Equals(path, StringComparison.OrdinalIgnoreCase)) s.Source = s.Library.FirstOrDefault() ?? "";
                foreach (var m in s.PerMonitor.Where(m => m.Value.Equals(path, StringComparison.OrdinalIgnoreCase)).Select(m => m.Key).ToList()) s.PerMonitor.Remove(m);
            });
        });
        // A file for all screens, or for one ("monitor", the per-screen mode). Only a library file is taken.
        Method("wallpaper.use", p =>
        {
            string path = Str(p, "path"), monitor = Str(p, "monitor");
            return Change(s =>
            {
                if (path.Length > 0 && !s.Library.Contains(path, StringComparer.OrdinalIgnoreCase)) return;
                if (monitor.Length > 0) s.PerMonitor[monitor] = path; else s.Source = path;
                s.Picks = unchecked(s.Picks + 1);
                if (path.Length > 0) s.Enabled = true;
            });
        });
        // The next file of the library, now. The wallpaper's process counts the changes, so it is only told.
        Method("wallpaper.next", _ => { WallpaperControl.Next(); return State(null, false); });
        // How the picture is shown is set for one screen when "monitor" names it (the per-screen mode), else for all.
        Method("wallpaper.set", p => Change(s =>
        {
            string monitor = s.Mode == "each" ? Str(p, "monitor") : ""; var look = s.LookFor(monitor);
            foreach (var v in p.ValueKind == JsonValueKind.Object ? p.EnumerateObject() : default)
            {
                bool on = v.Value.ValueKind == JsonValueKind.True; int n = v.Value.ValueKind == JsonValueKind.Number && v.Value.TryGetInt32(out int i) ? i : 0; string text = v.Value.ValueKind == JsonValueKind.String ? v.Value.GetString()! : "";
                switch (v.Name)
                {
                    case "enabled": s.Enabled = on; break;
                    case "paused": s.Paused = on; break;
                    case "pauseOnMaximized": s.PauseOnMaximized = on; break;
                    case "pauseOnBattery": s.PauseOnBattery = on; break;
                    case "mode": s.Mode = text; break;
                    case "fit": look = look with { Fit = text }; break;
                    case "align": look = look with { Align = text }; break;
                    case "brightness": look = look with { Brightness = n }; break;
                    case "volume": s.Volume = n; break;
                    case "speedPercent": look = look with { SpeedPercent = n }; break;
                    case "soundMonitor": s.SoundMonitor = text; break;
                    case "shuffle": s.Shuffle = on; break;
                    case "rotateMinutes": s.RotateMinutes = n; break;
                }
            }
            if (look != s.LookFor(monitor)) s.SetLook(monitor, look);
            // Turning "each" on starts every screen with what all of them showed.
            if (s.Mode == "each") foreach (var m in Screen.AllScreens) s.PerMonitor.TryAdd(MonitorIds.Of(m.DeviceName), s.Source);
        }));
    }
}
