using System.Text.Json; using Mazesta.Desktop.Localization; using Mazesta.Diagnostics.Windows;
using Microsoft.Extensions.DependencyInjection; using Microsoft.Extensions.Logging;
namespace Mazesta.App;

public sealed partial class WebBridge
{
    /// <summary>
    /// The connection troubleshooter of the Windows tools page. "netfix.check" only reads and probes; "netfix.auto" repairs by itself, checking
    /// after every step (<see cref="NetAutoRepair"/>), then mends what one browser has of its own; "netfix.run" does the repairs the user ticked,
    /// in a fixed order. Each says what Windows answered. Proxy settings and addressing that were removed are logged, so they can be put back.
    /// </summary>
    private void RegisterNetRepair()
    {
        var registry = new WindowsRegistry(); var runner = _sp.GetRequiredService<ICommandRunner>();
        bool busy = false;

        static object Checks(IReadOnlyList<NetCheck> checks) => checks.Select(c => new { id = c.Id, result = c.Result.ToString(), detail = c.Detail });
        static object Browsers(IReadOnlyList<BrowserReport> all) => all.Select(b => new
        {
            id = b.Id, name = b.Name, installed = b.Installed, running = b.Running, problems = b.Problems.Select(x => new { kind = x.Kind, detail = x.Detail, fixable = x.Fixable }),
        });
        async Task<IReadOnlyList<NetCheck>> Check()
        {
            var checks = await NetRepair.CheckAsync(registry, CancellationToken.None).ConfigureAwait(true);
            _log.LogInformation("Connection check: {Verdict}; {Steps}", NetRepair.Diagnose(checks), string.Join(" | ", checks.Select(c => $"{c.Id} {c.Result} {c.Detail}")));
            return checks;
        }
        Task<IReadOnlyList<BrowserReport>> ReadBrowsers() => Task.Run(BrowserCheck.Read);

        MethodAsync("netfix.check", async _ =>
        {
            var checks = await Check().ConfigureAwait(true);
            var verdict = NetRepair.Diagnose(checks); var proxy = NetRepair.ReadProxy(registry);
            return new
            {
                verdict = verdict.ToString(), checks = Checks(checks), browsers = Browsers(await ReadBrowsers().ConfigureAwait(true)),
                proxy = new { set = proxy.HasData, enabled = proxy.Enabled, server = proxy.Server, script = proxy.AutoConfigUrl }, suggested = NetRepair.Suggested(verdict, proxy),
            };
        });

        MethodAsync("netfix.auto", async _ =>
        {
            if (busy) throw new InvalidOperationException(Loc.Get("Tweaks_Busy"));
            busy = true;
            try
            {
                var ct = CancellationToken.None;
                IReadOnlyList<NetCheck> checks = []; IReadOnlyList<AdapterSetup> before = []; bool restart = false;
                void Report(string id, FixOutcome o, string? browser = null)
                {
                    _log.LogInformation("Automatic repair {Step} {Browser}: {Detail}; {Result}", id, browser, o.Detail, o.Error ?? "ok");
                    Push("netfix", new { id, browser, detail = o.Detail, error = o.Error });
                }
                foreach (var a in NetAutoRepair.Setup(registry)) _log.LogInformation("Adapter before repair: {Name}, DHCP {Dhcp}, {Addresses}, gateway {Gateways}, static DNS {Dns}", a.Name, a.Dhcp, a.Addresses, a.Gateways, a.StaticDns);

                var state = await NetAutoRepair.RunAsync(
                    async () =>
                    {
                        checks = await Check().ConfigureAwait(true);
                        Push("netfix", new { checks = Checks(checks) });
                        return new NetState(NetRepair.Diagnose(checks), NetRepair.ReadProxy(registry).HasData);
                    },
                    async id =>
                    {
                        Push("netfix", new { running = id });
                        switch (id)
                        {
                            case NetAutoRepair.Services: Report(id, await Task.Run(() => NetAutoRepair.StartServices(new WindowsServiceControl())).ConfigureAwait(true)); break;
                            case NetAutoRepair.Proxy:
                                var (was, error) = await NetRepair.ClearProxyAsync(registry, runner, ct).ConfigureAwait(true);
                                NetRepair.AnnounceProxyChange();
                                Report(id, new(error, $"server {was.Server ?? "—"}, script {was.AutoConfigUrl ?? "—"}"));
                                break;
                            case NetAutoRepair.Flush: Report(id, new(await NetRepair.FlushDnsAsync(runner, ct).ConfigureAwait(true), null)); break;
                            case NetAutoRepair.Enable or NetAutoRepair.Restart:
                                Report(id, await NetAutoRepair.AdaptersAsync(runner, id == NetAutoRepair.Enable, ct).ConfigureAwait(true));
                                await Task.Delay(8000).ConfigureAwait(true);   // the link and the address take a few seconds to come back
                                break;
                            case NetAutoRepair.Renew:
                                if (!NetAutoRepair.Setup(registry).All(a => !a.Dhcp)) Report(id, await NetAutoRepair.RenewAsync(runner, ct).ConfigureAwait(true));
                                break;
                            case NetAutoRepair.Dns:
                                before = NetAutoRepair.Setup(registry);
                                var current = DnsChoice.Current().Select(a => DnsChoice.Identify(a.Servers)).ToHashSet();
                                var scores = await DnsBench.RunAsync(DnsChoice.Providers.Where(x => !current.Contains(x.Key)).Select(x => (x.Key, x.Value[0])), ct).ConfigureAwait(true);
                                var best = DnsBench.Best(scores);
                                Report(id, best is null ? new("no DNS server answered", null)
                                    : new(await DnsChoice.ApplyAsync(best.Provider, runner, ct).ConfigureAwait(true), $"{best.Provider} {best.Server} ({best.MedianMs:F0} ms)"));
                                break;
                            case NetAutoRepair.Clock: Report(id, await NetAutoRepair.ResyncClockAsync(runner, ct).ConfigureAwait(true)); break;
                            case NetAutoRepair.Reset:
                                bool ip = NetAutoRepair.Setup(registry).All(a => a.Dhcp);
                                var (failed, output) = await NetRepair.ResetStackAsync(runner, ct, ip).ConfigureAwait(true);
                                _log.LogInformation("Reset output: {Output}", string.Join(" / ", output));
                                restart = failed is null;
                                Report(id, new(failed, ip ? "Winsock, TCP/IP" : "Winsock only: an address typed in by hand is kept"));
                                break;
                        }
                    },
                    async (id, after) =>
                    {
                        if (id != NetAutoRepair.Dns || after.Verdict is not (NetVerdict.DnsFails or NetVerdict.WebBlocked)) return;
                        var errors = new List<string>();
                        foreach (var c in before.SelectMany(NetAutoRepair.RestoreDns))
                        {
                            var r = await runner.RunAsync("netsh.exe", c, WindowsTool.Oem, null, ct).ConfigureAwait(true);
                            if (r.ExitCode != 0) errors.Add(r.Output.Count > 0 ? r.Output[^1] : $"exit code {r.ExitCode}");
                        }
                        Report("dnsback", new(errors.Count > 0 ? string.Join("; ", errors) : null, null));
                    }).ConfigureAwait(true);

                // What one browser has of its own. A browser is asked to close only when a file of its has to be changed.
                Push("netfix", new { running = "browsers" });
                foreach (var b in await ReadBrowsers().ConfigureAwait(true))
                    foreach (var problem in b.Problems.Where(x => x.Fixable))
                    {
                        bool closed = problem.Kind is not ("doh" or "proxy") || await BrowserCheck.CloseAsync(b.Id, ct).ConfigureAwait(true);
                        Report("browser", new(closed ? await BrowserCheck.FixAsync(problem, runner, ct).ConfigureAwait(true) : Loc.Format("NetFix_Browser_Open", b.Name), problem.Detail), b.Name);
                    }
                return new { verdict = state.Verdict.ToString(), checks = Checks(checks), restart, browsers = Browsers(await ReadBrowsers().ConfigureAwait(true)) };
            }
            finally { busy = false; }
        });

        MethodAsync("netfix.run", async p =>
        {
            if (busy) throw new InvalidOperationException(Loc.Get("Tweaks_Busy"));
            var steps = p.TryGetProperty("steps", out var a) && a.ValueKind == JsonValueKind.Array ? a.EnumerateArray().Select(e => e.GetString() ?? "").ToHashSet() : [];
            string dns = Str(p, "dns") == "google" ? "google" : "auto";
            var results = new List<object>(); bool restart = false;
            busy = true;
            try
            {
                if (steps.Contains(NetRepair.FixProxy))
                {
                    var (before, error) = await NetRepair.ClearProxyAsync(registry, runner, CancellationToken.None).ConfigureAwait(true);
                    NetRepair.AnnounceProxyChange();
                    _log.LogInformation("Proxy settings cleared (were: enabled {Enabled}, server {Server}, script {Script}): {Result}", before.Enabled, before.Server, before.AutoConfigUrl, error ?? "ok");
                    results.Add(new { id = NetRepair.FixProxy, error, done = before.HasData ? Loc.Format("NetFix_Proxy_Was", before.Server ?? "—", before.AutoConfigUrl ?? "—") : Loc.Get("NetFix_Proxy_Empty") });
                }
                if (steps.Contains(NetRepair.FixDns))
                {
                    string? error = await DnsChoice.ApplyAsync(dns, runner, CancellationToken.None).ConfigureAwait(true);
                    _log.LogInformation("Connection repair: DNS set to {Provider}: {Result}", dns, error ?? "ok");
                    results.Add(new { id = NetRepair.FixDns, error, done = Loc.Get(dns == "google" ? "NetFix_Dns_Google_Done" : "NetFix_Dns_Auto_Done") });
                }
                if (steps.Contains(NetRepair.FixFlush))
                {
                    string? error = await NetRepair.FlushDnsAsync(runner, CancellationToken.None).ConfigureAwait(true);
                    _log.LogInformation("Connection repair: DNS cache emptied: {Result}", error ?? "ok");
                    results.Add(new { id = NetRepair.FixFlush, error, done = Loc.Get("NetFix_Flush_Done") });
                }
                if (steps.Contains(NetRepair.FixReset))
                {
                    var (error, output) = await NetRepair.ResetStackAsync(runner, CancellationToken.None).ConfigureAwait(true);
                    _log.LogInformation("Connection repair: Winsock and IP reset: {Result}; {Output}", error ?? "ok", string.Join(" / ", output));
                    restart = error is null;
                    results.Add(new { id = NetRepair.FixReset, error, done = Loc.Get("NetFix_Reset_Done"), output });
                }
            }
            finally { busy = false; }
            return new { results, restart };
        });
    }
}
