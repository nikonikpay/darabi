using System.Text.Json.Nodes; using Mazesta.Diagnostics.Windows; using Xunit;
namespace Mazesta.Diagnostics.Tests;

public class NetAutoRepairTests
{
    private static async Task<List<string>> Run(params NetState[] states)
    {
        var made = new List<string>(); int i = 0;
        await NetAutoRepair.RunAsync(() => Task.FromResult(states[Math.Min(i++, states.Length - 1)]), id => { made.Add(id); return Task.CompletedTask; }, (_, _) => Task.CompletedTask);
        return made;
    }
    private static NetState S(NetVerdict v, bool proxy = false) => new(v, proxy);

    [Fact] public async Task A_working_connection_only_loses_its_proxy_and_dns_cache()
        => Assert.Equal(["proxy", "flush"], await Run(S(NetVerdict.Connected, true), S(NetVerdict.Connected)));

    [Fact] public async Task Repairs_stop_as_soon_as_it_is_connected()
        => Assert.Equal(["services", "flush", "dns"], await Run(S(NetVerdict.DnsFails), S(NetVerdict.DnsFails), S(NetVerdict.DnsFails), S(NetVerdict.Connected)));

    [Fact] public async Task With_no_line_the_address_the_adapter_and_last_the_stack_are_tried()
        => Assert.Equal(["services", "flush", "renew", "restart", "reset"], await Run(S(NetVerdict.NoGateway)));

    [Fact] public async Task Without_an_adapter_nothing_is_reset()
        => Assert.Equal(["services", "flush", "enable"], await Run(S(NetVerdict.NoAdapter)));

    [Fact] public void A_dns_typed_in_by_hand_is_put_back_and_an_automatic_one_stays_automatic()
    {
        Assert.Equal(["interface ipv4 set dnsservers name=\"Wi-Fi\" source=dhcp"], NetAutoRepair.RestoreDns(new("Wi-Fi", true, "", "", "")));
        Assert.Equal(["interface ipv4 set dnsservers name=\"Wi-Fi\" source=static address=1.1.1.1 register=primary validate=no", "interface ipv4 add dnsservers name=\"Wi-Fi\" address=8.8.8.8 index=2 validate=no"],
            NetAutoRepair.RestoreDns(new("Wi-Fi", true, "", "", "1.1.1.1,8.8.8.8")));
    }

    [Fact] public void Only_an_active_outgoing_block_rule_counts()
    {
        Assert.Equal(("x", @"C:\a\chrome.exe"), BrowserCheck.BlockRule(@"v2.31|Action=Block|Active=TRUE|Dir=Out|App=C:\a\chrome.exe|Name=x|"));
        Assert.Null(BrowserCheck.BlockRule(@"v2.31|Action=Block|Active=FALSE|Dir=Out|App=C:\a\chrome.exe|Name=x|"));
        Assert.Null(BrowserCheck.BlockRule(@"v2.31|Action=Allow|Active=TRUE|Dir=Out|App=C:\a\chrome.exe|Name=x|"));
    }

    [Fact] public void Firefoxs_own_proxy_and_dns_only_mode_are_found_and_removed()
    {
        const string prefs = "user_pref(\"network.proxy.type\", 1);\r\nuser_pref(\"network.proxy.http\", \"127.0.0.1\");\r\nuser_pref(\"network.proxy.http_port\", 10809);\r\nuser_pref(\"network.trr.mode\", 3);\r\n";
        Assert.Equal(("manual proxy 127.0.0.1:10809", true), BrowserCheck.FirefoxPrefs(prefs));
        Assert.Equal((null, false), BrowserCheck.FirefoxPrefs(BrowserCheck.WithoutFirefoxPref(BrowserCheck.WithoutFirefoxPref(prefs, "network.proxy.type"), "network.trr.mode")));
    }

    [Fact] public void An_enabled_extension_that_sets_a_proxy_is_named_and_a_disabled_one_is_not()
    {
        var prefs = JsonNode.Parse("""{"extensions":{"settings":{"aaa":{"manifest":{"name":"Free VPN"},"preferences":{"proxy":{"mode":"fixed_servers"}}},"bbb":{"state":0,"preferences":{"proxy":{"mode":"pac_script"}}},"ccc":{"preferences":{}}}}}""")!;
        Assert.Equal(["Free VPN"], BrowserCheck.ProxyExtensions(prefs));
    }

    [Theory] [InlineData("DnsOverHttpsMode", "automatic", false)] [InlineData("DnsOverHttpsMode", "secure", true)] [InlineData("ProxyMode", "system", false)] [InlineData("ProxyMode", "fixed_servers", true)]
    public void A_policy_counts_only_when_it_can_cut_a_browser_off(string name, string value, bool breaks) => Assert.Equal(breaks, BrowserCheck.PolicyBreaks(name, value));
}
