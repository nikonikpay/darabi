using System.Text.Json;
using Mazesta.Core.Hardware; using Mazesta.Hardware.Wmi;
using Microsoft.Extensions.DependencyInjection;
namespace Mazesta.App;

public sealed partial class WebBridge
{
    // Image holds older webcams on their maker's own driver (and scanners, which only make the rule call less virtual, never hide a camera).
    /// <summary>For the hands-on webcam check: how many cameras the computer really has, and which of the browser's camera names are software ones.</summary>
    private void RegisterCamera()
    {
        var wmi = _sp.GetRequiredService<IWmiQuery>();
        MethodAsync("camera.read", async p =>
        {
            var labels = p.ValueKind == JsonValueKind.Object && p.TryGetProperty("labels", out var l) && l.ValueKind == JsonValueKind.Array ? l.EnumerateArray().Select(x => x.GetString() ?? "").Where(x => x.Length > 0).ToList() : [];
            var devices = await Task.Run(() => wmi.Query(@"root\cimv2", "SELECT DeviceID,Name FROM Win32_PnPEntity WHERE PNPClass='Camera' OR PNPClass='Image'")
                .Select(r => new CameraKind.Device(r["Name"] as string ?? "", r["DeviceID"] as string ?? "")).ToList()).ConfigureAwait(true);
            return new { real = devices.Count(d => CameraKind.IsHardware(d.Id)), names = devices.Where(d => CameraKind.IsHardware(d.Id)).Select(d => d.Name), virt = labels.Where(l => CameraKind.IsVirtual(l, devices)) };
        });
    }
}
