using System.Runtime.InteropServices;
namespace Mazesta.Persistence;

/// <summary>A screen's lasting name. Windows' <c>\\.\DISPLAY2</c> is renumbered by a replug or a driver update; the monitor's device path stays.</summary>
public static class MonitorIds
{
    public static string Of(string deviceName)
    {
        var d = new DisplayDevice { Size = Marshal.SizeOf<DisplayDevice>() };
        return EnumDisplayDevices(deviceName, 0, ref d, 1 /* EDD_GET_DEVICE_INTERFACE_NAME */) && !string.IsNullOrEmpty(d.Id) ? d.Id : deviceName;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DisplayDevice
    {
        public int Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
        public int Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Key;
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool EnumDisplayDevices(string device, uint index, ref DisplayDevice data, uint flags);
}
