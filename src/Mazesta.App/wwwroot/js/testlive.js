// The Tests page while a queue runs: the readings of the parts under test as live charts (temperatures, power, frequencies, load, drive speed), every line
// switched on or off by its chip, and the test's log under them. Nothing here is made up: a line is a real sensor of the machine drawn from the monitor's
// own history, and a part without such a sensor simply has no line. The page's side column keeps the time left and the queue.
import { call } from "./bridge.js";
import { t } from "./i18n.js";
import { fmt } from "./format.js";
import { hw, value, subscribe, pick } from "./store.js";
import { h } from "./ui.js";
import { part, partOfId, hueOf } from "./parts.js";
import { RANGES } from "./chartcard.js";
import { runPanel } from "./testrun.js";

// [title key, [part, roles that name the sensor (the first one found is used)] ...]
const CARDS = [
  ["Live_Temps", ["Cpu", ["CpuPackageTemp", "CpuTctlTdie", "CpuCoreTemp"]], ["Gpu", ["GpuHotSpotTemp", "GpuCoreTemp"]], ["Memory", ["DimmTemp"]], ["Storage", ["StorageTemp"]]],
  ["Live_Power", ["Cpu", ["CpuPackagePower"]], ["Gpu", ["GpuPower"]]],
  ["Live_Clocks", ["Cpu", ["CpuEffectiveClockAverage", "CpuCoreClockAverage", "CpuCoreClock"]], ["Gpu", ["GpuCoreClock"]], ["Gpu", ["GpuMemoryClock"]]],
  ["Live_Load", ["Cpu", ["CpuTotalLoad"]], ["Gpu", ["GpuLoad3D", "GpuLoadD3D3D", "GpuLoadCompute"]], ["Memory", ["RamLoad"]]],
  ["Live_Rates", ["Storage", ["StorageReadRate"]], ["Storage", ["StorageWriteRate"]]],
];
const SPARE = ["#7cc4ff", "#c4a3ff", "#ffb86b", "#f0e6cc"];   // a part's second line wears another colour
const store = (key, fallback) => { try { return JSON.parse(localStorage.getItem(key)) ?? fallback; } catch { return fallback; } };
const keep = (key, v) => { try { localStorage.setItem(key, JSON.stringify(v)); } catch { /* not kept */ } };

// Several lines on one scale, as drawChart draws one: dotted graticule, the scale written at the start.
function drawLines(canvas, lines, windowSec, na) {
  const dpr = window.devicePixelRatio || 1, w = canvas.clientWidth, hgt = canvas.clientHeight;
  if (!w || !hgt) return;
  canvas.width = w * dpr; canvas.height = hgt * dpr;
  const g = canvas.getContext("2d"); g.scale(dpr, dpr); g.clearRect(0, 0, w, hgt);
  const css = getComputedStyle(document.documentElement);
  const live = lines.map((l) => ({ ...l, pts: l.series ? l.series.sec.map((s, i) => [s, l.series.val[i]]).filter(([s, v]) => s >= l.series.now - windowSec && v !== null) : [] })).filter((l) => l.pts.length);
  if (!live.length) { g.fillStyle = css.getPropertyValue("--paper-3"); g.font = "600 13px Vazirmatn"; g.textAlign = "center"; g.fillText(t(na ? "Value_NotAvailable" : "Live_NoData"), w / 2, hgt / 2); return; }
  const now = Math.max(...live.map((l) => l.series.now)), start = now - windowSec, all = live.flatMap((l) => l.pts.map((p) => p[1]));
  let lo = Math.min(...all), hi = Math.max(...all); if (hi - lo < 1e-6) { lo -= 1; hi += 1; }
  const pad = (hi - lo) * 0.12; lo -= pad; hi += pad;
  const L = 46, R = 8, T = 10, B = 20, X = (s) => L + ((s - start) / windowSec) * (w - L - R), Y = (v) => T + (1 - (v - lo) / (hi - lo)) * (hgt - T - B);
  g.strokeStyle = css.getPropertyValue("--rule-2"); g.lineWidth = 1; g.setLineDash([1, 3]); g.fillStyle = css.getPropertyValue("--paper-3"); g.font = "500 11px Archivo"; g.textAlign = "right";
  for (let i = 1; i < 10; i++) { const x = Math.round(L + ((w - L - R) * i) / 10) + 0.5; g.beginPath(); g.moveTo(x, T); g.lineTo(x, hgt - B); g.stroke(); }
  for (let i = 0; i <= 4; i++) { const v = lo + ((hi - lo) * i) / 4, y = Math.round(Y(v)) + 0.5; g.beginPath(); g.moveTo(L, y); g.lineTo(w - R, y); g.stroke(); g.fillText(v.toFixed(hi - lo < 10 ? 1 : 0), L - 8, y + 4); }
  g.setLineDash([]); g.lineWidth = 2; g.lineJoin = "round";
  for (const l of live) {
    g.strokeStyle = l.color; g.beginPath(); let prev = null;
    for (const [s, v] of l.pts) { if (prev === null || s - prev > 8) g.moveTo(X(s), Y(v)); else g.lineTo(X(s), Y(v)); prev = s; }
    g.stroke();
  }
}

export function liveView() {
  let windowSec = store("mazesta.testlive.window", 600), built = "", cards = [];
  const off = new Set(store("mazesta.testlive.off", []));
  const body = h("div", { class: "live-cards" });
  const ranges = h("div", { class: "chart-range", role: "group", "aria-label": t("Web_Chart_Window") }, RANGES.map((s) => h("button", { class: `btn ${s === windowSec ? "primary" : ""}`, type: "button", onclick: (e) => {
    windowSec = s; keep("mazesta.testlive.window", s); for (const b of ranges.children) b.classList.toggle("primary", b === e.currentTarget); redraw();
  } }, t("Web_Minutes", s / 60))));
  const run = runPanel(null, "tests");
  const el = h("section", { class: "hy-live" }, h("div", { class: "live-charts" }, h("header", { class: "live-head" }, h("h2", {}, t("Live_Title")), ranges), body), run.el);

  const redraw = () => { for (const c of cards) drawLines(c.canvas, c.lines.filter((l) => !off.has(l.id)), windowSec, c.lines.every((l) => value(l.id) === null)); };
  const paint = () => { for (const c of cards) for (const l of c.lines) l.now.textContent = fmt(value(l.id), l.unit) ?? ""; };
  async function refresh() {
    await Promise.all(cards.flatMap((c) => c.lines).map(async (l) => { try { l.series = await call("history.get", { id: l.id }); } catch { /* no history yet */ } }));
    redraw();
  }
  function build(kinds) {
    cards = []; body.replaceChildren();
    for (const [title, ...wants] of CARDS) {
      const lines = [], used = new Map();
      for (const [kind, roles] of wants) {
        if (!kinds.has(kind)) continue;
        const s = pick(hw.nodes.find((n) => n.kind === kind && !n.parent), ...roles); if (!s) continue;
        const nth = used.get(kind) || 0; used.set(kind, nth + 1);
        lines.push({ id: s.id, unit: s.unit, color: nth ? SPARE[nth - 1] : hueOf(kind), label: nth ? `${t(part(kind).key)} · ${s.name}` : t(part(kind).key), series: null, now: h("b", { class: "num" }) });
      }
      if (!lines.length) continue;
      const canvas = h("canvas", { class: "chart", role: "img", "aria-label": t(title) });
      const chips = h("div", { class: "live-chips" }, lines.map((l) => {
        const b = h("button", { type: "button", class: "live-chip", "aria-pressed": String(!off.has(l.id)), style: { "--c": l.color }, onclick: () => {
          off.has(l.id) ? off.delete(l.id) : off.add(l.id); keep("mazesta.testlive.off", [...off]); b.setAttribute("aria-pressed", String(!off.has(l.id))); redraw();
        } }, h("i"), h("span", {}, l.label), l.now);
        return b;
      }));
      body.append(h("article", { class: "live-card" }, h("h3", {}, t(title)), chips, canvas));
      cards.push({ canvas, lines });
    }
    paint(); refresh();
  }
  // The parts the queue loads (the combined power test loads the processor and the graphics card).
  function update(s) {
    if (!s.running) { built = ""; return; }
    const kinds = new Set();
    for (const r of s.rows) if (r.selected || r.outcome === "Running") { const k = partOfId(r.id); if (k === "Power") { kinds.add("Cpu"); kinds.add("Gpu"); } else kinds.add(k); }
    if (!kinds.size) for (const k of ["Cpu", "Gpu", "Memory", "Storage"]) kinds.add(k);
    const key = [...kinds].sort().join() + hw.nodes.length;
    if (key !== built) { built = key; build(kinds); }
  }
  const offSub = subscribe(() => { if (!el.offsetParent) return; paint(); refresh(); });
  const ro = new ResizeObserver(() => requestAnimationFrame(redraw)); ro.observe(body);
  return { el, update, off: () => { offSub(); ro.disconnect(); run.off(); } };
}
