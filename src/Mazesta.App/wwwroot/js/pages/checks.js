// Hands-on checks: what only a person can judge - a dead pixel, a key that does not register, a silent speaker, a dead microphone, a mouse
// button that double-clicks. The page gives each part a way to be exercised and shows exactly what the computer received; the technician
// decides. Nothing here is a measurement the app could make on its own, so the page draws no verdict itself.
import { t } from "../i18n.js";
import { h, icon, toast } from "../ui.js";
import { boot, logo } from "../app.js";
import { call, on } from "../bridge.js";

// A compact full-size layout, by KeyboardEvent.code (the physical key, whatever the keyboard language).
const KEYS = [
  ["Escape", "F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9", "F10", "F11", "F12", "PrintScreen", "ScrollLock", "Pause"],
  ["Backquote", "Digit1", "Digit2", "Digit3", "Digit4", "Digit5", "Digit6", "Digit7", "Digit8", "Digit9", "Digit0", "Minus", "Equal", "Backspace", "Insert", "Home", "PageUp", "NumLock", "NumpadDivide", "NumpadMultiply", "NumpadSubtract"],
  ["Tab", "KeyQ", "KeyW", "KeyE", "KeyR", "KeyT", "KeyY", "KeyU", "KeyI", "KeyO", "KeyP", "BracketLeft", "BracketRight", "Backslash", "Delete", "End", "PageDown", "Numpad7", "Numpad8", "Numpad9", "NumpadAdd"],
  ["CapsLock", "KeyA", "KeyS", "KeyD", "KeyF", "KeyG", "KeyH", "KeyJ", "KeyK", "KeyL", "Semicolon", "Quote", "Enter", "Numpad4", "Numpad5", "Numpad6"],
  ["ShiftLeft", "KeyZ", "KeyX", "KeyC", "KeyV", "KeyB", "KeyN", "KeyM", "Comma", "Period", "Slash", "ShiftRight", "ArrowUp", "Numpad1", "Numpad2", "Numpad3", "NumpadEnter"],
  ["ControlLeft", "MetaLeft", "AltLeft", "Space", "AltRight", "ContextMenu", "ControlRight", "ArrowLeft", "ArrowDown", "ArrowRight", "Numpad0", "NumpadDecimal"],
];
const LABEL = { Escape: "Esc", Backquote: "`", Minus: "-", Equal: "=", Backspace: "⌫", BracketLeft: "[", BracketRight: "]", Backslash: "\\", Semicolon: ";", Quote: "'",
  Comma: ",", Period: ".", Slash: "/", CapsLock: "Caps", ShiftLeft: "Shift", ShiftRight: "Shift", ControlLeft: "Ctrl", ControlRight: "Ctrl", MetaLeft: "Win", AltLeft: "Alt",
  AltRight: "Alt", ContextMenu: "Menu", Space: "Space", Enter: "Enter", Tab: "Tab", ArrowUp: "↑", ArrowDown: "↓", ArrowLeft: "←", ArrowRight: "→", PrintScreen: "PrtSc",
  ScrollLock: "ScrLk", Pause: "Pause", Insert: "Ins", Delete: "Del", Home: "Home", End: "End", PageUp: "PgUp", PageDown: "PgDn", NumLock: "Num", NumpadDivide: "/",
  NumpadMultiply: "*", NumpadSubtract: "-", NumpadAdd: "+", NumpadEnter: "Ent", NumpadDecimal: "." };
const label = (code) => LABEL[code] || code.replace(/^(Key|Digit|Numpad)/, (m) => (m === "Numpad" ? "N" : ""));
const WIDE = { Backspace: 2, Tab: 1.5, Backslash: 1.5, CapsLock: 1.8, Enter: 2.2, ShiftLeft: 2.3, ShiftRight: 2.7, Space: 6, ControlLeft: 1.3, ControlRight: 1.3 };
// Full-screen colours for dead or stuck pixels, then a gradient for banding and a fine checkerboard for pixel response.
const SCREENS = ["#000000", "#ffffff", "#ff0000", "#00ff00", "#0000ff", "#808080", "linear-gradient(90deg, #000, #fff)", "repeating-conic-gradient(#000 0 25%, #fff 0 50%) 0 0 / 2px 2px"];

const CHECK_TARGET = { Display: "display", Touch: "touch", Keys: "keys", Mouse: "mouse", Speakers: "speakers", Mic: "mic", Webcam: "webcam", Battery: "battery", Usb: "usb" };
// The technician's calls are kept (they were lost on leaving the page), so what was checked stays marked.
const VERDICTS = "mazesta.checks";
const verdicts = () => { try { return JSON.parse(localStorage.getItem(VERDICTS)) || {}; } catch { return {}; } };
const NOTES = "mazesta.checks.notes";
const notes = () => { try { return JSON.parse(localStorage.getItem(NOTES)) || {}; } catch { return {}; } };
const keep = (name, all) => { try { localStorage.setItem(name, JSON.stringify(all)); } catch { /* not kept */ } };
// What each check saw (the lit keys, the counts, the ports, the photo, the recording) is kept as it happens, so leaving the page or closing the
// app loses nothing. One entry per part: a key press does not rewrite the photo and the recording. All of it stays on this computer.
const PARTS = ["keys", "mouse", "touch", "usb", "battery", "webcam", "mic"], DATA = "mazesta.checks.data.";
const saved = (part) => { try { return JSON.parse(localStorage.getItem(DATA + part)); } catch { return null; } };
function save(part, value) {
  try { if (value == null) localStorage.removeItem(DATA + part); else localStorage.setItem(DATA + part, JSON.stringify(value)); }
  catch { toast(t("Checks_NotKept"), "fail"); }
}
const when = (at) => new Date(at).toLocaleString(document.documentElement.lang || undefined);
function onEvent(cleanup, type, fn) { document.addEventListener(type, fn); cleanup.push(() => document.removeEventListener(type, fn)); }
// A card and its row in the send box show the same call: each change is told to both.
const changed = () => document.dispatchEvent(new Event("mz-checks"));
function setVerdict(key, v) { const all = verdicts(); if (v) all[key] = v; else delete all[key]; keep(VERDICTS, all); changed(); }
function verdictButtons(key, cleanup) {
  // A call also tells the card to keep what is on it now (the camera's picture, a recording still running).
  const call_ = (v) => { document.dispatchEvent(new CustomEvent("mz-verdict", { detail: key })); setVerdict(key, v); };
  const ok = h("button", { class: "btn quiet chk-ok", onclick: () => call_("ok") }, icon("check"), t("Checks_Ok"));
  const bad = h("button", { class: "btn quiet chk-bad", onclick: () => call_("bad") }, icon("alert"), t("Checks_Problem"));
  // Taking a call back has its own button: a second press of OK used to do it, and calls are kept across restarts, so pressing OK on a check marked before looked like a dead button.
  const undo = h("button", { class: "btn quiet", title: t("Checks_Reset"), "aria-label": t("Checks_Reset"), onclick: () => setVerdict(key, "") }, icon("x"));
  const show = () => { const v = verdicts()[key]; ok.classList.toggle("on", v === "ok"); bad.classList.toggle("on", v === "bad"); undo.hidden = !v; };
  document.addEventListener("mz-checks", show); cleanup.push(() => document.removeEventListener("mz-checks", show)); show();
  return [ok, bad, undo];
}
const pageCleanup = [];
function card(key, ico, body) {
  const verdict = h("div", { class: "chk-verdict" }, h("span", { class: "caption" }, t("Checks_YourCall")), ...verdictButtons(key, pageCleanup));
  return h("section", { class: "panel chk", "data-a": CHECK_TARGET[key] }, h("header", { class: "panel-head" }, h("span", { class: "ico" }, icon(ico)),
    h("div", { class: "ttl" }, h("h2", { class: "panel-title" }, t(`Checks_${key}`)), h("div", { class: "panel-sub fa" }, t(`Checks_${key}_Sub`)))), body, verdict);
}

function display() {
  function start() {
    let i = 0;
    const hint = h("div", { class: "chk-hint" }, t("Checks_Display_Hint"));
    const layer = h("div", { class: "chk-screen", tabindex: "0" }, hint);
    const paint = () => { layer.style.background = SCREENS[i]; };
    const close = () => { if (document.fullscreenElement) document.exitFullscreen().catch(() => {}); layer.remove(); };
    const step = (d) => { i += d; if (i < 0) i = 0; if (i >= SCREENS.length) return close(); paint(); };
    layer.addEventListener("click", () => step(1));
    layer.addEventListener("contextmenu", (e) => { e.preventDefault(); step(-1); });
    layer.addEventListener("keydown", (e) => { e.preventDefault(); if (e.key === "Escape") close(); else if (e.key === "ArrowLeft" || e.key === "Backspace") step(-1); else step(1); });
    document.addEventListener("fullscreenchange", function gone() { if (!document.fullscreenElement) { document.removeEventListener("fullscreenchange", gone); layer.remove(); } });
    document.body.append(layer); paint(); layer.focus();
    layer.requestFullscreen().catch(() => {});
    setTimeout(() => hint.classList.add("fade"), 2500);
  }
  return card("Display", "eye", h("div", {}, h("p", { class: "chk-text" }, t("Checks_Display_Text")),
    h("div", { class: "btn-row" }, h("button", { class: "btn go", onclick: start }, icon("play"), t("Checks_Display_Start")))));
}

// The touch screen: a full-screen grid whose squares turn green where a finger passes (the sweep between two readings is filled in, so a fast swipe leaves no gap),
// and the most fingers seen down together. Only touch pointers count: the mouse and the touchpad would otherwise "pass" a screen that never felt a finger.
function touch() {
  const COLS = 14, ROWS = 8, result = h("p", { class: "caption" });
  const showResult = () => { const r = saved("touch"); result.textContent = r ? `${t("Checks_Touch_Result", r.seen, r.total, r.peak)} · ${when(r.at)}` : ""; };
  showResult(); onEvent(pageCleanup, "mz-checks-clear", showResult);
  const points = h("p", { class: "caption" }, navigator.maxTouchPoints > 0 ? t("Checks_Touch_Points", navigator.maxTouchPoints) : t("Checks_Touch_None"));
  function start() {
    const cells = Array.from({ length: COLS * ROWS }, () => h("span")), grid = h("div", { class: "chk-touch-grid" }, cells);
    const down = new Map(), status = h("span", { class: "lat" });
    let seen = 0, peak = 0;
    const show = () => { status.textContent = t("Checks_Touch_Status", seen, cells.length, down.size, peak); };
    const mark = (x, y) => {
      const r = grid.getBoundingClientRect(), col = Math.floor(((x - r.left) / r.width) * COLS), row = Math.floor(((y - r.top) / r.height) * ROWS), c = cells[row * COLS + col];
      if (col >= 0 && col < COLS && c && !c.classList.contains("hit")) { c.classList.add("hit"); seen++; }
    };
    const sweep = (from, to) => {
      const r = grid.getBoundingClientRect(), step = Math.min(r.width / COLS, r.height / ROWS) / 2, n = Math.max(1, Math.ceil(Math.hypot(to.x - from.x, to.y - from.y) / step));
      for (let i = 1; i <= n; i++) mark(from.x + ((to.x - from.x) * i) / n, from.y + ((to.y - from.y) * i) / n);
    };
    const on = (e) => {
      if (e.pointerType !== "touch") return;
      e.preventDefault();
      const batch = e.type === "pointermove" ? e.getCoalescedEvents?.() : null;   // empty when the browser has nothing finer: the event itself then
      for (const p of batch?.length ? batch : [e]) {
        const from = down.get(e.pointerId) || { x: p.clientX, y: p.clientY }, to = { x: p.clientX, y: p.clientY };
        sweep(from, to); down.set(e.pointerId, to);
      }
      peak = Math.max(peak, down.size); show();
    };
    const off = (e) => { if (e.pointerType === "touch") { down.delete(e.pointerId); show(); } };
    for (const type of ["pointerdown", "pointermove"]) grid.addEventListener(type, on);
    for (const type of ["pointerup", "pointercancel"]) grid.addEventListener(type, off);
    const close = () => { if (document.fullscreenElement) document.exitFullscreen().catch(() => {}); layer.remove(); if (seen) save("touch", { seen, total: cells.length, peak, at: Date.now() }); showResult(); };
    const layer = h("div", { class: "chk-touch", tabindex: "0" }, grid,
      h("div", { class: "chk-touch-bar" }, h("span", {}, t("Checks_Touch_Hint")), status, h("button", { class: "btn", onclick: close }, icon("stop"), t("Checks_Touch_Close"))));
    layer.addEventListener("keydown", (e) => { if (e.key === "Escape") close(); });
    document.addEventListener("fullscreenchange", function gone() { if (!document.fullscreenElement) { document.removeEventListener("fullscreenchange", gone); if (layer.isConnected) close(); } });
    document.body.append(layer); show(); layer.focus();
    layer.requestFullscreen().catch(() => {});
  }
  return card("Touch", "arrow", h("div", {}, h("p", { class: "chk-text" }, t("Checks_Touch_Text")),
    h("div", { class: "btn-row" }, h("button", { class: "btn go", onclick: start }, icon("play"), t("Checks_Touch_Start"))), points, result));
}

function keyboard(cleanup) {
  const keys = new Map(), last = h("span", { class: "lat" }, "-"), count = h("span", { class: "lat" }, "0");
  const board = h("div", { class: "kb" }, KEYS.map((row) => h("div", { class: "kb-row" }, row.map((code) => {
    const k = h("span", { class: "kb-key lat", style: { "--w": WIDE[code] || 1 }, title: code }, label(code)); keys.set(code, k); return k;
  }))));
  let armed = false;
  const lit = () => [...keys].filter(([, k]) => k.classList.contains("hit")).map(([code]) => code);
  const total = () => { count.textContent = `${lit().length} / ${keys.size}`; };
  const restore = () => { for (const k of keys.values()) k.classList.remove("hit", "down"); for (const code of saved("keys") || []) keys.get(code)?.classList.add("hit"); total(); last.textContent = "-"; };
  restore(); onEvent(cleanup, "mz-checks-clear", restore);
  const hit = (code, typed) => {
    const key = keys.get(code), fresh = key && !key.classList.contains("hit");
    key?.classList.add("hit", "down");
    last.textContent = `${code}${typed && typed.length === 1 ? ` (${typed})` : ""}`;
    total(); if (fresh) save("keys", lit());
  };
  const press = (e) => { e.preventDefault(); hit(e.code, e.key); };
  const onDown = (e) => { if (armed) press(e); };
  // Windows gives Print Screen to the system on the way down: the page sees only the release, so that is where the key counts.
  const onUp = (e) => { if (!armed) return; if (e.code === "PrintScreen") press(e); e.preventDefault(); keys.get(e.code)?.classList.remove("down"); };
  window.addEventListener("keydown", onDown, true); window.addEventListener("keyup", onUp, true);
  cleanup.push(() => { window.removeEventListener("keydown", onDown, true); window.removeEventListener("keyup", onUp, true); });
  // While it listens the app holds the keyboard (the Windows key opens no Start menu, shortcuts do nothing) and sends each key here; without that
  // (the hook was refused, or a browser) the page's own key events above do what they can.
  cleanup.push(on("checks.key", ({ code, down }) => { if (!armed) return; if (down) hit(code); else keys.get(code)?.classList.remove("down"); }));
  const held = h("p", { class: "chk-text", hidden: true }, t("Checks_Keys_Locked"));   // not a caption: those fold away behind a "?"
  const listen = async (want) => {
    armed = want; arm.classList.toggle("on", want); arm.lastChild.textContent = t(want ? "Checks_Keys_Stop" : "Checks_Keys_Start");
    if (!want) for (const k of keys.values()) k.classList.remove("down");
    let locked = false;
    try { locked = !!(await call("checks.keyLock", { on: want }))?.locked; } catch { /* no bridge for it: nothing is held */ }
    held.hidden = !(armed && locked);
  };
  const arm = h("button", { class: "btn go", onclick: () => listen(!armed) }, icon("play"), h("span", {}, t("Checks_Keys_Start")));
  const reset = h("button", { class: "btn quiet", onclick: () => { save("keys", null); restore(); } }, icon("refresh"), t("Checks_Reset"));
  const box = card("Keys", "menu", h("div", {}, h("p", { class: "chk-text" }, t("Checks_Keys_Text")),
    h("div", { class: "btn-row" }, arm, reset, h("span", { class: "grow" }), h("span", { class: "caption" }, t("Checks_Keys_Last")), last, h("span", { class: "caption" }, t("Checks_Keys_Count")), count),
    held, h("div", { class: "kb-wrap" }, board)));
  // A click anywhere else (another check, another page) ends the test: the keyboard is never held behind the person's back. Leaving the page does the same.
  const outside = (e) => { if (armed && !box.contains(e.target)) listen(false); };
  document.addEventListener("click", outside, true);
  cleanup.push(() => { document.removeEventListener("click", outside, true); if (armed) listen(false); });
  return box;
}

// A picker of the sound devices of one kind ("audioinput", "audiooutput"); the first entry is Windows' default. Names show once the microphone was allowed.
function devicePicker(kind, cleanup, onchange) {
  const sel = h("select", { class: "field", "aria-label": t(kind === "audioinput" ? "Checks_Mic_Input" : "Checks_Speakers_Output"), onchange: () => onchange(sel.value) });
  const fill = async () => {
    const keep = sel.value, list = (await navigator.mediaDevices.enumerateDevices()).filter((d) => d.kind === kind && d.deviceId !== "default" && d.deviceId !== "communications");
    sel.replaceChildren(h("option", { value: "" }, t("Checks_DefaultDevice")), ...list.map((d, i) => h("option", { value: d.deviceId }, d.label || `${t("Checks_Device")} ${i + 1}`)));
    sel.value = list.some((d) => d.deviceId === keep) ? keep : "";
  };
  fill().catch(() => {});
  navigator.mediaDevices.addEventListener("devicechange", fill); cleanup.push(() => navigator.mediaDevices.removeEventListener("devicechange", fill));
  sel.refill = fill;
  return sel;
}

function speakers(cleanup) {
  let ctx = null, playing = null, sink = "";
  const audio = () => { if (!ctx) { ctx = new AudioContext(); if (sink) ctx.setSinkId(sink).catch(() => {}); } return ctx; };
  const output = devicePicker("audiooutput", cleanup, (id) => { sink = id; stop(); ctx?.setSinkId(id).catch(() => {}); });
  const stop = () => { for (const o of [playing].flat()) { if (!o) continue; o.onended = null; try { o.stop(); } catch { /* already stopped */ } } playing = null; };
  cleanup.push(() => { stop(); ctx?.close(); });
  // Which side should be sounding, in words and in two lamps: a technician who hears nothing, or both sides, sees what was expected.
  const lamps = { l: h("span", { class: "kb-key lat" }, "L"), r: h("span", { class: "kb-key lat" }, "R") }, note = h("p", { class: "caption" });
  const show = (left, right) => { lamps.l.classList.toggle("hit", left); lamps.r.classList.toggle("hit", right); };
  // A 440 Hz tone (or a 20 Hz - 20 kHz sweep, for a rattle or a dead range) written sample by sample into a two-channel buffer whose other channel is silence: a channel
  // merger fed one side was mixed into both speakers on the owner's laptop and PC, a buffer with real zeros in one channel cannot be.
  function tone(left, right, sweep = false, start = 0, len = sweep ? 10 : 1.5) {
    const a = audio(), rate = a.sampleRate, n = Math.round(len * rate), buf = a.createBuffer(2, n, rate), wave = new Float32Array(n), now = a.currentTime + start;
    for (let i = 0, ph = 0; i < n; i++) {
      const s = i / rate, f = sweep ? 20 * Math.pow(1000, s / len) : 440;
      ph += (2 * Math.PI * f) / rate;
      wave[i] = 0.25 * Math.min(1, s / 0.05, (len - s) / 0.1) * Math.sin(ph);
    }
    if (left) buf.copyToChannel(wave, 0); if (right) buf.copyToChannel(wave, 1);
    const osc = a.createBufferSource(); osc.buffer = buf; osc.connect(a.destination); osc.start(now);
    const mono = a.destination.maxChannelCount < 2;
    note.textContent = mono ? t("Checks_Speakers_Mono") : t("Checks_Speakers_Channels", a.destination.maxChannelCount);
    return osc;
  }
  const play = (left, right, sweep = false) => { stop(); show(left, right); playing = tone(left, right, sweep); playing.onended = () => show(false, false); };
  const inTurn = () => {
    stop(); show(true, false); const first = tone(true, false), second = tone(false, true, false, 2.2); playing = [first, second];
    first.onended = () => show(false, true); second.onended = () => show(false, false);
  };
  return card("Speakers", "bolt", h("div", {}, h("p", { class: "chk-text" }, t("Checks_Speakers_Text")),
    h("div", { class: "btn-row" }, h("span", { class: "caption" }, t("Checks_Speakers_Output")), output),
    h("div", { class: "btn-row" },
      h("button", { class: "btn", onclick: () => play(true, false) }, t("Checks_Left")), h("button", { class: "btn", onclick: () => play(true, true) }, t("Checks_Both")),
      h("button", { class: "btn", onclick: () => play(false, true) }, t("Checks_Right")), h("button", { class: "btn go", onclick: inTurn }, icon("play"), t("Checks_InTurn")),
      h("button", { class: "btn", onclick: () => play(true, true, true) }, t("Checks_Sweep")),
      h("button", { class: "btn quiet", onclick: () => { stop(); show(false, false); } }, icon("stop"), t("Checks_Stop")), h("span", { class: "grow" }), lamps.l, lamps.r), note));
}

// The USB ports: each port holding a device Windows recognises is ticked, what is plugged in now and what is plugged in while the check runs.
// Read every two seconds while the check runs, never otherwise.
function usb(cleanup) {
  const list = h("div", { class: "chk-usb" }), status = h("p", { class: "caption" });
  const ports = new Map();   // "hub:port" (or the device id when Windows gives no port) -> its row
  const seen = new Set(); let timer = 0;
  // One row per port; what was found earlier stays until "reset", and a new Start refreshes the rows of what is plugged in now.
  const rowFor = (d) => h("div", { class: `chk-usb-row ${d.ok ? "ok" : "bad"}` }, icon(d.ok ? "check" : "alert"),
    h("b", { class: "fa" }, d.port != null ? t("Checks_Usb_Port", d.port, d.hub) : t("Checks_Usb_NoPort")), h("span", {}, d.name || d.id),
    d.ok ? null : h("span", { class: "caption" }, t("Checks_Usb_Error")));
  let found = {};
  const good = () => Object.values(found).filter((d) => d.ok).length;
  const add = (at, d) => { found[at] = d; const row = rowFor(d); ports.get(at)?.remove(); ports.set(at, row); list.append(row); };
  const restore = () => { found = {}; ports.clear(); seen.clear(); list.replaceChildren(); for (const [at, d] of Object.entries(saved("usb") || {})) add(at, d); status.textContent = ports.size ? t("Checks_Usb_Count", good()) : ""; };
  restore(); onEvent(cleanup, "mz-checks-clear", restore);
  const end = () => { clearInterval(timer); timer = 0; start.hidden = false; stop.hidden = true; };
  async function read() {
    let all; try { all = await call("usb.read"); } catch (e) { status.textContent = String(e.message || e); end(); return; }
    // Every device Windows recognises proves its port, plugged before Start or after; a flash drive keeps its id from port to port, so it counts by id and place.
    const place = (d) => (d.port != null ? `${d.hub}:${d.port}` : d.id), key = (d) => `${d.id}@${place(d)}`;
    for (const d of all) {
      if (seen.has(key(d))) continue;
      seen.add(key(d));
      const at = place(d);
      add(at, { id: d.id, name: d.name, ok: d.ok, port: d.port, hub: d.hub }); save("usb", found);
    }
    status.textContent = ports.size ? t("Checks_Usb_Count", good()) : t("Checks_Usb_Waiting");
  }
  const start = h("button", { class: "btn go", onclick: () => { seen.clear(); start.hidden = true; stop.hidden = false; status.textContent = t("Checks_Usb_Waiting"); read(); timer = setInterval(read, 2000); } }, icon("play"), t("Checks_Usb_Start"));
  const stop = h("button", { class: "btn quiet", hidden: true, onclick: end }, icon("stop"), t("Checks_Stop"));
  const reset = h("button", { class: "btn quiet", onclick: () => { end(); save("usb", null); restore(); } }, icon("refresh"), t("Checks_Reset"));
  cleanup.push(end);
  return card("Usb", "drive", h("div", {}, h("p", { class: "chk-text" }, t("Checks_Usb_Text")), h("div", { class: "btn-row" }, start, stop, reset), list, status));
}

// The camera: a live picture from the chosen device, with what it delivers (size and frames per second). One photo is kept on this computer as the
// evidence of the check (taken shortly after the camera starts, again by its button and on the technician's call); it is never sent.
function webcam(cleanup) {
  const video = h("video", { class: "chk-cam", autoplay: "", muted: "", playsinline: "" }), status = h("p", { class: "caption" });
  // No webcam in the computer: said so, with Mazesta's mark where the picture would be - never a virtual camera's own picture.
  const none = h("div", { class: "chk-cam chk-nocam", hidden: true }, logo(), h("span", {}, t("Checks_Webcam_Missing")));
  let stream = null, input = "", timer = 0, run = 0;
  const photo = h("img", { class: "chk-shot", alt: t("Checks_Webcam"), hidden: true }), taken = h("p", { class: "caption" });
  const showShot = () => { const s = saved("webcam"); photo.hidden = !s; if (s) photo.src = s.photo; else photo.removeAttribute("src"); taken.textContent = s ? t("Checks_Webcam_Saved", s.label || "-", when(s.at)) : ""; };
  showShot(); onEvent(cleanup, "mz-checks-clear", showShot);
  const cameras = async (labels) => { try { return await call("camera.read", { labels }); } catch { return { real: null, virt: [] }; } };   // unread: nothing is called virtual
  const missing = (virtual) => { video.hidden = true; none.hidden = false; status.textContent = virtual?.length ? t("Checks_Webcam_Virtual", virtual.join("، ")) : ""; };
  // A photo kept from a virtual camera is no evidence of anything: it is dropped.
  const first = saved("webcam")?.label;
  cameras(first ? [first] : []).then((c) => { if (first && c.virt.includes(first)) { save("webcam", null); showShot(); } if (c.real === 0 && !stream) missing(); });
  function shot() {
    if (!stream || !video.videoWidth) return;
    const scale = Math.min(1, 640 / video.videoWidth), canvas = h("canvas", { width: Math.round(video.videoWidth * scale), height: Math.round(video.videoHeight * scale) });
    canvas.getContext("2d").drawImage(video, 0, 0, canvas.width, canvas.height);
    save("webcam", { photo: canvas.toDataURL("image/jpeg", 0.8), label: stream.getVideoTracks()[0]?.label, at: Date.now() }); showShot();
  }
  onEvent(cleanup, "mz-verdict", (e) => { if (e.detail === "Webcam") shot(); });
  const picker = devicePicker("videoinput", cleanup, (id) => { input = id; if (stream) start(); });
  const stop = () => { run++; clearTimeout(timer); stream?.getTracks().forEach((x) => x.stop()); stream = null; video.srcObject = null; };
  cleanup.push(stop);
  const open = (id) => navigator.mediaDevices.getUserMedia({ video: { deviceId: id ? { exact: id } : undefined, width: { ideal: 1920 }, height: { ideal: 1080 } }, audio: false });
  async function start() {
    stop();
    const mine = run;
    video.hidden = false; none.hidden = true;
    let got;
    try { got = await open(input); }
    catch (e) { if (mine !== run) return; if (e.name === "NotFoundError" || e.name === "OverconstrainedError") missing(); else status.textContent = t("Checks_Webcam_Denied", e.name || String(e)); return; }
    const list = (await navigator.mediaDevices.enumerateDevices()).filter((d) => d.kind === "videoinput" && d.label);
    const virt = new Set((await cameras(list.map((d) => d.label))).virt);
    if (virt.has(got.getVideoTracks()[0]?.label)) {
      got.getTracks().forEach((x) => x.stop()); got = null;
      const real = list.find((d) => !virt.has(d.label));
      try { if (real) got = await open(real.deviceId); } catch (e) { if (mine === run) status.textContent = t("Checks_Webcam_Denied", e.name || String(e)); return; }
    }
    if (mine !== run) { got?.getTracks().forEach((x) => x.stop()); return; }   // stopped, or started again, meanwhile
    picker.refill().then(() => { for (const d of list) if (virt.has(d.label)) picker.querySelector(`option[value="${CSS.escape(d.deviceId)}"]`)?.remove(); }).catch(() => {});   // the names come with the permission
    if (!got) { missing([...virt]); return; }
    stream = got;
    video.srcObject = stream; video.muted = true; video.play().catch(() => {});
    timer = setTimeout(shot, 2000);   // the camera has set its exposure by then
    const track = stream.getVideoTracks()[0], s = track?.getSettings?.() || {};
    status.textContent = t("Checks_Webcam_Device", track?.label || "-", s.width || "?", s.height || "?", s.frameRate ? Math.round(s.frameRate) : "?");
    track?.addEventListener("ended", () => { status.textContent = t("Checks_Webcam_Lost"); stop(); });
  }
  return card("Webcam", "eye", h("div", {}, h("p", { class: "chk-text" }, t("Checks_Webcam_Text")),
    h("div", { class: "btn-row" }, h("span", { class: "caption" }, t("Checks_Webcam_Input")), picker),
    h("div", { class: "btn-row" }, h("button", { class: "btn go", onclick: start }, icon("play"), t("Checks_Webcam_Start")), h("button", { class: "btn", onclick: shot }, icon("eye"), t("Checks_Webcam_Shot")), h("button", { class: "btn quiet", onclick: stop }, icon("stop"), t("Checks_Stop"))),
    video, none, status, photo, taken));
}

function microphone(cleanup) {
  const bar = h("div", { class: "progress chk-level" }, h("i")), peak = h("span", { class: "lat" }, "-"), status = h("p", { class: "caption" });
  let stream = null, ctx = null, raf = 0, top = 0, input = "";
  const pickerSel = devicePicker("audioinput", cleanup, (id) => { input = id; if (stream) start(); });
  // The recording: at most a minute, kept on this computer and played back here.
  let recorder = null, limit = 0;
  const player = h("audio", { class: "chk-audio", controls: "", hidden: true }), recorded = h("p", { class: "caption" });
  const recText = h("span", {}, t("Checks_Mic_Record"));
  const showRecording = () => { const s = saved("mic"); player.hidden = !s; if (s) player.src = s.audio; else player.removeAttribute("src"); recorded.textContent = s ? t("Checks_Mic_Saved", s.label || "-", when(s.at)) : ""; };
  showRecording(); onEvent(cleanup, "mz-checks-clear", showRecording);
  const endRecording = () => { clearTimeout(limit); if (recorder?.state === "recording") recorder.stop(); recorder = null; recText.textContent = t("Checks_Mic_Record"); record.classList.remove("on"); };
  async function toggleRecording() {
    if (recorder) return endRecording();
    if (!stream) await start();
    if (!stream) return;
    const chunks = [], label = stream.getAudioTracks()[0]?.label, rec = new MediaRecorder(stream, { audioBitsPerSecond: 64000 });
    rec.ondataavailable = (e) => { if (e.data.size) chunks.push(e.data); };
    rec.onstop = () => {
      if (!chunks.length) return;
      const reader = new FileReader();
      reader.onload = () => { save("mic", { audio: reader.result, label, at: Date.now() }); showRecording(); };
      reader.readAsDataURL(new Blob(chunks, { type: rec.mimeType }));
    };
    recorder = rec; rec.start(); recText.textContent = t("Checks_Mic_StopRecord"); record.classList.add("on"); limit = setTimeout(endRecording, 60000);
  }
  const record = h("button", { class: "btn", onclick: toggleRecording }, icon("play"), recText);
  onEvent(cleanup, "mz-verdict", (e) => { if (e.detail === "Mic") endRecording(); });
  const stop = () => { endRecording(); cancelAnimationFrame(raf); stream?.getTracks().forEach((x) => x.stop()); ctx?.close(); stream = ctx = null; bar.firstChild.style.setProperty("--p", 0); };
  cleanup.push(stop);
  async function start() {
    stop(); top = 0;
    try { stream = await navigator.mediaDevices.getUserMedia({ audio: { deviceId: input ? { exact: input } : undefined, echoCancellation: false, noiseSuppression: false, autoGainControl: false } }); }
    catch (e) { status.textContent = t("Checks_Mic_Denied", e.name || String(e)); return; }
    pickerSel.refill().catch(() => {});   // the names come with the permission
    const track = stream.getAudioTracks()[0]; status.textContent = t("Checks_Mic_Device", track?.label || "-");
    ctx = new AudioContext(); const an = ctx.createAnalyser(); an.fftSize = 2048; ctx.createMediaStreamSource(stream).connect(an);
    const buf = new Float32Array(an.fftSize);
    const tick = () => {
      an.getFloatTimeDomainData(buf); let sum = 0; for (const v of buf) sum += v * v;
      const db = 20 * Math.log10(Math.sqrt(sum / buf.length) || 1e-9);   // dBFS: 0 is the loudest the input can take
      top = Math.max(top, db); bar.firstChild.style.setProperty("--p", Math.max(0, Math.min(1, (db + 60) / 60)));
      peak.textContent = `${db.toFixed(0)} dBFS (max ${top.toFixed(0)})`; raf = requestAnimationFrame(tick);
    };
    tick();
  }
  return card("Mic", "chat", h("div", {}, h("p", { class: "chk-text" }, t("Checks_Mic_Text")),
    h("div", { class: "btn-row" }, h("span", { class: "caption" }, t("Checks_Mic_Input")), pickerSel),
    h("div", { class: "btn-row" }, h("button", { class: "btn go", onclick: start }, icon("play"), t("Checks_Mic_Start")), record, h("button", { class: "btn quiet", onclick: stop }, icon("stop"), t("Checks_Stop")),
      h("span", { class: "grow" }), peak), bar, status, player, recorded));
}

function mouse(cleanup) {
  const names = ["Checks_Mouse_Left", "Checks_Mouse_Middle", "Checks_Mouse_Right", "Checks_Mouse_Back", "Checks_Mouse_Forward"];
  const btns = names.map((k) => h("span", { class: "kb-key wide" }, t(k), h("b", { class: "lat" }, "0")));
  const wheel = h("span", { class: "lat" }, "↑ 0 · ↓ 0"), dbl = h("span", { class: "lat" }, "0");
  let up = 0, down = 0, doubles = 0;
  const show = () => { wheel.textContent = `↑ ${up} · ↓ ${down}`; dbl.textContent = String(doubles); };
  const store = () => save("mouse", { buttons: btns.map((b) => +b.lastChild.textContent), up, down, doubles });
  const restore = () => {
    const s = saved("mouse"); up = s?.up || 0; down = s?.down || 0; doubles = s?.doubles || 0;
    btns.forEach((b, i) => { const n = s?.buttons?.[i] || 0; b.lastChild.textContent = String(n); b.classList.toggle("hit", n > 0); b.classList.remove("down"); });
    show();
  };
  restore(); onEvent(cleanup, "mz-checks-clear", restore);
  const pad = h("div", { class: "chk-pad", tabindex: "0" }, t("Checks_Mouse_Pad"));
  const press = (i) => { const b = btns[i]; if (!b) return; b.classList.add("hit", "down"); const n = b.lastChild; n.textContent = String(+n.textContent + 1); store(); };
  pad.addEventListener("mousedown", (e) => { e.preventDefault(); if (e.button <= 2) press(e.button); });
  pad.addEventListener("mouseup", (e) => { e.preventDefault(); if (e.button <= 2) btns[e.button]?.classList.remove("down"); });
  // Back and Forward (buttons 3 and 4) would otherwise walk the page's history, leave this page and lose the test, so their pointer events are
  // cancelled - and a cancelled pointerdown gets no mousedown after it, so these two are counted here, from the pointer events. A button pressed
  // while another is held arrives as a pointermove whose button names it; the held-buttons mask tells a press from a release.
  const XBIT = { 3: 8, 4: 16 };
  for (const type of ["pointerdown", "pointermove", "pointerup"]) pad.addEventListener(type, (e) => {
    if (!XBIT[e.button]) return;
    e.preventDefault();
    if (e.buttons & XBIT[e.button]) press(e.button); else btns[e.button].classList.remove("down");
  });
  const keepHere = (e) => { if (e.button > 2 && pad.matches(":hover")) { e.preventDefault(); e.stopPropagation(); } };
  for (const type of ["mouseup", "pointerup", "auxclick"]) window.addEventListener(type, keepHere, true);
  cleanup.push(() => { for (const type of ["mouseup", "pointerup", "auxclick"]) window.removeEventListener(type, keepHere, true); });
  pad.addEventListener("contextmenu", (e) => e.preventDefault());
  pad.addEventListener("auxclick", (e) => e.preventDefault());
  pad.addEventListener("dblclick", () => { doubles++; show(); store(); });
  pad.addEventListener("wheel", (e) => { e.preventDefault(); if (e.deltaY < 0) up++; else if (e.deltaY > 0) down++; show(); store(); }, { passive: false });
  const reset = h("button", { class: "btn quiet", onclick: () => { save("mouse", null); restore(); } }, icon("refresh"), t("Checks_Reset"));
  return card("Mouse", "arrow", h("div", {}, h("p", { class: "chk-text" }, t("Checks_Mouse_Text")), pad, h("div", { class: "btn-row" }, reset),
    h("div", { class: "chk-mouse" }, btns, h("span", { class: "caption" }, t("Checks_Mouse_Wheel")), wheel, h("span", { class: "caption" }, t("Checks_Mouse_Double")), dbl)));
}

// The battery as its own controller reports it: health is what it holds when full against what it held when new. The drain test reads the
// remaining capacity while the laptop runs on the battery; the page asks every fifteen seconds while the test is on, and never otherwise.
function battery(cleanup) {
  const facts = h("dl", { class: "kv" }), result = h("p", { class: "msg" }), health = h("div", { class: "chk-health", hidden: true });
  let timer = 0;
  const w = (mw) => (mw / 1000).toFixed(1), wh = (mwh) => (mwh / 1000).toFixed(1);
  const row = (key, value, latin = true) => h("div", {}, h("dt", {}, t(key)), h("dd", { class: latin ? "num" : "" }, value ?? t("Checks_Battery_NotReported")));
  function show(b) {
    if (!b) { facts.replaceChildren(h("p", { class: "caption" }, t("Checks_Battery_None"))); health.hidden = true; start.disabled = true; return; }
    start.disabled = false; health.hidden = b.healthPercent == null;
    if (b.healthPercent != null) health.replaceChildren(h("b", { class: "num" }, `${b.healthPercent} %`), h("span", { class: "caption" }, t("Checks_Battery_Health")),
      h("div", { class: "progress" }, h("i", { style: { "--p": Math.min(1, b.healthPercent / 100) } })));
    const state = b.charging ? "Charging" : b.discharging ? "Discharging" : "Idle";
    facts.replaceChildren(
      row("Checks_Battery_Model", [b.maker, b.name].filter(Boolean).join(" ") || null),
      row("Checks_Battery_Design", b.designMwh != null ? `${wh(b.designMwh)} Wh` : null), row("Checks_Battery_Full", b.fullMwh != null ? `${wh(b.fullMwh)} Wh` : null),
      row("Checks_Battery_Lost", b.lostMwh != null ? `${wh(b.lostMwh)} Wh` : null), row("Checks_Battery_Cycles", b.cycles != null ? String(b.cycles) : null),
      row("Checks_Battery_Charge", b.chargePercent != null ? `${b.chargePercent} %` : null), row("Checks_Battery_State", t(`Checks_Battery_State_${state}`), false),
      row("Checks_Battery_Rate", b.rateMw != null ? `${w(b.rateMw)} W` : null), row("Checks_Battery_Voltage", b.voltageMv != null ? `${(b.voltageMv / 1000).toFixed(2)} V` : null));
  }
  const hm = (min) => `${Math.floor(min / 60)}:${String(Math.round(min % 60)).padStart(2, "0")}`;
  const end = () => { clearInterval(timer); timer = 0; start.hidden = false; stop.hidden = true; };
  const restore = () => { const s = saved("battery"); result.className = "msg"; result.textContent = s ? `${s.text} · ${when(s.at)}` : ""; };
  restore(); onEvent(cleanup, "mz-checks-clear", restore);
  async function poll(cmd) {
    let r;
    try { r = await call("battery.test", { cmd }); } catch (e) { result.className = "msg fail"; result.textContent = String(e.message || e); end(); return; }
    if (r.battery) show(r.battery);
    if (r.state === "none") { show(null); end(); return; }
    if (r.state === "plugged" || r.state === "pluggedDuring") { result.className = "msg fail"; result.textContent = t(r.state === "plugged" ? "Checks_Battery_Plugged" : "Checks_Battery_PluggedDuring"); end(); return; }
    result.className = "msg";
    result.textContent = !r.drain ? t("Checks_Battery_Running", r.minutes)
      : r.drain.fullChargeMinutes != null ? t("Checks_Battery_Result", r.drain.usedMwh, r.minutes, r.drain.meanWatts, hm(r.drain.fullChargeMinutes))
        : t("Checks_Battery_Result_NoFull", r.drain.usedMwh, r.minutes, r.drain.meanWatts);
    if (r.drain) save("battery", { text: result.textContent, at: Date.now() });
  }
  const start = h("button", { class: "btn go", onclick: () => { start.hidden = true; stop.hidden = false; poll("start"); timer = setInterval(() => poll("read"), 15000); } }, icon("play"), t("Checks_Battery_Start"));
  const stop = h("button", { class: "btn quiet", hidden: true, onclick: () => { end(); call("battery.test", { cmd: "stop" }).catch(() => {}); } }, icon("stop"), t("Checks_Stop"));
  const refresh = h("button", { class: "btn quiet", onclick: () => call("battery.read").then((all) => show(all[0])).catch(() => {}) }, icon("refresh"), t("Checks_Battery_Refresh"));
  cleanup.push(() => { if (timer) { clearInterval(timer); call("battery.test", { cmd: "stop" }).catch(() => {}); } });
  call("battery.read").then((all) => show(all[0])).catch(() => show(null));
  return card("Battery", "bolt", h("div", {}, h("p", { class: "chk-text" }, t("Checks_Battery_Text")), health, facts, h("div", { class: "btn-row" }, start, stop, refresh), result));
}

// Parts the page cannot exercise but a laptop's or a case's service still has to note, judged by the technician.
const MORE = ["Wifi", "Bluetooth", "VideoOut", "Lan", "Body"];
// The calls above (and the parts the page cannot exercise), with a note each, sent into the service form before or after the work.
function sendBox(cleanup) {
  const keys = [...Object.keys(CHECK_TARGET), ...MORE];
  const service = h("input", { class: "field", dir: "ltr", value: document.getElementById("svc")?.value || "", placeholder: t("Reports_Notes_Service"), "aria-label": t("Reports_Notes_Service"), style: { width: "12em" } });
  const stage = h("select", { class: "field", "aria-label": t("Reports_Stage"), style: { width: "auto" } }, h("option", { value: "" }, t("Reports_Stage")),
    h("option", { value: "Before" }, t("Reports_Stage_Before")), h("option", { value: "After" }, t("Reports_Stage_After")));
  const rows = keys.map((k) => {
    const note = h("input", { class: "field", value: notes()[k] || "", placeholder: t("Checks_Note"), "aria-label": t("Checks_Note"), oninput: () => { const all = notes(); if (note.value.trim()) all[k] = note.value; else delete all[k]; keep(NOTES, all); } });
    const reset = () => { note.value = notes()[k] || ""; };
    document.addEventListener("mz-checks", reset); cleanup.push(() => document.removeEventListener("mz-checks", reset));
    return h("div", { class: "chk-send-row" }, h("span", { class: "fa" }, t(`Checks_${k}`)), h("div", { class: "btn-row" }, ...verdictButtons(k, cleanup)), note);
  });
  const status = h("p", { class: "caption", style: { minHeight: "1.6em" } });
  const send = h("button", { class: "btn primary", "data-a": "send-checks", onclick: async () => {
    const v = verdicts(), n = notes();
    const items = keys.filter((k) => v[k]).map((k) => ({ key: k, name: t(`Checks_${k}`), verdict: v[k], note: (n[k] || "").trim() }));
    if (!items.length) { toast(t("Checks_Send_Empty"), "fail"); return; }
    send.disabled = true;
    try { const r = await call("site.checks", { service: service.value, stage: stage.value, items }); if (r.error) toast(r.error, "fail"); else { status.textContent = t("Checks_Send_Done", r.service, r.items); toast(status.textContent, "ok"); } }
    catch (e) { toast(String(e.message || e), "fail"); }
    send.disabled = false;
  } }, icon("send"), t("Checks_Send_Button"));
  const clear = h("button", { class: "btn quiet", onclick: () => { keep(VERDICTS, {}); keep(NOTES, {}); for (const p of PARTS) save(p, null); status.textContent = ""; changed(); document.dispatchEvent(new Event("mz-checks-clear")); } }, icon("refresh"), t("Checks_Clear"));
  return h("section", { class: "panel chk chk-send", "data-a": "send" }, h("header", { class: "panel-head" }, h("span", { class: "ico" }, icon("send")),
    h("div", { class: "ttl" }, h("h2", { class: "panel-title" }, t("Checks_Send_Title")), h("div", { class: "panel-sub fa" }, t("Checks_Send_Sub")))),
    h("div", { class: "btn-row" }, service, stage, send, clear), h("div", { class: "chk-send-rows" }, rows), status);
}

export function mount(el) {
  const cleanup = pageCleanup;
  el.append(h("header", { class: "page-head" }, h("div", {}, h("h1", { class: "page-title" }, t("Nav_Checks")), h("p", { class: "page-lede" }, t("Checks_Lede")))),
    h("div", { class: "chk-grid" }, display(), touch(), speakers(cleanup), microphone(cleanup), webcam(cleanup), mouse(cleanup), battery(cleanup), usb(cleanup)), keyboard(cleanup));
  if (boot.staff) el.append(sendBox(cleanup));   // not an argument of the append above: a null there is written on the page
  return () => { cleanup.forEach((f) => f()); cleanup.length = 0; };
}
