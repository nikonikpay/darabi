using System.Text.RegularExpressions;
namespace Mazesta.Reporting;

/// <summary>What the report, its summary and the before/after page share: the app's cream palette, its line icons (the drawings of wwwroot/js/ui.js) and the embedded font.</summary>
internal static class ReportLook
{
    /// <summary>Raised when the look changes, so a report saved with an earlier one is drawn again when it is opened (<see cref="ReportStore.EnsureLook"/>).</summary>
    internal const string Marker = "<meta name=\"mazesta-look\" content=\"2\">";

    private static readonly Dictionary<string, string> Paths = new()
    {
        ["cpu"] = "M7 7h10v10H7zM10 10h4v4h-4zM9 3v4M15 3v4M9 17v4M15 17v4M3 9h4M3 15h4M17 9h4M17 15h4",
        ["gpu"] = "M2 6h20v11H2zM5 17v3M9 17v3M9.5 11.5a2.5 2.5 0 1 0 5 0 2.5 2.5 0 1 0-5 0M17 9.5h2M17 13.5h2",
        ["ram"] = "M3 7h18v9H3zM6 16v3M10 16v3M14 16v3M18 16v3M7 10h2v3H7zM11 10h2v3h-2zM15 10h2v3h-2z",
        ["drive"] = "M3 13h18v6H3zM3 13l3-8h12l3 8M17 16h.01M7 16h5",
        ["net"] = "M12 3a9 9 0 1 0 0 18 9 9 0 1 0 0-18M3 12h18M12 3c3.5 3.5 3.5 14.5 0 18M12 3c-3.5 3.5-3.5 14.5 0 18",
        ["board"] = "M4 4h16v16H4zM8 8h5v5H8zM16 8v2M16 13v2M8 16h8",
        ["win"] = "M3 5h18v11H3zM8 20h8M12 16v4",
        ["power"] = "M13 2 4 14h7l-1 8 9-12h-7z",
        ["fan"] = "M12 13.2a1.2 1.2 0 1 0 0-2.4 1.2 1.2 0 0 0 0 2.4M12 10.8C10.2 7.5 10.4 4 12.6 3.4c2.1-.6 3.4 2.2 1.2 5.6M13.2 12c3.7-.4 6.8 1.3 6.9 3.6.1 2.1-2.9 2.7-6.2.5M12 13.2c.4 3.7-1.7 6.6-4 6.4-2.1-.2-2.3-3.2.2-6.1M10.8 12C7.5 13.8 4 13.6 3.4 11.4c-.6-2.1 2.2-3.4 5.6-1.2",
        ["time"] = "M12 3a9 9 0 1 0 0 18 9 9 0 1 0 0-18M12 7v5l3 3",
        ["temp"] = "M14 14.8V5a2 2 0 0 0-4 0v9.8a4 4 0 1 0 4 0zM12 9v7",
        ["clock"] = "M3 12h4l2.5-6 4 12 2.5-6H21",
        ["load"] = "M3.5 17.5a9.5 9.5 0 1 1 17 0M12 14l4-4.5",
        ["fps"] = "M3 5h18v14H3zM10 9l5 3-5 3z",
        ["volt"] = "M9 3v5M15 3v5M6 8h12v3a6 6 0 0 1-12 0zM12 17v4",
        ["mem"] = "M12 3 3 8l9 5 9-5zM3 13l9 5 9-5",
        ["score"] = "M8 4h8v5a4 4 0 0 1-8 0zM8 6H4v2a4 4 0 0 0 4 4M16 6h4v2a4 4 0 0 1-4 4M12 13v4M8 21h8M10 17h4v4h-4z",
        ["other"] = "M4 4v16h16M7 15l4-5 3 3 5-6",
        ["check"] = "M5 12.5l4.5 4.5L19 7.5",
        ["x"] = "M6 6l12 12M18 6 6 18",
        ["alert"] = "M12 3 2 20h20zM12 9.5v4.5M12 17h.01",
        ["wait"] = "M6 3h12M6 21h12M7 3v3a5 5 0 0 0 10 0V3M7 21v-3a5 5 0 0 1 10 0v3",
        ["dash"] = "M6 12h12",
        ["bug"] = "M8 8a4 4 0 0 1 8 0v8a4 4 0 0 1-8 0zM8 12H3M21 12h-5M5 6l3 2M19 6l-3 2M5 19l3-3M19 19l-3-3",
        ["shield"] = "M12 3 4 6v6c0 4.5 3.2 8 8 9 4.8-1 8-4.5 8-9V6zM9 12l2 2 4-4",
        ["doc"] = "M7 3h7l5 5v13H7zM14 3v5h5",
        ["rows"] = "M8 6h13M8 12h13M8 18h13M3 6h.01M3 12h.01M3 18h.01",
        ["wrench"] = "M14.7 6.3a4 4 0 0 0-5.4 5.4L3 18l3 3 6.3-6.3a4 4 0 0 0 5.4-5.4l-2.6 2.6-2.4-.6-.6-2.4z",
        ["flask"] = "M9 3h6M10 3v6L4.5 18.5A1.7 1.7 0 0 0 6 21h12a1.7 1.7 0 0 0 1.5-2.5L14 9V3M7 15h10",
        ["sliders"] = "M4 6h10M18 6h2M4 12h4M12 12h8M4 18h12M20 18h0M14 4v4M8 10v4M16 16v4",
        ["apps"] = "M4 4h7v7H4zM13 4h7v7h-7zM4 13h7v7H4zM13 13h7v7h-7z",
        ["bulb"] = "M9 18h6M10 21h4M12 3a6 6 0 0 0-3.6 10.8c.6.5 1 1.2 1.1 2.2h5c.1-1 .5-1.7 1.1-2.2A6 6 0 0 0 12 3z",
    };
    // As in the app: the closed shapes of the line drawing get a soft fill of the same colour under it.
    private static readonly Dictionary<string, string> Drawn = Paths.ToDictionary(p => p.Key, p =>
    {
        string fill = string.Concat(Regex.Split(p.Value, "(?=M)").Where(s => Regex.IsMatch(s, @"z|a[\d. ]+0 1 [01] ")));
        return "<svg class=\"ico\" viewBox=\"0 0 24 24\" aria-hidden=\"true\">" + (fill.Length > 0 ? $"<path class=\"duo\" d=\"{fill}\"/>" : "") + $"<path d=\"{p.Value}\"/></svg>";
    });
    internal static string Ico(string name) => Drawn[name];

    /// <summary>The part a test or benchmark works, from its id ("cpu.stress", "bench.gpu.rt"): its icon, and the colour that part has everywhere in the app.</summary>
    internal static string PartOf(string id) => id.Split('.', '|').Select(p => p switch
    {
        "cpu" => "cpu", "memory" or "ram" => "ram", "gpu" or "ai" => "gpu", "storage" or "disk" or "drive" => "drive", "network" or "net" => "net", "power" => "power", "system" or "windows" => "win", _ => null,
    }).FirstOrDefault(p => p is not null) ?? "check";
    internal static string PartColor(string part) => part switch { "cpu" => "#1f64c4", "gpu" => "#6d3fc4", "ram" => "#0a7f8c", "drive" => "#b85410", "net" => "#c0307d", "board" => "#7a6a45", "power" => "#a67800", _ => "#4a6482" };
    internal static string PartTile(string part) => $"<span class=\"pt\" style=\"--c:{PartColor(part)}\">{Ico(part)}</span>";

    internal static string Face(ReportFont? f) => (f is null ? "" :
        $"@font-face{{font-family:'{f.Family}';font-weight:400;src:url(data:font/ttf;base64,{Convert.ToBase64String(f.Regular)}) format('truetype')}}" +
        $"@font-face{{font-family:'{f.Family}';font-weight:700;src:url(data:font/ttf;base64,{Convert.ToBase64String(f.Bold)}) format('truetype')}}")
        + "body{font-family:" + (f is null ? "" : $"'{f.Family}',") + "Tahoma,'Segoe UI',sans-serif}" + Base;

    /// <summary>Cream on screen; on paper the sheet itself is white and only the panels keep their tint (the summary, made to be printed, has them white as well).</summary>
    private const string Base = """

:root{--ground:#e2dfd3;--sheet:#fdfcf7;--panel:#f3f1e8;--inner:#e9e6db;--line:#dcd8ca;--ink:#1c2024;--soft:#3b4046;--mute:#595e63;--yellow:#ffd533;--gold:#765000;--dark:#1d1d1b;--ok:#0a6b54;--ok-b:#e3f0e8;--bad:#a82f17;--bad-b:#f9e4dd;--warn:#7d5200;--warn-b:#fbeec9}
*{box-sizing:border-box;-webkit-print-color-adjust:exact;print-color-adjust:exact}body{margin:0;background:var(--ground);color:var(--ink)}h1,h2,h3,h4,p{margin:0}
.lt,svg text{font-family:Bahnschrift,'Segoe UI',Arial,sans-serif;font-variant-numeric:tabular-nums}.lt{direction:ltr;unicode-bidi:isolate}
.ico{width:1.2em;height:1.2em;flex:none;vertical-align:-.25em;fill:none;stroke:currentColor;stroke-width:1.8;stroke-linecap:round;stroke-linejoin:round}.ico .duo{fill:currentColor;stroke:none;opacity:.16}
.pt{display:grid;place-items:center;flex:none;width:34px;height:34px;border-radius:11px;color:var(--c);background:color-mix(in srgb,var(--c) 15%,var(--sheet))}.pt .ico{width:21px;height:21px}
.key{display:grid;place-items:center;flex:none;width:34px;height:34px;border-radius:11px;color:var(--yellow);background:var(--dark)}.key .ico{width:20px;height:20px}
.mark{display:flex;flex:none;width:104px;padding:10px 13px;border-radius:12px;background:var(--yellow)}.logo{display:block;width:100%;height:auto}
.badge{display:inline-flex;align-items:center;gap:4px;border-radius:7px;padding:1px 8px;font-weight:700;white-space:nowrap;color:var(--mute);background:var(--inner)}.badge .ico{stroke-width:2.4}
@media print{:root{--sheet:#fff}body{background:#fff}}
""";
}
