using System.Globalization; using System.Text.Json; using System.Text.Json.Nodes;
using Mazesta.Core.Ai; using Mazesta.Desktop.Localization;
namespace Mazesta.App;

public sealed partial class WebBridge
{
    /// <summary>The page's own read handlers the assistant and a connected AI may ask, by <see cref="AppGuide.Features"/>. A fixed list: the messages, the site's
    /// key and every handler that changes something are not on it.</summary>
    private static readonly IReadOnlyDictionary<string, (string Method, string? Only)> AssistantFeatures = new Dictionary<string, (string, string?)>
    {
        ["battery"] = ("battery.read", null), ["usb"] = ("usb.read", null), ["drive_age"] = ("drives.age", null), ["fans"] = ("fans.state", null), ["gpu_fan"] = ("gpufan.state", null),
        ["game_mode"] = ("gameboost.state", null), ["power_plan"] = ("gaming.state", null), ["driver_latency"] = ("latency.state", null), ["internet"] = ("netfix.check", null),
        ["hibernate_and_page_file"] = ("sys.state", null), ["wake"] = ("wake.state", null), ["startup"] = ("autorun.state", null), ["trend"] = ("trend.get", null),
        ["windows_update"] = ("tweaks.state", "update"), ["app_update"] = ("upd.state", null), ["driver_backup"] = ("driverbackup.state", null), ["lights"] = ("rgb.look", null), ["windows_tweaks"] = ("tweaks.state", "tweaks"),
    };
    private static readonly string FeatureSchema = new JsonObject
    {
        ["type"] = "object", ["properties"] = new JsonObject { ["what"] = new JsonObject { ["type"] = "string", ["enum"] = new JsonArray([.. AssistantFeatures.Keys.Select(k => (JsonNode)k)]) } }, ["required"] = new JsonArray("what"),
    }.ToJsonString();
    /// <summary>What a box holds for its own drawing, and a drive's serial number: neither is an answer.</summary>
    private static readonly HashSet<string> FeatureNoise = ["presets", "points", "serial"];

    private async Task<JsonNode?> CallFeature(string method, object? args, Func<Func<Task<string>>, Task<string>> ui)
        => JsonNode.Parse(await ui(async () => JsonSerializer.Serialize(await _methods[method](JsonSerializer.SerializeToElement(args ?? new { })), Json_)).ConfigureAwait(false));

    private async Task<string> ReadFeature(string what, Func<Func<Task<string>>, Task<string>> ui)
    {
        if (!AssistantFeatures.TryGetValue(what, out var f)) return new JsonObject { ["error"] = "unknown feature; one of: " + string.Join(", ", AssistantFeatures.Keys) }.ToJsonString();
        var state = await CallFeature(f.Method, null, ui).ConfigureAwait(false);
        if (f.Only is { } key) state = state?[key]?.DeepClone();
        Strip(state);
        var o = new JsonObject { ["feature"] = what, ["state"] = state };
        if (state is JsonArray { Count: 0 }) o["note"] = what == "battery" ? "Windows reports no battery (a desktop computer)" : "nothing was found";
        if (what == "driver_latency" && state is JsonObject lat && lat["done"]?.GetValue<bool>() != true)
        {
            lat.Remove("verdict"); lat.Remove("lost");   // the box's starting values, not a finding
            o["note"] = "not measured yet: say so; set_feature driver_latency start measures it";
        }
        if (what == "trend")
        {
            foreach (var s in state?["series"]?.AsArray() ?? [])
            {
                // "1405-10" was read as a month of the other calendar: the month goes by its name
                if (Loc.IsRtl) foreach (var m in s!["months"]!.AsArray()) { var ym = m!["key"]!.GetValue<string>().Split('-'); m["key"] = CultureInfo.GetCultureInfo("fa-IR").DateTimeFormat.MonthNames[int.Parse(ym[1], CultureInfo.InvariantCulture) - 1] + " " + ym[0]; }
                s!["measures"] = s["kind"]!.GetValue<string>() switch
                {
                    "cpu-load" or "gpu-load" => "temperature in °C at full load", "cpu-idle" or "gpu-idle" => "temperature in °C at idle", "drive" => "drive temperature in °C",
                    "life" => "percent of the drive's life left", _ => "fan speed in rpm at full load",
                };
            }
            o["note"] = "avg is the month's average of what 'measures' says, never a load. state TooLittle means there are not two full months to compare yet: say that nothing can be judged for that part, not that it is stable or good";
        }
        if (what == "startup") o["note"] = "the services are only those the app knows; names not listed are unknown";
        return o.ToJsonString(Json_);

        static void Strip(JsonNode? n)
        {
            if (n is JsonObject x) { foreach (var k in x.Select(p => p.Key).Where(FeatureNoise.Contains).ToList()) x.Remove(k); foreach (var p in x) Strip(p.Value); }
            else if (n is JsonArray l) foreach (var i in l) Strip(i);
        }
    }

    /// <summary>Sets one of the few states that are undone with one click, after a yes. Whether it was done is read back from the feature, never assumed.</summary>
    private async Task<string> SetFeature(string what, string value, Func<string, IReadOnlyList<(string, string)>, CancellationToken, Task<bool[]?>> ask, Func<Activity, Func<Task<string>>, Task<string>> running,
        Func<Func<Task<string>>, Task<string>> ui, CancellationToken ct)
    {
        static string Fail(string why) => JsonSerializer.Serialize(new { done = false, error = why }, Json_);
        async Task<string> Change(string label, Func<Task<string?>> work)
        {
            string shown = Loc.Format("Assist_Set_" + what, label);
            if (await ask("change", [(shown, "")], ct).ConfigureAwait(false) is null) return JsonSerializer.Serialize(new { done = false, declined = true, reason = "the user declined; nothing was changed" }, Json_);
            return await work().ConfigureAwait(false) is { } why ? Fail(why) : JsonSerializer.Serialize(new { done = true, now = shown }, Json_);
        }
        switch (what)
        {
            case "fans" or "gpu_fan":
            {
                string prefix = what == "fans" ? "fans" : "gpufan"; var s = await CallFeature(prefix + ".state", null, ui).ConfigureAwait(false);
                if (s?["supported"]?.GetValue<bool>() != true) return Fail(s?["error"]?.GetValue<string>() ?? "this computer's fans can not be controlled from here");
                var builtin = s["profiles"]!["builtin"]!.AsArray().Select(x => x!.GetValue<string>()).ToList();
                if (builtin.Concat(s["profiles"]!["custom"]!.AsArray().Select(x => x!.GetValue<string>())).FirstOrDefault(x => x.Equals(value, StringComparison.OrdinalIgnoreCase)) is not { } name)
                    return Fail("no such profile; the profiles are " + string.Join(", ", builtin));
                // Settings made by hand and never saved would be gone with the profile: they are kept under a name of their own first, so there is a way back.
                string? kept = s["profile"]?.GetValue<string>() == "custom" ? Loc.Format("Assist_Set_Kept", DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss", CultureInfo.InvariantCulture)) : null;
                string label = !builtin.Contains(name) ? name : Loc.Get(name == "auto" ? "Fans_Profile_auto" : "Fans_Preset_" + name);
                return await Change(kept is null ? label : Loc.Format("Assist_Set_KeptAs", label, kept), async () =>
                {
                    if (kept is not null)
                        try { await CallFeature(prefix + ".profile.save", new { name = kept }, ui).ConfigureAwait(false); }
                        catch (ArgumentException) { return Loc.Get("Assist_Set_NotKept"); }   // a graphics card's fixed speed can not be a profile
                    var after = await CallFeature(prefix + ".profile", new { name }, ui).ConfigureAwait(false);
                    return after?["error"]?.GetValue<string>() ?? (after?["profile"]?.GetValue<string>() == name ? null : Loc.Get("Assist_Set_NotTaken"));
                }).ConfigureAwait(false);
            }
            case "game_mode":
            {
                if (value is not ("on" or "off")) return Fail("value is on or off");
                return await Change(Loc.Get("Assist_Set_" + value), async () =>
                {
                    var after = await CallFeature("gameboost.switch", new { on = value == "on" }, ui).ConfigureAwait(false);
                    return after?["on"]?.GetValue<bool>() == (value == "on") ? null : Loc.Get(value == "on" ? "Assist_Set_NoServices" : "Assist_Set_NotTaken");
                }).ConfigureAwait(false);
            }
            case "power_plan":
            {
                var plans = (await CallFeature("gaming.state", null, ui).ConfigureAwait(false))?["plans"]?.AsArray() ?? [];
                var plan = plans.FirstOrDefault(p => p!["name"]?.GetValue<string>().Equals(value, StringComparison.OrdinalIgnoreCase) == true);
                if (plan is null) return Fail("no such plan; the plans are " + string.Join(", ", plans.Select(p => p!["name"]?.GetValue<string>())));
                int index = plan["index"]!.GetValue<int>();
                return await Change(plan["name"]!.GetValue<string>(), async () =>
                {
                    await CallFeature("gaming.exec", new { cmd = "activate", index = index.ToString(CultureInfo.InvariantCulture) }, ui).ConfigureAwait(false);
                    for (int i = 0; i < 20; i++)   // the command switches on its own time
                    {
                        if ((await CallFeature("gaming.state", null, ui).ConfigureAwait(false))?["plans"]?[index]?["active"]?.GetValue<bool>() == true) return null;
                        await Task.Delay(250, CancellationToken.None).ConfigureAwait(false);
                    }
                    return Loc.Get("Assist_Set_NotTaken");
                }).ConfigureAwait(false);
            }
            case "driver_latency":
                // It listens and changes nothing: no question.
                return await running(new("latency", () => null), async () =>
                {
                    await CallFeature("latency.start", null, ui).ConfigureAwait(false);
                    try { while ((await CallFeature("latency.state", null, ui).ConfigureAwait(false))?["running"]?.GetValue<bool>() == true) await Task.Delay(1000, ct).ConfigureAwait(false); }
                    catch (OperationCanceledException) { await CallFeature("latency.stop", null, ui).ConfigureAwait(false); throw; }
                    return await ReadFeature("driver_latency", ui).ConfigureAwait(false);
                }).ConfigureAwait(false);
            default: return Fail("unknown feature");
        }
    }
}
