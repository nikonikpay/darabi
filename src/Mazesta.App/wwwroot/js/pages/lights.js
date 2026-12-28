// The lighting page: the colours and effects of the memory, graphics card, board, fans and strips, through OpenRGB (a separate program the app runs as its server).
// A panel for the whole set (one colour, a gradient of two, or a ready spectrum, with one effect by name and its speed and brightness, for every device that has it),
// then a card for each device with the same choice and its own modes, and, for a board, the number of LEDs of each output (an addressable header is listed with
// none until it is told). The makers' own lighting programs are stopped while the page holds the lights and started again when it lets go; the page says which.
// Nothing is shown as done that the program refused.
import { model3d, LANE } from "../model3d.js";
import { call } from "../bridge.js";
import { t } from "../i18n.js";
import { h, icon } from "../ui.js";
import { box } from "../groups.js";
import { coolerScreen } from "../cooler-screen.js";
import { schematic, play, halt } from "../schematic.js";
import { rigLights, plugKey } from "../rig-lights.js";
import { rigKind, rigName, openPart } from "../laptop-parts.js";

const MODEL3D = { Memory: "ram", Graphics: "gpu", Motherboard: "board", Cooler: "fan" };
const ICON = { Motherboard: "board", Memory: "ram", Graphics: "gpu", Cooler: "fan", Strip: "strip", Keyboard: "keyboard", Mouse: "mouse", Storage: "drive", Case: "case", Other: "bolt" };
const HUE = { Motherboard: "p-board", Memory: "p-ram", Graphics: "p-gpu", Cooler: "p-cpu", Storage: "p-storage", Strip: "p-net" };
const PALETTE = ["#ff0000", "#ff5a00", "#ffa000", "#ffd400", "#a8ff00", "#00e676", "#00e5ff", "#2979ff", "#3d2bff", "#8e44ff", "#ff2bd6", "#ffffff"];
const LOOKS = { solid: "drop", gradient: "duo", preset: "layers" };
const FX_ICON = { Static: "bulb", Breathing: "pulse", Rainbow: "rainbow", Cycle: "refresh", Flash: "bolt", Music: "volume", Screen: "win" };
// These two follow the PC (the app runs them): no speed to choose.
const LIVE = ["Music", "Screen"];
const SPECTRUM = ["#ff0000", "#ffd400", "#00e676", "#00e5ff", "#2979ff", "#ff2bd6", "#ff0000"];
// Which way the colours run matters for an effect that travels, and for a still one of two or more colours (a gradient laid one way or the other).
const MOVES = ["Flow", "Rainbow", "Chase", "Music", "Screen"];
const directed = (st, several) => !st.own && (MOVES.includes(st.fx) || (st.fx === "Static" && several));
const back = (dir) => dir === "rtl" || dir === "btt";

// Colours that go together, worked out from the one the user picked (hue turned on the wheel): next to it, across from it, a triad, and shades of it.
function toHsl(hex) {
  const n = parseInt(hex.slice(1), 16), r = (n >> 16) / 255, g = ((n >> 8) & 255) / 255, b = (n & 255) / 255, mx = Math.max(r, g, b), mn = Math.min(r, g, b), l = (mx + mn) / 2, d = mx - mn;
  let hh = 0; if (d) hh = mx === r ? ((g - b) / d + (g < b ? 6 : 0)) : mx === g ? (b - r) / d + 2 : (r - g) / d + 4;
  return { h: hh * 60, s: d ? d / (1 - Math.abs(2 * l - 1)) : 0, l };
}
function fromHsl(h, s, l) {
  h = ((h % 360) + 360) % 360; const k = (n) => (n + h / 30) % 12, a = s * Math.min(l, 1 - l), f = (n) => l - a * Math.max(-1, Math.min(k(n) - 3, Math.min(9 - k(n), 1)));
  return "#" + [f(0), f(8), f(4)].map((x) => Math.round(x * 255).toString(16).padStart(2, "0")).join("");
}
function harmonies(hex) {
  const { h, s, l } = toHsl(hex), bright = Math.max(s, 0.85), mid = Math.min(Math.max(l, 0.4), 0.6);
  return [["analogous", [fromHsl(h - 35, bright, mid), hex, fromHsl(h + 35, bright, mid)]], ["complement", [hex, fromHsl(h + 180, bright, mid)]],
    ["triad", [hex, fromHsl(h + 120, bright, mid), fromHsl(h + 240, bright, mid)]], ["mono", [fromHsl(h, bright, 0.3), fromHsl(h, bright, 0.5), fromHsl(h, bright, 0.75)]]];
}
// The first LED that is lit: what the card's colour starts as (a card that began dark must not offer black, which would switch the part off).
const lit = (d) => (d.colors || []).find((c) => /^#[0-9a-f]{6}$/i.test(c) && c.toLowerCase() !== "#000000");
// Laid as the LED strips on the cards are: the first LED at the start of the line (the right in Persian).
const grad = (cs) => cs.length > 1 ? `linear-gradient(${document.dir === "rtl" ? 270 : 90}deg, ${cs.join(", ")})` : cs[0];
const ONBOARD = { "Onboard lights": "Rgb_Zone_Onboard" };
// A device that is one light here may well have several on it, but takes one colour for all of them: "1 LED" would say otherwise.
const ledsText = (n) => n === 1 ? t("Rgb_Leds_One") : t("Rgb_Leds", n);
const MAX_STOPS = 4;   // a gradient takes two to four colours
const look = (color) => ({ dir: "ltr", kind: "solid", a: color, g: [color, fromHsl(toHsl(color).h + 180, 1, 0.5)], edit: 0, preset: null, fx: "Static", own: "" });

// What the host kept as a device's (or the whole set's) look, turned back into the choice the page shows, so a page opened later shows what is set, not a fresh start.
const pick = (o, k) => o?.[k] ?? o?.[k[0].toUpperCase() + k.slice(1)];
function seed(st, lk, modes = []) {
  if (!lk) return false;
  const mode = pick(lk, "mode"), palette = pick(lk, "palette"), color = pick(lk, "color"), leds = pick(lk, "leds");
  if (pick(lk, "off") || leds?.length) return false;   // a dark or a per-LED look is shown by the strip itself
  if (mode) { const univ = ["Static", "Flow", "Breathing", "Rainbow", "Cycle", "Flash", "Random", "Chase", ...LIVE].includes(mode); st.fx = univ ? mode : "Static"; st.own = univ ? "" : String(modes.find((m) => m.name === mode)?.index ?? ""); }
  if (palette?.startsWith("custom:")) { const cs = palette.slice(7).split(",").slice(0, MAX_STOPS); if (cs.length > 1) { st.kind = "gradient"; st.g = cs; st.edit = 0; st.a = cs[0]; st.touched = true; } }
  else if (palette) { st.kind = "preset"; st.preset = palette; st.touched = true; }
  else if (color) { st.a = color; st.touched = true; }
  st.speed = pick(lk, "speed") ?? st.speed; st.bright = pick(lk, "brightness") ?? st.bright; st.dir = pick(lk, "direction") || st.dir;
  return true;
}

// What is chosen on each card and on the whole set, kept for the app's run: going to another page and back shows the last choice, not a fresh one.
const ui = new Map();
const allSt = { ...look("#ff0000"), speed: 60, bright: 100 };
let chosen = "all";   // the part on the stage: a device's key, or the whole set

export function mount(el) {
  let state = null;
  const msg = h("p", { class: "msg" }), makers = h("p", { class: "note", hidden: true });
  const keep = h("input", { type: "checkbox", class: "switch", "aria-label": t("Rgb_Keep") });
  // A laptop is not searched by itself (the search reads the bus some laptops' touchpads are on); this is how the user asks for it.
  const lapAuto = h("input", { type: "checkbox", class: "switch", "aria-label": t("Rgb_LaptopAuto"), onchange: () => run("rgb.laptopAuto", { on: lapAuto.checked }) });
  const lapBox = h("div", { hidden: true }, h("label", { class: "rgb-field inline" }, lapAuto, h("span", {}, t("Rgb_LaptopAuto"))), h("p", { class: "note" }, t("Rgb_LaptopNote")));
  // What the lights do at sleep and shutdown (the background monitor carries it out).
  const powerEnd = h("select", { class: "field", "aria-label": t("Rgb_PowerEnd"), onchange: (e) => run("rgb.powerEnd", { value: e.target.value }) }, ...["leave", "off", "on"].map((v) => h("option", { value: v }, t("Rgb_PowerEnd_" + v))));
  const start = h("button", { class: "btn primary", type: "button", onclick: () => run("rgb.start", { keepMakers: keep.checked }) }, icon("bolt"), t("Rgb_Connect"));
  const release = h("button", { class: "btn tint t-release", type: "button", hidden: true, onclick: () => run("rgb.release") }, icon("swap"), t("Rgb_Release"));
  const dark = h("button", { class: "btn tint t-dark", type: "button", hidden: true, onclick: () => run("rgb.dark", { on: !state?.dark }) }, icon("bulb"), t("Rgb_Dark_Off"));
  // A search from the beginning: the lights' server is started afresh and every part looked for again; the report below says what was found, what was not, and what stood in the way.
  const rescan = h("button", { class: "btn tint t-scan", type: "button", onclick: () => run("rgb.rescan", { keepMakers: keep.checked }) }, icon("search"), t("Rgb_Rescan"));
  const scanBox = h("section", { class: "rgb-scan", hidden: true, "aria-live": "polite" });
  // Parts Windows lists whose lights controller no driver of the app drives yet: shown as found, and nothing is sent to them.
  const foundBox = h("section", { class: "rgb-found", hidden: true });
  const list = h("div", { class: "rgb-cards" });
  let alive = true, poll = 0;

  function drawScan(r) {
    const names = (a) => a.join(t("Rgb_Sep"));
    const kind = (k) => t(`Rgb_Kind_${k}`);
    const rows = r.found.length
      ? r.found.map((d) => h("li", {}, icon(ICON[d.kind] || "bolt"), h("b", {}, d.name), h("small", {}, [kind(d.kind), d.vendor, d.leds ? ledsText(d.leds) : ""].filter(Boolean).join(" · "))))
      : [h("li", { class: "none" }, t("Rgb_Scan_None"))];
    const blockers = [];
    if (r.makersStopped.length) blockers.push(h("p", { class: "note ok" }, t("Rgb_Scan_MakersStopped", names(r.makersStopped))));
    if (r.makersRunning.length) blockers.push(h("p", { class: "note warn" }, t("Rgb_Scan_MakersRunning", names(r.makersRunning))));
    if (r.monitorsClosed.length) blockers.push(h("p", { class: "note ok" }, t("Rgb_Scan_MonitorsClosed", names(r.monitorsClosed))));
    if (r.monitors.length) blockers.push(h("p", { class: "note warn" }, t("Rgb_Scan_Monitors", names(r.monitors))),
      h("div", { class: "btn-row" }, h("button", { class: "btn primary", type: "button", onclick: () => run("rgb.rescan", { keepMakers: keep.checked, closeMonitors: true }) }, icon("stop"), t("Rgb_Scan_CloseAndSearch"))));
    const missing = r.missing.length ? [h("p", { class: "note warn" }, t("Rgb_Scan_Missing", names(r.missing.map(kind)))), h("p", { class: "note" }, t("Rgb_Scan_MissingWhy"))] : [];
    const clear = !blockers.length && !missing.length && r.found.length;
    scanBox.hidden = false;
    scanBox.replaceChildren(h("h3", { class: "h3" }, t("Rgb_Scan_Title", r.at)), h("ul", { class: "rgb-scan-list" }, rows), ...missing, ...blockers,
      clear ? h("p", { class: "note ok" }, t("Rgb_Scan_Clear")) : null, r.cards.length ? h("p", { class: "note" }, t("Rgb_Scan_Cards", names(r.cards))) : null);
  }

  // The colour of a look (st): one colour, a gradient of two the user picks (either stop is edited by the same swatches and hue), or a spectrum (ready, or made from
  // the colour), above a strip that shows it as it will run. Colour changes update in place: a redraw would drop the hue slider out of the user's hand.
  function studio(st, changed) {
    const cur = () => st.kind === "gradient" ? st.g[st.edit] : st.a;
    const presetColors = () => st.preset?.startsWith("custom:") ? st.preset.slice(7).split(",") : (state?.palettes || []).find((p) => p.id === st.preset)?.colors;
    const colors = () => st.kind === "gradient" ? st.g : st.kind === "preset" && st.preset ? presetColors() || [st.a] : [st.a];
    const preview = h("div", { class: "rgb-preview", role: "img" }, h("i"));
    const setColor = (c) => { if (st.kind === "gradient") st.g[st.edit] = c; else st.a = c; st.touched = true; update(); };
    const well = h("input", { type: "color", class: "rgb-well", "aria-label": t("Rgb_Color"), oninput: (e) => setColor(e.target.value) });
    const hex = h("b", { class: "rgb-hex lat" });
    const hue = h("input", { type: "range", class: "rgb-hue", dir: "ltr", min: 0, max: 360, value: 0, title: t("Rgb_Hue"), "aria-label": t("Rgb_Hue"), oninput: (e) => setColor(fromHsl(Number(e.target.value), 1, 0.5)) });
    const sws = PALETTE.map((c) => h("button", { class: "rgb-sw", type: "button", style: { background: c, color: c }, title: c, "aria-label": c, onclick: () => setColor(c) }));
    const picker = h("div", { class: "rgb-picker" }, h("label", { class: "rgb-wellbox" }, well, hex), h("div", { class: "rgb-pickcol" }, h("div", { class: "rgb-swatches", role: "group", "aria-label": t("Rgb_Color") }, sws), hue));
    // The colours of a gradient: two to four, each a button that selects it for the picker below; add one (copied from the last, hue turned) or remove the selected one.
    const stops = h("div", { class: "rgb-stops" });
    const drawStops = () => stops.replaceChildren(...[
      ...st.g.map((c, i) => h("button", { type: "button", class: "rgb-stop", "aria-pressed": String(st.edit === i), onclick: () => { st.edit = i; update(); } },
        h("i", { style: { background: c } }), h("span", {}, h("small", {}, t("Rgb_Stop", i + 1)), h("b", { class: "lat" }, c.toUpperCase())))),
      h("button", { type: "button", class: "rgb-swapbtn", title: t("Rgb_Swap"), "aria-label": t("Rgb_Swap"), onclick: () => { st.g.reverse(); st.edit = st.g.length - 1 - st.edit; update(); } }, icon("swap")),
      st.g.length < MAX_STOPS ? h("button", { type: "button", class: "rgb-swapbtn", title: t("Rgb_AddStop"), "aria-label": t("Rgb_AddStop"), onclick: () => { st.g.push(fromHsl(toHsl(st.g[st.g.length - 1]).h + 70, 1, 0.5)); st.edit = st.g.length - 1; update(); } }, "+") : null,
      st.g.length > 2 ? h("button", { type: "button", class: "rgb-swapbtn", title: t("Rgb_DropStop"), "aria-label": t("Rgb_DropStop"), onclick: () => { st.g.splice(st.edit, 1); st.edit = Math.min(st.edit, st.g.length - 1); update(); } }, "−") : null].filter(Boolean));
    const chip = (cs, label, pressed, onclick, wide) => h("button", { class: `rgb-pal${wide ? " wide" : ""}`, type: "button", "aria-pressed": String(pressed), title: label, "aria-label": label, onclick }, h("i", { style: { background: grad(cs) } }), h("span", {}, label));
    const pairs = h("div", { class: "rgb-palettes" }), presets = h("div", { class: "rgb-palettes" }), mine = h("div", { class: "rgb-palettes" });
    const body = h("div", { class: "rgb-look-body" });
    const tabs = Object.keys(LOOKS).map((k) => h("button", { type: "button", role: "radio", class: "rgb-tab", onclick: () => { st.kind = k; draw(); } }, icon(LOOKS[k]), h("span", {}, t("Rgb_Look_" + k))));
    function update() {
      const c = cur(), cs = colors();
      well.value = c; hex.textContent = c.toUpperCase();
      if (document.activeElement !== hue) hue.value = Math.round(toHsl(c).h);
      for (const b of sws) b.setAttribute("aria-pressed", String(b.title === c.toLowerCase()));
      if (st.kind === "gradient") drawStops();
      // Rainbow and colour cycle always show the whole spectrum; only "Flow" moves the colours chosen here.
      const spectrum = st.fx === "Rainbow" || st.fx === "Cycle" || (st.fx === "Random" && cs.length < 2), flow = st.fx === "Flow" && cs.length > 1;
      const shown = spectrum ? SPECTRUM : flow ? [...cs, cs[0]] : cs, aimed = directed(st, cs.length > 1);
      // With a direction the preview runs as it is named (left to right starts, and travels, from the left); otherwise as the page reads.
      preview.firstChild.style.background = aimed && shown.length > 1 ? `linear-gradient(${back(st.dir) ? 270 : 90}deg, ${shown.join(", ")})` : grad(shown);
      preview.dataset.fx = st.own ? "" : st.fx; preview.dataset.dir = aimed ? (back(st.dir) ? "back" : "on") : ""; preview.setAttribute("aria-label", t("Rgb_Preview"));
      changed?.(cs.length > 1);
      pairs.replaceChildren(...harmonies(st.g[0]).map(([id, cs2]) => chip(cs2, t("Rgb_Harm_" + id), st.g.join() === cs2.join(), () => { st.g = [...cs2]; st.edit = Math.min(st.edit, st.g.length - 1); update(); })));
      for (const b of presets.children) b.setAttribute("aria-pressed", String(b.dataset.id === st.preset));
      mine.replaceChildren(...harmonies(st.a).map(([id, cs2]) => { const v = "custom:" + cs2.join(","); return chip(cs2, t("Rgb_Harm_" + id), st.preset === v, () => { st.preset = v; update(); }); }));
    }
    function draw() {
      tabs.forEach((b, i) => b.setAttribute("aria-checked", String(Object.keys(LOOKS)[i] === st.kind)));
      presets.replaceChildren(...(state?.palettes || []).map((p) => { const b = chip(p.colors, t("Rgb_Palette_" + p.id), st.preset === p.id, () => { st.preset = st.preset === p.id ? null : p.id; update(); }, true); b.dataset.id = p.id; return b; }));
      body.replaceChildren(...(st.kind === "solid" ? [picker]
        : st.kind === "gradient" ? [stops, picker, h("p", { class: "rgb-sub" }, t("Rgb_Suggest")), pairs, h("p", { class: "note" }, t("Rgb_Gradient_Note"))]
        : [h("p", { class: "rgb-sub" }, t("Rgb_Palettes")), presets, h("p", { class: "rgb-sub" }, t("Rgb_Harmony")), mine]));
      update();
    }
    draw();
    return {
      el: h("div", { class: "rgb-studio" }, h("div", { class: "rgb-tabs", role: "radiogroup", "aria-label": t("Rgb_ColorKind") }, tabs), preview, body),
      update, draw, colors,
      // What the bridge is sent: the colour, and the spectrum it runs through when there is one.
      payload: () => st.kind === "gradient" ? { color: st.g[0], palette: `custom:${st.g.join(",")}` } : st.kind === "preset" && st.preset ? { color: colors()[0], palette: st.preset } : { color: st.a },
      direction: () => directed(st, colors().length > 1) ? { direction: st.dir } : {},
      set disabled(v) { this.el.classList.toggle("off", v); this.el.inert = v; },
    };
  }

  // The effects every device is offered, as tiles, and a list of the devices' own (for a card, its own modes by number; for the set, by name).
  function effects(st, own, onPick, oneLight) {
    const tiles = (state?.effects || []).map((e) => h("button", { type: "button", role: "radio", class: "rgb-fx", "data-fx": e, onclick: () => { st.fx = e; st.own = ""; sel.value = ""; mark(); onPick(); } }, icon(FX_ICON[e] || "sparkle"), h("span", {}, t("Rgb_Fx_" + e))));
    const sel = h("select", { class: "field", "aria-label": t("Rgb_OwnMode"), onchange: () => { st.own = sel.value; mark(); onPick(); } }, h("option", { value: "" }, t("Rgb_OwnMode_None")), own);
    sel.value = st.own;
    // Which way the colours run: shown for the effects that travel, and for a still look of two or more colours (the caller says how many there are).
    const dirSel = h("select", { class: "field", "aria-label": t("Rgb_Dir"), onchange: () => { st.dir = dirSel.value; onPick(); } }, ...["ltr", "rtl", "ttb", "btt"].map((v) => h("option", { value: v }, t("Rgb_Dir_" + v))));
    dirSel.value = st.dir || "ltr";
    const dirRow = h("label", { class: "rgb-field" }, h("span", {}, t("Rgb_Dir")), dirSel);
    let several = false;
    const live = h("p", { class: "note" }, t("Rgb_Live_Note"));
    const mark = () => { tiles.forEach((b) => b.setAttribute("aria-checked", String(!st.own && b.dataset.fx === st.fx))); dirRow.hidden = oneLight || !directed(st, several); live.hidden = !!st.own || !LIVE.includes(st.fx); };
    mark();
    return { el: h("div", { class: "rgb-fxbox" }, h("div", { class: "rgb-fxs", role: "radiogroup", "aria-label": t("Rgb_Effect") }, tiles), live, h("div", { class: "rgb-opts" }, dirRow, own.length ? h("label", { class: "rgb-field" }, h("span", {}, t("Rgb_OwnMode")), sel) : null)),
      colours(many) { several = many; mark(); } };
  }

  // ——— The whole set ———
  const allSpeed = range("Rgb_Speed", allSt.speed), allBright = range("Rgb_Brightness", allSt.bright);
  allSpeed.el.querySelector("input").addEventListener("change", () => { allSt.speed = allSpeed.value(); }); allBright.el.querySelector("input").addEventListener("change", () => { allSt.bright = allBright.value(); });
  const allBody = h("div", { class: "rgb-all-body", hidden: true });
  let allStudio = null;
  let allSeeded = false;
  function drawAll(s) {
    if (!allSeeded) { allSeeded = true; seed(allSt, pick(s.scene, "all"), []); allSpeed.set(allSt.speed); allBright.set(allSt.bright); }
    const sync = () => { allBright.el.hidden = !allSt.own && allSt.fx === "Static"; allSpeed.el.hidden = allBright.el.hidden || (!allSt.own && LIVE.includes(allSt.fx)); allStudio.update(); };
    const fxs = effects(allSt, s.modeNames.map((n) => h("option", { value: n }, n)), sync);
    allStudio = studio(allSt, fxs.colours); paced(allStudio, allSpeed);
    const touched = () => { allPreview = true; paintOverview(); };
    const controls = h("div", { onclick: touched, oninput: touched, onchange: touched }, h("p", { class: "rgb-sub" }, t("Rgb_Effect")), fxs.el, allStudio.el, h("div", { class: "rgb-row" }, allSpeed.el, allBright.el));
    allBody.replaceChildren(h("div", { class: "rgb-split" }, h("div", { class: "rgb-side" }, controls,
      h("div", { class: "btn-row" },
        h("button", { class: "btn primary", type: "button", onclick: () => { allPreview = false; run("rgb.set", { device: -1, ...allStudio.payload(), modeName: allSt.own || allSt.fx, ...allStudio.direction(), ...(allSt.own || allSt.fx !== "Static" ? { speed: allSpeed.value(), brightness: allBright.value() } : {}) }); } }, icon("check"), t("Rgb_ApplyAll")),
        h("button", { class: "btn", type: "button", onclick: () => { allPreview = false; run("rgb.set", { device: -1, color: "" }); } }, t("Rgb_OffAll"))),
      h("p", { class: "note" }, t("Rgb_Effect_Note"))),
      h("div", { class: "rgb-stage" }, tower, overview, h("p", { class: "note rgb-led-hint" }, t("Rgb_Drawing_Note")))));
    if (!tower.firstChild) model3d(tower, rigKind(), { name: rigName(), colors: (lane, seconds) => rig(lane, seconds), onPick: (part) => { const key = rig.of(part); if (key) select(key); else openPart(part); } });
    sync(); paintOverview();
  }

  // The whole set on one stage: the home page's 3D computer with the lights of the parts inside it, a keyboard and a mouse before it, and what has no place there (a strip) drawn small below.
  // A click opens the part. Each plays the look it was given; a change in the set's controls plays on all of them before it is applied.
  const overview = h("div", { class: "rgb-overview" }), tower = h("div", { class: "rgb-tower" });
  const laptop = rigKind() === "laptop"; let rig = rigLights(null);
  let minis = [], allPreview = false;
  function drawOverview(s) {
    for (const m of minis) halt(m.drawing);
    const inside = rigLights(s.devices, null, laptop).keys; tower.hidden = !laptop && !inside.size;   // a laptop is shown as one even when only loose devices are lit: its keys stay dark
    minis = s.devices.map((d, i) => ({ d, i })).filter(({ d }) => !inside.has(d.key)).map(({ d, i }) => ({ d, i, drawing: schematic(d, { fans: fansOf(d) }) }));
    overview.replaceChildren(...minis.map(({ d, i, drawing }) => h("button", { type: "button", class: "rgb-mini", onclick: () => select(d.key) }, drawing.el, h("span", {}, partName(s.devices, i)))));
    paintOverview();
  }
  function paintOverview() {
    const tried = allPreview && allStudio && allSt.own === "" ? { fx: allSt.fx, colors: allStudio.colors(), speed: allSpeed.value(), bright: allSt.fx === "Static" ? 100 : allBright.value(), back: back(allSt.dir) } : null;
    rig = rigLights(state?.devices, tried, laptop); tower.desk?.(rig.desk); tower.redraw?.();
    for (const { d, drawing } of minis) { const lk = tried || d.shown; if (lk) play(drawing, lk); else { halt(drawing); drawing.set(d.colors); } }
  }

  // The row of parts: the one chosen is on the stage below. Each carries its lights' colours as they are.
  const fansOf = (d) => new Set(d.zones.filter((z) => z.resizable && localStorage.getItem(plugKey(d, z)) !== "strip").map((z) => z.name));
  const partName = (all, i) => { const same = all.filter((x) => x.name === all[i].name); return same.length > 1 ? `${all[i].name} (${same.indexOf(all[i]) + 1})` : all[i].name; };
  const rail = h("div", { class: "rgb-rail", role: "group", "aria-label": t("Rgb_All"), hidden: true });
  const glow = (colors) => { const step = Math.max(1, Math.floor(colors.length / 8)), cs = colors.filter((_, i) => i % step === 0); return cs.length > 1 ? `linear-gradient(90deg, ${cs.join(", ")})` : cs[0] || "#000000"; };
  const rails = new Map();
  function drawRail(s) {
    if (chosen !== "all" && !s.devices.some((d) => d.key === chosen)) chosen = "all";
    // A part with a model is its own 3D picture (lit with the colours it reports), turned by dragging; the buttons are made once, so the models are not rebuilt at every poll.
    const part = (key, ico, name, colors, cls, kind) => {
      let b = rails.get(key);
      if (!b) {
        const model = MODEL3D[kind] ? h("div", { class: "rgb-part-model" }) : null;
        b = h("button", { type: "button", class: `rgb-part ${cls}${model ? " has-model" : ""}`, "data-key": key, onclick: (e) => { if (!e.target.closest("canvas") || !b.dragged) select(key); } }, model ?? icon(ico), h("span", { dir: "auto" }), h("i"));
        if (model) { model3d(model, MODEL3D[kind], { name, ram: name, colors: () => b.colors, modules: 1 }); model.addEventListener("pointerdown", () => { b.dragged = false; }); model.addEventListener("pointermove", () => { b.dragged = true; }); }
        rails.set(key, b);
      }
      b.colors = colors; b.title = name; b.querySelector("span").textContent = name; b.querySelector("i").style.background = glow(colors);
      return b;
    };
    rail.hidden = !s.devices.length;
    rail.replaceChildren(part("all", "sliders", t("Rgb_All"), s.devices.map((d) => d.colors[0] || "#000000"), "p-lights-all"),
      ...s.devices.map((d, i) => part(d.key, ICON[d.kind] || "bolt", partName(s.devices, i), d.colors, HUE[d.kind] || "p-tool", d.kind)));
    for (const b of rail.children) b.setAttribute("aria-pressed", String(b.dataset.key === chosen));
  }
  function select(key) {
    chosen = key;
    for (const b of rail.children) b.setAttribute("aria-pressed", String(b.dataset.key === chosen));
    allBox.hidden = chosen !== "all" || !state?.devices.length;
    for (const c of list.children) c.hidden = c.dataset.key !== chosen;
  }
  // The preview runs at the speed chosen (the devices' own speeds differ, so it is only a likeness).
  function paced(s, sp) { const set = () => s.el.style.setProperty("--rgb-dur", `${(6 - sp.value() / 22).toFixed(2)}s`); sp.el.querySelector("input").addEventListener("input", set); set(); }

  function range(key, value) {
    const input = h("input", { type: "range", class: "range", min: 0, max: 100, value, "aria-label": t(key) }), out = h("b", { class: "num" }, `${value}%`);
    input.addEventListener("input", () => { out.textContent = `${input.value}%`; });
    return { el: h("label", { class: "rgb-field grow" }, h("span", {}, t(key)), h("span", { class: "rgb-range" }, input, out)), value: () => Number(input.value), set: (v) => { input.value = v; out.textContent = `${v}%`; } };
  }

  function show(s) {
    const first = !state; state = s; powerEnd.value = s.powerEnd || "leave";
    lapBox.hidden = !s.laptop; lapAuto.checked = !!s.laptopAuto;
    start.hidden = s.connected || s.connecting; release.hidden = !s.connected && !(s.makers || []).length; dark.hidden = !s.connected; dark.lastChild.textContent = t(s.dark ? "Rgb_Dark_On" : "Rgb_Dark_Off");
    clearTimeout(poll); if (s.connecting && alive) poll = setTimeout(() => alive && run("rgb.state", undefined, true), 2000);   // the first search runs on its own: ask again until it is done
    if (!s.error && s.connecting) busy(t("Rgb_Connecting"));
    else { msg.className = `msg ${s.error ? "fail" : ""}`; msg.textContent = s.error || (!s.found && !s.connected ? t("Rgb_NotFound") : s.connected && !s.devices.length ? t("Rgb_Empty") : ""); }
    const shown = s.makers?.length ? t("Rgb_Makers_Stopped", s.makers.join("، ")) : s.running?.length ? t("Rgb_Makers_Running", s.running.join("، ")) : "";
    makers.hidden = !shown; makers.textContent = shown;
    const only = s.unsupported || []; foundBox.hidden = !only.length;
    foundBox.replaceChildren(...only.map((u) => h("p", { class: "note warn" }, t("Rgb_FoundOnly", u.name, u.controller))));
    if (s.scan) drawScan(s.scan);
    const had = !allBody.hidden; allBody.hidden = !s.devices.length;
    if (first || !had) drawAll(s);   // drawn once the devices are there, then kept (so a slider in use is not taken away)
    list.replaceChildren(...s.devices.map(card)); drawRail(s); drawOverview(s); select(chosen);
    if (!s.error && s.report) msg.textContent = reportText(s.report);
    if (!s.error && s.note) msg.textContent = [msg.textContent, s.note].filter(Boolean).join(" ");
  }

  function reportText(r) {
    const name = (s) => (state?.effects || []).includes(s) ? t("Rgb_Fx_" + s) : s;
    const parts = [r.native + r.simulated ? t("Rgb_Report", name(r.effect), r.native, r.simulated) : t("Rgb_Report_Still", name(r.effect), r.still)];
    if (r.skipped?.length) parts.push(t("Rgb_Report_Skipped", r.skipped.join("، ")));
    return r.effect ? parts.join(" ") : "";
  }

  function card(d) {
    const key = `${d.index}:${d.name}`;   // the name too: after a new search the numbers can belong to other devices
    let mine = ui.get(key);
    if (!mine) { mine = { ...look(lit(d) || "#ff0000"), speed: null, bright: null, touched: false }; ui.set(key, mine); seed(mine, pick(pick(state.scene, "devices"), d.key) || pick(state.scene, "all"), d.modes); }
    if (!mine.touched) mine.a = lit(d) || mine.a;   // follows the lights until the user picks a colour of their own
    const single = d.leds === 1; let many = false;
    const speed = range("Rgb_Speed", mine.speed ?? (single ? 30 : 60)), bright = range("Rgb_Brightness", mine.bright ?? 100);
    // On a one-light device several still colours take turns, so they have a speed and a brightness like an effect.
    const turns = () => single && d.perLed && many && mine.fx === "Static";
    speed.el.querySelector("input").addEventListener("change", () => { mine.speed = speed.value(); }); bright.el.querySelector("input").addEventListener("change", () => { mine.bright = bright.value(); });
    let fxs = null;
    const studioC = studio(mine, (several) => { many = several; fxs?.colours(several); if (single && !mine.own && mine.fx === "Static") speed.el.hidden = bright.el.hidden = !turns(); }); paced(studioC, speed);
    const ownMode = () => mine.own === "" ? null : d.modes.find((m) => String(m.index) === mine.own);
    // What the chosen look can be given: an effect of ours takes all three; a device's own mode what it says it takes.
    const takes = () => ownMode() ?? { color: true, speed: (mine.fx !== "Static" || turns()) && !LIVE.includes(mine.fx), brightness: mine.fx !== "Static" || turns() };
    function sync() { const m = takes(); studioC.disabled = !m.color; speed.el.hidden = !m.speed; bright.el.hidden = !m.brightness; studioC.update(); }
    fxs = effects(mine, d.modes.map((m) => h("option", { value: String(m.index) }, m.name)), sync, single);
    sync();
    const go = () => { const m = takes(); run("rgb.set", { device: d.index, ...(m.color ? studioC.payload() : {}), ...(mine.own !== "" ? { mode: Number(mine.own) } : { modeName: mine.fx, ...(single ? {} : studioC.direction()) }), ...(m.speed ? { speed: speed.value() } : {}), ...(m.brightness ? { brightness: bright.value() } : {}) }); };
    // The LEDs as they are lit. Where the device takes a colour for each LED, an LED is a button: it opens the colour picker for that one alone.
    const one = h("input", { type: "color", class: "rgb-one", tabindex: "-1", "aria-hidden": "true" }); let oneLed = -1;
    one.addEventListener("change", () => { if (oneLed >= 0) run("rgb.led", { device: d.index, led: oneLed, color: one.value }); });
    const pickable = d.perLed && !single;
    const onPick = pickable ? (i) => { const c = d.colors[i]; oneLed = i; one.value = /^#[0-9a-f]{6}$/i.test(c) ? c : "#ffffff"; if (one.showPicker) one.showPicker(); else one.click(); } : null;
    // The drawing shows the lights as the device reports them; once the user changes a choice here, or when a moving effect is set, it plays that choice.
    const screen = h("div", { class: "sc-screen" }); let drawing = null, preview = false;
    const paint = () => {
      if (mine.own !== "" || (!preview && mine.fx === "Static")) { halt(drawing); drawing.set(d.colors); return; }
      play(drawing, { fx: mine.fx, colors: studioC.colors(), speed: speed.value(), bright: mine.fx === "Static" && !turns() ? 100 : bright.value(), back: directed(mine, many) && back(mine.dir) });
    };
    const redraw = () => {
      if (drawing) halt(drawing);
      drawing = schematic(d, { fans: fansOf(d), onPick });
      screen.replaceChildren(drawing.el, one); paint();
    };
    const plugs = d.zones.filter((z) => z.resizable && z.leds > 0).map((z) => {
      const sel = h("select", { class: "field", "aria-label": `${z.name}: ${t("Rgb_Plug")}`, onchange: () => { localStorage.setItem(plugKey(d, z), sel.value); redraw(); drawOverview(state); } }, ...["fan", "strip"].map((v) => h("option", { value: v }, t("Rgb_Plug_" + v))));
      sel.value = localStorage.getItem(plugKey(d, z)) === "strip" ? "strip" : "fan";
      return h("label", { class: "rgb-field" }, h("span", { class: "lat" }, z.name), sel);
    });
    redraw();
    // After the controls' own handlers have run (the events bubble up to here).
    const touched = () => { preview = true; paint(); };
    const controls = h("div", { onclick: touched, oninput: touched, onchange: touched }, h("p", { class: "rgb-sub" }, t("Rgb_Effect")), fxs.el, studioC.el, h("div", { class: "rgb-row" }, speed.el, bright.el));
    const zones = d.zones.filter((z) => !z.resizable && z.leds > 0);   // the headers that take a length are in the top box
    const zoneRows = zones.length ? h("div", { class: "rgb-zones" }, h("h3", { class: "h3" }, t("Rgb_Zones")), zones.map((z) => zoneRow(d, z)),
) : null;
    const el = box({ cls: HUE[d.kind] || "p-tool", ico: ICON[d.kind] || "bolt", title: d.name, sub: [t(`Rgb_Kind_${d.kind}`), d.vendor, d.leds ? ledsText(d.leds) : ""].filter(Boolean).join(" · "), extra: "rgb-card", a: "rgb",
      body: [h("div", { class: "rgb-split" },
        h("div", { class: "rgb-side" }, controls, single && d.perLed ? h("p", { class: "note" }, t("Rgb_OneLight")) : null,
          h("div", { class: "btn-row" }, h("button", { class: "btn primary", type: "button", onclick: go }, icon("check"), t("Rgb_Apply")), h("button", { class: "btn", type: "button", onclick: () => run("rgb.set", { device: d.index, color: "" }) }, t("Rgb_Off"))),
          headers(d), plugs.length ? h("div", { class: "rgb-row sc-plugs" }, h("b", {}, t("Rgb_Plug")), plugs) : null, zoneRows),
        h("div", { class: "rgb-stage" }, screen, h("p", { class: "note rgb-led-hint" }, [pickable ? t("Rgb_Led_Hint") : "", t("Rgb_Drawing_Note")].filter(Boolean).join(" "))))] });
    el.dataset.key = d.key;
    return el;
  }

  function zoneRow(d, z) {
    const own = ONBOARD[z.name];   // the app's own zone (the board's uncounted lights) is named in the page's language; the others by their device
    return h("div", { class: "rgb-zone" }, h("span", { class: own ? "" : "lat" }, own ? t(own) : z.name), h("span", { class: "rgb-zone-n" }, ledsText(z.leds)));
  }

  // The headers of the board that take a length. A strip cannot say how long it is, so "Detect" asks: the header is given n LEDs with the last one red, and the answer halves the range.
  const probes = new Map(); let identifying = null;   // the header lit white for the user to find its socket
  const identify = (d, z) => { identifying = `${d.key}|${z.name}`; run("rgb.identify", { device: d.index, zone: z.index }); };
  const identified = () => { identifying = null; run("rgb.identify", { stop: true }); };
  function headerRow(d, z) {
    const pk = `${d.key}|${z.name}`, pr = probes.get(pk), name = h("span", { class: "rgb-hdr-name" }, h("b", { class: "lat" }, z.name), h("small", {}, d.name));
    if (pr) {
      const next = () => { pr.n = Math.ceil((pr.lo + pr.hi) / 2); run("rgb.probe", { device: d.index, zone: z.index, leds: pr.n }); };
      const answer = (yes) => { if (yes) pr.lo = pr.n; else pr.hi = pr.n - 1; if (pr.lo >= pr.hi) { probes.delete(pk); run("rgb.zone", { device: d.index, zone: z.index, leds: pr.lo }); } else next(); };
      return h("div", { class: "rgb-hdr probing" }, name, h("p", { class: "rgb-ask" }, t("Rgb_Detect_Ask"), " ", h("b", { class: "num" }, pr.n)),
        h("div", { class: "btn-row" }, h("button", { class: "btn primary", type: "button", onclick: () => answer(true) }, t("Rgb_Yes")), h("button", { class: "btn", type: "button", onclick: () => answer(false) }, t("Rgb_No")),
          h("button", { class: "btn", type: "button", onclick: () => { probes.delete(pk); run("rgb.zone", { device: d.index, zone: z.index, leds: pr.orig, undo: true }); } }, t("Rgb_Cancel"))));
    }
    if (identifying === pk) return h("div", { class: "rgb-hdr probing" }, name, h("p", { class: "rgb-ask" }, t("Rgb_Identify_Ask")),
      h("div", { class: "btn-row" }, h("button", { class: "btn primary", type: "button", onclick: identified }, t("Rgb_Identify_Done")),
        h("button", { class: "btn", type: "button", onclick: () => { identifying = null; run("rgb.zone", { device: d.index, zone: z.index, leds: z.min }).then(() => run("rgb.identify", { stop: true })); } }, t("Rgb_Identify_None"))));
    const n = h("input", { type: "number", class: "field num", min: z.min, max: z.max, value: z.leds, inputmode: "numeric", "aria-label": `${z.name}: ${t("Rgb_Zone_Count")}` });
    const detect = () => { const p = { lo: Math.max(z.min, 1), hi: z.max, n: 0, orig: z.leds || Math.min(60, z.max) }; probes.set(pk, p); p.n = Math.ceil((p.lo + p.hi) / 2); run("rgb.probe", { device: d.index, zone: z.index, leds: p.n }); };
    return h("div", { class: "rgb-hdr" }, name, n, h("small", {}, t("Rgb_Zone_Max", z.max)),
      h("div", { class: "btn-row" }, h("button", { class: "btn primary", type: "button", onclick: () => run("rgb.zone", { device: d.index, zone: z.index, leds: Number(n.value) }) }, t("Rgb_Zone_Set")), h("button", { class: "btn", type: "button", onclick: detect }, t("Rgb_Detect")),
        h("button", { class: "btn", type: "button", onclick: () => identify(d, z) }, t("Rgb_Identify"))),
      !z.counted && z.leds > 0 ? h("p", { class: "note warn rgb-ask" }, t("Rgb_Zone_Unset", z.leds)) : null);
  }
  // The header lengths are the board's own setting: they sit in its panel, under its controls.
  function headers(d) {
    const rows = d.zones.filter((z) => z.resizable).map((z) => headerRow(d, z));
    return rows.length ? h("section", { class: "rgb-hdrs" }, h("h3", { class: "h3" }, t("Rgb_Hdrs")), h("p", { class: "caption" }, t("Rgb_Hdrs_Sub")), ...rows, h("div", { class: "rgb-tip" }, icon("bulb"), h("span", {}, t("Rgb_LedTip")))) : null;
  }

  // a turning ring beside the words, so it is clear the search is running
  function busy(text) { msg.className = "msg busy"; msg.replaceChildren(h("span", { class: "as-ring", "aria-hidden": "true" }), text); }

  async function run(method, params) {
    busy(t("Tools_Working")); start.disabled = true; start.classList.add("busy");
    try { show(await call(method, params)); } catch (e) { msg.className = "msg fail"; msg.textContent = String(e.message || e); } finally { start.disabled = false; start.classList.remove("busy"); }
  }

  const allBox = box({ cls: "p-lights-all", ico: "sliders", title: t("Rgb_All"), sub: t("Rgb_All_Sub"), i: 1, body: [allBody] });
  // The buttons and their answer sit right under the parts, in the column that stays in view; the longer reports follow at the foot of the page.
  const ctl = h("section", { class: "rgb-bar solo rgb-ctl" },
    h("div", { class: "rgb-bar-ctl" }, h("div", { class: "btn-row" }, start, rescan, dark, release), h("label", { class: "rgb-keep" }, keep, t("Rgb_Keep")), h("label", { class: "rgb-field inline" }, h("span", {}, t("Rgb_PowerEnd")), powerEnd)),
    msg);
  const side = h("div", { class: "rgb-col" }, rail, ctl);
  const bar = h("section", { class: "rgb-bar solo" },
    h("div", { class: "rgb-bar-main" },
      lapBox, makers, foundBox, scanBox,
      h("details", { class: "rgb-more" }, h("summary", {}, t("Rgb_More")), h("p", { class: "note" }, t("Rgb_Note")), h("p", { class: "note" }, t("Rgb_PowerEnd_Note")))));
  const grid = h("div", { class: "rgb-grid" }, allBox, list);
  // A cooler with a screen of its own has its panel under the stage.
  const top = h("div", { class: "rgb-top", hidden: true });
  const cooler = coolerScreen(() => { top.append(cooler.el); top.hidden = false; }, (seconds) => rig(LANE.cpu, seconds));
  el.append(h("header", { class: "page-head" }, h("div", {}, h("h1", { class: "page-title" }, t("Nav_Lights")), h("p", { class: "page-lede" }, t("Rgb_Page_Lede")))), side, bar, grid, top);
  run("rgb.state");
  return () => { alive = false; clearTimeout(poll); cooler.stop(); if (identifying) call("rgb.identify", { stop: true }).catch(() => {}); /* the connection is the host's: it is let go by the button or when the app closes */ };
}
