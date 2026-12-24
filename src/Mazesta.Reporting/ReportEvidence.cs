using System.Text; using System.Text.RegularExpressions;
namespace Mazesta.Reporting;

/// <summary>One line of a test's evidence as the reader sees it; <paramref name="Latin"/>: still the executor's own English, shown left to right.</summary>
public sealed record EvidenceLine(string Text, bool Latin);

/// <summary>
/// A test's evidence laid out to be read: one boxed block with a clear start and end, and inside it what needs attention, what was checked,
/// the drives as tables, how the test was run, and last (small) what the program itself used. Nothing the tiles above it do not already show
/// is left out, and a part whose form is not recognised is kept exactly as written.
/// </summary>
internal static class ReportEvidence
{
    private const RegexOptions O = RegexOptions.Compiled | RegexOptions.CultureInvariant;
    private static readonly Regex Warning = new(@"^(needs attention|health declining|not tested|wrong results|GPU error|I/O error|WHEA logged|Windows logged|not proof|no reply|try another)|could not be read|\b[1-9]\d* (wrong|differed)|[1-9]\d* short read|read back wrong|refused|not every pattern|still wrong|first mismatch|first faded", O);
    private static readonly Regex Result = new(@"\bwrong\b|differed|verified|blocks|every (core|pass)|compared|passes=|tested=|held=\d+ MiB|frames=|check frames=|ran on \d|hot spot above|peak core|residual|locked in RAM|installed RAM tested|lost=|latency|jitter|FPS|dispatches=|core visits=|multiplies=|work per visit", O);
    private static readonly Regex Drive = new(@"^(?<name>.+?)(?: S/N (?<serial>.+?))?: (?<status>Healthy|Warning|Unhealthy|Unknown)(?<facts>(, .+)?)$", O);
    private static readonly Regex Nvme = new(@"^(?<name>.+) NVMe log: critical warning (?<warn>.+), media errors (?<media>\d+), spare (?<spare>\d+)% \(threshold (?<th>\d+)%\), used (?<used>\d+)%, unsafe shutdowns (?<unsafe>\d+), error-log entries (?<log>\d+)$", O);
    private static readonly Regex DriveAt = new(@"^drive (?<d>\S+)$", O);
    private static readonly Regex Wear = new(@"wear (\d+)%", O), Temp = new(@"(\d+) °C(?: \(max (\d+) °C\))?", O), Hours = new(@"power-on (\d+) h", O), Bad = new(@"sectors (\d+)", O), Uncorrected = new(@"write errors ([\d-]+)/([\d-]+)", O), Verified = new(@"^verified (\d+) MiB in (\d+) pass", O);

    /// <summary>The parts of a detail, cut at ";" and new lines, but not inside brackets.</summary>
    internal static IEnumerable<string> Split(string detail)
    {
        int depth = 0, from = 0;
        for (int i = 0; i <= detail.Length; i++)
        {
            char c = i < detail.Length ? detail[i] : '\n';
            if (c == '(') depth++; else if (c == ')') depth = Math.Max(0, depth - 1);
            else if (c == '\n' || (c == ';' && depth == 0)) { if (detail[from..i].Trim() is { Length: > 0 } p) yield return p; from = i + 1; depth = 0; }
        }
    }

    /// <summary>A benchmark's settings line, "label: value · label: value", as pairs; null for anything else.</summary>
    private static List<(string Label, string Value)>? Settings(string part)
    {
        var pieces = part.Split(" · ");
        if (pieces.Length < 2 || !pieces.All(p => p.IndexOf(": ", StringComparison.Ordinal) is > 0 and < 40)) return null;
        return [.. pieces.Select(p => (p[..p.IndexOf(": ", StringComparison.Ordinal)], p[(p.IndexOf(": ", StringComparison.Ordinal) + 2)..]))];
    }

    /// <summary>A long line cut at its commas, leaving brackets whole; a short one as it is.</summary>
    private static IEnumerable<string> Facts(string line)
    {
        if (line.Length <= 90) { yield return line; yield break; }
        int depth = 0, from = 0;
        for (int i = 0; i < line.Length; i++)
        {
            if (line[i] == '(') depth++; else if (line[i] == ')') depth = Math.Max(0, depth - 1);
            else if (depth == 0 && line[i] == ',' && i + 1 < line.Length && line[i + 1] == ' ') { yield return line[from..i].Trim(); from = i + 2; }
        }
        yield return line[from..].Trim();
    }

    private static bool Short(string html) => html.Length <= 70;

    internal static void Write(StringBuilder b, IReadOnlyList<string> parts, ReportText w, Func<string, IReadOnlyList<EvidenceLine>>? explain, Func<string?, string> escape)
    {
        if (parts.Count == 0) return;
        string E(string? s) => escape(s);
        string Lt(string? s) => $"<bdi class=\"lt\">{E(s)}</bdi>";
        var warn = new List<string>(); var results = new List<string>(); var method = new List<string>(); var own = new List<string>(); var setup = new List<string>();
        var drives = new List<Match>(); var logs = new List<Match>(); var passes = new List<(string Drive, string Mib, string Count)>(); string? at = null;
        foreach (var part in parts)
        {
            if (Settings(part) is { } settings) setup.AddRange(settings.Select(s => $"<span><i>{E(s.Label)}</i><bdi class=\"lt\">{E(s.Value)}</bdi></span>"));
            else if (Nvme.Match(part) is { Success: true } n) logs.Add(n);
            else if (Drive.Match(part) is { Success: true } d) drives.Add(d);
            else if (DriveAt.Match(part) is { Success: true } da) at = da.Groups["d"].Value.TrimEnd('\\');
            else if (at is not null && Verified.Match(part) is { Success: true } v) passes.Add((at, v.Groups[1].Value, v.Groups[2].Value));
            else
            {
                // A benchmark (it has run settings) passes nothing: its lines are how it was run.
                var list = part.StartsWith("Mazesta's own load", StringComparison.Ordinal) ? own : Warning.IsMatch(part) ? warn : setup.Count == 0 && Result.IsMatch(part) ? results : method;
                foreach (var line in explain?.Invoke(part) ?? [new(part, true)])
                {
                    // A long sentence of the executor's own English is one fact to a line, not a paragraph.
                    foreach (var html in line.Latin ? Facts(line.Text).Select(Lt) : [E(line.Text)])
                        if (!list.Contains(html)) list.Add(html);   // a method line repeated for each drive is said once
                }
            }
        }

        b.Append("<div class=\"ev\"><div class=\"ev-h\">").Append(ReportLook.Ico("flask")).Append(E(w.Detail)).Append("</div>");
        void Row(string cls, string title, string body) => b.Append("<div class=\"ev-r ").Append(cls).Append("\"><b>").Append(ReportLook.Ico(cls switch { "warn" => "alert", "ok" => "check", "drive" => "drive", "own" => "apps", _ => "sliders" })).Append(E(title)).Append("</b><div>").Append(body).Append("</div></div>");
        void List(string cls, string title, List<string> items) { if (items.Count > 0) Row(cls, title, "<ul" + (items.Count > 3 && items.All(Short) ? " class=\"two\"" : "") + ">" + string.Concat(items.Select(x => x.StartsWith("<bdi", StringComparison.Ordinal) ? "<li dir=\"ltr\">" + x + "</li>" : "<li>" + x + "</li>")) + "</ul>"); }
        string Table(string[] head, IEnumerable<string[]> rows) => "<table><thead><tr>" + string.Concat(head.Select(h => "<th>" + E(h) + "</th>")) + "</tr></thead><tbody>"
            + string.Concat(rows.Select(r => "<tr>" + string.Concat(r.Select(c => "<td>" + c + "</td>")) + "</tr>")) + "</tbody></table>";
        string Or(Group g, string unit = "") => g.Success && g.Value != "-" ? Lt(g.Value + unit) : "—";

        if (setup.Count > 0) Row("how", w.EvSetup, "<div class=\"kv\">" + string.Concat(setup) + "</div>");
        List("warn", w.EvWarn, warn);
        if (drives.Count > 0) Row("drive", w.EvDrives, Table([w.Drive, w.Health, w.EvLife, w.EvTemp, w.EvHours, w.EvBad], drives.Select(d =>
        {
            string facts = d.Groups["facts"].Value; var wear = Wear.Match(facts); var temp = Temp.Match(facts); var bad = Bad.Match(facts); var un = Uncorrected.Match(facts);
            int? used = wear.Success ? int.Parse(wear.Groups[1].Value) : null;
            string status = DriveHealthWords.Verdict(d.Groups["status"].Value, used)!;
            return new[]
            {
                Lt(d.Groups["name"].Value), $"<span class=\"badge {(status == "Healthy" ? "Good" : status == "Unhealthy" ? "Problem" : "Attention")}\">{E(w.HealthName(status))}</span>",
                used is { } u ? Lt($"{Math.Clamp(100 - u, 0, 100)} %") : "—",
                temp.Success ? Lt($"{temp.Groups[1].Value} °C" + (temp.Groups[2].Success ? $" / {temp.Groups[2].Value} °C" : "")) : "—",
                Or(Hours.Match(facts).Groups[1]),
                bad.Success ? Lt(bad.Groups[1].Value) : un.Success ? Lt($"{un.Groups[1].Value}/{un.Groups[2].Value}") : "—",
            };
        })));
        if (logs.Count > 0) Row("drive", w.EvNvme, Table([w.Drive, w.EvCritical, w.EvMedia, w.EvSpare, w.EvUsed, w.EvUnsafe, w.EvLog], logs.Select(n => new[]
        {
            Lt(n.Groups["name"].Value), n.Groups["warn"].Value == "none" ? E(w.EvNone) : Lt(n.Groups["warn"].Value), Or(n.Groups["media"]), Lt($"{n.Groups["spare"].Value}% ({n.Groups["th"].Value}%)"), Or(n.Groups["used"], "%"), Or(n.Groups["unsafe"]), Or(n.Groups["log"]),
        })));
        if (passes.Count > 0) Row("ok", w.EvResult, Table([w.Drive, w.EvVerified, w.EvPasses], passes.Select(p => new[] { Lt(p.Drive), Lt(p.Mib + " MiB"), Lt(p.Count) })));
        List("ok", w.EvResult, results);
        List("how", w.EvMethod, method);
        List("own", w.EvOwn, own);
        b.Append("</div>");
    }

    /// <summary>Quieter than the figures above it: the reader who wants the proof finds it, the others pass over it.</summary>
    internal const string Css = """

.ev{margin:4px 14px 12px;border:1px solid var(--line);border-radius:12px;overflow:hidden;font-size:11.5px;line-height:1.6;color:var(--soft)}
.ev-h{display:flex;align-items:center;gap:7px;background:var(--inner);color:var(--ink);font-weight:700;padding:3px 11px;break-after:avoid}
.ev-r{--e:var(--mute);display:grid;grid-template-columns:122px 1fr;border-top:1px solid var(--line)}.ev-r>b{display:flex;gap:6px;padding:4px 11px;color:var(--e);background:var(--panel)}.ev-r>b .ico{margin-top:.2em}.ev-r>div{padding:3px 11px;min-width:0;overflow-x:auto}
.ev-r.warn{--e:var(--bad)}.ev-r.warn>b{background:var(--bad-b)}.ev-r.ok{--e:var(--ok)}.ev-r.drive{--e:#b85410}.ev-r.own{color:var(--mute);font-size:11px}
.ev ul{margin:0;padding:0;list-style:none}.ev ul.two{columns:2;column-gap:28px}.ev li{break-inside:avoid;overflow-wrap:anywhere;border-bottom:1px solid var(--inner);padding:1px 0}.ev li:last-child{border-bottom:0}.ev li[dir=ltr]{text-align:left}
.ev .kv{display:flex;flex-wrap:wrap;gap:3px 6px;padding:2px 0}.ev .kv span{border:1px solid var(--line);border-radius:6px;padding:0 7px}.ev .kv i{font-style:normal;color:var(--mute);margin-inline-end:5px}.ev .kv bdi{font-weight:600;color:var(--ink)}
.ev table{font-size:11px}.ev th,.ev td{padding:2px 7px}.ev th{font-size:11px;white-space:nowrap;background:none}.ev .badge{font-size:11px}.ev tbody tr:last-child td{border-bottom:0}
@media(max-width:640px){.ev-r{grid-template-columns:1fr}.ev ul.two{columns:1}}
""";
}
