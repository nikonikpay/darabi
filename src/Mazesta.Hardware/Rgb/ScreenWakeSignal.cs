using System.Runtime.InteropServices;
namespace Mazesta.Hardware.Rgb;

/// <summary>
/// Says when the screen comes back after being off. A laptop with Modern Standby (no S3 sleep) sends no suspend or resume message when it sleeps and wakes, but its lights lose what they were
/// showing all the same; its screen going off and on again is what Windows does tell. <see cref="Woke"/> is raised on a thread of the system's.
/// </summary>
public sealed class ScreenWakeSignal : IDisposable
{
    private const uint PowerSettingChange = 0x8013, UseCallback = 2;
    private static readonly Guid ConsoleDisplayState = new("6fe69556-704a-47a0-8f24-c28d936fda47");

    [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate uint Notify(nint context, uint type, nint setting);
    [StructLayout(LayoutKind.Sequential)] private struct Recipient { public nint Callback, Context; }

    private readonly Notify _notify; private nint _recipient, _registration; private int _state = -1;

    public event Action? Woke;

    public ScreenWakeSignal()
    {
        _notify = OnChange;
        _recipient = Marshal.AllocHGlobal(Marshal.SizeOf<Recipient>());
        Marshal.StructureToPtr(new Recipient { Callback = Marshal.GetFunctionPointerForDelegate(_notify) }, _recipient, false);
        if (PowerSettingRegisterNotification(ConsoleDisplayState, UseCallback, _recipient, out _registration) != 0) _registration = 0;
    }

    /// <summary>Whether this change of the display's state (0 off, 1 on, 2 dimmed) is the screen coming back. The first state heard is only where things stand.</summary>
    public static bool CameBack(int was, int now) => was == 0 && now != 0;

    private uint OnChange(nint context, uint type, nint setting)
    {
        if (type != PowerSettingChange || setting == 0) return 0;
        int now = Marshal.ReadInt32(setting, 20), was = Interlocked.Exchange(ref _state, now);   // the setting's GUID and data length come first
        if (CameBack(was, now)) Woke?.Invoke();
        return 0;
    }

    public void Dispose()
    {
        if (_registration != 0) { _ = PowerSettingUnregisterNotification(_registration); _registration = 0; }
        if (_recipient != 0) { Marshal.FreeHGlobal(_recipient); _recipient = 0; }
    }

    [DllImport("powrprof.dll")] private static extern uint PowerSettingRegisterNotification(in Guid setting, uint flags, nint recipient, out nint registration);
    [DllImport("powrprof.dll")] private static extern uint PowerSettingUnregisterNotification(nint registration);
}
