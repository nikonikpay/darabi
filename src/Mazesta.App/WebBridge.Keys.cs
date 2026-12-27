using System.Runtime.InteropServices;
using Mazesta.Core.Tray;
using Mazesta.Desktop.Localization;
using Mazesta.Desktop.Services;
using Mazesta.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Mazesta.App;

/// <summary>The global shortcuts, changed from the settings and from each tool's own box (see <see cref="ShortcutSettings"/>).</summary>
public sealed partial class WebBridge
{
    private void RegisterKeys()
    {
        object Keys() => new { keys = ShortcutSettings.Read(_config) };
        void Refuse(string? problem)
        {
            if (problem is not null) throw new ArgumentException(problem.Length == 0 ? Loc.Get("Settings_Keys_Bad") : Loc.Format("Keys_Taken", Loc.Get(problem switch
            {
                "quickSearch" => "Keys_QuickSearch", "fileSearch" => "Keys_FileSearch", "wheel" => "Keys_Wheel", "colorPick" => "Keys_ColorPick",
                "overlayToggle" => "Settings_Keys_Toggle", "overlayMove" => "Settings_Keys_Move", "overlayLayout" => "Settings_Keys_Layout", "overlayPreset" => "Settings_Keys_Preset", _ => "Settings_Keys_Menu",
            })));
        }
        // saved first, then the tray (which holds these with the app shut) reads the file again; the overlay's own are registered again here
        void Applied() { _store.Save(_config); SignalTray(FileSearchSignals.Settings); _sp.GetRequiredService<OverlayService>().KeysChanged(); }

        Method("keys.state", _ => Keys());
        Method("keys.set", p =>
        {
            string name = Str(p, "name"), value = Str(p, "value");
            Refuse(ShortcutSettings.Problem(_config, name, value));
            var key = Hotkey.TryParse(value)!; var text = key.ToString();
            // A new combination is asked of Windows once, so one another program holds is refused here rather than doing nothing when pressed. The ones
            // this program may hold itself (the current ones, ruled out above, and the two fixed spares) and the defaults are not asked.
            if (text != ShortcutSettings.Read(_config)[name] && text != ShortcutSettings.Read(new AppConfig())[name]
                && text != ShortcutSettings.Reserved && text != FileSearchSignals.FallbackColorKey && HeldElsewhere(key)) throw new ArgumentException(Loc.Get("Keys_Held"));
            Refuse(ShortcutSettings.Set(_config, name, value)); Applied();
            return Keys();
        });
        Method("keys.reset", p =>
        {
            Refuse(ShortcutSettings.Reset(_config, [.. p.GetProperty("names").EnumerateArray().Select(n => n.GetString() ?? "")])); Applied();
            return Keys();
        });
    }

    private static bool HeldElsewhere(Hotkey key)
    {
        const int probe = 0x4D7F;
        if (!RegisterHotKey(0, probe, key.Modifiers, key.VirtualKey)) return true;
        UnregisterHotKey(0, probe);
        return false;
    }

    [DllImport("user32.dll")] private static extern bool RegisterHotKey(nint window, int id, int modifiers, int vk);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(nint window, int id);
}
