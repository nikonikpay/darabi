using System.Diagnostics; using System.Text.Json; using System.Text.Json.Nodes; using System.Text.RegularExpressions; using Microsoft.Win32;
namespace Mazesta.Diagnostics.Windows;

/// <summary>Something set for one browser alone that can stop it connecting while the others do. <see cref="Kind"/>: "policy", "doh" (secure DNS with
/// no fallback), "extension" (an extension sets the proxy), "proxy" (Firefox's own proxy), "firewall" (an outbound block rule).</summary>
public sealed record BrowserProblem(string Kind, string Detail, bool Fixable)
{
    /// <summary>What the fix needs: the file, the registry key and value, or the rule's name.</summary>
    public string Target { get; init; } = "";
}

public sealed record BrowserReport(string Id, string Name, string? Exe, IReadOnlyList<BrowserProblem> Problems)
{
    public bool Installed => Exe is not null;
    public bool Running { get; init; }
}

/// <summary>
/// "It connects in one browser and not in another": what Chrome, Edge, Firefox and Opera can each have of their own - a proxy forced by policy or
/// set inside the browser, a secure-DNS server with no way back, an extension that routes the traffic, a firewall rule against its program. It
/// reads settings; it does not open a page in the browser, so a clean result means no such setting was found, not that the browser was seen
/// connecting. A browser's files are changed only while it is closed (it rewrites them on exit), with the old file kept beside.
/// </summary>
public static class BrowserCheck
{
    private sealed record Browser(string Id, string Name, string Process, string[] Exes, string? UserData, string? PolicyKey);

    private static IEnumerable<Browser> All()
    {
        static string F(Environment.SpecialFolder folder, string rest) => Path.Combine(Environment.GetFolderPath(folder), rest);
        const Environment.SpecialFolder Pf = Environment.SpecialFolder.ProgramFiles, Pf86 = Environment.SpecialFolder.ProgramFilesX86, Local = Environment.SpecialFolder.LocalApplicationData, Roaming = Environment.SpecialFolder.ApplicationData;
        yield return new("chrome", "Google Chrome", "chrome", [F(Pf, @"Google\Chrome\Application\chrome.exe"), F(Pf86, @"Google\Chrome\Application\chrome.exe"), F(Local, @"Google\Chrome\Application\chrome.exe")],
            F(Local, @"Google\Chrome\User Data"), @"SOFTWARE\Policies\Google\Chrome");
        yield return new("edge", "Microsoft Edge", "msedge", [F(Pf86, @"Microsoft\Edge\Application\msedge.exe"), F(Pf, @"Microsoft\Edge\Application\msedge.exe")],
            F(Local, @"Microsoft\Edge\User Data"), @"SOFTWARE\Policies\Microsoft\Edge");
        yield return new("firefox", "Mozilla Firefox", "firefox", [F(Pf, @"Mozilla Firefox\firefox.exe"), F(Pf86, @"Mozilla Firefox\firefox.exe"), F(Local, @"Mozilla Firefox\firefox.exe")],
            F(Roaming, @"Mozilla\Firefox\Profiles"), @"SOFTWARE\Policies\Mozilla\Firefox");
        yield return new("opera", "Opera", "opera", [F(Local, @"Programs\Opera\opera.exe"), F(Local, @"Programs\Opera\launcher.exe"), F(Pf, @"Opera\opera.exe"), F(Pf, @"Opera\launcher.exe")],
            F(Roaming, @"Opera Software\Opera Stable"), null);
        yield return new("operagx", "Opera GX", "opera", [F(Local, @"Programs\Opera GX\opera.exe"), F(Local, @"Programs\Opera GX\launcher.exe")], F(Roaming, @"Opera Software\Opera GX Stable"), null);
    }

    public static IReadOnlyList<BrowserReport> Read()
    {
        var rules = FirewallRules();
        var reports = new List<BrowserReport>();
        foreach (var b in All())
        {
            string? exe = b.Exes.FirstOrDefault(File.Exists);
            // Opera GX is listed only where it is installed; the four main browsers are always answered for.
            if (exe is null) { if (b.Id != "operagx") reports.Add(new(b.Id, b.Name, null, [])); continue; }
            var problems = new List<BrowserProblem>();
            if (b.PolicyKey is not null) Policies(b, problems);
            if (b.Id == "firefox") FirefoxFiles(b.UserData!, problems); else ChromiumFiles(b.UserData!, problems);
            var folder = Path.GetDirectoryName(exe)! + Path.DirectorySeparatorChar;
            foreach (var (name, app) in rules.Select(BlockRule).OfType<(string Name, string App)>())
                if (b.Exes.Contains(app, StringComparer.OrdinalIgnoreCase)
                    || app.StartsWith(folder, StringComparison.OrdinalIgnoreCase) && Path.GetFileName(app).Equals(b.Process + ".exe", StringComparison.OrdinalIgnoreCase))
                    // A rule named by a resource string ("@…") is Windows' own, and netsh cannot address it by that text.
                    problems.Add(new("firewall", $"{name} ({app})", !name.StartsWith('@')) { Target = $"name=\"{name}\" dir=out program=\"{app}\"" });
            reports.Add(new(b.Id, b.Name, exe, problems) { Running = IsRunning(b.Process) });
        }
        return reports;
    }

    private static bool IsRunning(string process)
    {
        var found = Process.GetProcessesByName(process);
        foreach (var p in found) p.Dispose();
        return found.Length > 0;
    }

    private static void Policies(Browser b, List<BrowserProblem> problems)
    {
        foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
        {
            using var root = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
            void Add(string key, string name, string shown) => problems.Add(new("policy", $"{hive}\\{key}\\{name} = {shown}", true) { Target = $"{(int)hive}|{key}|{name}" });
            if (b.Id == "firefox")
            {
                string key = b.PolicyKey + @"\Proxy";
                using var proxy = root.OpenSubKey(key);
                if (proxy?.GetValue("Mode") is string mode && mode is "manual" or "autoConfig") Add(key, "Mode", mode);
                continue;
            }
            using var policy = root.OpenSubKey(b.PolicyKey!);
            if (policy is null) continue;
            foreach (var name in new[] { "ProxySettings", "ProxyMode", "ProxyServer", "ProxyPacUrl", "DnsOverHttpsMode" })
                if (policy.GetValue(name)?.ToString() is { Length: > 0 } value && PolicyBreaks(name, value)) Add(b.PolicyKey!, name, value);
        }
    }

    /// <summary>"direct", "system" and auto-detect leave the connection to Windows; a fixed server or a script does not. Secure DNS only breaks
    /// when it has no fallback ("secure").</summary>
    public static bool PolicyBreaks(string name, string value) => name switch
    {
        "DnsOverHttpsMode" => value == "secure",
        "ProxyMode" => value is "fixed_servers" or "pac_script",
        "ProxySettings" => value.Contains("fixed_servers", StringComparison.Ordinal) || value.Contains("pac_script", StringComparison.Ordinal),
        _ => true,
    };

    /// <summary>A rule that blocks a program's outgoing connections and is on, from the registry's "v2.x|Action=Block|…" text; null for any other rule.</summary>
    public static (string Name, string App)? BlockRule(string rule)
    {
        var parts = rule.Split('|').Select(p => p.Split('=', 2)).Where(p => p.Length == 2).GroupBy(p => p[0]).ToDictionary(g => g.Key, g => g.First()[1]);
        return parts.GetValueOrDefault("Action") == "Block" && parts.GetValueOrDefault("Active") == "TRUE" && parts.GetValueOrDefault("Dir") == "Out"
            && parts.TryGetValue("App", out var app) && parts.TryGetValue("Name", out var name) ? (name, Environment.ExpandEnvironmentVariables(app)) : null;
    }

    private static IReadOnlyList<string> FirewallRules()
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var key = root.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\FirewallRules");
        return key is null ? [] : [.. key.GetValueNames().Select(n => key.GetValue(n)).OfType<string>()];
    }

    // ——— Chrome, Edge, Opera ———
    private static void ChromiumFiles(string userData, List<BrowserProblem> problems)
    {
        if (!Directory.Exists(userData)) return;
        var state = Path.Combine(userData, "Local State");
        if (Json(state) is { } local && DohMode(local) == "secure")
            problems.Add(new("doh", $"secure DNS only: {local["dns_over_https"]?["templates"]?.ToString()}", true) { Target = state });
        // Opera keeps its one profile in the folder itself; Chrome and Edge in Default, Profile 1, …
        foreach (var profile in Directory.GetDirectories(userData).Where(d => Path.GetFileName(d) == "Default" || Path.GetFileName(d).StartsWith("Profile ", StringComparison.Ordinal)).Prepend(userData))
            foreach (var file in new[] { "Preferences", "Secure Preferences" })
                if (Json(Path.Combine(profile, file)) is { } prefs)
                    foreach (var name in ProxyExtensions(prefs))
                        if (problems.All(p => p.Detail != name)) problems.Add(new("extension", name, false));
    }

    public static string? DohMode(JsonNode localState) => (localState as JsonObject)?["dns_over_https"]?["mode"]?.ToString();

    /// <summary>The enabled extensions that have set the browser's proxy (Chrome keeps what an extension sets under its own "preferences").</summary>
    public static IReadOnlyList<string> ProxyExtensions(JsonNode prefs)
    {
        var found = new List<string>();
        if ((prefs as JsonObject)?["extensions"]?["settings"] is not JsonObject all) return found;
        foreach (var (id, node) in all)
        {
            if (node is not JsonObject e || e["preferences"] is not JsonObject set || !set.ContainsKey("proxy")) continue;
            if (e["state"]?.ToString() == "0" || e["disable_reasons"] is JsonArray { Count: > 0 } || e["disable_reasons"] is JsonValue r && r.ToString() != "0") continue;
            var mode = set["proxy"]?["mode"]?.ToString();
            if (mode is "system" or "direct" or "auto_detect") continue;
            found.Add(e["manifest"]?["name"]?.ToString() is { Length: > 0 } n && !n.StartsWith("__MSG_", StringComparison.Ordinal) ? n : id);
        }
        return found;
    }

    private static JsonNode? Json(string path)
    {
        try { return File.Exists(path) ? JsonNode.Parse(File.ReadAllText(path)) : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }

    // ——— Firefox ———
    private static void FirefoxFiles(string profiles, List<BrowserProblem> problems)
    {
        if (!Directory.Exists(profiles)) return;
        foreach (var profile in Directory.GetDirectories(profiles))
        {
            var prefs = Path.Combine(profile, "prefs.js");
            if (!File.Exists(prefs)) continue;
            var (proxy, secureDnsOnly) = FirefoxPrefs(File.ReadAllText(prefs));
            if (proxy is not null) problems.Add(new("proxy", $"{Path.GetFileName(profile)}: {proxy}", true) { Target = prefs });
            if (secureDnsOnly) problems.Add(new("doh", $"{Path.GetFileName(profile)}: network.trr.mode = 3", true) { Target = prefs });
        }
    }

    /// <summary>Firefox's own proxy (type 1: typed in, 2: a script; absent or 5: Windows') and secure DNS with no fallback (trr mode 3).</summary>
    public static (string? Proxy, bool SecureDnsOnly) FirefoxPrefs(string prefs)
    {
        string? Value(string name) => Regex.Match(prefs, $@"^user_pref\(""{Regex.Escape(name)}"",\s*""?(.*?)""?\);", RegexOptions.Multiline) is { Success: true } m ? m.Groups[1].Value : null;
        var proxy = Value("network.proxy.type") switch
        {
            "1" => $"manual proxy {Value("network.proxy.http") ?? Value("network.proxy.socks")}:{Value("network.proxy.http_port") ?? Value("network.proxy.socks_port")}",
            "2" => $"proxy script {Value("network.proxy.autoconfig_url")}",
            _ => null,
        };
        return (proxy, Value("network.trr.mode") == "3");
    }

    public static string WithoutFirefoxPref(string prefs, string name) => Regex.Replace(prefs, $@"^user_pref\(""{Regex.Escape(name)}"",.*\r?\n?", "", RegexOptions.Multiline);

    // ——— repairs ———

    /// <summary>Asks a browser's windows to close, as the user would, and waits a little. It is never killed: unsaved forms are the user's.</summary>
    public static async Task<bool> CloseAsync(string id, CancellationToken ct)
    {
        var name = All().First(b => b.Id == id).Process;
        foreach (var p in Process.GetProcessesByName(name)) using (p) p.CloseMainWindow();
        for (int i = 0; i < 20 && IsRunning(name); i++) await Task.Delay(500, ct).ConfigureAwait(false);
        return !IsRunning(name);
    }

    /// <summary>Null when fixed, else why not. A change to a browser's own file waits for the browser to be closed (the caller closes it).</summary>
    public static async Task<string?> FixAsync(BrowserProblem problem, ICommandRunner runner, CancellationToken ct)
    {
        try
        {
            switch (problem.Kind)
            {
                case "firewall":
                    var r = await runner.RunAsync("netsh.exe", $"advfirewall firewall set rule {problem.Target} new enable=no", WindowsTool.Oem, null, ct).ConfigureAwait(false);
                    return r.ExitCode == 0 ? null : r.Output.Count > 0 ? r.Output[^1] : $"exit code {r.ExitCode}";
                case "policy":
                    var at = problem.Target.Split('|');
                    using (var root = RegistryKey.OpenBaseKey((RegistryHive)int.Parse(at[0], System.Globalization.CultureInfo.InvariantCulture), RegistryView.Registry64))
                    using (var key = root.OpenSubKey(at[1], writable: true)) key?.DeleteValue(at[2], throwOnMissingValue: false);
                    return null;
                case "doh" or "proxy":
                    var text = File.ReadAllText(problem.Target);
                    File.Copy(problem.Target, problem.Target + ".mazesta-backup", overwrite: true);
                    if (Path.GetFileName(problem.Target) == "prefs.js") text = WithoutFirefoxPref(text, problem.Kind == "doh" ? "network.trr.mode" : "network.proxy.type");
                    else
                    {
                        var json = JsonNode.Parse(text)!;
                        var doh = json["dns_over_https"]!.AsObject(); doh["mode"] = "automatic"; doh.Remove("templates");
                        text = json.ToJsonString();
                    }
                    File.WriteAllText(problem.Target, text);
                    return null;
                default: return null;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or System.Security.SecurityException) { return e.Message; }
    }
}
