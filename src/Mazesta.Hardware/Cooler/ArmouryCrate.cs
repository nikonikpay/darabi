using System.ComponentModel; using System.Diagnostics;
using Mazesta.Core.Gaming;
namespace Mazesta.Hardware.Cooler;

/// <summary>
/// ASUS's program for the Ryujin: its services keep writing to the cooler, so they are stopped while a file is stored and started again right after, always,
/// because they are also what drives the cooler's pump and fans.
/// </summary>
public sealed class ArmouryCrate(IServiceControl services)
{
    private static readonly string[] Services = ["ArmouryCrateService", "ROG Live Service"];
    private static readonly string[] Programs = ["ArmouryCrate", "ArmouryCrate.UserSessionHelper", "ArmouryHtmlDebugServer", "ArmourySocketServer", "ArmourySwAgent", "asus_framework"];

    /// <summary>Stops the services that run and closes the programs they leave. The services stopped, or null when one would not stop.</summary>
    public IReadOnlyList<string>? Stop()
    {
        var stopped = new List<string>();
        foreach (string name in Services)
        {
            bool running; try { running = services.Query(name) is { Running: true }; } catch (Win32Exception) { running = false; }
            if (!running) continue;
            if (services.Stop(name) is not null) { Start(stopped); return null; }
            stopped.Add(name);
        }
        foreach (string name in Programs)
            foreach (var p in Process.GetProcessesByName(name))
                using (p) try { p.Kill(); p.WaitForExit(1000); } catch (Exception e) when (e is Win32Exception or InvalidOperationException) { }
        return stopped;
    }

    /// <summary>False when one of them did not start again.</summary>
    public bool Start(IReadOnlyList<string> stopped) => stopped.Select(services.Start).ToList().TrueForAll(error => error is null);
}
