using System.Runtime.InteropServices;
namespace Mazesta.Monitoring;

/// <summary>Windows' own event tracing (ETW), what <see cref="FrameRateMonitor"/> and <see cref="LatencyTrace"/> both listen through.</summary>
internal static class Etw
{
    /// <summary>EVENT_TRACE_PROPERTIES for a real-time session with room for the name after it, written at the documented offsets (x64).
    /// Clock: 1 is the performance counter, 2 the system time. The flags make it a session of the kernel's own events.</summary>
    internal static IntPtr FillProperties(IntPtr p, int clock, int kernelFlags = 0)
    {
        for (int i = 0; i < PropertiesSize + NameBytes; i += 4) Marshal.WriteInt32(p, i, 0);
        Marshal.WriteInt32(p, 0, PropertiesSize + NameBytes);   // Wnode.BufferSize
        Marshal.WriteInt32(p, 40, clock);                       // Wnode.ClientContext
        Marshal.WriteInt32(p, 44, 0x20000);                     // Wnode.Flags: WNODE_FLAG_TRACED_GUID
        Marshal.WriteInt32(p, 48, 64);                          // BufferSize (KB)
        Marshal.WriteInt32(p, 64, 0x100 | (kernelFlags != 0 ? 0x02000000 : 0));   // LogFileMode: real time, and a system logger of our own
        Marshal.WriteInt32(p, 68, 1);                           // FlushTimer: a second, so events arrive about a second late at most
        Marshal.WriteInt32(p, 72, kernelFlags);                 // EnableFlags
        Marshal.WriteInt32(p, 116, PropertiesSize);             // LoggerNameOffset
        return p;
    }
    internal static int EventsLost(IntPtr p) => Marshal.ReadInt32(p, 88) + Marshal.ReadInt32(p, 100);   // events, and whole buffers the reader was too late for

    internal const uint ErrorAlreadyExists = 183, ErrorAccessDenied = 5, ErrorCancelled = 1223, ControlStop = 1, EnableProvider = 1;
    internal const int PropertiesSize = 120, NameBytes = 1024;
    internal const uint ProcessTraceModeRealTime = 0x100, ProcessTraceModeEventRecord = 0x10000000;
    internal const ulong InvalidHandle = ulong.MaxValue;

    [UnmanagedFunctionPointer(CallingConvention.StdCall)] internal delegate void EventRecordCallback(IntPtr record);

    [StructLayout(LayoutKind.Sequential)] internal struct EventTraceHeader { public ushort Size; public ushort FieldTypeFlags; public uint Version; public uint ThreadId; public uint ProcessId; public long TimeStamp; public Guid Guid; public uint KernelTime; public uint UserTime; }
    [StructLayout(LayoutKind.Sequential)] internal struct EventTrace { public EventTraceHeader Header; public uint InstanceId; public uint ParentInstanceId; public Guid ParentGuid; public IntPtr MofData; public uint MofLength; public uint ClientContext; }
    [StructLayout(LayoutKind.Sequential)] internal struct SystemTime { public ushort Year, Month, DayOfWeek, Day, Hour, Minute, Second, Milliseconds; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] internal struct TimeZoneInformation
    {
        public int Bias; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string StandardName; public SystemTime StandardDate; public int StandardBias;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DaylightName; public SystemTime DaylightDate; public int DaylightBias;
    }
    [StructLayout(LayoutKind.Sequential)] internal struct TraceLogfileHeader
    {
        public uint BufferSize, Version, ProviderVersion, NumberOfProcessors; public long EndTime; public uint TimerResolution, MaximumFileSize, LogFileMode, BuffersWritten;
        public Guid LogInstanceGuid; public IntPtr LoggerName, LogFileName; public TimeZoneInformation TimeZone; public long BootTime, PerfFreq, StartTime; public uint ReservedFlags, BuffersLost;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] internal struct EventTraceLogfile
    {
        public string? LogFileName; public string LoggerName; public long CurrentTime; public uint BuffersRead; public uint ProcessTraceMode; public EventTrace CurrentEvent;
        public TraceLogfileHeader LogfileHeader; public IntPtr BufferCallback; public uint BufferSize, Filled, EventsLost; public IntPtr EventRecordCallback; public uint IsKernelTrace; public IntPtr Context;
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] internal static extern uint StartTraceW(out ulong handle, string name, IntPtr properties);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] internal static extern uint ControlTraceW(ulong handle, string? name, IntPtr properties, uint code);
    [DllImport("advapi32.dll")] internal static extern uint EnableTraceEx2(ulong handle, ref Guid provider, uint controlCode, byte level, ulong matchAny, ulong matchAll, uint timeout, IntPtr parameters);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] internal static extern ulong OpenTraceW(ref EventTraceLogfile logfile);
    [DllImport("advapi32.dll")] internal static extern uint ProcessTrace(ulong[] handles, uint count, IntPtr start, IntPtr end);
    [DllImport("advapi32.dll")] internal static extern uint CloseTrace(ulong handle);
}
