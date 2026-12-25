using System.Diagnostics; using System.Runtime.InteropServices; using Microsoft.Win32.SafeHandles;
namespace Mazesta.Diagnostics.Windows;

/// <summary>Ends a child process when this object is closed, and so when this program ends in any way, a crash or a forced end included: Windows closes
/// the handle then. Without it the assistant's engine stayed behind with the model's gigabytes.</summary>
public sealed class ChildJob : IDisposable
{
    private const uint KillOnClose = 0x2000; private const int ExtendedLimit = 9;
    private readonly SafeFileHandle _job = CreateJobObjectW(0, 0);

    /// <summary>False when Windows would not tie it (the child runs on all the same).</summary>
    public bool Add(Process child)
    {
        var limit = new ExtendedLimitInformation { LimitFlags = KillOnClose };
        return !_job.IsInvalid && SetInformationJobObject(_job, ExtendedLimit, ref limit, Marshal.SizeOf<ExtendedLimitInformation>()) && AssignProcessToJobObject(_job, child.SafeHandle);
    }
    public void Dispose() => _job.Dispose();

    /// <summary>JOBOBJECT_EXTENDED_LIMIT_INFORMATION on 64-bit Windows; only the flags are set.</summary>
    [StructLayout(LayoutKind.Explicit, Size = 144)] private struct ExtendedLimitInformation { [FieldOffset(16)] public uint LimitFlags; }
    [DllImport("kernel32.dll", SetLastError = true)] private static extern SafeFileHandle CreateJobObjectW(nint attributes, nint name);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool SetInformationJobObject(SafeFileHandle job, int kind, ref ExtendedLimitInformation info, int size);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool AssignProcessToJobObject(SafeFileHandle job, SafeProcessHandle process);
}
