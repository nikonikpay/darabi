import { call, on } from "./bridge.js";
import { t } from "./i18n.js";
import { h, icon } from "./ui.js";
import { box } from "./groups.js";
import { face } from "./cooler-face.js";
import { model3d } from "./model3d.js";
import { rigKind } from "./laptop-parts.js";

const VIDEO_STEP = 0.1;    // a video is taken ten frames a second
let sourceSide = 960;      // frames are kept no larger than this on their longer side: enough for any of these screens
const STILL_SIDE = 2400;   // one picture alone is kept larger, so that a part of it cut out and enlarged stays sharp
const OWN_FRAMES = 100;    // at most, for a picture that only stands on the 3D computer: ten seconds of video

// The size a source frame is kept at.
const kept = (w, h, side = sourceSide) => { const k = Math.min(1, side / Math.max(w, h)); return { resizeWidth: Math.max(1, Math.round(w * k)), resizeHeight: Math.max(1, Math.round(h * k)), resizeQuality: "high" }; };

// The screen shows every frame equally long, so frames of uneven length are laid on an even beat: as fine as the shortest one, as far as the limit
// allows, a long frame standing in several places. The round takes as long as before.
function evenly(frames, max) {
  const total = frames.reduce((a, f) => a + f.delay, 0), beat = Math.min(...frames.map((f) => f.delay));
  if (frames.every((f) => f.delay === beat)) return frames;
  const count = Math.min(max, Math.max(frames.length, Math.round(total / beat))), out = [];
  let i = 0, ends = frames[0].delay;
  for (let k = 0; k < count; k++) {
    const at = ((k + 0.5) * total) / count; while (at > ends && i < frames.length - 1) ends += frames[++i].delay;
    out.push({ bitmap: frames[i].bitmap, delay: total / count });
  }
  for (const f of frames) if (!out.some((o) => o.bitmap === f.bitmap)) f.bitmap.close();
  return out.map((f) => ({ ...f, delay: Math.round(f.delay) }));
}

// A GIF's frames, thinned evenly to the screen's limit; a kept frame stays as long as the ones left out after it did.
async function gifFrames(file, max) {
  const decoder = new ImageDecoder({ data: await file.arrayBuffer(), type: "image/gif" });
  try {
    await decoder.completed; await decoder.tracks.ready;
    const total = decoder.tracks.selectedTrack.frameCount, count = Math.min(total, max), frames = [];
    for (let i = 0; i < total; i++) {
      const { image } = await decoder.decode({ frameIndex: i });
      const delay = Math.round((image.duration ?? 100000) / 1000) || 100, slot = Math.floor((i * count) / total);
      if (slot === frames.length) frames.push({ bitmap: await createImageBitmap(image, kept(image.displayWidth, image.displayHeight, max === 1 ? STILL_SIDE : sourceSide)), delay });
      else frames[frames.length - 1].delay += delay;
      image.close();
    }
    return count > 1 ? evenly(frames, max) : [{ ...frames[0], delay: 0 }];
  } finally { decoder.close(); }
}

// A video's frames from the chosen second on, as far as the screen's limit reaches.
async function videoFrames(file, start, max) {
  const video = h("video", { muted: true, preload: "auto" }), url = URL.createObjectURL(file);
  const wait = (event) => new Promise((done, fail) => {
    const timer = setTimeout(() => fail(new Error("timeout")), 8000);
    video.addEventListener(event, () => { clearTimeout(timer); done(); }, { once: true });
    video.addEventListener("error", () => { clearTimeout(timer); fail(new Error("video")); }, { once: true });
  });
  try {
    const loaded = wait("loadeddata"); video.src = url; await loaded;
    if (!video.videoWidth) throw new Error("video");
    const frames = [], from = Math.min(Math.max(0, start), Math.max(0, video.duration - VIDEO_STEP));
    for (let i = 0; i < max; i++) {
      const at = from + i * VIDEO_STEP + 0.001; if (i && at >= video.duration) break;
      const seeked = wait("seeked"); video.currentTime = at; await seeked;
      frames.push({ bitmap: await createImageBitmap(video, kept(video.videoWidth, video.videoHeight, max === 1 ? STILL_SIDE : sourceSide)), delay: VIDEO_STEP * 1000 });
    }
    return frames.length > 1 ? frames : [{ ...frames[0], delay: 0 }];
  } finally { video.removeAttribute("src"); video.load(); URL.revokeObjectURL(url); }
}

const isVideo = (f) => f.type.startsWith("video/") || /\.(mp4|m4v|webm|mov|mkv)$/i.test(f.name);
async function readFrames(file, start, max) {
  if (isVideo(file)) return videoFrames(file, start, max);
  if (file.type === "image/gif") return gifFrames(file, max);
  const full = await createImageBitmap(file), bitmap = await createImageBitmap(full, kept(full.width, full.height, STILL_SIDE)); full.close();
  return [{ bitmap, delay: 0 }];
}

// Where a frame lands on a screen of W×H: its scale, and how far its middle may be moved either way before the screen would show past its edge (for a frame
// smaller than the screen: before the frame would leave the screen).
function placing(bitmap, W, H, fit, turn, zoom) {
  const side = turn % 2, bw = side ? bitmap.height : bitmap.width, bh = side ? bitmap.width : bitmap.height;
  const k = (fit === "cover" ? Math.max : Math.min)(W / bw, H / bh) * zoom;
  return { k, x: Math.abs(bw * k - W) / 2, y: Math.abs(bh * k - H) / 2 };
}
const within = (v, limit) => Math.min(limit, Math.max(-limit, v));

// One frame laid on the screen's own size: filling it (cut at the edges) or whole (black around it), turned by quarter turns, then made larger or smaller
// and moved as the person chose.
function lay(canvas, bitmap, fit, turn, zoom, move) {
  const g = canvas.getContext("2d"), W = canvas.width, H = canvas.height, at = placing(bitmap, W, H, fit, turn, zoom), k = at.k;
  g.setTransform(1, 0, 0, 1, 0, 0); g.fillStyle = "#000"; g.fillRect(0, 0, W, H); g.imageSmoothingQuality = "high";
  g.translate(W / 2 + within(move.x, at.x), H / 2 + within(move.y, at.y)); g.rotate((turn * Math.PI) / 2);
  g.drawImage(bitmap, (-bitmap.width * k) / 2, (-bitmap.height * k) / 2, bitmap.width * k, bitmap.height * k);
}

// The screen of a cooler that has one: a picture, GIF or video put on it, and a test of the screen itself. What the cooler cannot report (brightness,
// whether a picture shows) is asked of the person. Without a cooler that takes a picture, the chosen one stands on the 3D computer alone, at once, and the box says so; a laptop has no
// pump on its picture, so there the box is shown only with such a cooler. The page is told when the box is there, to make room for it.
// colors: the lights of the cooler as they are, for its picture beside the settings.
export function coolerScreen(found, colors) {
  const asus = () => screen?.maker === "asus";   // its program is always started again, and there is no screen test for it
  let screen = null, own = false, put = Promise.resolve(), file = null, frames = [], turn = 0, timer = 0, reading = 0, busy = false;
  let zoom = 1, move = { x: 0, y: 0 }, shown = 0, grab = null, wheeled = 0;   // the framing: the size, how far moved (in the screen's pixels), and the frame on show
  const now = h("p", { class: "msg", "aria-live": "polite" }), out = h("div", { class: "cooler-result" });
  const line = (ok, text) => h("p", { class: `note ${ok ? "ok" : "warn"}` }, text);
  const say = (text, fail = false) => { now.className = `msg ${fail ? "fail" : ""}`; now.textContent = text; };
  const button = (cls, label, onclick, ico) => h("button", { class: cls, type: "button", onclick }, ico ? icon(ico) : null, label);
  const askOnce = (question, yes, no, then) => out.replaceChildren(h("p", { class: "note warn" }, question),
    h("div", { class: "btn-row" }, button("btn primary", yes, () => { out.replaceChildren(); then(); }), button("btn", no, () => out.replaceChildren())));
  // A question only the person looking at the cooler can answer.
  const seen = (question, yes, no) => {
    const e = h("div", {}), answer = (ok) => e.replaceChildren(line(ok, t(ok ? yes : no)));
    e.append(h("p", { class: "note" }, t(question)), h("div", { class: "btn-row" }, button("btn primary", t("Cooler_Yes"), () => answer(true)), button("btn", t("Cooler_No"), () => answer(false))));
    return e;
  };
  const maker = (m) => line(m !== "failed", t(m === "back" ? "Cooler_Back" : m === "failed" ? "Cooler_Back_Failed" : "Cooler_Back_Absent"));
  // after a picture or an erase the maker's program is only worth a line when it was left closed or did not come back
  const makerNews = (m) => m === "failed" ? line(false, t("Cooler_Back_Failed")) : m === "closed" ? line(true, t("Cooler_Maker_Closed")) : null;

  // The app's own dialog: an <input type="file"> opens nothing in an app run as administrator.
  async function choose() {
    try {
      const picked = await call("cooler.pick"); if (!picked) return;
      lock(true); say(t("Cooler_Reading"));
      const answer = await fetch(picked.url); if (!answer.ok) throw new Error("file");
      file = new File([await answer.blob()], picked.name, { type: picked.type }); reframe();
    } catch { say(t("Cooler_File_Bad"), true); lock(false); return; }
    load();
  }
  const pick = button("btn", t("Cooler_Pick"), choose, "camera"), name = h("span", { class: "caption lat" });
  const fit = h("select", { class: "field", "aria-label": t("Cooler_Fit"), title: t("Cooler_Fit"), onchange: () => laid() }, ["cover", "contain"].map((v) => h("option", { value: v }, t(`Cooler_Fit_${v}`))));
  const rotate = h("button", { class: "btn icon", type: "button", title: t("Cooler_Rotate"), "aria-label": t("Cooler_Rotate"), onclick: () => { turn = (turn + 1) % 4; move = { x: 0, y: 0 }; laid(); } }, icon("refresh"));
  const start = h("input", { type: "number", class: "field num", min: 0, step: 1, value: 0, "aria-label": t("Cooler_Start"), onchange: () => load() });
  const startRow = h("label", { class: "cooler-start", hidden: true }, h("span", {}, t("Cooler_Start")), start);
  const canvas = h("canvas", { class: "cooler-preview", role: "img", "aria-label": t("Cooler_Media_Title"), hidden: true }), info = h("p", { class: "caption" });
  // The screen's own shape, before and after a file is chosen; pressing it chooses one.
  const frame = h("button", { class: "cooler-frame", type: "button", title: t("Cooler_Pick"), "aria-label": t("Cooler_Pick"), onclick: () => { if (!frames.length) choose(); } }, icon("camera"), canvas);   // with a file there, it is dragged instead
  const pump = h("div", { class: "cooler-pump" });   // the pump in 3D, its screen playing what is chosen here
  // The part of the file that is shown: its size by the slider or the wheel, its place by dragging the preview (or the arrow keys).
  const size = h("input", { type: "range", class: "range", min: 50, max: 500, step: 5, value: 100, "aria-label": t("Cooler_Zoom"), oninput: () => zoomTo(size.value / 100), onchange: () => settle() }), sized = h("b", { class: "num" }, "100%");
  const reset = button("btn", t("Cooler_Reframe"), () => { reframe(); draw(); settle(); });
  const opts = h("div", { class: "cooler-opts", hidden: true }, h("div", { class: "cooler-line" }, fit, rotate),
    h("div", { class: "cooler-line cooler-size" }, h("span", {}, t("Cooler_Zoom")), size, sized, reset), h("p", { class: "caption" }, t("Cooler_Frame_Hint")), startRow, info);
  const picture = (there) => { opts.hidden = canvas.hidden = !there; frame.classList.toggle("full", there); frame.title = t(there ? "Cooler_Frame_Hint" : "Cooler_Pick"); frame.setAttribute("aria-label", frame.title); };
  function reframe() { zoom = 1; move = { x: 0, y: 0 }; size.value = 100; sized.textContent = "100%"; }
  function shift(dx, dy) {
    if (!frames.length) return;
    const at = placing(frames[shown].bitmap, canvas.width, canvas.height, fit.value, turn, zoom);
    move = { x: within(move.x + dx, at.x), y: within(move.y + dy, at.y) }; draw();
  }
  function zoomTo(wanted) {
    const next = Math.min(5, Math.max(0.5, wanted)), grown = next / zoom;
    zoom = next; move = { x: move.x * grown, y: move.y * grown };   // what was in the middle stays there
    size.value = Math.round(next * 100); sized.textContent = `${size.value}%`; shift(0, 0);
  }
  // where nothing is sent, the 3D computer takes the new framing once the hand is off
  function settle() { if (own) laid(); }
  const held = () => frames.length && !busy;
  frame.addEventListener("pointerdown", (e) => { if (!held() || e.button) return; grab = { x: e.clientX, y: e.clientY }; frame.setPointerCapture(e.pointerId); e.preventDefault(); });
  frame.addEventListener("pointermove", (e) => {
    if (!grab) return;
    const per = canvas.width / canvas.getBoundingClientRect().width;
    shift((e.clientX - grab.x) * per, (e.clientY - grab.y) * per); grab = { x: e.clientX, y: e.clientY };
  });
  for (const end of ["pointerup", "pointercancel"]) frame.addEventListener(end, () => { if (grab) { grab = null; settle(); } });
  frame.addEventListener("wheel", (e) => { if (!held()) return; e.preventDefault(); zoomTo(zoom * (e.deltaY < 0 ? 1.1 : 1 / 1.1)); clearTimeout(wheeled); wheeled = setTimeout(settle, 300); }, { passive: false });
  frame.addEventListener("keydown", (e) => {
    const step = { ArrowLeft: [-10, 0], ArrowRight: [10, 0], ArrowUp: [0, -10], ArrowDown: [0, 10] }[e.key], grow = { "+": 1.1, "=": 1.1, "-": 1 / 1.1 }[e.key];
    if (!held() || (!step && !grow)) return;
    e.preventDefault(); if (step) shift(...step); else zoomTo(zoom * grow); settle();
  });
  const reopen = h("input", { type: "checkbox", class: "switch", "aria-label": t("Cooler_Reopen") });
  const send = button("btn primary", t("Cooler_Send"), upload, "check");   // one press: the owner asked for no second question
  const clear = button("btn", t("Cooler_Clear"), () => own ? unput() : askOnce(t(asus() ? "Cooler_Asus_Clear_Ask" : "Cooler_Clear_Ask"), t("Cooler_Clear_Yes"), t("Cooler_Cancel"), erase), "x");
  const test = button("btn", t("Cooler_Test_Run"), run, "play"); test.title = t("Cooler_Test_Note");
  const note = h("p", { class: "note" }), untried = h("p", { class: "caption spec-note", hidden: true }, t("Cooler_Asus_Untried"));
  const keepOpen = h("label", { class: "rgb-keep", title: t("Cooler_Reopen_Note") }, reopen, t("Cooler_Reopen")), mystiqueNotes = ["Cooler_Reopen_Note", "Cooler_Test_Note"].map((k) => h("p", { class: "note" }, t(k)));
  const light = h("input", { type: "range", class: "range", min: 0, max: 100, value: 0, "aria-label": t("Cooler_Light"), onchange: () => dim(Number(light.value)) }), lit = h("b", { class: "num" });
  const lightRow = h("label", { class: "cooler-line", hidden: true }, h("span", {}, t("Cooler_Light")), light, lit);
  const el = box({ cls: "p-cpu", ico: "fan", title: t("Cooler_Test_Title"), sub: "", a: "cooler", extra: "cooler-box", body: [
    h("div", { class: "cooler-body" }, pump, frame, h("div", { class: "cooler-side" },
      h("div", { class: "btn-row" }, pick, name), opts,
      keepOpen, h("div", { class: "btn-row" }, send, clear, test), lightRow)),
    untried, now, out,
    h("details", { class: "rgb-more" }, h("summary", {}, t("Rgb_More")), note, ...mystiqueNotes)] });
  el.hidden = true;
  const lock = (on_) => { busy = on_; for (const b of [pick, frame, clear, test, rotate, fit, start, light, size, reset]) b.disabled = on_; send.disabled = on_ || !frames.length; };
  lock(false);

  const off = on("cooler", (d) => say(d.what === "frame" ? t("Cooler_Sending", d.value, d.total) : d.what === "percent" ? t("Cooler_Percent", d.value) : t(d.what === "turn" ? "Cooler_Step_Turn" : "Cooler_Step_Light", d.value)));
  call("cooler.state").then(async (s) => {
    const laptop = rigKind() === "laptop"; if (!s.found && laptop) return;
    own = (!s.found || !s.picture) && !laptop; if (own) { await face.ready(); sourceSide = 640; s = { ...s, width: face.canvas.width, height: face.canvas.height, maxFrames: OWN_FRAMES }; }
    screen = s; el.hidden = false; lock(!!s.busy); found?.(); model3d(pump, "aio", { colors: colors && ((_, seconds) => colors(seconds)) });
    if (s.found) el.querySelector(".panel-head .ttl").append(h("div", { class: "panel-sub fa" }, s.name));
    canvas.width = s.width; canvas.height = s.height; frame.style.aspectRatio = `${s.width} / ${s.height}`; frame.style.inlineSize = s.width > s.height ? "290px" : ""; note.textContent = t(asus() ? s.stills ? "Cooler_Asus_Stills_Note" : "Cooler_Asus_Note" : "Cooler_Media_Note", s.width, s.height, s.maxFrames);
    if (own) {
      for (const e of [send, test, keepOpen, el.querySelector(".rgb-more")]) e.hidden = true; clear.lastChild.textContent = t("Cooler_Own_Clear");
      untried.hidden = false; untried.textContent = t(s.found ? "Cooler_NoPicture" : "Cooler_Own_Absent") + " " + t("Cooler_Own_Note", OWN_FRAMES * VIDEO_STEP); return;
    }
    if (!asus()) return;
    keepOpen.hidden = test.hidden = true; for (const n of mystiqueNotes) n.hidden = true;
    if (!s.picture) { for (const e of [frame, el.querySelector(".cooler-side"), el.querySelector(".rgb-more")]) e.hidden = true; now.textContent = t("Cooler_NoPicture"); return; }
    if (s.stills) untried.textContent = t("Cooler_Asus_Stills");   // said in place of "not tried": this one was, and takes one frame only
    untried.hidden = false; if (s.light && !s.busy) dim();
  }).catch(() => {});

  // The screen's brightness: read without a number, set with one. The line is there only once the cooler has said it.
  async function dim(percent) {
    lock(true);
    try { const r = await call("cooler.light", percent === undefined ? undefined : { percent }); if (r.percent != null) { light.value = r.percent; lit.textContent = `${r.percent}%`; lightRow.hidden = false; } say(r.error || "", !!r.error); }
    catch (e) { if (percent !== undefined) say(String(e.message || e), true); } finally { lock(false); }
  }

  // The chosen file as it will look, running at its own pace.
  function draw() { if (!frames.length) return; lay(canvas, frames[shown].bitmap, fit.value, turn, zoom, move); face.attempt(canvas); }
  function preview() {
    clearTimeout(timer); shown = 0; if (!frames.length) return;
    const step = () => { draw(); if (frames.length > 1) timer = setTimeout(() => { shown = (shown + 1) % frames.length; step(); }, Math.max(20, frames[shown].delay)); };
    step();
  }
  // The frames as the screen takes them.
  function sheets() { const sheet = h("canvas", { width: screen.width, height: screen.height }); return frames.map((f) => { lay(sheet, f.bitmap, fit.value, turn, zoom, move); return { data: sheet.toDataURL("image/jpeg", 0.95).split(",")[1], delay: f.delay }; }); }
  const blobs = (data) => data.map((f) => ({ jpeg: new Blob([Uint8Array.from(atob(f.data), (c) => c.charCodeAt(0))], { type: "image/jpeg" }), delay: f.delay }));
  // Chosen or laid out anew: where nothing is sent it is on the 3D computer at once, one after the other so the last one stays.
  function laid() { preview(); if (!own || !frames.length) return; const list = blobs(sheets()); put = put.then(() => face.keep(list)).then(() => say(t("Cooler_Own_Shown"))).catch(() => say(t("Cooler_File_Bad"), true)); }
  function unput() { reading++; drop(); picture(false); name.textContent = ""; say(""); put = put.then(() => face.clear()); }
  function drop() { clearTimeout(timer); face.attempt(null); for (const f of frames) f.bitmap.close(); frames = []; shown = 0; grab = null; }
  async function load() {
    const mine = ++reading; lock(true); out.replaceChildren(); say(t("Cooler_Reading"));
    try {
      const next = await readFrames(file, Number(start.value) || 0, screen.maxFrames);
      if (mine !== reading) { for (const f of next) f.bitmap.close(); return; }
      drop(); frames = next; name.textContent = file.name; startRow.hidden = !isVideo(file); picture(true);
      info.textContent = frames.length > 1 ? t("Cooler_Info_Anim", frames.length, Math.round(frames.reduce((a, f) => a + f.delay, 0) / 100) / 10) : t("Cooler_Info_Still");
      say(""); laid();
    } catch { drop(); picture(false); name.textContent = ""; say(t("Cooler_File_Bad"), true); } finally { if (mine === reading) lock(false); }
  }

  async function work(first, method, params, done) {
    lock(true); out.replaceChildren(); say(first);
    try { const r = await call(method, params); say(""); out.replaceChildren(...done(r).filter(Boolean)); }
    catch (e) { say(String(e.message || e), true); } finally { lock(false); }
  }
  function upload() {
    const data = sheets();
    work(t("Tools_Working"), "cooler.upload", { frames: data, reopen: reopen.checked }, (r) => { if (r.done) face.keep(blobs(data)); else if (r.erased) face.clear(); return [r.done ? seen("Cooler_Sent_Ask", "Cooler_Seen_Yes", "Cooler_Seen_No") : line(false, r.error), r.done ? line(true, t("Cooler_Sent", r.seconds)) : null, makerNews(r.maker)]; });
  }
  function erase() { work(t("Tools_Working"), "cooler.clear", undefined, (r) => { if (r.done || r.erased) { drop(); picture(false); name.textContent = ""; face.clear(); } return [line(r.done, r.done ? t("Cooler_Cleared") : r.error), makerNews(r.maker)]; }); }
  function run() {
    work(t("Tools_Working"), "cooler.test", undefined, (r) => [...r.turns.map((x) => line(x.confirmed, t(x.confirmed ? "Cooler_Turn_Ok" : "Cooler_Turn_No", x.degrees))),
      r.light ? seen("Cooler_Light_Ask", "Cooler_Light_Yes", "Cooler_Light_No") : null, r.error ? line(false, r.error) : null, r.restored ? null : line(false, t("Cooler_NotRestored")), maker(r.maker)]);
  }
  return { el, stop: () => { off?.(); reading++; drop(); } };
}
