// The Tests page while a queue runs: the readings of the parts under test as live charts (temperatures, power, frequencies, load, drive speed), every line
// switched on or off by its chip, and the test's log under them. Nothing here is made up: a line is a real sensor of the machine drawn from the monitor's
// own history, and a part without such a sensor simply has no line. The page's side column keeps the time left and the queue.
import { call } from "./bridge.js";
import { t } from "./i18n.js";
import { fmt } from "./format.js";
import { hw, value, subscribe, pick, topNodes } from "./store.js";
import { h } from "./ui.js";
import { part, hueOf, sensorsUnder } from "./parts.js";
import { RANGES } from "./chartcard.js";
import { runPanel } from "./testrun.js";
import { minSec } from "./hybrid.js";

// [title key, [part, roles that name the sensor (the first one found is used), every = one line per device of that part (two processors, several drives)] ...]
// Every main part is drawn whatever test runs, so the heat of the neighbours shows while one part is loaded.
const CARDS = [
  ["Live_Temps", ["Cpu", ["CpuPackageTemp", "CpuTctlTdie", "CpuCoreTemp"], true], ["Gpu", ["GpuCoreTemp"], true], ["Gpu", ["GpuHotSpotTemp"], true, "Overlay_HotSpot"], ["Gpu", ["GpuVramTemp"], true, "Overlay_VramTemp"], ["Memory", ["DimmTemp"]], ["Motherboard", ["BoardTemp"]], ["Storage", ["StorageTemp"], true]],
  ["Live_Power", ["Cpu", ["CpuPackagePower"], true], ["Gpu", ["GpuPower"], true]],
  ["Live_Clocks", ["Cpu", ["CpuEffectiveClockAverage", "CpuCoreClockAverage", "CpuCoreClock"], true], ["Gpu", ["GpuCoreClock"], true], ["Gpu", ["GpuMemoryClock"]]],
  ["Live_Load", ["Cpu", ["CpuTotalLoad"], true], ["Gpu", ["GpuLoad3D", "GpuLoadD3D3D", "GpuLoadCompute"], true], ["Memory", ["RamLoad"]]],
  ["Live_Rates", ["Storage", ["StorageReadRate"], true], ["Storage", ["StorageWriteRate"], true]],
];
const SPARE = ["#7cc4ff", "#c4a3ff", "#ff9ec4", "#f0e6cc", "#8fe3b0", "#ffd36b", "#ff8f7a"];   // a part's second line wears another colour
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
  // The end of each line is tagged with its name and last value (as the design's chart); the margin on that side is as wide as the widest tag.
  g.font = "700 11px Vazirmatn";
  const tags = live.map((l) => { const last = l.pts[l.pts.length - 1][1], text = `${l.label}  ${fmt(last, l.unit) ?? ""}`; return { l, last, text, tw: g.measureText(text).width + 16 }; });
  const L = 46, R = Math.min(w * 0.4, Math.max(...tags.map((x) => x.tw)) + 14), T = 10, B = 20, X = (s) => L + ((s - start) / windowSec) * (w - L - R), Y = (v) => T + (1 - (v - lo) / (hi - lo)) * (hgt - T - B);
  g.strokeStyle = css.getPropertyValue("--rule-2"); g.lineWidth = 1; g.setLineDash([1, 3]); g.fillStyle = css.getPropertyValue("--paper-3"); g.font = "500 11px Archivo"; g.textAlign = "right";
  for (let i = 1; i < 10; i++) { const x = Math.round(L + ((w - L - R) * i) / 10) + 0.5; g.beginPath(); g.moveTo(x, T); g.lineTo(x, hgt - B); g.stroke(); }
  for (let i = 0; i <= 4; i++) { const v = lo + ((hi - lo) * i) / 4, y = Math.round(Y(v)) + 0.5; g.beginPath(); g.moveTo(L, y); g.lineTo(w - R, y); g.stroke(); g.fillText(v.toFixed(hi - lo < 10 ? 1 : 0), L - 8, y + 4); }
  g.textAlign = "center"; g.direction = "ltr";   // the page is right to left; the axis "−10:00" must not turn around
  for (let i = 0; i <= 10; i += 2) { const sec = Math.round((windowSec * (10 - i)) / 10); g.fillText(sec ? `−${Math.floor(sec / 60)}:${String(sec % 60).padStart(2, "0")}` : "0:00", L + ((w - L - R) * i) / 10, hgt - 5); }
  g.setLineDash([]); g.lineWidth = 2; g.lineJoin = "round";
  for (const l of live) {
    g.strokeStyle = l.color; g.beginPath(); let prev = null;
    for (const [s, v] of l.pts) { if (prev === null || s - prev > 8) g.moveTo(X(s), Y(v)); else g.lineTo(X(s), Y(v)); prev = s; }
    g.stroke();
  }
  // Tags from the top down, pushed apart so two close lines do not hide each other.
  tags.sort((a, b) => Y(a.last) - Y(b.last));
  tags.forEach((x, i) => { x.cy = Math.max(Y(x.last), i ? tags[i - 1].cy + 19 : T + 9); });
  for (let i = tags.length - 1; i >= 0; i--) tags[i].cy = Math.min(tags[i].cy, i < tags.length - 1 ? tags[i + 1].cy - 19 : hgt - B - 9);   // then back up from the floor so none leaves the chart
  for (const x of tags) {
    const cy = x.cy;
    g.fillStyle = x.l.color; g.beginPath(); g.arc(X(now), Y(x.last), 3.5, 0, Math.PI * 2); g.fill();
    g.beginPath(); g.roundRect(w - R + 6, cy - 9, R - 6, 18, 5); g.fill();
    g.fillStyle = "#14161b"; g.font = "700 11px Vazirmatn"; g.textAlign = "center"; g.direction = "ltr"; g.fillText(x.text, w - R + 6 + (R - 6) / 2, cy + 4);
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
  // The clock stays on top while the charts scroll under it: the test running and the time it has left.
  const clockName = h("b", {}), clockLeft = h("b", { class: "num lat" }), clockStage = h("small", {}), clock = h("div", { class: "live-clock" }, clockName, h("span", {}, t("Hy_Left")), clockLeft, clockStage);
  const el = h("section", { class: "hy-live" }, h("div", { class: "live-charts" }, h("header", { class: "live-head" }, clock, ranges), body), run.el);

  const redraw = () => { for (const c of cards) drawLines(c.canvas, c.lines.filter((l) => !off.has(l.id)), windowSec, c.lines.every((l) => value(l.id) === null)); };
  const paint = () => { for (const c of cards) for (const l of c.lines) l.now.textContent = fmt(value(l.id), l.unit) ?? ""; };
  async function refresh() {
    await Promise.all(cards.flatMap((c) => c.lines).map(async (l) => { try { l.series = await call("history.get", { id: l.id }); } catch { /* no history yet */ } }));
    redraw();
  }
  function build() {
    cards = []; body.replaceChildren();
    for (const [title, ...wants] of CARDS) {
      const lines = [], used = new Set(); let spare = 0;   // no two lines of one chart share a spare colour
      for (const [kind, roles, every, what] of wants) {   // `what` names a second reading of the same part
        const nodes = topNodes(kind);
        (every ? nodes : nodes.slice(0, 1)).forEach((n, i) => {
          const s = kind === "Motherboard" ? sensorsUnder(n).find((x) => roles.includes(x.role)) : pick(n, ...roles); if (!s) return;
          const first = !used.has(kind); used.add(kind);
          const many = every && nodes.length > 1, name = t(part(kind).key) + (many ? ` ${i + 1}` : "") + (what ? ` · ${t(what)}` : "");   // two drives are Storage 1 and Storage 2, as the design has them
          lines.push({ id: s.id, unit: s.unit, color: first ? hueOf(kind) : SPARE[spare++ % SPARE.length], label: name, series: null, now: h("b", { class: "num" }) });
        });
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
  // All the main parts are drawn for every test; the clock names the test that runs and its time left.
  function update(s) {
    if (!s.running) { built = ""; return; }
    const key = String(hw.nodes.length);
    if (key !== built) { built = key; build(); }
    const now = s.rows.find((r) => r.outcome === "Running");
    clockName.textContent = now ? now.name : ""; clockStage.textContent = now?.status ?? "";   // what it is doing now: a light phase shows next to nothing on the charts
    const left = now ? Math.max(0, (Number.parseInt(now.duration, 10) || 0) * (1 - now.percent)) : null;
    clockLeft.textContent = left === null ? "" : minSec(left);
  }
  const offSub = subscribe(() => { if (!el.offsetParent) return; paint(); refresh(); });
  const ro = new ResizeObserver(() => requestAnimationFrame(redraw)); ro.observe(body);
  return { el, update, off: () => { offSub(); ro.disconnect(); run.off(); } };
}
