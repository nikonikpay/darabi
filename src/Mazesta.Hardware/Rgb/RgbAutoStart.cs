using System.Management; using Mazesta.Core.Rgb; using Mazesta.Hardware.Lhm; using Mazesta.Hardware.Wmi;
namespace Mazesta.Hardware.Rgb;

/// <summary>Whether this machine is a laptop, for <see cref="RgbScene.MayStartByItself"/>: the chassis type Windows reports, else whether there is a battery.</summary>
public static class RgbAutoStart
{
    private static readonly Lazy<bool> Laptop = new(() =>
    {
        try
        {
            using var search = new ManagementObjectSearcher("SELECT ChassisTypes FROM Win32_SystemEnclosure");
            using var found = search.Get();
            foreach (ManagementBaseObject o in found)
                using (o)
                    if (o["ChassisTypes"] is System.Collections.IEnumerable types && types.Cast<object>().Select(Convert.ToInt32).ToList() is { Count: > 0 } codes && codes.Any(c => c is not (1 or 2)))   // 1 other, 2 unknown
                        return codes.Any(WmiInventoryParser.PortableChassis.Contains);
        }
        catch (Exception e) when (e is ManagementException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException) { }
        return PowerSource.HasBattery.Value;
    });

    /// <summary>Whether the app or the tray may start the lights' server without the user pressing anything.</summary>
    public static bool Allowed(RgbScene scene) => scene.MayStartByItself(Laptop.Value);
    public static bool IsLaptop => Laptop.Value;

    private static readonly Lazy<string?> Maker = new(() => Mazesta.Core.Inventory.MakerBrand.Of(LampArrayKeyboard.Machine().Maker));
    /// <summary>The name on this laptop's lid, null when its BIOS names no maker.</summary>
    public static string? LaptopBrand => Maker.Value;
}
