using System.Runtime.InteropServices;
namespace Mazesta.Diagnostics;

/// <summary>
/// Tells Windows not to save power on this program while it loads or measures the machine. A program whose window is minimised or covered is otherwise
/// moved to the efficient quality of service: on a hybrid Intel processor its threads go to the E cores, on any processor to lower clocks, and a
/// benchmark or a stress test then says little about the part. Only while a load runs: at rest the choice is Windows' again, so the resting copy stays cheap.
/// A child process has its own state and must ask for itself. A Windows without the call (before 10 1709) runs as before.
/// </summary>
public sealed class FullSpeed : IDisposable
{
    private const int PowerThrottling = 4; private const uint ExecutionSpeed = 1;

    public FullSpeed() => Set(ExecutionSpeed);
    public void Dispose() => Set(0);

    // The mask says which policies the program decides itself; the state, always 0 here, that they are off.
    private static void Set(uint control)
    {
        var state = new ThrottlingState { Version = 1, ControlMask = control };
        SetProcessInformation(GetCurrentProcess(), PowerThrottling, ref state, Marshal.SizeOf<ThrottlingState>());
    }

    /// <summary>Whether Windows has it that this process is never slowed to save power; null when it does not say.</summary>
    internal static bool? IsOn()
    {
        var state = new ThrottlingState { Version = 1 };
        return GetProcessInformation(GetCurrentProcess(), PowerThrottling, ref state, Marshal.SizeOf<ThrottlingState>()) ? (state.ControlMask & ExecutionSpeed) != 0 && (state.StateMask & ExecutionSpeed) == 0 : null;
    }

    [StructLayout(LayoutKind.Sequential)] private struct ThrottlingState { public uint Version, ControlMask, StateMask; }
    [DllImport("kernel32.dll")] private static extern nint GetCurrentProcess();
    [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool SetProcessInformation(nint process, int kind, ref ThrottlingState state, int size);
    [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetProcessInformation(nint process, int kind, ref ThrottlingState state, int size);
}
