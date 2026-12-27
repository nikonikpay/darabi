using System.Runtime.InteropServices;
namespace Mazesta.Hardware.Cooler;

/// <summary>The paths under which Windows opens the devices plugged in now.</summary>
internal static class UsbPaths
{
    public static readonly Guid Hid = new("4d1e55b2-f16f-11cf-88cb-001111000030");

    /// <summary>The first path of this class of interface that <paramref name="match"/> takes, or null.</summary>
    public static string? Find(Guid kind, Func<string, bool> match)
    {
        nint set = SetupDiGetClassDevsW(ref kind, 0, 0, 0x12 /* present, device interfaces */);
        if (set == -1) return null;
        nint detail = Marshal.AllocHGlobal(2048);
        try
        {
            for (uint i = 0; ; i++)
            {
                var data = new InterfaceData { Size = Marshal.SizeOf<InterfaceData>() };
                if (!SetupDiEnumDeviceInterfaces(set, 0, ref kind, i, ref data)) return null;
                Marshal.WriteInt32(detail, nint.Size == 8 ? 8 : 6);
                if (!SetupDiGetDeviceInterfaceDetailW(set, ref data, detail, 2048, out _, 0)) continue;
                if (Marshal.PtrToStringUni(detail + 4) is { } path && match(path)) return path;
            }
        }
        finally { Marshal.FreeHGlobal(detail); SetupDiDestroyDeviceInfoList(set); }
    }

    [StructLayout(LayoutKind.Sequential)] private struct InterfaceData { public int Size; public Guid Class; public int Flags; public nint Reserved; }
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern nint SetupDiGetClassDevsW(ref Guid classGuid, nint enumerator, nint window, uint flags);
    [DllImport("setupapi.dll", SetLastError = true)] private static extern bool SetupDiEnumDeviceInterfaces(nint set, nint device, ref Guid classGuid, uint index, ref InterfaceData data);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool SetupDiGetDeviceInterfaceDetailW(nint set, ref InterfaceData data, nint detail, int size, out int needed, nint info);
    [DllImport("setupapi.dll")] private static extern bool SetupDiDestroyDeviceInfoList(nint set);
}
