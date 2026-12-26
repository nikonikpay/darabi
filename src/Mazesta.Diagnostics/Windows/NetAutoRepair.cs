using System.Net.NetworkInformation; using System.Net.Sockets; using Microsoft.Win32; using Mazesta.Core.Gaming;
namespace Mazesta.Diagnostics.Windows;

/// <summary>Where the connection stands, as far as choosing the next repair needs to know.</summary>
public sealed record NetState(NetVerdict Verdict, bool ProxySet);

/// <summary>What one repair did: <see cref="Detail"/> is what was found or changed, in plain technical words; <see cref="Error"/> is Windows' own.</summary>
public sealed record FixOutcome(string? Error, string? Detail);

/// <summary>A connected adapter's addressing as Windows stores it: DHCP or typed in by hand, and the DNS servers typed in (empty: from DHCP).</summary>
public sealed record AdapterSetup(string Name, bool Dhcp, string Addresses, string Gateways, string StaticDns);

/// <summary>
/// "My internet does not connect", done by itself: check, make the one repair that fits what the check says, check again, until it is connected
/// or nothing is left to try. The proxy settings and the DNS cache are cleared in any case (the user asked for that by pressing the button); the
/// Winsock reset is last, since it needs a restart. A change of DNS that did not help is put back.
/// </summary>
public static class NetAutoRepair
{
    public const string Services = "services", Proxy = "proxy", Flush = "flush", Enable = "enable", Renew = "renew", Restart = "restart", Dns = "dns", Clock = "clock", Reset = "reset";
    private static readonly string[] Order = [Services, Proxy, Flush, Enable, Renew, Dns, Clock, Restart, Reset];

    /// <summary>The next repair to make, or null when there is none left that fits.</summary>
    public static string? Next(NetState state, IReadOnlySet<string> tried)
    {
        var v = state.Verdict;
        bool noLine = v is NetVerdict.NoAddress or NetVerdict.NoGateway or NetVerdict.NoInternet;
        return Order.FirstOrDefault(id => !tried.Contains(id) && id switch
        {
            Services => v != NetVerdict.Connected,
            Proxy => state.ProxySet,
            Flush => true,
            Enable => v == NetVerdict.NoAdapter,
            Renew or Restart => noLine,
            Dns => v is NetVerdict.DnsFails or NetVerdict.WebBlocked,
            Clock => v == NetVerdict.SecureFails,
            _ => v is not (NetVerdict.Connected or NetVerdict.NoAdapter),
        });
    }

    /// <summary><paramref name="apply"/> makes a repair, <paramref name="undo"/> takes back the one just made when the check after it shows it did
    /// not help (only the DNS has something to take back). Returns where the connection stands at the end.</summary>
    public static async Task<NetState> RunAsync(Func<Task<NetState>> check, Func<string, Task> apply, Func<string, NetState, Task> undo)
    {
        var tried = new HashSet<string>();
        var state = await check().ConfigureAwait(false);
        while (Next(state, tried) is { } id)
        {
            tried.Add(id);
            await apply(id).ConfigureAwait(false);
            if (id == Reset) break;   // takes effect only after a restart: there is nothing to check yet
            var after = await check().ConfigureAwait(false);
            await undo(id, after).ConfigureAwait(false);
            state = after;
        }
        return state;
    }

    private const string Interfaces = @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\";

    /// <summary>The setup of every adapter that is up, read before anything is changed, so it can be put back (by the app, or by hand from the log).</summary>
    public static IReadOnlyList<AdapterSetup> Setup(IRegistryAccess registry) =>
        [.. NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                && n.GetIPProperties().UnicastAddresses.Any(a => a.Address.AddressFamily == AddressFamily.InterNetwork))
            .Select(n =>
            {
                var ip = n.GetIPProperties(); string key = Interfaces + n.Id;
                return new AdapterSetup(n.Name, registry.Get(RegistryHive.LocalMachine, key, "EnableDHCP") is not int d || d != 0,
                    string.Join(", ", ip.UnicastAddresses.Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork).Select(a => $"{a.Address}/{a.PrefixLength}")),
                    string.Join(", ", ip.GatewayAddresses.Where(g => g.Address.AddressFamily == AddressFamily.InterNetwork).Select(g => g.Address.ToString())),
                    registry.Get(RegistryHive.LocalMachine, key, "NameServer") as string ?? "");
            })];

    /// <summary>Puts an adapter's DNS back as <see cref="Setup"/> read it.</summary>
    public static IReadOnlyList<string> RestoreDns(AdapterSetup adapter)
    {
        var servers = adapter.StaticDns.Split([',', ' '], StringSplitOptions.RemoveEmptyEntries);
        if (servers.Length == 0) return [$"interface ipv4 set dnsservers name=\"{adapter.Name}\" source=dhcp"];
        return [$"interface ipv4 set dnsservers name=\"{adapter.Name}\" source=static address={servers[0]} register=primary validate=no",
            .. servers.Skip(1).Select((s, i) => $"interface ipv4 add dnsservers name=\"{adapter.Name}\" address={s} index={i + 2} validate=no")];
    }

    /// <summary>Starts the services a connection needs; one that was switched off altogether is set to automatic first.</summary>
    public static FixOutcome StartServices(IServiceControl services)
    {
        var done = new List<string>(); var errors = new List<string>();
        foreach (var name in new[] { "Dhcp", "Dnscache", "NlaSvc", "WlanSvc" })
        {
            if (services.Query(name) is not { } info || info.Running) continue;
            string? error = info.StartType == 4 ? services.SetStartType(name, 2) : null;
            error ??= services.Start(name);
            if (error is null) done.Add(name); else errors.Add($"{name}: {error}");
        }
        return new(errors.Count > 0 ? string.Join("; ", errors) : null, done.Count > 0 ? $"started: {string.Join(", ", done)}" : "all running");
    }

    /// <summary>A PowerShell command on the physical network adapters (VPN and virtual ones are not touched); it prints the names it acted on.</summary>
    public static async Task<FixOutcome> AdaptersAsync(ICommandRunner runner, bool enable, CancellationToken ct)
    {
        string command = enable ? "Get-NetAdapter -Physical | Where-Object Status -eq 'Disabled' | Enable-NetAdapter -Confirm:$false -PassThru | ForEach-Object Name"
            : "Get-NetAdapter -Physical | Where-Object Status -ne 'Disabled' | Restart-NetAdapter -Confirm:$false -PassThru | ForEach-Object Name";
        var r = await runner.RunAsync(@"WindowsPowerShell\v1.0\powershell.exe", $"-NoProfile -NonInteractive -Command \"$ErrorActionPreference='Stop'; {command}\"", WindowsTool.Oem, null, ct).ConfigureAwait(false);
        return r.ExitCode != 0 ? new(r.Output.Count > 0 ? r.Output[0] : $"exit code {r.ExitCode}", null)
            : new(null, r.Output.Count > 0 ? string.Join(", ", r.Output) : enable ? "no disabled adapter" : "no adapter");
    }

    public static async Task<FixOutcome> RenewAsync(ICommandRunner runner, CancellationToken ct)
    {
        var r = await runner.RunAsync("ipconfig.exe", "/renew", WindowsTool.Oem, null, ct).ConfigureAwait(false);
        return r.ExitCode == 0 ? new(null, null) : new(r.Output.Count > 0 ? r.Output[^1] : $"exit code {r.ExitCode}", null);
    }

    public static async Task<FixOutcome> ResyncClockAsync(ICommandRunner runner, CancellationToken ct)
    {
        await runner.RunAsync("net.exe", "start w32time", WindowsTool.Oem, null, ct).ConfigureAwait(false);   // fails harmlessly when it already runs
        var r = await runner.RunAsync("w32tm.exe", "/resync /force", WindowsTool.Oem, null, ct).ConfigureAwait(false);
        return new(r.ExitCode == 0 ? null : r.Output.Count > 0 ? r.Output[^1] : $"exit code {r.ExitCode}", r.ExitCode == 0 ? $"clock synchronized: {DateTime.Now:yyyy-MM-dd HH:mm}" : null);
    }
}
