using System.Runtime.InteropServices; using Microsoft.Extensions.Logging;
namespace Mazesta.App;

public sealed partial class WebBridge
{
    private KeyboardLock? _keyLock;

    /// <summary>The key test of the hands-on checks: the page asks for the keyboard while it listens, and each key reaches it as a "checks.key" event.
    /// Given back when the page stops, leaves, or is loaded afresh, and when the window closes.</summary>
    private void RegisterKeyTest()
    {
        _keyLock = new KeyboardLock(() => _window.IsHandleCreated && GetForegroundWindow() == _window.Handle, (code, down) => _window.Dispatcher.BeginInvoke(() => Post(new { ev = "checks.key", d = new { code, down } })));
        Method("checks.keyLock", p =>
        {
            if (!Bool(p, "on")) { _keyLock.Stop(); return new { locked = false }; }
            if (!_keyLock.Start()) _log.LogWarning("The keyboard could not be held for the key test (error {Error})", Marshal.GetLastWin32Error());
            return new { locked = _keyLock.On };
        });
        // a page that reloads never says stop
        _core.NavigationStarting += (_, _) => _keyLock.Stop();
        _cleanup.Add(_keyLock.Dispose);
    }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
}
