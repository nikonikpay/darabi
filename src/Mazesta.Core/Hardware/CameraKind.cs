using System.Text.RegularExpressions;
namespace Mazesta.Core.Hardware;

/// <summary>
/// Whether a camera the browser lists is a program pretending to be one. A DirectShow virtual camera (Intel's, a streaming program's) has no
/// device behind it, so Windows' device tree does not hold it; the browser still opens it and shows its own picture, which says nothing about
/// the computer's webcam.
/// </summary>
public static partial class CameraKind
{
    /// <summary>A camera Windows' device tree holds: its name and device instance id.</summary>
    public sealed record Device(string Name, string Id);

    /// <summary>Windows 11's software cameras do appear in the tree, under the software-device enumerators.</summary>
    public static bool IsHardware(string id) => !id.StartsWith(@"SWD\", StringComparison.OrdinalIgnoreCase) && !id.StartsWith(@"ROOT\", StringComparison.OrdinalIgnoreCase);

    public static bool IsVirtual(string label, IReadOnlyList<Device> devices)
    {
        var real = devices.Where(d => IsHardware(d.Id)).ToList();
        if (real.Count == 0) return true;
        var usb = UsbIds().Match(label);   // Chromium ends a USB camera's label with (vid:pid)
        if (usb.Success && real.Any(d => d.Id.Contains($"VID_{usb.Groups[1].Value}&PID_{usb.Groups[2].Value}", StringComparison.OrdinalIgnoreCase))) return false;
        string name = usb.Success ? label[..usb.Index].Trim() : label.Trim();
        if (name.Length > 0 && real.Any(d => d.Name.Contains(name, StringComparison.OrdinalIgnoreCase) || name.Contains(d.Name, StringComparison.OrdinalIgnoreCase))) return false;
        // A real camera is there but this name is not it: called virtual only when it says so itself, so no real camera is ever hidden on a guess.
        return label.Contains("virtual", StringComparison.OrdinalIgnoreCase);
    }

    [GeneratedRegex(@"\(([0-9a-fA-F]{4}):([0-9a-fA-F]{4})\)\s*$")] private static partial Regex UsbIds();
}
