using System.Globalization; using System.Text; using Mazesta.Core.Hardware; using Mazesta.Core.Inventory;
namespace Mazesta.Reporting;

/// <summary>A font to embed so the file looks the same on any machine (regular and bold TTF bytes).</summary>
public sealed record ReportFont(string Family, byte[] Regular, byte[] Bold);

/// <summary>The complete human report: one self-contained, offline HTML file (no scripts, no external requests) that is also what the PDF is printed from.</summary>
public static class ReportHtml
{
    private static readonly CultureInfo Inv = ReportFormat.Inv;
    // Not WebUtility.HtmlEncode: it turns every non-ASCII character (all of the Persian text) into a numeric entity.
    private static string E(string? s) => (s ?? "").Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;").Replace("'", "&#39;");
    private static string Lt(string? s) => $"<bdi class=\"lt\">{E(s)}</bdi>";

    /// <summary>A name as it reads: Persian in the page's own font and direction, anything else as a Latin run.</summary>
    private static string Name(string s) => s.Any(c => c is >= '\u0600' and <= '\u06FF') ? $"<bdi>{E(s)}</bdi>" : Lt(s);

    public static string Write(SessionReport r, ReportFont? font = null, ReportText? wording = null, Func<string, IReadOnlyList<EvidenceLine>>? explain = null)
    {
        var w = wording ?? ReportText.Persian;
        var b = new StringBuilder(32 * 1024);
        b.Append("<!DOCTYPE html><html lang=\"").Append(w.Language).Append("\" dir=\"").Append(w.IsRtl ? "rtl" : "ltr").Append("\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">")
         .Append("<meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; style-src 'unsafe-inline'; script-src 'unsafe-inline'; font-src data:; img-src data:\">")
         .Append(ReportLook.Marker).Append("<title>").Append(E(w.TitleOf(r.Kind))).Append(" — ").Append(E(r.ShopName)).Append("</title><style>").Append(Css(font)).Append("</style></head><body><main>");
        Header(b, r, w); Summary(b, r, w); WorkDone(b, r, w); Findings(b, r, w);
        Tests(b, r, w, explain);
        if (r.Kind == ReportKind.Benchmark) { Benchmarks(b, r, w, explain); Sensors(b, r, w); } else { Sensors(b, r, w); Benchmarks(b, r, w, explain); }   // the report's subject first
        Machine(b, r.Machine, w, r.Findings);
        b.Append("<footer>").Append(E(w.Footer)).Append("<br>").Append(Lt($"Mazesta Test {r.AppVersion} · {r.Id}")).Append("</footer></main>").Append(b.ToString().Contains("data-dur=") ? "<script>" + ChartJs + "</script>" : "").Append("</body></html>");
        return b.ToString();
    }

    /// <summary>The before/after page (spec 4.4) for two reports of the same machine: each test's outcome on both sides, each sensor's average and
    /// maximum with the change, and each benchmark number with the change. A value one side did not measure is written as such, never as 0,
    /// and changes are shown with their sign only - whether higher is better depends on the metric, so nothing is coloured as good or bad.</summary>
    public static string WriteComparison(SessionReport before, SessionReport after, ReportComparison c, ReportFont? font = null, ReportText? wording = null)
    {
        var w = wording ?? ReportText.Persian; var b = new StringBuilder(16 * 1024);
        string N(double? v, string unit) => v is { } x ? Lt(Units.FormatMeasured(x, unit, 1)) : E(w.NotMeasured);
        string D(double? v, string unit) => v is { } x ? Lt((x > 0 ? "+" : "") + Units.FormatMeasured(x, unit, 1)) : "";
        string O(ReportOutcome? o) => o is { } x ? $"<span class=\"badge {x}\">{Ico(OutcomeIcon(x))}{E(w.OutcomeName(x))}</span>" : E(w.NotMeasured);
        void Head(params string[] columns) { b.Append("<table><thead><tr>"); foreach (var col in columns) b.Append("<th>").Append(E(col)).Append("</th>"); b.Append("</tr></thead><tbody>"); }

        b.Append("<!DOCTYPE html><html lang=\"").Append(w.Language).Append("\" dir=\"").Append(w.IsRtl ? "rtl" : "ltr").Append("\"><head><meta charset=\"utf-8\">")
         .Append("<meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; style-src 'unsafe-inline'; font-src data:; img-src data:\">")
         .Append("<title>").Append(E(w.CompareTitle)).Append(" — ").Append(E(after.ShopName)).Append("</title><style>").Append(Css(font)).Append("</style></head><body><main>")
         .Append(Band(w.CompareTitle, after.ShopName,
            after.ServiceNumber is { } service ? ("doc", $"<b>{w.ServiceNumber}: {Lt(service)}</b>") : null,
            ("time", w.Before + ": " + Lt(ReportFormat.Stamp(before.StartedAt) + " · " + before.Id)), ("time", w.After + ": " + Lt(ReportFormat.Stamp(after.StartedAt) + " · " + after.Id))));
        if (c.Tests.Count > 0)
        {
            b.Append(Section("flask", w.Results)); Head(w.Name, w.Before, w.After);
            foreach (var t in c.Tests) b.Append("<tr><td>").Append(E(t.Name)).Append("</td><td>").Append(O(t.Before)).Append("</td><td>").Append(O(t.After)).Append("</td></tr>");
            b.Append("</tbody></table>");
        }
        if (c.Sensors.Count > 0)
        {
            b.Append(Section("clock", w.Sensors)); Head(w.Sensor, $"{w.Avg} · {w.Before}", $"{w.Avg} · {w.After}", w.Change, $"{w.Max} · {w.Before}", $"{w.Max} · {w.After}", w.Change);
            foreach (var s in c.Sensors)
                b.Append("<tr><td>").Append(Lt(s.Name)).Append("</td><td>").Append(N(s.AverageBefore, s.Unit)).Append("</td><td>").Append(N(s.AverageAfter, s.Unit)).Append("</td><td>").Append(D(s.AverageDelta, s.Unit))
                 .Append("</td><td>").Append(N(s.MaxBefore, s.Unit)).Append("</td><td>").Append(N(s.MaxAfter, s.Unit)).Append("</td><td>").Append(D(s.MaxDelta, s.Unit)).Append("</td></tr>");
            b.Append("</tbody></table>");
        }
        if (c.Benchmarks.Count > 0)
        {
            b.Append(Section("score", w.Benchmarks)); Head(w.Benchmarks, w.Metric, w.Before, w.After, w.Change);
            foreach (var m in c.Benchmarks)
            {
                string percent = m.Delta is { } d && m.Before is { } before0 && before0 != 0 ? $" ({(d > 0 ? "+" : "")}{(d / before0 * 100).ToString("F1", Inv)}%)" : "";
                b.Append("<tr><td>").Append(E(m.Benchmark)).Append("</td><td>").Append(E(m.Metric)).Append("</td><td>").Append(N(m.Before, m.Unit)).Append("</td><td>").Append(N(m.After, m.Unit))
                 .Append("</td><td>").Append(D(m.Delta, m.Unit)).Append(percent.Length > 0 ? Lt(percent) : "").Append("</td></tr>");
            }
            b.Append("</tbody></table>");
        }
        Machine(b, after.Machine, w, after.Findings);
        b.Append("<footer>").Append(E(w.Footer)).Append("</footer></main></body></html>");
        return b.ToString();
    }

    // In print a head keeps room for the first row under it (padding, taken back by the margin): Chromium does not hold a grid to the head above it with break-after.
    private static string Css(ReportFont? f) => ReportLook.Face(f) + FullCss + ReportEvidence.Css;
    private const string FullCss = """

@page{size:A4;margin:12mm}body{font-size:13.5px;line-height:1.7}
main{max-width:940px;margin:24px auto;background:var(--sheet);padding:28px 32px;border-radius:20px}small{font-size:12px;color:var(--mute)}
.top{display:flex;align-items:center;flex-wrap:wrap;gap:12px 16px;padding:14px 16px;border-radius:16px;background:var(--dark);color:#f2f0e9}.top .mark{width:112px}.top .title{flex:1 1 200px}.top h1{font-size:21px;line-height:1.5}.top small{color:#c0bdb3}.top .meta{display:grid;gap:1px;font-size:12px;color:#dcd9cf}.top .meta .ico{color:var(--yellow);margin-inline-end:6px}
.sec{display:flex;align-items:center;gap:10px;margin:24px 0 10px}h2{font-size:18px}h2+.note,.sec+.note{margin:-4px 0 10px;font-size:12.5px;color:var(--mute)}
.verdict{--v:var(--gold);--vb:var(--panel);display:flex;align-items:center;gap:14px;margin:14px 0 10px;padding:14px 16px;border-radius:16px;color:var(--v);background:var(--vb);border:1px solid color-mix(in srgb,var(--v) 26%,var(--vb))}.verdict.Passed{--v:var(--ok);--vb:var(--ok-b)}.verdict.Failed{--v:var(--bad);--vb:var(--bad-b)}.verdict.Incomplete{--v:var(--warn);--vb:var(--warn-b)}.vi{display:grid;place-items:center;flex:none;width:48px;height:48px;border-radius:14px;background:var(--v);color:var(--sheet)}.vi .ico{width:28px;height:28px}.verdict b{display:block;font-size:18px;line-height:1.6}.verdict p{color:var(--soft);font-size:13px}
.cards{display:flex;flex-wrap:wrap;gap:8px}.card{flex:1 1 104px;display:flex;align-items:center;gap:9px;background:var(--panel);border:1px solid var(--line);border-radius:12px;padding:8px 12px}.card .ico{width:20px;height:20px;color:var(--mute)}.card b{display:block;font-size:20px;line-height:1.3;font-weight:600}.card span{display:block;color:var(--mute);font-size:12px;line-height:1.4}.card.ok .ico{color:var(--ok)}.card.bad{background:var(--bad-b);border-color:color-mix(in srgb,var(--bad) 30%,var(--bad-b))}.card.bad .ico{color:var(--bad)}.card.warn .ico{color:var(--warn)}
.glance{display:grid;grid-template-columns:1fr 1fr;gap:5px 10px}.glance a{display:flex;align-items:center;gap:8px;min-width:0;padding:4px 8px;border:1px solid var(--line);border-radius:10px;background:var(--panel);color:inherit;text-decoration:none;break-inside:avoid}.glance a:hover{background:var(--inner)}.glance a>b{flex:1;min-width:0;font-size:12.5px;line-height:1.5}.glance a>.lt{font-size:12px;color:var(--mute)}.glance .pt{width:26px;height:26px;border-radius:8px}.glance .pt .ico{width:16px;height:16px}
.badge{font-size:12px}.badge.Passed,.badge.Good{background:var(--ok-b);color:var(--ok)}.badge.Failed,.badge.Problem{background:var(--bad);color:#fff}.badge.Unsupported,.badge.Error,.badge.Inconclusive,.badge.Attention{background:var(--warn-b);color:var(--warn)}
.finding{display:flex;gap:11px;border:1px solid var(--line);border-radius:14px;background:var(--panel);padding:10px 12px;margin:8px 0;break-inside:avoid}.finding>div{flex:1;min-width:0}.fi{display:grid;place-items:center;flex:none;width:32px;height:32px;border-radius:10px;background:var(--inner);color:var(--soft)}.fi .ico{width:19px;height:19px}.finding.Problem{background:var(--bad-b);border-color:color-mix(in srgb,var(--bad) 30%,var(--bad-b))}.finding.Problem .fi{background:var(--bad);color:#fff}.finding.Attention{background:var(--warn-b);border-color:color-mix(in srgb,var(--warn) 30%,var(--warn-b))}.finding.Attention .fi,.finding.Attention .badge{background:var(--warn);color:#fff}
.finding.Good{padding:6px 12px;margin:5px 0;background:none;border-radius:10px;font-size:12.5px;line-height:1.6}.finding.Good .fi{width:24px;height:24px;border-radius:7px;background:var(--ok-b);color:var(--ok)}.finding.Good .fi .ico{width:15px;height:15px;stroke-width:2.6}
.measures{margin-top:3px;color:var(--soft);font-size:12px}.say{display:flex;gap:8px;margin-top:6px;padding:6px 10px;border-radius:9px;background:var(--warn-b);color:#4a3500;font-size:12.5px}.say .ico{color:var(--warn);margin-top:.25em}.finding .say{background:var(--sheet)}
table{width:100%;border-collapse:collapse}th,td{padding:6px 9px;border-bottom:1px solid var(--line);text-align:start;vertical-align:top}th{background:var(--panel);font-size:12px;color:var(--soft)}tr{break-inside:avoid}.spec th{width:28%;white-space:nowrap}.spec th .ico{margin-inline-end:8px;width:1.4em;height:1.4em}.sens{table-layout:fixed;font-size:12.5px}.sens th:first-child{width:28%}.sens .peak{width:30%}.sens td{overflow-wrap:anywhere}.sens small{font-size:11px}
.tcard{border:1px solid var(--line);border-radius:16px;margin:12px 0;overflow:hidden}.th{display:flex;gap:11px;align-items:center;flex-wrap:wrap;padding:10px 14px;background:var(--panel);border-bottom:1px solid var(--line)}.tcard.Failed .th{background:var(--bad-b)}.tn{flex:1 1 220px;min-width:0}.tn b{display:block;font-size:15px;line-height:1.5}.tn small{display:block;line-height:1.5}
.tm{display:flex;gap:6px;align-items:center;flex-wrap:wrap}.chip{display:inline-flex;align-items:center;gap:5px;background:var(--sheet);border:1px solid var(--line);border-radius:7px;padding:1px 8px;font-size:12px}.chip .ico{color:var(--mute)}.chip.bad{border-color:var(--bad);color:var(--bad)}.chip.bad .ico{color:inherit}
.tiles{display:grid;grid-template-columns:repeat(auto-fill,minmax(178px,1fr));gap:7px;padding:10px 14px 4px}.tile{display:flex;flex-direction:column;background:var(--panel);border-radius:10px;padding:6px 10px 7px;break-inside:avoid}.tl{display:flex;align-items:center;gap:7px;font-size:12px;line-height:1.5}.tl .ico{color:var(--c);width:17px;height:17px}.ts{color:var(--mute);font-size:10.5px;line-height:1.4}
.mid{display:flex;align-items:baseline;gap:7px;margin-top:auto}.mid b{font-size:17px;font-weight:600;line-height:1.5;white-space:nowrap}.mid span,.mm{font-size:10.5px;color:var(--mute)}.mm{display:flex;flex-wrap:wrap;justify-content:space-between;gap:0 8px;margin-top:4px;line-height:1.4}.mm bdi{color:var(--ink);font-size:11.5px}.tile.Score{background:var(--warn-b)}.tile.Score .mid b{font-size:20px}
.rng{position:relative;height:4px;border-radius:2px;background:color-mix(in srgb,var(--c) 24%,var(--sheet));margin-top:3px}.rng i{position:absolute;top:-3px;width:10px;height:10px;margin-inline-start:-5px;border-radius:50%;background:var(--c);border:2px solid var(--panel)}
.chips{display:flex;flex-wrap:wrap;gap:4px 6px;margin:4px 14px 8px;align-items:center;font-size:11.5px}.chips .cl{color:var(--mute)}.chips span{display:inline-flex;align-items:center;gap:5px;border:1px solid var(--line);border-radius:7px;padding:0 8px;color:var(--soft)}.chips span .ico{color:var(--c)}.chips span b{color:var(--ink);font-weight:600}.idle{margin:2px 14px 10px;font-size:11.5px;color:var(--mute)}
.charts{display:grid;grid-template-columns:1fr 1fr;gap:9px;margin-top:10px}.tcard .charts{margin:0;padding:6px 14px 10px}.chart{border:1px solid var(--line);border-radius:12px;padding:7px 10px;break-inside:avoid}.chart svg:not(.ico){width:100%;height:auto;display:block;direction:ltr}h3.cat,.chart h4{display:flex;align-items:center;gap:7px;font-size:13px}.cat .ico,.chart h4 .ico{color:var(--c);width:18px;height:18px}h3.cat{margin:16px 0 6px;font-size:14.5px;break-after:avoid}.chart h4 small{font-weight:400}
.lg{display:flex;flex-wrap:wrap;gap:2px 10px;margin-top:4px;font-size:11.5px;color:var(--soft)}.lg i{display:inline-block;width:12px;height:4px;border-radius:2px;margin-inline-end:5px;vertical-align:3px}.lg span{cursor:pointer;user-select:none;padding:1px 4px;border-radius:5px}.lg span:hover{background:var(--panel)}.lg span:focus-visible{outline:2px solid var(--gold)}.lg span.off{opacity:.4;text-decoration:line-through}.hint{font-size:11px;color:var(--mute)}
.lead{margin:4px 14px 6px;font-size:12.5px}.tcard>.say{margin:2px 14px 10px}.box{white-space:pre-wrap;background:var(--panel);border:1px solid var(--line);border-radius:12px;padding:10px 14px}footer{margin-top:24px;padding-top:10px;border-top:1px solid var(--line);color:var(--mute);font-size:11.5px}
@media print{.hint{display:none}.sec{break-inside:avoid;padding-bottom:210px;margin-bottom:-206px}.keep{break-inside:avoid;padding-bottom:130px;margin-bottom:-130px}main{margin:0;padding:0;max-width:none;border-radius:0}}
@media(max-width:640px){main{margin:0;padding:14px;border-radius:0}.charts,.glance{grid-template-columns:1fr}}
""";

    /// <summary>The dark band at the head of a page: the logo, what the page is, and the lines that say which run it is.</summary>
    private static string Band(string title, string shop, params (string Icon, string Html)?[] lines)
        => "<header class=\"top\"><span class=\"mark\">" + MazestaLogo.Svg("#1d1d1b", "logo") + "</span><div class=\"title\"><h1>" + E(title) + "</h1><small>" + E(shop) + "</small></div><div class=\"meta\">"
         + string.Concat(lines.OfType<(string Icon, string Html)>().Select(l => "<div>" + Ico(l.Icon) + l.Html + "</div>")) + "</div></header>";
    private static string Section(string icon, string title) => "<div class=\"sec\"><span class=\"key\">" + Ico(icon) + "</span><h2>" + E(title) + "</h2></div>";
    /// <summary>An advice line with its lamp.</summary>
    private static string Say(string text) => "<div class=\"say\">" + Ico("bulb") + "<div class=\"advice\">" + E(text).Replace("\n", "<br>") + "</div></div>";

    private static void Header(StringBuilder b, SessionReport r, ReportText w)
    {
        string service = r.ServiceNumber is { } number ? $"{w.ServiceNumber}: {Lt(number)}" : "", stage = w.StageOf(r.ServiceStage) is { } at ? E(at) : "";
        b.Append(Band(w.TitleOf(r.Kind), r.ShopName, service.Length + stage.Length > 0 ? ("doc", $"<b>{service}{(service.Length > 0 && stage.Length > 0 ? " · " : "")}{stage}</b>") : null,
            ("time", w.Started + ": " + Lt(ReportFormat.Stamp(r.StartedAt)) + " · " + w.Finished + ": " + Lt(ReportFormat.Stamp(r.FinishedAt))),
            ("wait", w.Duration + ": " + Lt(ReportFormat.Duration(r.DurationSeconds)) + " · " + w.ReportId + ": " + Lt(r.Id))));
    }

    private static void Summary(StringBuilder b, SessionReport r, ReportText w)
    {
        if (r.ShownVerdict is not { } verdict) { b.Append("<div class=\"verdict Benchmark\"><span class=\"vi\">").Append(Ico("score")).Append("</span><p>").Append(E(w.MeasurementsOnly)).Append("</p></div>"); return; }
        // Everything ran and nothing failed, but a drive is wearing out: that is not "the tests were not completed", and it is said as it is.
        var open = r.Tests.Where(t => t.ShownOutcome != ReportOutcome.Passed).ToList();
        bool attention = verdict == ReportVerdict.Incomplete && open.Count > 0 && open.All(t => t.Attention) || r.ShownNeedsAttention;
        var look = r.ShownNeedsAttention ? ReportVerdict.Incomplete : verdict;
        b.Append("<div class=\"verdict ").Append(look).Append("\"><span class=\"vi\">").Append(Ico(VerdictIcon(look, attention))).Append("</span><div><small>").Append(E(w.Verdict)).Append("</small><b>").Append(E(attention ? w.VerdictAttention : w.VerdictName(verdict))).Append("</b>");
        // Which test failed, or what needs attention, is said here and not left to be looked for below.
        var reasons = look == ReportVerdict.Failed ? r.Tests.Where(t => t.ShownOutcome == ReportOutcome.Failed).Select(t => t.Name)
            : attention ? r.Findings?.Where(f => f.Level is "Problem" or "Attention" && f.Subject is not null && f.Title.Length > 0).Select(f => f.Title) : null;
        if (string.Join(w.IsRtl ? "، " : ", ", reasons?.Distinct() ?? []) is { Length: > 0 } why) b.Append("<p>").Append(E(why)).Append("</p>");
        b.Append("</div></div><div class=\"cards\">");
        void Card(string icon, string cls, string label, int value) => b.Append("<div class=\"card ").Append(value > 0 ? cls : "").Append("\">").Append(Ico(icon)).Append("<div><b class=\"lt\">").Append(value.ToString(Inv)).Append("</b><span>").Append(E(label)).Append("</span></div></div>");
        var c = r.ShownCounts;
        Card("flask", "", w.Total, c.Total); Card("check", "ok", w.Passed, c.Passed); Card("x", "bad", w.Failed, c.Failed); Card("dash", "", w.NotDone, c.Cancelled + c.Unsupported + c.NotRun); int unsure = r.Tests.Count(t => t.Outcome is ReportOutcome.Inconclusive or ReportOutcome.Error && !t.CleanButShort && !t.NothingChecked);   // without it the cards did not add up to the total
        if (unsure > 0) Card("wait", "warn", open.All(t => t.Attention) ? w.OutcomeAttention : w.OutcomeName(ReportOutcome.Inconclusive), unsure);
        Card("bug", "bad", w.Errors, (int)Math.Min(int.MaxValue, c.Errors));
        b.Append("</div>");
    }

    // ---- test cards: one card per test, its figures grouped by kind with icons, its own charts ----

    private enum Cat { Score, Time, Temp, Fps, Load, Mem, Clock, Power, Fan, Volt, Other }
    private static Cat CatOf(SensorSummary s) => s.Kind switch { "Temperature" => Cat.Temp, "Load" => Cat.Load, "Clock" => Cat.Clock, "Power" => Cat.Power, "Fan" or "Control" => Cat.Fan, "Voltage" => Cat.Volt, "Data" or "SmallData" => Cat.Mem, _ => Cat.Other };
    /// <summary>What a benchmark's own figure is, from its unit: only a speed or a score is a result; the clock, heat or time measured beside it carries that kind's icon.</summary>
    private static Cat CatOf(string unit) => unit switch { "°C" => Cat.Temp, "W" => Cat.Power, "V" => Cat.Volt, "MHz" or "MT/s" => Cat.Clock, "GB" or "MB" => Cat.Mem, "%" or "cores" => Cat.Load, "RPM" => Cat.Fan, "FPS" => Cat.Fps, "s" or "ms" or "µs" or "ns" or "CL" => Cat.Time, "" => Cat.Other, _ => Cat.Score };
    private static string CatColor(Cat c) => c switch { Cat.Temp => "#b3361a", Cat.Fps => "#0a7a5f", Cat.Score => "#8a6400", Cat.Mem => "#0a7f8c", Cat.Load => "#1f64c4", Cat.Clock => "#6d3fc4", Cat.Power => "#a67800", Cat.Fan => "#4a6482", Cat.Volt => "#c0307d", _ => "#595e63" };
    private static string CatName(Cat c, ReportText w) => c switch { Cat.Temp => w.KindTemp, Cat.Fps => w.KindFps, Cat.Score => w.KindScore, Cat.Mem => w.KindMem, Cat.Load => w.KindLoad, Cat.Clock => w.KindClock, Cat.Power => w.KindPower, Cat.Fan => w.KindFan, Cat.Volt => w.KindVolt, _ => w.KindOther };
    private static readonly string[] Palette = ["#c08f00", "#1f64c4", "#0a7a5f", "#6d3fc4", "#b3361a", "#c0307d"];
    private static readonly System.Text.RegularExpressions.Regex FpsRx = new(@"(?<v>\d+(?:\.\d+)?) FPS (?<k>average|lowest half-second|highest half-second)", System.Text.RegularExpressions.RegexOptions.Compiled);

    internal static string VerdictIcon(ReportVerdict verdict, bool attention) => attention ? "alert" : verdict switch { ReportVerdict.Passed => "shield", ReportVerdict.Failed => "alert", _ => "wait" };
    internal static string OutcomeIcon(ReportOutcome o) => o switch { ReportOutcome.Passed => "check", ReportOutcome.Failed => "x", ReportOutcome.Cancelled or ReportOutcome.NotRun => "dash", _ => "wait" };
    private static string LevelIcon(string? level) => level switch { "Good" => "check", "Problem" or "Attention" => "alert", _ => "bulb" };
    private static string Ico(string name) => ReportLook.Ico(name);
    private static string CatIco(Cat c) => Ico(c.ToString().ToLowerInvariant());

    /// <summary>The part a sensor belongs to, so "Core" is never anonymous in a chart legend.</summary>
    private static string Short(SensorSummary s)
    {
        string r = s.Role ?? "", tag = r.StartsWith("Cpu") ? "CPU" : r.StartsWith("Gpu") ? "GPU" : r.StartsWith("Ram") ? "RAM" : r.StartsWith("Storage") ? "Drive" : r.StartsWith("Net") ? "Net" : r.StartsWith("Board") || r.StartsWith("Chipset") ? "Board" : "";
        return tag.Length == 0 || s.Name.StartsWith(tag, StringComparison.OrdinalIgnoreCase) ? s.Name : $"{tag} · {s.Name}";
    }

    /// <summary>One figure: the kind's icon, its name, then min / average / max and where the average sits between the extremes. Every tile has the same height so a row lines up.</summary>
    private static void Tile(StringBuilder b, Cat c, string label, string? sub, double? min, double? avg, double? max, string unit, ReportText w, bool exact = false)
    {
        string V(double v) => Lt(exact && unit.Length == 0 && v == Math.Floor(v) ? v.ToString("N0", Inv) : exact ? Units.FormatMeasured(v, unit) : Units.FormatMeasured(v, unit, 1));
        b.Append("<div class=\"tile ").Append(c).Append("\" style=\"--c:").Append(CatColor(c)).Append("\"><div class=\"tl\">").Append(CatIco(c)).Append("<span>").Append(Name(label)).Append("</span></div>")
         .Append(string.IsNullOrWhiteSpace(sub) ? "" : "<div class=\"ts\">" + Lt(sub) + "</div>");
        if (avg is { } a) b.Append("<div class=\"mid\"><b>").Append(V(a)).Append("</b>").Append(min is null && max is null ? "" : "<span>" + E(w.Avg) + "</span>").Append("</div>");
        if (min is { } m0 && max is { } m1 && avg is { } m2 && m1 - m0 > 1e-9)
            b.Append("<div class=\"rng\"><i style=\"inset-inline-start:").Append(Math.Clamp((m2 - m0) / (m1 - m0) * 100, 0, 100).ToString("F1", Inv)).Append("%\"></i></div>");
        if (min is not null || max is not null)
            b.Append("<div class=\"mm\">").Append(min is { } lo ? $"<span>{E(w.Min)} {V(lo)}</span>" : "").Append(max is { } hi ? $"<span>{E(w.Max)} {V(hi)}</span>" : "").Append("</div>");
        b.Append("</div>");
    }

    private sealed record Score(string Label, double Value, string Unit);
    // "links: …" is what the adapters say they can do, not a speed that was measured
    private static readonly System.Text.RegularExpressions.Regex RateRx = new(@"(?<!\blinks: .*)(?<v>\d[\d,]*(?:\.\d+)?) (?<u>Gop/s|GFLOPS|MB/s|GB/s|IOPS|Mbps)", System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>The test's own result figures (speed, operations per second…) read out of its evidence text, each with the words said next to it.</summary>
    private static List<Score> ScoresOf(string? detail)
    {
        var list = new List<Score>(); if (detail is null) return list;
        string? drive = null;
        foreach (var clause in detail.Split([';', '\n']))
        {
            if (clause.Trim() is var at && at.StartsWith("drive ", StringComparison.Ordinal)) drive = at[6..].TrimEnd('\\');
            if (clause.Contains("FPS") || clause.Contains(" avg ")) continue;
            var m = RateRx.Match(clause); if (!m.Success) continue;
            string label = clause.Remove(m.Index, m.Length).Trim(' ', ':', '=', ',', '-', '·');
            if (label.Length > 60) label = label[..60].TrimEnd();
            if (drive is not null) label = $"{drive} {label}".Trim();
            list.Add(new(label.Length == 0 ? m.Groups["u"].Value : label.Length < 14 ? $"{m.Groups["u"].Value} · {label}" : label, double.Parse(m.Groups["v"].Value.Replace(",", ""), Inv), m.Groups["u"].Value));
        }
        return list;
    }

    /// <summary>The evidence clauses no tile shows: the FPS clauses, the sensor averages (when the card has the sensors) and the result figures are left out, the rest is kept as written.</summary>
    private static List<string> Leftover(string? detail, bool hasSensors)
    {
        var list = new List<string>(); if (string.IsNullOrWhiteSpace(detail)) return list;
        foreach (var clause in ReportEvidence.Split(detail))
        {
            if (FpsRx.IsMatch(clause) || (hasSensors && clause.Contains(" avg ")) || (!clause.Contains("FPS") && !clause.Contains(" avg ") && RateRx.IsMatch(clause))) continue;
            list.Add(clause);
        }
        return list;
    }

    private static void Tests(StringBuilder b, SessionReport r, ReportText w, Func<string, IReadOnlyList<EvidenceLine>>? explain)
    {
        if (r.Tests.Count == 0) return;
        b.Append(Section("flask", w.Results));
        ReportOutcome Shown(TestEntry t) => t.NothingChecked ? ReportOutcome.NotRun : t.ShownOutcome;
        string Badge(TestEntry t) => $"<span class=\"badge {Shown(t)}\">{Ico(t.Attention ? "alert" : OutcomeIcon(Shown(t)))}{E(t.Attention ? w.OutcomeAttention : w.OutcomeName(t))}</span>";
        // The whole run at a glance, each line a way to its own card below.
        if (r.Tests.Count > 1)
            b.Append("<nav class=\"glance\">").Append(string.Concat(r.Tests.Select((t, i) => $"<a href=\"#t{i}\">{ReportLook.PartTile(ReportLook.PartOf(t.Id))}<b>{E(t.Name)}</b>{(t.DurationSeconds > 0 ? Lt(ReportFormat.Duration(t.DurationSeconds)) : "")}{Badge(t)}</a>"))).Append("</nav>");
        foreach (var (i, t) in r.Tests.Index())
        {
            double? Fps(string kind) => t.Detail is null ? null : FpsRx.Matches(t.Detail).Where(m => m.Groups["k"].Value.StartsWith(kind)).Select(m => (double?)double.Parse(m.Groups["v"].Value, Inv)).FirstOrDefault();
            string badges = $"{Badge(t)}<span class=\"chip\">{Ico("time")}{Lt(ReportFormat.Duration(t.DurationSeconds))}</span><span class=\"chip{(t.ErrorCount > 0 ? " bad" : "")}\">{Ico("bug")}{E(w.Errors)} {Lt(t.ErrorCount.ToString(Inv))}</span>";
            string? options = t.Options.Count > 0 ? E(w.Options) + ": " + string.Join(" · ", t.Options.Select(o => Lt($"{o.Key}={o.Value}"))) : null;
            Card(b, Shown(t).ToString(), $"t{i}", t.Name, options, badges, ScoresOf(t.Detail), (Fps("lowest"), Fps("average"), Fps("highest")),
                r.TestSensors?.FirstOrDefault(x => x.TestId == t.Id)?.Sensors ?? [], t.DurationSeconds, t.CleanButShort ? w.MoreTime(t) : t.NothingChecked ? w.NotCheckedNote : t.Advice, t.Detail, w, t.Id, explain, t.CleanButShort ? string.Join("\n", new[] { w.Plain(t), w.Coverage(t) }.OfType<string>()) : null);
        }
    }

    /// <summary>Legend toggles for the test charts: click hides/shows a line (the vertical scale refits the visible ones), double-click isolates it. Numbers match SeriesChart.</summary>
    private const string ChartJs = "(function(){var W=520,H=170,L=48,R=8,T=8,B=36;document.querySelectorAll('.chart[data-dur]').forEach(function(c){var dur=+c.getAttribute('data-dur'),fixed=c.getAttribute('data-fixed')==='1',pl=[].slice.call(c.querySelectorAll('polyline')),lg=[].slice.call(c.querySelectorAll('.lg span')),yt=[].slice.call(c.querySelectorAll('.yt'));"
        + "var data=pl.map(function(p){return p.getAttribute('data-p').split(' ').map(function(s){var a=s.split(',');return[+a[0],+a[1]]})});"
        + "function draw(){var lo=Infinity,hi=-Infinity;data.forEach(function(d,i){var off=lg[i].classList.contains('off');pl[i].style.display=off?'none':'';if(off)return;d.forEach(function(q){lo=Math.min(lo,q[1]);hi=Math.max(hi,q[1])})});if(lo===Infinity)return;"
        + "if(fixed){lo=0;hi=100}else{if(hi-lo<1e-9)hi=lo+1;var pad=(hi-lo)*.08;lo=lo>=0?Math.max(0,lo-pad):lo-pad;hi+=pad}"
        + "data.forEach(function(d,i){pl[i].setAttribute('points',d.map(function(q){return(L+q[0]/dur*(W-L-R)).toFixed(1)+','+(T+(hi-q[1])/(hi-lo)*(H-T-B)).toFixed(1)}).join(' '))});"
        + "yt.forEach(function(t){var v=hi-(+t.getAttribute('data-f'))*(hi-lo);t.textContent=v.toFixed(hi-lo<10?1:0)})}"
        + "lg.forEach(function(s,i){function tg(){s.classList.toggle('off');draw()}s.onclick=tg;s.onkeydown=function(e){if(e.key==='Enter'||e.key===' '){e.preventDefault();tg()}};s.ondblclick=function(){var only=lg.every(function(o,j){return j===i||o.classList.contains('off')});lg.forEach(function(o,j){o.classList.toggle('off',only?false:j!==i)});draw()}})})})();";

    private static bool IsZero(SensorSummary s) => Math.Abs(s.Min) < 1e-9 && Math.Abs(s.Max) < 1e-9;
    private static bool IsFlat(SensorSummary s) => s.Max - s.Min <= Math.Max(1e-9, Math.Abs(s.Average) * 0.005);
    /// <summary>The parts of the machine a test works, from its id ("cpu.stress", "bench.gpu.rt"); null (unknown id) keeps every sensor.</summary>
    private static string? DomainOf(string? id)
    {
        if (id is null) return null;
        var p = id.Split('.', '|'); string k = p[0] == "bench" && p.Length > 1 ? p[1] : p[0];
        return k switch { "cpu" => "Cpu", "memory" => "Ram", "gpu" => "Gpu", "storage" => "Storage", "network" => "Net", "ai" => "Gpu+Cpu", _ => null };
    }
    private static string RoleDomain(string? role) => role switch { null => "Board", _ when role.StartsWith("Cpu") => "Cpu", _ when role.StartsWith("Gpu") => "Gpu", _ when role.StartsWith("Ram") || role.StartsWith("Dimm") => "Ram", _ when role.StartsWith("Storage") => "Storage", _ when role.StartsWith("Net") => "Net", _ => "Board" };

    /// <summary>One card for a test or a benchmark run: its result figures first, then every reading taken during that run by kind (min, average, max), then that run's own charts.</summary>
    private static void Card(StringBuilder b, string cls, string? anchor, string name, string? note, string badges, IReadOnlyList<Score> scores, (double? Low, double? Avg, double? High) fps,
        IReadOnlyList<SensorSummary> allSensors, double seconds, string? advice, string? detail, ReportText w, string? testId = null, Func<string, IReadOnlyList<EvidenceLine>>? explain = null, string? lead = null)
    {
        // Only the parts the test works: a CPU test shows no drives or network, a graphics test no storage; unknown tests keep everything.
        var domain = DomainOf(testId);
        var sensors = domain is null ? allSensors : allSensors.Where(s => domain.Contains(RoleDomain(s.Role))).ToList();
        var idle = sensors.Where(IsZero).ToList(); sensors = [.. sensors.Where(s => !IsZero(s))];
        bool figures = sensors.Count > 0 || fps.Avg is not null || scores.Count > 0;
        b.Append("<section class=\"tcard ").Append(cls).Append(anchor is null ? "\"" : $"\" id=\"{anchor}\"").Append("><div class=\"keep\"><header class=\"th\">").Append(ReportLook.PartTile(ReportLook.PartOf(testId ?? ""))).Append("<div class=\"tn\"><b>").Append(E(name)).Append("</b>");
        if (note is not null) b.Append("<small>").Append(note).Append("</small>");
        b.Append("</div><div class=\"tm\">").Append(badges).Append("</div></header></div>");

        if (figures)
        {
            // One dense grid: each tile carries its kind's colour and icon, so no row is spent on a heading; the hardware line shows only when the card spans more than one device.
            bool multi = sensors.Select(s => s.Hardware).Distinct().Count() > 1;
            b.Append("<div class=\"tiles\">");
            foreach (var cat in Enum.GetValues<Cat>())
            {
                foreach (var sc in scores.Where(x => CatOf(x.Unit) == cat)) Tile(b, cat, sc.Label, null, null, sc.Value, null, sc.Unit, w, exact: true);
                if (cat == Cat.Fps && fps.Avg is not null) Tile(b, cat, "FPS", null, fps.Low, fps.Avg, fps.High, "FPS", w);
                foreach (var sn in sensors.Where(x => CatOf(x) == cat && !IsFlat(x))) Tile(b, cat, Short(sn), multi ? sn.Hardware : null, sn.Min, sn.Average, sn.Max, sn.Unit, w);
            }
            b.Append("</div>");
            var flat = sensors.Where(IsFlat).OrderBy(x => CatOf(x)).ToList();   // no range to show: one small chip each instead of a tile
            if (flat.Count > 0) b.Append("<div class=\"chips\"><b class=\"cl\">").Append(E(w.Steady)).Append(":</b>").Append(string.Join("", flat.Select(x => "<span style=\"--c:" + CatColor(CatOf(x)) + "\">" + CatIco(CatOf(x)) + Lt(flat.Count(y => Short(y) == Short(x)) > 1 ? $"{Short(x)} · {x.Hardware}" : Short(x)) + "<b>" + Lt(ReportFormat.Value(x.Average, x)) + "</b></span>"))).Append("</div>");
        }

        var charts = Enum.GetValues<Cat>().Where(c => c is not (Cat.Score or Cat.Time or Cat.Fps or Cat.Volt or Cat.Other)).Select(c => (c, list: sensors.Where(s => CatOf(s) == c && s.Kind != "Control" && s.Trace.Count > 1 && !IsFlat(s)).ToList())).Where(x => x.list.Count > 0).ToList();
        if (charts.Count > 0)
        {
            b.Append("<div class=\"charts\">");
            foreach (var (c, list) in charts) SeriesChart(b, c, [.. list.Take(Palette.Length)], seconds, w);   // the first six (the main parts); every sensor's figures are in its tile
            b.Append("</div>");
        }
        if (idle.Count > 0) b.Append("<div class=\"idle\"><b>").Append(E(w.IdleZero)).Append(":</b> ").Append(string.Join(" · ", idle.Select(s => Lt(Short(s))))).Append("</div>");
        if (lead is not null) b.Append("<div class=\"lead\">").Append(E(lead).Replace("\n", "<br>")).Append("</div>");
        if (!string.IsNullOrWhiteSpace(advice)) b.Append(Say(advice));
        // Nothing is dropped: whatever the evidence says that no tile above shows (times, counts, set-up, every other unit) follows in one plain line.
        ReportEvidence.Write(b, Leftover(detail, sensors.Count > 0), w, explain, E);
        b.Append("</section>");
    }

    /// <summary>One kind of reading (every temperature, every load…) of one test over that test's own time, one line per sensor with its legend.</summary>
    private static void SeriesChart(StringBuilder b, Cat cat, List<SensorSummary> list, double seconds, ReportText w)
    {
        const double W = 520, H = 170, L = 48, R = 8, T = 8, B = 36;   // the page script (ChartJs) redraws with the same numbers
        bool pct = cat == Cat.Load;
        double lo = pct ? 0 : list.Min(s => s.Trace.Min(p => p.Value)), hi = pct ? 100 : list.Max(s => s.Trace.Max(p => p.Value));
        if (hi - lo < 1e-9) hi = lo + 1;
        if (!pct) { double pad = (hi - lo) * .08; lo = lo >= 0 ? Math.Max(0, lo - pad) : lo - pad; hi += pad; }   // no clock, fan or memory below zero
        double dur = Math.Max(1, Math.Max(seconds, list.Max(s => s.Trace.Max(p => p.Seconds))));
        double X(double s) => L + s / dur * (W - L - R);
        double Y(double v) => T + (hi - v) / (hi - lo) * (H - T - B);
        string F(double d) => d.ToString("F1", Inv);
        string unit = list[0].Unit;
        b.Append("<div class=\"chart\" data-dur=\"").Append(F(dur)).Append("\" data-fixed=\"").Append(pct ? 1 : 0).Append("\" style=\"--c:").Append(CatColor(cat)).Append("\"><h4>").Append(CatIco(cat)).Append(E(CatName(cat, w))).Append(" <small>").Append(Lt(unit)).Append("</small></h4><div class=\"hint\">").Append(E(w.ChartHint)).Append("</div>")
         .Append($"<svg viewBox=\"0 0 {W} {H}\" role=\"img\" aria-label=\"{E(CatName(cat, w))}\">");
        foreach (double f in new[] { 0, 1 / 3.0, 2 / 3.0, 1 })
        {
            double y = T + f * (H - T - B); double v = hi - f * (hi - lo);
            b.Append($"<line x1=\"{L}\" x2=\"{W - R}\" y1=\"{F(y)}\" y2=\"{F(y)}\" stroke=\"#dcd8ca\" stroke-width=\"1\"/><text class=\"yt\" data-f=\"{F(f)}\" x=\"{L - 5}\" y=\"{F(y + 3.5)}\" text-anchor=\"end\" font-size=\"13\" fill=\"#595e63\">{v.ToString(hi - lo < 10 ? "F1" : "F0", Inv)}</text>");
        }
        b.Append($"<text x=\"10\" y=\"{F((T + H - B) / 2)}\" transform=\"rotate(-90 10 {F((T + H - B) / 2)})\" text-anchor=\"middle\" font-size=\"13\" font-weight=\"700\" fill=\"#3b4046\">{E(unit)}</text>");
        foreach (double f in new[] { 0, .5, 1 })
            b.Append($"<text x=\"{F(L + f * (W - L - R))}\" y=\"{H - 18}\" text-anchor=\"{(f == 0 ? "start" : f == 1 ? "end" : "middle")}\" font-size=\"13\" fill=\"#595e63\">{E(ReportFormat.Duration(dur * f))}</text>");
        b.Append($"<text x=\"{F((L + W - R) / 2)}\" y=\"{H - 4}\" text-anchor=\"middle\" font-size=\"13\" font-weight=\"700\" fill=\"#3b4046\">{E(w.AxisTime)}</text>");
        for (int i = 0; i < list.Count; i++)
            b.Append($"<polyline fill=\"none\" stroke=\"{Palette[i % Palette.Length]}\" stroke-width=\"2\" stroke-linejoin=\"round\" stroke-linecap=\"round\" data-p=\"").Append(string.Join(' ', list[i].Trace.Select(p => $"{F(p.Seconds)},{p.Value.ToString("R", Inv)}"))).Append("\" points=\"").Append(string.Join(' ', list[i].Trace.Select(p => $"{F(X(p.Seconds))},{F(Y(p.Value))}"))).Append("\"/>");
        b.Append("</svg><div class=\"lg\">");
        for (int i = 0; i < list.Count; i++) b.Append("<span role=\"button\" tabindex=\"0\"><i style=\"background:").Append(Palette[i % Palette.Length]).Append("\"></i>").Append(Lt(Short(list[i]))).Append("</span>");
        b.Append("</div></div>");
    }

    /// <summary>The whole session's readings by kind, each with the test it peaked in (the per-test cards hold the rest).</summary>
    private static void Sensors(StringBuilder b, SessionReport r, ReportText w)
    {
        b.Append(Section("clock", r.Kind == ReportKind.Benchmark ? w.BenchmarkSensors : w.Sensors));
        if (r.Sensors.Count == 0) { b.Append("<p>").Append(w.NoSensors).Append("</p>"); return; }
        bool perTest = r.TestSensors is { Count: > 0 };
        foreach (var cat in Enum.GetValues<Cat>())
        {
            var rows = r.Sensors.Where(s => CatOf(s) == cat).ToList();
            if (rows.Count == 0) continue;
            b.Append("<h3 class=\"cat\" style=\"--c:").Append(CatColor(cat)).Append("\">").Append(CatIco(cat)).Append(E(CatName(cat, w))).Append("</h3><table class=\"sens\"><thead><tr><th>").Append(w.Sensor).Append("</th><th>").Append(w.Min).Append("</th><th>").Append(w.Avg).Append("</th><th>").Append(w.Max).Append("</th>");
            b.Append(perTest ? "<th class=\"peak\">" + E(w.PeakIn) + "</th>" : "").Append("<th>").Append(w.Samples).Append("</th></tr></thead><tbody>");
            foreach (var s in rows)
            {
                b.Append("<tr><td>").Append(Lt(Short(s))).Append("<br><small class=\"ts\">").Append(Lt(s.Hardware)).Append("</small></td><td>").Append(Lt(ReportFormat.Value(s.Min, s))).Append("</td><td><b>").Append(Lt(ReportFormat.Value(s.Average, s))).Append("</b></td><td>").Append(Lt(ReportFormat.Value(s.Max, s))).Append("</td>");
                if (perTest)
                {
                    var peak = r.TestSensors!.SelectMany(x => x.Sensors.Where(q => q.Id == s.Id).Select(q => (x.TestId, q.Max))).DefaultIfEmpty().MaxBy(p => p.Max);
                    b.Append("<td>").Append(peak.TestId is null ? "" : E(r.Tests.FirstOrDefault(t => t.Id == peak.TestId)?.Name ?? r.Benchmarks?.FirstOrDefault(x => BenchKey(x) == peak.TestId)?.Name ?? peak.TestId.Split('|')[0])).Append("</td>");
                }
                b.Append("<td>").Append(Lt(s.Samples.ToString(Inv))).Append("</td></tr>");
            }
            b.Append("</tbody></table>");
        }
        if (perTest) return;   // older reports have no per-test figures: the whole-session charts stay
        b.Append("<div class=\"charts\">");
        foreach (var s in r.Sensors.Where(s => s.Trace.Count > 1)) Chart(b, r, s);
        b.Append("</div>");
    }

    /// <summary>The checkup's findings, the ones that need action first; each with what it means and the numbers it stands on.</summary>
    /// <summary>What the technician wrote about the work done on the customer's system (kept apart from every measured value).</summary>
    private static void WorkDone(StringBuilder b, SessionReport r, ReportText w)
    {
        if (string.IsNullOrWhiteSpace(r.ServiceNotes)) return;
        b.Append(Section("wrench", w.WorkDone)).Append("<div class=\"box\">").Append(E(r.ServiceNotes.Trim())).Append("</div>");
    }

    private static void Findings(StringBuilder b, SessionReport r, ReportText w)
    {
        if (r.Findings is not { Count: > 0 }) return;
        b.Append(Section("shield", w.Checkup)).Append("<p class=\"note\">").Append(E(w.CheckupNote)).Append("</p>");
        foreach (var f in r.Findings.OrderBy(f => f.Level switch { "Problem" => 0, "Attention" => 1, "Note" => 2, _ => 3 }))
        {
            b.Append("<div class=\"finding ").Append(E(f.Level)).Append("\"><span class=\"fi\">").Append(Ico(LevelIcon(f.Level))).Append("</span><div><div><b>").Append(E(f.Title)).Append("</b>");
            if (!string.IsNullOrWhiteSpace(f.Subject)) b.Append(" · ").Append(Lt(f.Subject));
            if (f.Level != "Good") b.Append(" <span class=\"badge ").Append(E(f.Level)).Append("\">").Append(E(w.LevelName(f.Level))).Append("</span>");
            b.Append("</div><div>").Append(E(f.Text)).Append("</div>");
            if (!string.IsNullOrWhiteSpace(f.Hint)) b.Append(Say(f.Hint));
            if (f.Measures.Count > 0) b.Append("<div class=\"measures\">").Append(string.Join(" · ", f.Measures.Select(m => E(m.Name) + ": " + Lt(m.Value)))).Append("</div>");
            if (!string.IsNullOrWhiteSpace(f.Source)) b.Append("<div class=\"measures\">").Append(E(w.MakerFigures)).Append(": ").Append(Lt(f.Source)).Append("</div>");
            b.Append("</div></div>");
        }
    }

    private static void Benchmarks(StringBuilder b, SessionReport r, ReportText w, Func<string, IReadOnlyList<EvidenceLine>>? explain)
    {
        if (r.Benchmarks is not { Count: > 0 }) return;
        b.Append(Section("score", w.Benchmarks));
        foreach (var bm in r.Benchmarks)
        {
            double seconds = bm.StartedAt is { } s0 ? Math.Max(0, (bm.FinishedAt - s0).TotalSeconds) : 0;
            string badges = $"<span class=\"chip\">{Ico("time")}{Lt(ReportFormat.Duration(seconds))}</span><span class=\"chip\">{E(w.MeasuredAt)} {Lt(ReportFormat.Stamp(bm.FinishedAt))}</span>";
            var scores = bm.Metrics.Select(m => new Score(m.Name, m.Value, m.Unit)).ToList();
            Card(b, "Bench", null, bm.Name, null, badges, scores, (null, null, null),
                r.TestSensors?.FirstOrDefault(x => x.TestId == BenchKey(bm))?.Sensors ?? [], seconds, null, bm.Detail, w, bm.Id, explain);
        }
    }

    /// <summary>The key a benchmark run's own sensor figures are stored under (the same benchmark can run twice in one report).</summary>
    public static string BenchKey(BenchmarkEntry bm) => $"{bm.Id}|{bm.FinishedAt.UtcTicks}";

    /// <summary>A small line chart of one sensor over the session, with the span of each test shaded behind it.</summary>
    private static void Chart(StringBuilder b, SessionReport r, SensorSummary s)
    {
        const double W = 360, H = 90, Pad = 4;
        double total = Math.Max(1, r.DurationSeconds), lo = s.Min, hi = s.Max, span = hi - lo < 1e-9 ? 1 : hi - lo;
        double X(double sec) => Pad + Math.Clamp(sec / total, 0, 1) * (W - 2 * Pad);
        double Y(double v) => H - Pad - (v - lo) / span * (H - 2 * Pad);
        string F(double d) => d.ToString("F1", Inv);
        b.Append("<div class=\"chart\"><h4>").Append(Lt($"{s.Hardware} · {s.Name}")).Append("</h4><small>").Append(Lt($"{ReportFormat.Value(s.Min, s)} – {ReportFormat.Value(s.Max, s)}")).Append("</small>")
         .Append($"<svg viewBox=\"0 0 {W} {H}\" role=\"img\" aria-label=\"{E(s.Name)}\">");
        foreach (var t in r.Tests.Where(t => t.Outcome != ReportOutcome.NotRun))
        {
            double a = X((t.StartedAt - r.StartedAt).TotalSeconds), z = X((t.FinishedAt - r.StartedAt).TotalSeconds);
            b.Append($"<rect x=\"{F(a)}\" y=\"0\" width=\"{F(Math.Max(1, z - a))}\" height=\"{H}\" fill=\"{(t.Outcome == ReportOutcome.Failed ? "#f3c9bd" : "#f0e6c4")}\" opacity=\".55\"/>");
        }
        b.Append("<polyline fill=\"none\" stroke=\"#c08f00\" stroke-width=\"1.6\" stroke-linejoin=\"round\" points=\"").Append(string.Join(' ', s.Trace.Select(p => $"{F(X(p.Seconds))},{F(Y(p.Value))}"))).Append("\"/></svg></div>");
    }

    private static void Machine(StringBuilder b, HardwareInventory m, ReportText w, IReadOnlyList<FindingEntry>? findings)
    {
        string Icon(string label) => label.Length == 0 ? "" : Ico(label == w.Cpu ? "cpu" : label == w.Gpu ? "gpu" : label == w.Ram ? "ram" : label == w.Board ? "board" : label == w.Bios ? "sliders" : label == w.Storage ? "drive" : label == w.Network ? "net" : label == w.Os ? "win" : "apps");
        b.Append(Section("cpu", w.Machine)).Append("<table class=\"spec\"><tbody>");
        foreach (var row in ReportFormat.MachineRows(m, w, findings))
            b.Append("<tr><th>").Append(Icon(row.Label)).Append(E(row.Label)).Append("</th><td>").Append(Lt(row.Value))
             .Append(row.Health is null ? "" : $" <span class=\"badge {row.Level ?? "Note"}\">{Ico(LevelIcon(row.Level))}{E(row.Health)}</span>").Append("</td></tr>");
        b.Append("</tbody></table>");
    }

}
