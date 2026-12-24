using Mazesta.Core.Rgb;
namespace Mazesta.Hardware.Rgb;

/// <summary>What a drawing of the computer plays for one device: the effect, the colours it runs through, its speed and brightness in percent, and whether it runs backwards.
/// It follows the choices of <see cref="RgbSession.ApplyLookAsync"/>, so the picture shows what was really put on the part.</summary>
public sealed record RgbShown(string Fx, IReadOnlyList<string> Colors, int Speed, int Bright, bool Back)
{
    /// <summary>Null when only the device can say (no look of ours, a colour for each LED, an effect of its own, or one it was not given): its reported colours are shown then.</summary>
    public static RgbShown? Of(RgbDevice d, RgbScene scene)
    {
        if (scene.Dark) return Still("#000000");
        var look = scene.Devices.GetValueOrDefault(RgbScene.DeviceKey(d.Vendor, d.Name, d.Location)) ?? scene.All;
        if (look is null) return null;
        if (look.Off) return Still("#000000");
        var palette = RgbPalettes.Find(look.Palette)?.Colors; var color = RgbColor.Parse(look.Color)?.Hex; bool perLed = d.LedCount > 0 && d.Modes.Any(m => m.PerLed);
        if (look.Mode is not { Length: > 0 } && look.Leds is not null) return null;
        string? fx = look.Mode is { Length: > 0 } m ? RgbEffects.Universal(m) : RgbEffects.Static;
        if (fx is null) return null;
        bool native = fx != RgbEffects.Static && RgbEffects.NativeName(d.Modes.Select(x => x.Name), fx) is not null, several = palette is { Count: > 1 } && perLed;
        if (fx == RgbEffects.Flow && palette is not { Count: > 1 }) fx = RgbEffects.Static;   // one colour has nothing to flow through
        string tint = color ?? palette?.FirstOrDefault() ?? "#ffffff";
        if (fx == RgbEffects.Static && !(several && d.Colors.Count == 1))   // several still colours take turns on a device that is one light
            return color is null && palette is null ? null : several ? new(fx, palette!, 50, 100, RgbEffects.Reverse(look.Direction)) : Still(tint);
        if (!native && !perLed) return null;
        if (fx == RgbEffects.Static) fx = RgbEffects.Flow;
        // breathing and flashing are in the one colour; the others go through the palette
        return new(fx, palette is null || fx is RgbEffects.Breathing or RgbEffects.Flash ? [tint] : palette, look.Speed ?? 50, look.Brightness ?? 100, RgbEffects.Reverse(look.Direction));
    }

    private static RgbShown Still(string hex) => new(RgbEffects.Static, [hex], 50, 100, false);
}
