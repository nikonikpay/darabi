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
    private static readonly Regex Warning = new(@"^(needs attention|health declining|not tested|wrong results|GPU error|I/O error|WHEA logged|Windows logged|not proof|no reply|try another)|could not be read|\b[1-9]\d* (wrong|differed)|[1-9]\d* short read|read back wrong|refused|not every pattern|under the half|still wrong|first mismatch|first faded", O);
    private static readonly Regex Result = new(@"\bwrong\b|differed|verified|blocks|every (core|pass)|compared|passes=|tested=|frames=|check frames=|ran on \d|hot spot above|peak core|residual|locked in RAM|installed RAM tested|lost=|latency|jitter|FPS|dispatches=|core visits=|multiplies=|work per visit", O);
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

    internal static void Write(StringBuilder b, IReadOnlyList<string> parts, ReportText w, Func<string, IReadOnlyList<EvidenceLine>>? explain, Func<string?, string> escape)
    {
        if (parts.Count == 0) return;
        string E(string? s) => escape(s);
        string Lt(string? s) => $"<bdi class=\"lt\">{E(s)}</bdi>";
        var warn = new List<string>(); var results = new List<string>(); var method = new List<string>(); var own = new List<string>();
        var drives = new List<Match>(); var logs = new List<Match>(); var passes = new List<(string Drive, string Mib, string Count)>(); string? at = null;
        foreach (var part in parts)
        {
            if (Nvme.Match(part) is { Success: true } n) logs.Add(n);
            else if (Drive.Match(part) is { Success: true } d) drives.Add(d);
            else if (DriveAt.Match(part) is { Success: true } da) at = da.Groups["d"].Value.TrimEnd('\\');
            else if (at is not null && Verified.Match(part) is { Success: true } v) passes.Add((at, v.Groups[1].Value, v.Groups[2].Value));
            else
            {
                var list = part.StartsWith("Mazesta's own load", StringComparison.Ordinal) ? own : Warning.IsMatch(part) ? warn : Result.IsMatch(part) ? results : method;
                foreach (var line in explain?.Invoke(part) ?? [new(part, true)])
                {
                    string html = line.Latin ? Lt(line.Text) : E(line.Text);
                    if (!list.Contains(html)) list.Add(html);   // a method line repeated for each drive is said once
                }
            }
        }

        b.Append("<div class=\"ev\"><div class=\"ev-h\">").Append(Ico("check")).Append(E(w.Detail)).Append("</div>");
        void Row(string cls, string title, string body) => b.Append("<div class=\"ev-r ").Append(cls).Append("\"><b>").Append(E(title)).Append("</b><div>").Append(body).Append("</div></div>");
        void List(string cls, string title, List<string> items) { if (items.Count > 0) Row(cls, title, "<ul" + (items.Count > 3 ? " class=\"two\"" : "") + ">" + string.Concat(items.Select(x => "<li>" + x + "</li>")) + "</ul>"); }
        string Table(string[] head, IEnumerable<string[]> rows) => "<table><thead><tr>" + string.Concat(head.Select(h => "<th>" + E(h) + "</th>")) + "</tr></thead><tbody>"
            + string.Concat(rows.Select(r => "<tr>" + string.Concat(r.Select(c => "<td>" + c + "</td>")) + "</tr>")) + "</tbody></table>";
        string Or(Group g, string unit = "") => g.Success && g.Value != "-" ? Lt(g.Value + unit) : "—";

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

    private static string Ico(string name) => ReportHtml.Ico(name);

    internal const string Css = @"
.ev{margin:4px 14px 12px;border:1.5px solid #c3ccd9;border-radius:8px;overflow:hidden;font-size:12px;line-height:1.65}
.ev-h{display:flex;align-items:center;gap:6px;background:#201E1E;color:#FDD400;font-weight:700;padding:3px 10px;break-after:avoid}
.ev-r{display:grid;grid-template-columns:96px 1fr;border-top:1px solid #dfe4ec;break-inside:avoid}
.ev-r>b{padding:4px 9px;font-size:11.5px;border-inline-start:4px solid var(--e);background:var(--eb);color:var(--e)}
.ev-r>div{padding:3px 10px;min-width:0;overflow-x:auto}
.ev-r.warn{--e:#a11a1a;--eb:#fdecec} .ev-r.ok{--e:#146c2e;--eb:#eaf7ee} .ev-r.drive{--e:#1d4fb8;--eb:#eaf0fd} .ev-r.how{--e:#4a5566;--eb:#f2f4f7} .ev-r.own{--e:#7a8594;--eb:#fafbfc;color:#6b7686;font-size:11px}
.ev ul{margin:0;padding-inline-start:16px} .ev ul.two{columns:2;column-gap:28px} .ev li{break-inside:avoid;overflow-wrap:anywhere}
.ev table{font-size:11.5px} .ev th,.ev td{padding:2px 7px} .ev th{font-size:11px;white-space:nowrap} .ev tbody tr:nth-child(even){background:#f8f9fb} .ev tbody tr:last-child td{border-bottom:0}
@media(max-width:640px){.ev-r{grid-template-columns:1fr} .ev ul.two{columns:1}}";
}
