using System.Diagnostics; using System.IO; using System.Net; using System.Net.Sockets;
namespace Mazesta.Hardware.Rgb;

/// <summary>Finds OpenRGB on the machine (the build puts its portable folder in <c>OpenRGB</c> beside the app) and starts it as the server this app talks to.</summary>
public static class OpenRgbHost
{
    public static string? Find(string appFolder)
    {
        string[] places =
        [
            Path.Combine(appFolder, "OpenRGB", "OpenRGB.exe"), Path.Combine(appFolder, "Redist", "OpenRGB", "OpenRGB.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "OpenRGB", "OpenRGB.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "OpenRGB", "OpenRGB.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "OpenRGB", "OpenRGB.exe"),
        ];
        return places.FirstOrDefault(File.Exists);
    }

    /// <summary>The ports a server is looked for on, in this order, and started on: the SDK's usual one first. A port can be taken by something else (Windows hands the
    /// same numbers to outgoing connections), and the server then ends at once; the next one is tried.</summary>
    public static readonly int[] Ports = [6742, 6743, 6744, 6745, 6746, 6747];

    /// <summary>The first of <see cref="Ports"/> something listens on (an OpenRGB the user or the tray started), or null.</summary>
    public static async Task<int?> FindListeningAsync(CancellationToken ct)
    {
        foreach (int p in Ports) if (await ListeningAsync(p, ct).ConfigureAwait(false)) return p;
        return null;
    }

    /// <summary>Whether a server can be started on this port (nothing holds it, as a listener or as the end of a connection).</summary>
    public static bool CanBind(int port)
    {
        try { var l = new TcpListener(IPAddress.Loopback, port) { ExclusiveAddressUse = true }; l.Start(); l.Stop(); return true; }
        catch (SocketException) { return false; }
    }

    /// <summary>Whether something already listens on the SDK port (an OpenRGB the user started, with its SDK server on).</summary>
    public static async Task<bool> ListeningAsync(int port, CancellationToken ct)
    {
        // The table of listeners answers at once; a connect to a closed local port takes a second or more on Windows (it retries), which is what made the search for six ports last ten.
        try { if (!System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(e => e.Port == port && (IPAddress.Loopback.Equals(e.Address) || IPAddress.Any.Equals(e.Address)))) return false; }
        catch (System.Net.NetworkInformation.NetworkInformationException) { }   // no table: the connect below decides
        try { using var t = new TcpClient(); using var c = CancellationTokenSource.CreateLinkedTokenSource(ct); c.CancelAfter(1500); await t.ConnectAsync("127.0.0.1", port, c.Token).ConfigureAwait(false); return true; }
        catch (Exception e) when (e is SocketException or OperationCanceledException or IOException) { return false; }
    }

    /// <summary>Starts OpenRGB as a server and nothing else: no window and no tray icon (its window is what asks the questions, like how long a strip is, and
    /// what the user would have to close). Its settings go in <paramref name="configDir"/>, not in the user's own OpenRGB. Waits for the port (its device
    /// scan goes on after that). Null if it did not come up in time; the process is returned so that whoever started it can close it again.</summary>
    public static async Task<Process?> StartAsync(string exe, int port, string configDir, CancellationToken ct, Action<string>? gaveUp = null)
    {
        Directory.CreateDirectory(configDir);
        var info = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden, WorkingDirectory = Path.GetDirectoryName(exe)! };
        info.ArgumentList.Add("--server"); info.ArgumentList.Add("--server-host"); info.ArgumentList.Add("127.0.0.1"); info.ArgumentList.Add("--server-port"); info.ArgumentList.Add(port.ToString(System.Globalization.CultureInfo.InvariantCulture));
        info.ArgumentList.Add("--config"); info.ArgumentList.Add(configDir);
        info.ArgumentList.Add("--loglevel"); info.ArgumentList.Add("6");   // the log names each device search as it starts: what RgbScanLog reads when one crashes the server
        var process = Process.Start(info);
        for (int i = 0; i < 40 && !ct.IsCancellationRequested; i++)
        {
            if (await ListeningAsync(port, ct).ConfigureAwait(false)) return process;
            // One that crashed before it listened is still handed back: the connect then fails and the caller reads in its log which device search did it.
            if (process is { HasExited: true }) { if (process.ExitCode != -1 && (uint)process.ExitCode >= 0xC0000000) return process; break; }
            await Task.Delay(500, ct).ConfigureAwait(false);
        }
        gaveUp?.Invoke(State(process, port));   // before it is ended: afterwards there is nothing left to see
        try { if (process is { HasExited: false }) process.Kill(true); } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        process?.Dispose(); return null;
    }

    /// <summary>For the log, when a server did not come up: whether its process still runs and what listens on the port, on any address (a field PC whose server
    /// started but was never seen listening).</summary>
    private static string State(Process? process, int port)
    {
        string run, listeners;
        try { run = process is null ? "no process" : process.HasExited ? $"ended with 0x{process.ExitCode:X8}" : "still running"; }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { run = "unknown"; }
        try { listeners = string.Join(", ", System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Where(e => e.Port == port)); }
        catch (System.Net.NetworkInformation.NetworkInformationException e) { listeners = "unreadable: " + e.Message; }
        return $"process {run}; listening on the port: {(listeners.Length > 0 ? listeners : "nothing")}";
    }
}
