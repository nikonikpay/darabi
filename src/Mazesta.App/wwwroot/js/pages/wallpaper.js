// The live wallpaper: a library of the user's own videos and pictures, which of them each screen shows, how it fits, and when it stands still.
// The wallpaper itself is drawn by a small process of its own that keeps running when the app is closed; this page only writes its settings and
// shows what it reports back (playing, or why it is paused). The page asks again every two seconds while it is open and visible.
import { call } from "../bridge.js";
import { t, fa, rtl } from "../i18n.js";
import { h, icon, toast } from "../ui.js";
import { box } from "../groups.js";

const MODES = [["same", "Wp_Mode_Same"], ["each", "Wp_Mode_Each"], ["span", "Wp_Mode_Span"]];
const FITS = [["fill", "Wp_Fit_Fill"], ["fit", "Wp_Fit_Fit"], ["stretch", "Wp_Fit_Stretch"], ["center", "Wp_Fit_Center"]];
const ALIGNS = [["center", "Wp_Fit_Center"], ["top", "Wp_Align_Top"], ["bottom", "Wp_Align_Bottom"], ["left", "Wp_Align_Left"], ["right", "Wp_Align_Right"]];
const SPEEDS = [50, 75, 100, 125, 150, 200];
const ROTATE = [0, 1, 5, 15, 30, 60];
const PAUSED = { manual: "Wp_Paused_Manual", locked: "Wp_Paused_Locked", display: "Wp_Paused_Display", remote: "Wp_Paused_Remote", busy: "Wp_Paused_Busy", battery: "Wp_Paused_Battery", fullscreen: "Wp_Paused_Full", covered: "Wp_Paused_Covered" };
const ERRORS = { missing: "Wp_Err_Missing", unsupported: "Wp_Err_Unsupported", lost: "Wp_Err_Lost" };
const fileName = (p) => p.split("\\").pop();

export function mount(el) {
  let state = null, chosen = "", shown = "", waiting = 0, last = Promise.resolve();
  const thumbs = new Map();   // sent with a change, not with every two-second look
  const msg = h("p", { class: "msg", "aria-live": "polite" });
  const banner = h("div", { class: "banner", hidden: true });
  const screens = h("div"), library = h("div", { class: "wp-library" }), settings = h("div");
  const enabled = h("input", { type: "checkbox", class: "switch", onchange: (e) => set({ enabled: e.target.checked }) });
  const pause = h("button", { class: "btn", onclick: () => set({ paused: !state.settings.paused }) });
  const next = h("button", { class: "btn", onclick: () => act("wallpaper.next") }, icon("refresh"), t("Wp_Next"));
  const add = h("button", { class: "btn primary", onclick: () => act("wallpaper.add") }, icon("folder"), t("Wp_Add"));

  el.append(h("header", { class: "page-head" }, h("div", {}, h("h1", { class: "page-title" }, t("Nav_Wallpaper")), h("p", { class: "page-lede" }, t("Wp_Lede")))),
    h("div", { class: "wake-bar" }, h("label", { class: "wp-on" }, enabled, h("b", {}, t("Wp_On"))), pause, next, add), msg, banner,
    h("div", { class: "panels flow" },
      box({ ico: "win", title: t("Wp_Screens_Title"), sub: t("Wp_Screens_Sub"), i: 0, a: "screens", wide: true, body: screens }),
      box({ ico: "play", title: t("Wp_Library_Title"), sub: t("Wp_Library_Sub"), i: 1, a: "library", wide: true, body: [library, h("p", { class: "note" }, t("Wp_Library_Note"))] }),
      box({ cls: "p-tool", ico: "gear", title: t("Wp_Settings_Title"), sub: t("Wp_Settings_Sub"), i: 2, a: "settings", wide: true, body: settings })));

  // One after another, so an earlier answer is never drawn over a later one; a click made during the two-second look waits for it and is not lost.
  function act(method, params) { waiting++; return last = last.then(() => run(method, params)).finally(() => { waiting--; }); }
  async function run(method, params) {
    try {
      const r = await call(method, params);
      show(r);
      if (r.error) toast(r.error === "no-exe" ? t("Wp_NoExe") : t("Wp_Failed", r.error), "fail");
    } catch (e) { msg.className = "msg fail"; msg.textContent = String(e.message || e); }
  }
  const each = () => state.settings.mode === "each";
  const setLook = (patch) => set(each() ? { ...patch, monitor: chosen } : patch);
  const set = (patch) => act("wallpaper.set", patch);

  function show(s) {
    for (const x of s.library) if (x.thumb) thumbs.set(x.path, x.thumb); else x.thumb = thumbs.get(x.path);
    state = s;
    if (!s.monitors.some((m) => m.id === chosen)) chosen = (s.monitors.find((m) => m.primary) || s.monitors[0])?.id || "";
    enabled.checked = s.settings.enabled;
    pause.replaceChildren(icon(s.settings.paused ? "play" : "pause"), t(s.settings.paused ? "Wp_Resume" : "Wp_Pause"));
    pause.disabled = !s.settings.enabled;
    next.disabled = !s.settings.enabled || s.library.filter((x) => x.exists).length < 2;
    banner.hidden = !s.conflict;
    if (s.conflict) banner.replaceChildren(h("span", { class: "grow" }, t("Wp_Conflict", s.conflict)));
    // only what changed is drawn again: a redraw would take a list's focus or a slider out of the hand
    const key = JSON.stringify([s.settings, s.monitors, s.screens, s.library.map((x) => [x.path, x.exists]), chosen, s.running]);
    if (key === shown) return;
    shown = key;
    renderScreens(); renderLibrary(); renderSettings();
  }

  function statusOf(monitor) {
    const st = state.settings;
    if (!st.enabled) return h("span", { class: "pill none" }, t("Wp_Off"));
    const x = state.screens.find((s) => s.monitor === (st.mode === "span" ? "span" : monitor));
    if (!x) return h("span", { class: "pill none" }, t(state.conflict ? "Wp_Blocked" : "Wp_Nothing"));
    if (x.error) return h("span", { class: "pill warn" }, t(ERRORS[x.error] || "Wp_Err_Unsupported"));
    return x.paused ? h("span", { class: "pill warn" }, t(PAUSED[x.paused] || "Wp_Paused_Manual")) : h("span", { class: "pill ok" }, t("Wp_Playing"));
  }

  const chosenFor = (id) => (state.settings.mode === "each" ? state.settings.perMonitor[id] : null) ?? state.settings.source;
  // what a screen really shows (it changes by itself), else what is chosen; a screen not chosen for yet has the common one
  const sourceOf = (id) => (state.settings.enabled && state.screens.find((s) => s.monitor === (state.settings.mode === "span" ? "span" : id))?.source) || chosenFor(id);

  // The screens drawn where Windows places them (left to right is left to right whatever the language), each with its picture and what it is doing.
  function renderScreens() {
    const m = state.monitors, st = state.settings;
    const left = Math.min(...m.map((x) => x.x)), top = Math.min(...m.map((x) => x.y)), wide = Math.max(...m.map((x) => x.x + x.width)) - left, high = Math.max(...m.map((x) => x.y + x.height)) - top;
    const thumb = (path) => state.library.find((x) => x.path === path)?.thumb;
    const desk = h("div", { class: "wp-desk", style: { aspectRatio: `${wide} / ${high}`, maxWidth: `${Math.min(720, 260 * wide / high)}px` } }, m.map((x, i) => {
      const src = thumb(sourceOf(x.id));
      const tile = h("button", { class: "wp-screen", "aria-pressed": st.mode === "each" && x.id === chosen ? "true" : "false", onclick: () => { chosen = x.id; shown = ""; show(state); },
        style: { left: `${(x.x - left) / wide * 100}%`, top: `${(x.y - top) / high * 100}%`, width: `${x.width / wide * 100}%`, height: `${x.height / high * 100}%` } },
        h("b", { class: "num" }, String(i + 1)), h("small", { class: "lat" }, `${x.width}×${x.height}`));
      if (src) tile.style.backgroundImage = `url(${src})`;
      return tile;
    }));
    const rows = m.map((x, i) => h("div", { class: "wake-row" },
      h("span", { class: "wake-name" }, h("b", {}, t("Wp_Screen", fa(i + 1)) + (x.primary ? ` · ${t("Wp_Primary")}` : "")), h("small", { class: "lat" }, sourceOf(x.id) ? fileName(sourceOf(x.id)) : "—")),
      statusOf(x.id)));
    screens.replaceChildren(choice("Wp_Mode", MODES, st.mode, (v) => set({ mode: v })), desk,
      st.mode === "each" ? h("p", { class: "note" }, t("Wp_Each_Note", fa(m.findIndex((x) => x.id === chosen) + 1))) : "",
      st.mode === "span" && m.length < 2 ? h("p", { class: "note" }, t("Wp_Span_One")) : "", ...rows);
  }

  function renderLibrary() {
    const st = state.settings, current = sourceOf(chosen);
    if (!state.library.length) { library.replaceChildren(h("p", { class: "note" }, t("Wp_Empty"))); return; }
    library.replaceChildren(...state.library.map((x) => {
      const use = h("button", { class: "wp-item", "aria-pressed": x.path === current ? "true" : "false", title: x.path, disabled: !x.exists,
        onclick: () => act("wallpaper.use", { path: x.path, monitor: st.mode === "each" ? chosen : "" }) },
        x.thumb ? h("img", { src: x.thumb, alt: "" }) : h("span", { class: "wp-nothumb" }, icon(x.kind === "video" ? "play" : "eye")),
        h("span", { class: "wp-name lat" }, x.name), h("small", {}, x.exists ? t(x.kind === "video" ? "Wp_Kind_Video" : x.kind === "gif" ? "Wp_Kind_Gif" : "Wp_Kind_Image") : t("Wp_Err_Missing")));
      return h("div", { class: "wp-cell" }, use, h("button", { class: "btn quiet wp-remove", title: t("Wp_Remove"), "aria-label": t("Wp_Remove"), onclick: () => act("wallpaper.remove", { path: x.path }) }, icon("x")));
    }));
  }

  function choice(labelKey, items, value, pick) {
    return h("div", { class: "wp-line" }, h("span", { class: "wp-label" }, t(labelKey)),
      h("div", { class: "seg", role: "group", "aria-label": t(labelKey) }, items.map(([v, key]) => h("button", { "aria-pressed": v === value ? "true" : "false", onclick: () => pick(v) }, t(key)))));
  }
  function select(labelKey, items, value, pick) {
    const sel = h("select", { class: "field", "aria-label": t(labelKey), onchange: () => pick(sel.value) }, items.map(([v, text]) => h("option", { value: String(v) }, text)));
    sel.value = String(value);
    return h("div", { class: "wp-line" }, h("span", { class: "wp-label" }, t(labelKey)), sel);
  }
  function toggle(labelKey, noteKey, value, pick) {
    const sw = h("input", { type: "checkbox", class: "switch", onchange: (e) => pick(e.target.checked) });
    sw.checked = value;
    return h("label", { class: "wake-row" }, h("span", { class: "wake-name" }, h("b", {}, t(labelKey)), h("small", {}, t(noteKey))), sw);
  }

  const percent = (v) => `${fa(v)}${rtl ? "٪" : "%"}`;
  function slider(labelKey, value, min, text, pick) {
    const level = h("span", { class: "caption" }, text(value));
    const range = h("input", { type: "range", min: String(min), max: "100", step: "5", class: "wp-range", "aria-label": t(labelKey), oninput: (e) => { level.textContent = text(+e.target.value); }, onchange: (e) => pick(+e.target.value) });
    range.value = String(value);
    return h("div", { class: "wp-line" }, h("span", { class: "wp-label" }, t(labelKey)), range, level);
  }

  function renderSettings() {
    const st = state.settings, m = state.monitors, look = (each() && st.looks?.[chosen]) || st;
    settings.replaceChildren(
      each() ? h("p", { class: "note" }, t("Wp_Look_Note", fa(m.findIndex((x) => x.id === chosen) + 1))) : "",
      choice("Wp_Fit", FITS, look.fit, (v) => setLook({ fit: v })),
      look.fit === "stretch" ? "" : choice("Wp_Align", ALIGNS, look.align, (v) => setLook({ align: v })),
      slider("Wp_Brightness", look.brightness, 10, percent, (v) => setLook({ brightness: v })),
      select("Wp_Speed", SPEEDS.map((v) => [v, `${fa(v / 100)}×`]), look.speedPercent, (v) => setLook({ speedPercent: +v })),
      each() ? h("p", { class: "note" }, t("Wp_All_Note")) : "",
      slider("Wp_Volume", st.volume, 0, (v) => v ? percent(v) : t("Wp_Muted"), (v) => set({ volume: v })),
      m.length > 1 && st.mode !== "span" ? select("Wp_SoundFrom", [["", t("Wp_Sound_Auto")], ...m.map((x, i) => [x.id, t("Wp_Screen", fa(i + 1))])], m.some((x) => x.id === st.soundMonitor) ? st.soundMonitor : "", (v) => set({ soundMonitor: v })) : "",
      select("Wp_Rotate", ROTATE.map((v) => [v, v ? t("Wp_Rotate_Minutes", fa(v)) : t("Wp_Rotate_Never")]), st.rotateMinutes, (v) => set({ rotateMinutes: +v })),
      toggle("Wp_Shuffle", "Wp_Shuffle_Note", st.shuffle, (v) => set({ shuffle: v })),
      toggle("Wp_PauseMax", "Wp_PauseMax_Note", st.pauseOnMaximized, (v) => set({ pauseOnMaximized: v })),
      toggle("Wp_PauseBattery", "Wp_PauseBattery_Note", st.pauseOnBattery, (v) => set({ pauseOnBattery: v })),
      h("p", { class: "note" }, t("Wp_Always_Note")));
  }

  act("wallpaper.state");
  const timer = setInterval(() => { if (!document.hidden && !waiting) act("wallpaper.state", { noThumbs: true }); }, 2000);
  return () => clearInterval(timer);
}
