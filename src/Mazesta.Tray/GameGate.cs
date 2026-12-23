using System.Runtime.InteropServices; using Mazesta.Persistence;
namespace Mazesta.Tray;

/// <summary>
/// Keeps the search's and the round menu's shortcuts out of games: while a full-screen program is in front they are given back to Windows, so the game itself gets the keys.
/// Windows calls when another window comes forward; only while a game is in front is it asked again now and then, for one that left full screen without losing its place.
/// </summary>
internal sealed class GameGate : IDisposable
{
    private readonly string _configFile; private readonly WinEvent _onFront; private readonly nint _hook; private readonly System.Windows.Forms.Timer _again = new();
    public bool Closed { get; private set; }
    public event Action? Changed;

    public GameGate(string configFile)
    {
        _configFile = configFile; _onFront = (_, _, _, _, _, _, _) => { Check(); if (!Closed) Later(1500); };   // a game comes forward first and fills the screen a moment later
        _hook = SetWinEventHook(3 /* EVENT_SYSTEM_FOREGROUND */, 3, 0, _onFront, 0, 0, 0); _again.Tick += (_, _) => { _again.Stop(); Check(); }; Check();
    }

    /// <summary>Asked now; true while the shortcuts are to stay off.</summary>
    public bool Check()
    {
        bool closed = GpuAutoSwitch.GameInFront() && TrayIntervals.MenusOffInGames(_configFile); if (closed) Later(5000);
        if (closed != Closed) { Closed = closed; Changed?.Invoke(); }
        return closed;
    }

    private void Later(int ms) { _again.Stop(); _again.Interval = ms; _again.Start(); }
    public void Dispose() { Changed = null; if (_hook != 0) UnhookWinEvent(_hook); _again.Dispose(); }

    private delegate void WinEvent(nint hook, uint what, nint window, int item, int child, uint thread, uint time);
    [DllImport("user32.dll")] private static extern nint SetWinEventHook(uint from, uint to, nint module, WinEvent call, uint process, uint thread, uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(nint hook);
}
