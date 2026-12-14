// The drawings of the lighting page: each part as a line drawing in a recessed window, its LEDs the only colour on it. The lights are drawn from what the device
// reports (how many, its zones, a keyboard's key map and names); where on the real part each one sits is not reported, so the places are a likeness and the page says so.
// A header of the board cannot say what is plugged into it: it is drawn as a fan, or as a strip when the user says so.
import { t } from "./i18n.js";

const NS = "http://www.w3.org/2000/svg";
const svg = (tag, attrs = {}, ...kids) => { const e = document.createElementNS(NS, tag); for (const [k, v] of Object.entries(attrs)) if (v != null) e.setAttribute(k, v); e.append(...kids.flat(2).filter((k) => k != null)); return e; };
const rect = (x, y, width, height, cls, rx = 3) => svg("rect", { x, y, width, height, rx, class: cls });
const circle = (cx, cy, r, cls) => svg("circle", { cx, cy, r, class: cls });
const path = (d, cls) => svg("path", { d, class: cls });
const text = (x, y, s, cls = "sc-text", anchor = "middle") => svg("text", { x, y, class: cls, "text-anchor": anchor }, document.createTextNode(s));

// A fan seen from the front: seven blades around a hub. The blades turn (CSS).
function rotor(cx, cy, r) {
  const blade = `M ${cx} ${cy - r * 0.28} C ${cx + r * 0.2} ${cy - r * 0.62}, ${cx + r * 0.52} ${cy - r * 0.86}, ${cx + r * 0.34} ${cy - r * 0.93} C ${cx + r * 0.02} ${cy - r}, ${cx - r * 0.26} ${cy - r * 0.7}, ${cx - r * 0.2} ${cy - r * 0.2} Z`;
  return svg("g", { class: "sc-blades" }, circle(cx, cy, r * 0.96, "sc-sweep"), Array.from({ length: 7 }, (_, i) => svg("path", { d: blade, class: "sc-blade", transform: `rotate(${(360 / 7) * i} ${cx} ${cy})` })));
}
function fanFrame(cx, cy, size) {
  const h = size / 2;
  return svg("g", {}, rect(cx - h, cy - h, size, size, "sc-body", size * 0.12),
    [[-1, -1], [1, -1], [1, 1], [-1, 1]].map(([x, y]) => circle(cx + x * h * 0.82, cy + y * h * 0.82, size * 0.035, "sc-hole")), circle(cx, cy, h * 0.9, "sc-hollow"));
}

// A fan on its own, for the fans page.
export function fanIcon() {
  return svg("svg", { class: "sc sc-fanicon", viewBox: "0 0 100 100", "aria-hidden": "true" }, fanFrame(50, 50, 96), rotor(50, 50, 38), circle(50, 50, 11, "sc-hub"));
}

export function schematic(d, { fans = new Set(), onPick = null } = {}) {
  const leds = [];   // by LED number
  const root = svg("svg", { class: "sc", role: onPick ? "group" : "img", "aria-label": t("Rgb_Drawing", d.name), direction: "ltr" });
  // One LED: a soft halo and its core, both in the group's colour.
  const led = (i, shape, extra = null) => {
    const halo = shape.cloneNode(); halo.setAttribute("class", "sc-halo"); shape.setAttribute("class", "sc-core");
    const g = svg("g", { class: "sc-led" }, svg("title", {}, document.createTextNode(d.ledNames?.[i] || t("Rgb_Led", i + 1))), halo, shape, extra);
    if (onPick && i < d.colors.length) {
      g.classList.add("pick"); g.setAttribute("tabindex", "0"); g.setAttribute("role", "button"); g.setAttribute("aria-label", t("Rgb_Led", i + 1));
      g.addEventListener("click", () => onPick(i)); g.addEventListener("keydown", (e) => { if (e.key === "Enter" || e.key === " ") { e.preventDefault(); onPick(i); } });
    }
    leds[i] = g; return g;
  };
  const dot = (i, cx, cy, r) => led(i, circle(cx, cy, r));
  const bar = (i, x, y, w, h) => led(i, rect(x, y, w, h, "", Math.min(2.5, w / 3)));
  // `n` LEDs from number `from` along a straight run, as bars that share its length.
  const row = (from, n, x, y, w, h) => Array.from({ length: n }, (_, k) => bar(from + k, x + (w / n) * k + Math.min(0.6, w / n / 6), y, Math.max(0.8, w / n - Math.min(1.2, w / n / 3)), h));
  const ring = (from, n, cx, cy, r) => Array.from({ length: n }, (_, k) => { const a = (k / n) * 2 * Math.PI - Math.PI / 2; return dot(from + k, cx + r * Math.cos(a), cy + r * Math.sin(a), Math.max(1.2, Math.min(5, (Math.PI * r) / n - 0.8))); });
  // Rows of squares, for a long strip or anything with no drawing of its own.
  const grid = (from, n, x, y, w, per) => { const c = w / per; return { els: Array.from({ length: n }, (_, k) => bar(from + k, x + (k % per) * c + 0.8, y + Math.floor(k / per) * c + 0.8, c - 1.6, c - 1.6)), height: Math.ceil(n / per) * c }; };

  const zones = []; { let at = 0; for (const z of d.zones) { zones.push({ ...z, from: at }); at += z.leds; } if (at !== d.leds) zones.splice(0, zones.length, { name: "", leds: d.leds, from: 0 }); }
  const n = d.leds, W = 360, parts = [];
  let H = 180;

  if (d.kind === "Motherboard") {
    parts.push(rect(60, 6, 240, 190, "sc-pcb", 6), rect(68, 14, 34, 70, "sc-body", 5), rect(122, 30, 66, 66, "sc-body", 4), rect(134, 42, 42, 42, "sc-chip", 2),
      [0, 1, 2, 3].map((i) => rect(206 + i * 13, 18, 7, 100, "sc-slot", 1.5)), rect(272, 40, 18, 60, "sc-slot", 2),
      rect(76, 112, 150, 9, "sc-slot", 1.5), rect(76, 134, 150, 6, "sc-slot", 1.5), rect(76, 154, 150, 9, "sc-slot", 1.5),
      rect(232, 128, 52, 52, "sc-body", 8), [0, 1, 2, 3, 4].map((i) => rect(112 + i * 15, 14, 11, 9, "sc-chip", 1)),
      [0, 1, 2, 3].map((i) => circle(68 + (i % 2) * 224, 14 + Math.floor(i / 2) * 174, 3, "sc-hole")),
      // The small things that make a board read as a board: the socket's contacts, the power plugs, the cell, the drive ports and a few traces.
      Array.from({ length: 49 }, (_, i) => circle(138 + (i % 7) * 5.7, 46 + Math.floor(i / 7) * 5.7, 0.9, "sc-pin")),
      rect(268, 104, 20, 8, "sc-slot", 1), circle(104, 176, 9, "sc-chip"), circle(104, 176, 5, "sc-hub"),
      [0, 1, 2, 3].map((i) => rect(286, 128 + i * 12, 12, 9, "sc-slot", 1)), path("M 102 60 H 114 V 104 H 196 M 188 58 H 200 M 188 70 H 196 V 126 H 232 M 126 170 H 190 V 182 H 250", "sc-trace"));
    // The board's own lights sit on its covers; each header runs out below the board to what is plugged into it.
    const spots = [[74, 20, 22, 58], [238, 134, 40, 40], [292, 14, 4, 170], [64, 100, 4, 80]];
    zones.filter((z) => !z.resizable && z.leds > 0).forEach((z, zi) => {
      const [x, y, w, h] = spots[zi % spots.length], per = Math.max(1, Math.round(Math.sqrt((z.leds * w) / h))), rows = Math.ceil(z.leds / per);
      parts.push(Array.from({ length: z.leds }, (_, k) => bar(z.from + k, x + (k % per) * (w / per), y + Math.floor(k / per) * (h / rows), Math.max(1.6, w / per - 1.4), Math.max(1.6, h / rows - 1.4))));
    });
    // The headers with fans side by side in one row, the strips under them one above the other. A header's name is its number when a fan's column is too narrow for it.
    const headers = zones.filter((z) => z.resizable), withFan = headers.filter((z) => fans.has(z.name) && z.leds > 0);
    let y = 216;
    if (withFan.length) {
      const slot = W / withFan.length, size = Math.min(104, slot - 10), cy = y + 8 + size / 2;
      withFan.forEach((z, k) => {
        const cx = slot * (k + 0.5), name = z.name.length * 5.4 <= slot - 4 ? z.name : z.name.replace(/^Addressable /, "");
        parts.push(text(cx, y, name), fanFrame(cx, cy, size), rotor(cx, cy, size * 0.31), circle(cx, cy, size * 0.095, "sc-hub"), ring(z.from, z.leds, cx, cy, size * 0.385));
      });
      y += size + 34;
    }
    for (const z of headers.filter((z) => !withFan.includes(z))) {
      parts.push(rect(8, y - 6, 12, 12, "sc-chip", 2), text(30, y - 10, z.name, "sc-text", "start"), path(`M 20 ${y} H 28`, "sc-wire"), rect(28, y - 6, 324, 12, "sc-body", 6), z.leds > 0 ? row(z.from, z.leds, 34, y - 3.5, 312, 7) : text(190, y + 3, "0 LED"));
      y += 34;
    }
    H = headers.length ? y - 8 : 202;
  } else if (d.kind === "Memory") {
    H = 124;
    parts.push(path("M 14 34 H 346 V 100 H 192 V 94 H 184 V 100 H 14 Z", "sc-pcb"), path("M 24 34 H 336 L 346 46 V 84 L 334 92 H 26 L 14 84 V 46 Z", "sc-body"),
      path("M 40 84 L 96 44 H 118 L 62 84 Z M 240 84 L 296 44 H 318 L 262 84 Z", "sc-chip"), Array.from({ length: 52 }, (_, i) => rect(20 + i * 6.1 + (i >= 27 ? 6 : 0), 101, 3.4, 9, "sc-gold", 0.6)),
      path(Array.from({ length: 22 }, (_, i) => `M ${126 + i * 5} 52 v 24`).join(" "), "sc-trace"), [22, 338].map((x) => circle(x, 66, 3, "sc-hole")),
      rect(22, 14, 316, 22, "sc-hollow", 6), row(0, n, 28, 18, 304, 14));
  } else if (d.kind === "Graphics") {
    H = 168;
    parts.push(rect(8, 12, 9, 140, "sc-slot", 1), rect(18, 22, 334, 116, "sc-body", 12), rect(70, 139, 150, 12, "sc-pcb", 1), Array.from({ length: 30 }, (_, i) => rect(76 + i * 4.7, 142, 2.6, 8, "sc-gold", 0.5)),
      path(Array.from({ length: 52 }, (_, i) => `M ${28 + i * 6.1} 46 v 84`).join(" "), "sc-trace"), path("M 24 130 H 346 M 24 46 H 346", "sc-wire"), [4, 40, 76, 112].map((y) => rect(10, y + 20, 5, 18, "sc-chip", 1)),
      [0, 1, 2].map((i) => svg("g", {}, circle(78 + i * 108, 88, 44, "sc-hollow"), rotor(78 + i * 108, 88, 40), circle(78 + i * 108, 88, 11, "sc-hub"))),
      rect(300, 14, 34, 9, "sc-chip", 1), rect(54, 26, 252, 12, "sc-hollow", 6), row(0, n, 58, 28.5, 244, 7));
  } else if (d.kind === "Cooler") {
    H = 200;
    parts.push(fanFrame(180, 100, 188), rotor(180, 100, 62), circle(180, 100, 17, "sc-hub"), ring(0, n, 180, 100, 74));
  } else if (d.kind === "Keyboard") {
    const keys = zones.find((z) => z.matrix);
    let y = 14;
    if (keys) {
      const cols = keys.width, rows = Math.ceil(keys.matrix.length / cols), c = 340 / cols, hh = Math.min(26, Math.max(c, 15));
      parts.push(rect(4, 6, 352, rows * hh + 16, "sc-body", 10));
      keys.matrix.forEach((local, k) => {
        if (local < 0 || local >= keys.leds) return;
        const i = keys.from + local, x = 10 + (k % cols) * c, ky = y + Math.floor(k / cols) * hh, label = (d.ledNames?.[i] || "").replace(/^Key: /, "");
        parts.push(led(i, rect(x + 0.7, ky + 0.7, c - 1.4, hh - 1.4, "", 2.5), label && label.length <= 3 && c >= 12 ? text(x + c / 2, ky + hh / 2 + 3, label, "sc-key") : null));
      });
      y += rows * hh + 20;
    }
    for (const z of zones.filter((x) => x !== keys && x.leds > 0)) {
      if (z.name) parts.push(text(10, y + 6, z.name, "sc-text", "start"));
      const g = grid(z.from, z.leds, 10, y + 10, 340, 24); parts.push(g.els); y += g.height + 18;
    }
    H = y;
  } else if (d.kind === "Mouse") {
    H = 210;
    parts.push(path("M 180 10 C 232 10 240 70 238 112 C 236 172 214 200 180 200 C 146 200 124 172 122 112 C 120 70 128 10 180 10 Z", "sc-body"), path("M 123 84 H 237 M 180 10 V 84", "sc-wire"), rect(172, 28, 16, 36, "sc-chip", 8));
    if (n === 1) parts.push(dot(0, 180, 150, 14));
    else if (n > 1) {
      const many = Math.ceil((n - 2) / 2);
      parts.push(bar(0, 176, 32, 8, 28), dot(1, 180, 154, 12), Array.from({ length: n - 2 }, (_, k) => dot(k + 2, 180 + (k % 2 ? 49 : -49), 92 + (Math.floor(k / 2) * 84) / Math.max(1, many - 1), Math.min(5, 40 / many))));
    }
  } else if (d.kind === "Storage") {
    H = 110;
    parts.push(path("M 20 28 H 340 V 84 H 20 V 62 H 28 V 50 H 20 Z", "sc-pcb"), Array.from({ length: 8 }, (_, i) => rect(21, 31 + i * 6.4, 7, 3.2, "sc-gold", 0.5)), rect(44, 36, 80, 40, "sc-chip"), rect(136, 36, 80, 40, "sc-chip"), rect(228, 36, 96, 40, "sc-chip"), row(0, n, 44, 12, 280, 10));
  } else if (d.kind === "Case") {
    const g = grid(0, n, 110, 24, 92, 8); H = Math.max(210, 36 + g.height);
    parts.push(rect(94, 6, 172, H - 16, "sc-body", 10), rect(106, 18, 100, H - 40, "sc-hollow", 6), [0, 1, 2].map((i) => svg("g", {}, circle(236, 46 + i * 56, 22, "sc-hollow"), rotor(236, 46 + i * 56, 20), circle(236, 46 + i * 56, 6, "sc-hub"))), g.els);
  } else {
    const g = grid(0, n, 14, 16, 332, Math.max(8, Math.min(30, n)));
    H = g.height + 32; parts.push(rect(6, 8, 348, g.height + 16, "sc-body", 10), g.els);
  }

  root.setAttribute("viewBox", `0 0 ${W} ${H}`); root.append(...parts.flat(2).filter(Boolean));
  const runs = zones.filter((z) => z.leds > 0).map((z) => ({ from: z.from, n: z.leds }));
  return { el: root, runs: runs.length ? runs : [{ from: 0, n }], set(colors) { leds.forEach((g, i) => { if (g) g.style.color = colors[i] || "#000000"; }); } };
}

// ——— The effects as the drawings play them: a likeness of what the app or the device does, not a reading of the lights. ———
const hex = (r, g, b) => "#" + [r, g, b].map((v) => Math.round(Math.max(0, Math.min(255, v))).toString(16).padStart(2, "0")).join("");
const rgb = (c) => { const v = parseInt(c.slice(1), 16); return [v >> 16, (v >> 8) & 255, v & 255]; };
const scale = (c, f) => hex(...rgb(c).map((v) => v * Math.max(0, Math.min(1, f))));
const frac = (x) => x - Math.floor(x);
const sample = (cs, pos, loop) => {
  const n = cs.length; if (n === 1) return cs[0];
  const at = loop ? frac(pos) * n : Math.max(0, Math.min(1, pos)) * (n - 1), i = Math.min(Math.floor(at), loop ? n - 1 : n - 2), f = at - i, a = rgb(cs[i]), b = rgb(cs[loop ? (i + 1) % n : i + 1]);
  return hex(...a.map((v, k) => v + (b[k] - v) * f));
};
const wheel = (h) => { const k = (m) => Math.max(0, Math.min(1, Math.abs(frac(h + m) * 6 - 3) - 1)); return hex(k(0) * 255, k(2 / 3) * 255, k(1 / 3) * 255); };
const noise = (i, k) => frac(Math.sin(i * 12.9898 + k * 78.233) * 43758.5453);

export function frame(look, seconds, runs, total) {
  const { fx, colors, speed = 60, bright = 100, back = false } = look;
  const rate = 0.2 + 1.8 * speed / 100, level = bright / 100, dir = back ? 1 : -1, out = new Array(total).fill("#000000"), c0 = colors[0];
  for (const { from, n } of runs) for (let k = 0; k < n; k++) {
    const i = from + k, p = k / n, along = n <= 1 ? 0 : (back ? n - 1 - k : k) / (n - 1);
    let c = sample(colors, along, false);
    if (fx === "Rainbow") c = wheel(frac(p + dir * seconds * rate * 0.5));
    else if (fx === "Cycle") c = wheel(frac(seconds * rate * 0.25));
    else if (fx === "Flow" && colors.length > 1) c = sample(colors, p + dir * seconds * rate * 0.5, true);
    else if (fx === "Breathing") c = scale(c0, 0.5 - 0.5 * Math.cos(Math.PI * seconds * rate));
    else if (fx === "Flash") c = frac(seconds * rate) < 0.5 ? c0 : "#000000";
    else if (fx === "Random") { const u = seconds * rate / 1.2 + noise(i, -2), s = Math.floor(u); const pick = (m) => colors.length > 1 ? colors[Math.floor(noise(i, m) * colors.length)] : wheel(noise(i, m)); c = sample([pick(s), pick(s + 1)], u - s, false); }
    else if (fx === "Chase") { const q = frac(p + dir * seconds * rate * 0.4) / 0.35; c = q >= 1 ? "#000000" : scale(colors.length > 1 ? sample(colors, q, false) : c0, Math.sin(Math.PI * q)); }
    else if (fx === "Music") { const loud = Math.abs(Math.sin(seconds * 5.3) * Math.sin(seconds * 2.1)); c = scale(c, loud * n - (back ? n - 1 - k : k)); }
    else if (fx === "Screen") c = wheel(frac(along * 0.5 + seconds * 0.08));
    out[i] = level >= 1 ? c : scale(c, level);
  }
  return out;
}

// One clock for every drawing that moves: ten pictures a second, none while the window is hidden or the user asked for less motion; a drawing taken off the page leaves it.
const moving = new Map(); let clock = 0;
export function play(drawing, look) {
  const total = drawing.runs.reduce((a, r) => Math.max(a, r.from + r.n), 0);
  if (look.fx === "Static" || matchMedia("(prefers-reduced-motion: reduce)").matches) { moving.delete(drawing); drawing.set(frame(look, 0.7, drawing.runs, total)); return; }
  moving.set(drawing, { look, total, seen: false });
  clock ||= setInterval(() => {
    if (document.hidden) return;
    const seconds = performance.now() / 1000;
    for (const [dr, m] of moving) { if (dr.el.isConnected) { m.seen = true; dr.set(frame(m.look, seconds, dr.runs, m.total)); } else if (m.seen) moving.delete(dr); }
    if (!moving.size) { clearInterval(clock); clock = 0; }
  }, 100);
}
export function halt(drawing) { moving.delete(drawing); }
