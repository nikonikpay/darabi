using Mazesta.Core.Hardware; using Xunit;
namespace Mazesta.Core.Tests;

public class CameraKindTests
{
    private static readonly CameraKind.Device Usb = new("HD Webcam", @"USB\VID_046D&PID_0825&MI_00\7&1");
    [Fact] public void With_no_camera_device_every_listed_camera_is_software() => Assert.True(CameraKind.IsVirtual("Intel Virtual Camera", []));
    [Fact] public void A_software_device_is_not_a_camera() => Assert.True(CameraKind.IsVirtual("Windows Virtual Camera", [new("Windows Virtual Camera", @"SWD\VCAMDEVAPI\1")]));
    [Fact] public void A_usb_camera_is_matched_by_its_ids() => Assert.False(CameraKind.IsVirtual("Logi something (046d:0825)", [Usb]));
    [Fact] public void A_camera_is_matched_by_name() => Assert.False(CameraKind.IsVirtual("HD Webcam", [Usb]));
    [Fact] public void Beside_a_real_one_only_a_self_declared_virtual_is_virtual()
    {
        Assert.True(CameraKind.IsVirtual("OBS Virtual Camera", [Usb]));
        Assert.False(CameraKind.IsVirtual("Some Other Name", [Usb]));
    }
}
