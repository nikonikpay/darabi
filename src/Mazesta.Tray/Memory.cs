using System.Runtime;
using System.Runtime.InteropServices;
namespace Mazesta.Tray;

/// <summary>What a check touched (the drives' report, WMI, the sensors when the tray had to open them itself) would stay resident for the next ten minutes; it is handed back so the idle footprint is the icon's, not the poll's.</summary>
internal static class Memory
{
    [DllImport("kernel32.dll")] private static extern bool SetProcessWorkingSetSize(IntPtr process, IntPtr min, IntPtr max);

    public static void Release()
    {
        GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true); GC.WaitForPendingFinalizers(); GC.Collect();
        SetProcessWorkingSetSize(System.Diagnostics.Process.GetCurrentProcess().Handle, -1, -1);
    }
}
