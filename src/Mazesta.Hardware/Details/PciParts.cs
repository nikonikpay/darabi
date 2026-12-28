using System.Runtime.InteropServices;
namespace Mazesta.Hardware.Details;

/// <summary>A PCI device in the device tree: <see cref="Address"/> is its device and function on its bus, <see cref="Disk"/> the drive's name when it is an NVMe controller.</summary>
public sealed record PciNode(string Name, uint Address, bool Bridge, IReadOnlyList<PciNode> Children, string? Disk = null);

/// <summary>
/// Names the parts at a PCI address, for an error record that only gives the address: the device itself, or, when the address is a port, what is
/// plugged in behind it. No part is returned when nothing present matches the address and the ids, so a name is never guessed.
/// </summary>
public static class PciParts
{
    private static readonly Guid DeviceKeys = new("A45C254E-DF1C-4EFD-8020-67D146A850E0");
    private const uint Desc = 2, CompatibleIds = 4, FriendlyName = 14, BusNumber = 23, Address = 30;
    private const uint Enumerator = 0x1, Present = 0x100;

    public static IReadOnlyList<string> At(int segment, int bus, int device, int function, int vendor, int deviceId)
    {
        if (segment != 0) return [];   // not met on any machine checked, and how Windows numbers its buses then is not verified
        if (CM_Get_Device_ID_List_SizeW(out uint len, "PCI", Enumerator | Present) != 0 || len == 0) return [];
        var buffer = new char[len];
        if (CM_Get_Device_ID_ListW("PCI", buffer, len, Enumerator | Present) != 0) return [];
        string ids = $"VEN_{vendor:X4}&DEV_{deviceId:X4}";
        foreach (var id in new string(buffer).Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!id.Contains(ids, StringComparison.OrdinalIgnoreCase) || CM_Locate_DevNodeW(out uint dev, id, 0) != 0) continue;
            if (Uint(dev, BusNumber) == bus && Uint(dev, Address) == (uint)((device << 16) | function)) return Parts(Read(dev, 0));
        }
        return [];
    }

    /// <summary>A device is itself; a port is what is behind it, through any switch, one name per physical device (a graphics card's sound function is the card).</summary>
    public static IReadOnlyList<string> Parts(PciNode node)
    {
        if (!node.Bridge) return [node.Disk ?? node.Name];
        return [.. node.Children.GroupBy(c => c.Address >> 16).SelectMany(g => Parts(g.OrderBy(c => c.Address).First())).Distinct()];
    }

    private static PciNode Read(uint dev, int depth)
    {
        var compatible = Text(dev, DeviceKeys, CompatibleIds) ?? "";
        bool bridge = compatible.Contains(@"PCI\CC_0604", StringComparison.OrdinalIgnoreCase), nvme = compatible.Contains(@"PCI\CC_010802", StringComparison.OrdinalIgnoreCase);
        var children = new List<PciNode>(); string? disk = null;
        for (int found = CM_Get_Child(out uint child, dev, 0); found == 0 && depth < 8; found = CM_Get_Sibling(out child, child, 0))
        {
            var id = IdOf(child) ?? "";
            if (bridge && id.StartsWith(@"PCI\", StringComparison.OrdinalIgnoreCase)) children.Add(Read(child, depth + 1));
            else if (nvme && id.StartsWith(@"SCSI\DISK", StringComparison.OrdinalIgnoreCase)) disk = Text(child, DeviceKeys, FriendlyName);
        }
        // the description, not the friendly name: Windows numbers the latter ("... #6")
        return new(Text(dev, DeviceKeys, Desc) ?? IdOf(dev) ?? "PCI", Uint(dev, Address) ?? 0, bridge, children, disk);
    }

    private static uint? Uint(uint dev, uint pid)
    {
        var key = new DevPropKey { Fmtid = DeviceKeys, Pid = pid }; var buffer = new byte[4]; uint size = 4;
        return CM_Get_DevNode_PropertyW(dev, ref key, out _, buffer, ref size, 0) == 0 && size == 4 ? BitConverter.ToUInt32(buffer) : null;
    }

    /// <summary>A string property; a list of strings comes back with its parts joined by new lines.</summary>
    private static string? Text(uint dev, Guid set, uint pid)
    {
        var key = new DevPropKey { Fmtid = set, Pid = pid }; uint size = 0;
        CM_Get_DevNode_PropertyW(dev, ref key, out _, null, ref size, 0);   // CR_BUFFER_SMALL, with the size
        if (size == 0) return null;
        var buffer = new byte[size];
        if (CM_Get_DevNode_PropertyW(dev, ref key, out _, buffer, ref size, 0) != 0) return null;
        var s = System.Text.Encoding.Unicode.GetString(buffer, 0, (int)size).TrimEnd('\0').Replace('\0', '\n');
        return s.Length > 0 ? s : null;
    }

    private static string? IdOf(uint dev)
    {
        var id = new char[512];
        return CM_Get_Device_IDW(dev, id, id.Length, 0) == 0 ? new string(id).TrimEnd('\0') : null;
    }

    [StructLayout(LayoutKind.Sequential)] private struct DevPropKey { public Guid Fmtid; public uint Pid; }
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] private static extern int CM_Get_Device_ID_List_SizeW(out uint len, string filter, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] private static extern int CM_Get_Device_ID_ListW(string filter, [Out] char[] buffer, uint len, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] private static extern int CM_Locate_DevNodeW(out uint devInst, string deviceId, int flags);
    [DllImport("cfgmgr32.dll")] private static extern int CM_Get_DevNode_PropertyW(uint devInst, ref DevPropKey key, out uint type, byte[]? buffer, ref uint size, int flags);
    [DllImport("cfgmgr32.dll")] private static extern int CM_Get_Child(out uint child, uint devInst, int flags);
    [DllImport("cfgmgr32.dll")] private static extern int CM_Get_Sibling(out uint sibling, uint devInst, int flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] private static extern int CM_Get_Device_IDW(uint devInst, char[] buffer, int length, int flags);
}
