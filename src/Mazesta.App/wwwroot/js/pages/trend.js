// The computer over the months: each part's temperature at rest and at full load, its fan at full load and each drive's temperature, one point a month,
// with what changed said in words first. Only months that were measured are drawn; a change is only judged when both ends have enough readings.
import { call } from "../bridge.js";
import { t, fa, rtl } from "../i18n.js";
import { h, icon } from "../ui.js";
import { box } from "../groups.js";

const FA_MONTHS = ["فروردین", "اردیبهشت", "خرداد", "تیر", "مرداد", "شهریور", "مهر", "آبان", "آذر", "دی", "بهمن", "اسفند"];
const EN_MONTHS = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];
const monthName = (key, year = false) => { const [y, m] = key.split("-"), n = (rtl ? FA_MONTHS : EN_MONTHS)[+m - 1]; return year ? `${n} ${fa(y)}` : n; };
const abs = (v) => fa(Math.abs(v) < 10 ? Math.abs(Math.round(v * 10) / 10) : Math.abs(Math.round(v)));
const NS = "http://www.w3.org/2000/svg";
const s = (tag, attrs, text) => { const e = document.createElementNS(NS, tag); for (const [k, v] of Object.entries(attrs)) e.setAttribute(k, v); if (text !== undefined) e.textContent = text; return e; };
const months = (a, b) => { const out = []; let [y, m] = a.split("-").map(Number); for (;;) { const k = `${y}-${String(m).padStart(2, "0")}`; out.push(k); if (k >= b) return out; if (++m > 12) { m = 1; y++; } } };

// Lines over the months, one axis. A month nobody measured breaks the line. Each point has a hover area as wide as its month.
function chart(lines, unit) {
  const keys = lines.flatMap((l) => l.months.map((m) => m.key)).sort(), all = months(keys[0], keys[keys.length - 1]).slice(-12);
  const W = 560, H = 210, L = 40, R = 16, T = 22, B = 28;
  const vals = lines.flatMap((l) => l.months.filter((m) => all.includes(m.key)).map((m) => m.avg));
  let lo = Math.min(...vals), hi = Math.max(...vals); const pad = Math.max((hi - lo) * 0.2, unit === "RPM" ? 100 : 4); lo = Math.max(0, lo - pad); hi += pad;
  const step = (W - L - R) / all.length, X = (i) => L + step * (i + 0.5), Y = (v) => T + (1 - (v - lo) / (hi - lo)) * (H - T - B);
  const svg = s("svg", { viewBox: `0 0 ${W} ${H}`, class: "trend-chart", role: "img", "aria-label": lines.map((l) => l.name).join("، ") });
  for (let i = 0; i <= 3; i++) { const v = lo + ((hi - lo) * i) / 3, y = Y(v); svg.append(s("line", { x1: L, x2: W - R, y1: y, y2: y, class: "grid" }), s("text", { x: L - 6, y: y + 4, class: "tick lat", "text-anchor": "end" }, Math.round(v))); }
  all.forEach((k, i) => svg.append(s("text", { x: X(i), y: H - 8, class: "tick", "text-anchor": "middle" }, monthName(k))));
  for (const l of lines) {
    const at = new Map(l.months.map((m) => [m.key, m])); let run = [];
    const flush = () => { if (run.length > 1) svg.append(s("polyline", { points: run.map((p) => p.join(",")).join(" "), class: `line ${l.cls}` })); run = []; };
    all.forEach((k, i) => { const m = at.get(k); if (m) run.push([X(i), Y(m.avg)]); else flush(); }); flush();
    all.forEach((k, i) => { const m = at.get(k); if (m) svg.append(s("circle", { cx: X(i), cy: Y(m.avg), r: 4.5, class: `dot ${l.cls}` })); });
    const last = [...all].reverse().find((k) => at.has(k)); if (last) svg.append(s("text", { x: X(all.indexOf(last)), y: Y(at.get(last).avg) - 10, class: "val lat", "text-anchor": "middle" }, Math.round(at.get(last).avg)));
  }
  all.forEach((k, i) => {
    const rows = lines.map((l) => [l, l.months.find((m) => m.key === k)]).filter((x) => x[1]); if (!rows.length) return;
    const g = s("rect", { x: L + step * i, y: T - 10, width: step, height: H - T - B + 14, class: "hit" });
    g.append(s("title", {}, [monthName(k, true), ...rows.map(([l, m]) => `${l.name}: ${m.avg} ${unit} (${t("Trend_Readings", fa(m.n))})`)].join("\n"))); svg.append(g);
  });
  return h("div", { class: "trend-plot", dir: "ltr" }, svg);
}

export function mount(el) {
  const say = h("div", { class: "trend-say", "aria-live": "polite" }, h("p", { class: "caption" }, t("Trend_Reading")));
  const grid = h("div", { class: "panels flow" });
  el.append(h("header", { class: "page-head" }, h("div", {}, h("h1", { class: "page-title" }, t("Nav_Trend")), h("p", { class: "page-lede" }, t("Trend_Lede")))), say, grid);

  function sentence(x) {
    const kind = x.kind.startsWith("fan") ? "Fan" : x.kind === "life" ? "Life" : x.kind.endsWith("idle") ? "Idle" : x.kind === "drive" ? "Drive" : "Load";
    return t(`Trend_${kind}_${x.state}`, x.part, abs(x.change), monthName(x.from, true));
  }
  function show(r) {
    const judged = r.series.filter((x) => x.state !== "TooLittle"), worse = judged.filter((x) => x.state === "Worse"), better = judged.filter((x) => x.state === "Better");
    const line = (cls, ico, text) => h("p", { class: `trend-line ${cls}` }, icon(ico), h("span", {}, text));
    // the good news names the parts it is about: a part not compared yet has not passed
    const names = (l) => [...new Set(l.map((x) => x.part))], known = names(judged), yet = names(r.series).filter((p) => !known.includes(p)), list = (l) => l.map((p) => `\u2068${p}\u2069`).join(" · ");
    say.replaceChildren(...[
      ...worse.map((x) => line("warn", "alert", sentence(x))), ...better.map((x) => line("ok", "check", sentence(x))),
      judged.length && !worse.length ? line("ok", "check", t("Trend_AllSteady", list(known))) : null, judged.length && yet.length ? line("", "clock", t("Trend_NotYet", list(yet))) : null, judged.length ? null : line("", "clock", t("Trend_TooLittle", fa(r.days)))].filter(Boolean));
    const of = (kind, part) => r.series.find((x) => x.kind === kind && x.part === part);
    const parts = (kinds) => [...new Set(r.series.filter((x) => kinds.includes(x.kind)).map((x) => x.part))];
    const table = (lines, unit) => h("table", { class: "trend-table" }, h("thead", {}, h("tr", {}, h("th", {}, t("Trend_Month")), ...lines.map((l) => h("th", {}, l.name)))),
      h("tbody", {}, [...new Set(lines.flatMap((l) => l.months.map((m) => m.key)))].sort().reverse().map((k) => h("tr", {}, h("td", {}, monthName(k, true)), ...lines.map((l) => { const m = l.months.find((v) => v.key === k); return h("td", {}, m ? h("bdi", { class: "num" }, `${m.avg} ${unit}`) : "—"); })))));
    const cards = []; let i = 0;
    const card = (kind, a, title, part, lines, unit, foot) => cards.push(box({ kind, a, i: i++, title, sub: h("bdi", { class: "lat" }, part), more: table(lines, unit), body: [
      lines.length > 1 ? h("div", { class: "trend-legend" }, lines.map((l) => h("span", { class: `key ${l.cls}` }, l.name))) : null, chart(lines, unit), foot ? h("p", { class: "note" }, foot) : null] }));
    for (const [k, kind, title] of [["cpu", "Cpu", "Trend_Cpu"], ["gpu", "Gpu", "Trend_Gpu"]]) for (const p of parts([`${k}-idle`, `${k}-load`])) {
      const lines = [[`${k}-load`, "load", "Trend_AtLoad"], [`${k}-idle`, "idle", "Trend_AtIdle"]].map(([id, cls, key]) => of(id, p) && { cls, name: t(key), months: of(id, p).months }).filter(Boolean);
      card(kind, k, t(title), p, lines, "°C");
      const fan = of(`fan-${k}`, p); if (fan) card(kind, null, t(`Trend_${kind}Fan`), p, [{ cls: "load", name: t("Trend_AtLoad"), months: fan.months }], "RPM");
    }
    for (const p of parts(["drive", "life"])) {
      const temp = of("drive", p), life = of("life", p), left = life?.months[life.months.length - 1], lines = temp ? [{ cls: "load", name: t("Trend_Temp"), months: temp.months }] : [{ cls: "load", name: t("Trend_Life"), months: life.months }];
      card("Storage", null, t("Trend_Drive"), p, lines, temp ? "°C" : "%", temp && left ? t("Trend_LifeLeft", fa(Math.round(left.avg))) : null);
    }
    grid.replaceChildren(...cards);
  }
  call("trend.get").then(show).catch((e) => say.replaceChildren(h("p", { class: "msg fail" }, String(e.message || e))));
}
