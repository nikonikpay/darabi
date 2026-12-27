// The file tools of the Windows tools page: what holds a file open, where the disk space went, pictures made smaller, many files renamed, a colour from the screen. Files come only from the host's own dialogs (files.pick); the host
// acts only on what was picked there. Every answer is what Windows reported; "could not check" is never shown as "nothing found".
import { call } from "../bridge.js";
import { t } from "../i18n.js";
import { h, icon, toast, ask } from "../ui.js";
import { hotkeys } from "../hotkeys.js";
import { box } from "../groups.js";

const lat = (s) => h("span", { class: "lat" }, s);
const pickBtn = (kind, key, then) => h("button", { class: "btn", onclick: async () => { const p = await call("files.pick", { kind }); if (p?.length) then(p); } }, icon(kind === "folder" ? "folder" : "doc"), t(key));
// Files sent from Explorer's right-click menu (through the host), by tool; each box takes its own when it is made
// (a box already on screen takes them at once: the page is not made again when it is the one shown)
const sent = {}, live = {};
export function shellFiles(list) { for (const r of list) { const b = live[r.tool]; if (b?.el.isConnected) b.use(r.paths); else sent[r.tool] = r.paths; } }
const listen = (tool, use, el) => { live[tool] = { use, el }; const p = sent[tool]; if (p) { delete sent[tool]; queueMicrotask(() => use(p)); } return el; };
const menuNote = () => h("p", { class: "note" }, t("Files_Menu_Note"));
const shown = (paths) => paths.length === 1 ? lat(paths[0]) : t("Files_Picked_Many", paths.length);

// ——— What holds a file open (Restart Manager) ———
export function lockBox(i) {
  let paths = [];
  const picked = h("p", { class: "fl-picked" }), msg = h("p", { class: "msg", "aria-live": "polite" }), list = h("ul", { class: "fl-list" });
  const again = h("button", { class: "btn quiet", hidden: true, onclick: () => find() }, icon("refresh"), t("Files_Recheck"));
  const use = (p) => { paths = p; picked.replaceChildren(shown(p)); find(); };
  async function find() {
    list.replaceChildren(); again.hidden = false; msg.className = "msg"; msg.textContent = t("Tools_Working");
    try {
      const r = await call("locks.find", { paths });
      if (r.error) { msg.className = "msg fail"; msg.textContent = t("Files_Lock_Failed", r.error); return; }
      msg.className = `msg ${r.holders.length ? "" : "ok"}`;
      msg.textContent = (r.holders.length ? t("Files_Lock_Found", r.holders.length) : t("Files_Lock_None")) + (r.truncated ? " " + t("Files_Lock_Truncated", r.cap) : "");
      list.replaceChildren(...r.holders.map(row));
    } catch (e) { msg.className = "msg fail"; msg.textContent = String(e.message || e); }
  }
  const row = (x) => h("li", {},
    h("div", {}, h("b", {}, x.name), " ", h("span", { class: "caption" }, t(`Files_Lock_Kind_${x.kind}`), " · ", lat(`PID ${x.pid}`)), x.path ? h("small", {}, lat(x.path)) : null),
    x.canClose ? h("button", { class: "btn stop", onclick: () => close(x) }, t("Files_Lock_Close")) : h("span", { class: "caption" }, t("Files_Lock_Protected")));
  async function close(x) {
    if (!await ask(t("Files_Lock_CloseAsk", x.name))) return;
    const r = await call("locks.close", { paths, pid: x.pid, start: x.start });
    if (r.error) toast(t("Files_Lock_CloseFailed", x.name, r.error), "fail"); else toast(t("Files_Lock_Closed", x.name));
    find();
  }
  return listen("lock", use, box({ ico: "lock", cls: "p-tool", title: t("Files_Lock_Title"), sub: t("Files_Lock_Sub"), i, a: "locks",
    body: [h("div", { class: "btn-row", style: { marginTop: 0 } }, pickBtn("files", "Files_PickFile", use), pickBtn("folder", "Files_PickFolder", use), h("span", { class: "grow" }), again), picked, msg, list, menuNote()] }));
}

// ——— Pictures made smaller: the longest side down to a size, a new file beside each original ———
export function imageBox(i, onEvent) {
  let paths = [];
  const picked = h("p", { class: "fl-picked" }), msg = h("p", { class: "msg", "aria-live": "polite" }), list = h("ul", { class: "fl-list" });
  const size = h("select", { class: "field lat", "aria-label": t("Files_Img_Size") },
    [800, 1280, 1920, 2560].map((n) => h("option", { value: n, selected: n === 1280 }, `${n} px`)), h("option", { value: "custom" }, t("Files_Img_Custom")));
  const custom = h("input", { class: "field lat", inputmode: "numeric", hidden: true, "aria-label": t("Files_Img_Custom"), placeholder: "1600" });
  const quality = h("select", { class: "field", "aria-label": t("Files_Img_Quality") },
    [[95, "Files_Img_Q_High"], [85, "Files_Img_Q_Normal"], [70, "Files_Img_Q_Small"]].map(([v, k]) => h("option", { value: v, selected: v === 85 }, t(k))));
  size.onchange = () => { custom.hidden = size.value !== "custom"; };
  const run = h("button", { class: "btn primary", disabled: true, onclick: go }, icon("play"), t("Files_Img_Run"));
  const use = (p) => { paths = p; picked.replaceChildren(shown(p)); run.disabled = false; list.replaceChildren(); msg.textContent = ""; };
  async function go() {
    run.disabled = true; list.replaceChildren(); msg.className = "msg"; msg.textContent = t("Tools_Working");
    try {
      const r = await call("img.resize", { paths, size: size.value === "custom" ? custom.value.trim() : size.value, quality: quality.value });
      msg.className = `msg ${r.ok === r.total ? "ok" : "fail"}`; msg.textContent = t("Files_Img_Done", r.ok, r.total);
    } catch (e) { msg.className = "msg fail"; msg.textContent = String(e.message || e); }
    finally { run.disabled = false; }
  }
  onEvent("imgdone", (x) => {
    msg.textContent = t("Files_Img_Progress", x.index + 1, x.total);
    list.append(h("li", {}, h("div", {}, h("b", {}, lat(x.name)), x.error
      ? h("small", { class: "fail" }, x.error === "format" ? t("Files_Img_Format") : x.error)
      : h("small", {}, lat(`${x.width}×${x.height} → ${x.newWidth}×${x.newHeight} · ${bytes(x.oldBytes)} → ${bytes(x.newBytes)}`), " ", lat(x.output))), h("span")));
  });
  return listen("resize", use, box({ ico: "camera", cls: "p-tool", title: t("Files_Img_Title"), sub: t("Files_Img_Sub"), i, a: "images",
    body: [h("div", { class: "btn-row", style: { marginTop: 0 } }, pickBtn("images", "Files_PickImages", use)), picked,
      h("div", { class: "fl-opts" }, h("label", {}, t("Files_Img_Size"), size, custom), h("label", {}, t("Files_Img_Quality"), quality)),
      h("div", { class: "btn-row" }, run), msg, list],
    more: [h("p", { class: "note" }, t("Files_Img_Note")), menuNote()] }));
}

// ——— Many files renamed: a preview of every new name first; the batch runs only when nothing clashes, and the last one can be undone ———
export function renameBox(i) {
  let paths = [];
  const picked = h("p", { class: "fl-picked" }), msg = h("p", { class: "msg", "aria-live": "polite" }), list = h("ul", { class: "fl-list fl-ren" });
  const field = (key, ph) => h("input", { class: "field", "aria-label": t(key), placeholder: ph || "", oninput: preview });
  const find = field("Files_Ren_Find"), replace = field("Files_Ren_Replace"), start = h("input", { class: "field lat", inputmode: "numeric", value: "1", "aria-label": t("Files_Ren_Start"), oninput: preview });
  const check = (key) => h("input", { type: "checkbox", class: "switch", "aria-label": t(key), onchange: preview });
  const regex = check("Files_Ren_Regex"), matchCase = check("Files_Ren_Case");
  const mode = h("div", { class: "choice", role: "radiogroup", "aria-label": t("Files_Ren_Title") },
    ["replace", "number"].map((v) => h("label", {}, h("input", { type: "radio", name: "ren-mode", value: v, checked: v === "replace", onchange: () => { sync(); preview(); } }), h("b", {}, t(`Files_Ren_Mode_${v}`)))));
  const findRow = h("label", {}, t("Files_Ren_Find"), find), startRow = h("label", { hidden: true }, t("Files_Ren_Start"), start);
  const replaceLabel = h("span", {}, t("Files_Ren_Replace")), flags = h("div", { class: "fl-opts" }, h("label", { class: "fl-check" }, regex, t("Files_Ren_Regex")), h("label", { class: "fl-check" }, matchCase, t("Files_Ren_Case")));
  const run = h("button", { class: "btn primary", disabled: true, onclick: apply }, t("Files_Ren_Run"));
  const undo = h("button", { class: "btn quiet", hidden: true, onclick: undoLast }, icon("refresh"), t("Files_Ren_Undo"));
  const number = () => mode.querySelector("input:checked")?.value === "number";
  function sync() { const n = number(); findRow.hidden = n; flags.hidden = n; startRow.hidden = !n; replaceLabel.textContent = t(n ? "Files_Ren_Base" : "Files_Ren_Replace"); }
  const rule = () => ({ paths, find: find.value, replace: replace.value, regex: regex.checked, matchCase: matchCase.checked, number: number(), start: start.value.trim() });
  const use = (p) => { paths = p; picked.replaceChildren(shown(p)); preview(); };
  let seq = 0;
  async function preview() {
    if (!paths.length) return;
    const my = ++seq, r = await call("rename.preview", rule());
    if (my !== seq) return;   // a newer keystroke's preview is on its way
    if (r.error) { msg.className = "msg fail"; msg.textContent = t("Files_Ren_BadRegex", r.error); list.replaceChildren(); run.disabled = true; return; }
    const STATE = { Same: "", Ready: "ok", Clash: "fail", Bad: "fail" };
    list.replaceChildren(...r.items.slice(0, 300).map((x) => h("li", { class: STATE[x.state] }, h("div", {}, lat(x.name), x.state === "Same" ? null : h("small", {}, "→ ", lat(x.newName))),
      h("span", { class: "caption" }, x.state === "Same" ? t("Files_Ren_Same") : x.state === "Ready" ? "" : t(`Files_Ren_${x.state}`)))));
    run.disabled = !r.ready || r.blocked > 0;
    msg.className = `msg ${r.blocked ? "fail" : ""}`;
    msg.textContent = r.blocked ? t("Files_Ren_Blocked_N", r.blocked) : t("Files_Ren_Ready", r.ready, r.items.length);
  }
  async function apply() {
    run.disabled = true;
    try {
      const r = await call("rename.apply", rule());
      msg.className = `msg ${r.failed.length ? "fail" : "ok"}`;
      msg.textContent = t("Files_Ren_Done", r.renamed) + (r.failed.length ? " " + t("Files_Ren_Failed", r.failed.map((f) => f.name).join("، ")) : "");
      list.replaceChildren(); paths = []; picked.replaceChildren(); last();
    } catch (e) { msg.className = "msg fail"; msg.textContent = String(e.message || e); run.disabled = false; }
  }
  async function undoLast() {
    const r = await call("rename.undo");
    msg.className = `msg ${r.failed.length ? "fail" : "ok"}`;
    msg.textContent = t("Files_Ren_Undone", r.renamed) + (r.failed.length ? " " + t("Files_Ren_Failed", r.failed.map((f) => f.name).join("، ")) : "");
    last();
  }
  const last = () => call("rename.last").then((x) => { undo.hidden = !x.count; undo.textContent = ""; undo.append(icon("refresh"), t("Files_Ren_Undo_N", x.count)); });
  last();
  return listen("rename", use, box({ ico: "doc", cls: "p-tool", title: t("Files_Ren_Title"), sub: t("Files_Ren_Sub"), wide: true, i, a: "rename",
    body: [h("div", { class: "btn-row", style: { marginTop: 0 } }, pickBtn("files", "Files_PickFile", use), pickBtn("folder", "Files_PickFolder", use), h("span", { class: "grow" }), undo), picked, mode,
      h("div", { class: "fl-opts" }, findRow, h("label", {}, replaceLabel, replace), startRow), flags, h("div", { class: "btn-row" }, run), msg, list],
    more: [h("p", { class: "note" }, t("Files_Ren_Note")), menuNote()] }));
}

// ——— A colour from anywhere on the screen: the tray's picker (it works with the app closed and shows the pick in a window of its own) ———
export function colorBox(i) {
  const msg = h("p", { class: "msg", "aria-live": "polite" });
  const pick = h("button", { class: "btn primary", onclick: async () => {
    const r = await call("color.pick");
    msg.className = r.open ? "msg" : "msg fail"; msg.textContent = r.open ? "" : t("Files_Search_NoTray");
  } }, icon("drop"), t("Files_Color_Pick"));
  return box({ ico: "drop", cls: "p-tool", title: t("Files_Color_Title"), sub: t("Files_Color_Sub"), i, a: "color",
    body: [h("div", { class: "btn-row", style: { marginTop: 0 } }, pick), msg, h("p", { class: "note" }, t("Files_Color_How")), hotkeys(["colorPick"])] });
}

// ——— The quick file search: it lives in the tray (its index and window), so this only opens it there ———
export function searchBox(i) {
  const msg = h("p", { class: "msg", "aria-live": "polite" }), how = h("p", { class: "note" }, t("Files_Search_How"));
  const label = h("span", {}, t("Files_Search_Open"));
  const quickLabel = h("span", {}, t("Files_Search_Quick", "Ctrl+Alt+F"));
  const button = (method, cls, text) => h("button", { class: cls, onclick: async () => {
    const r = await call(method);
    msg.className = r.open ? "msg" : "msg fail";
    msg.textContent = r.open ? "" : t(r.on ? "Files_Search_NoTray" : "Files_Search_Off");
  } }, icon("search"), text);
  const keys = hotkeys(["quickSearch", "fileSearch"], (k) => { label.textContent = t("Files_Search_Open_Key", k.fileSearch); quickLabel.textContent = t("Files_Search_Quick", k.quickSearch); });
  call("search.state").then((s) => {
    if (!s.on) { msg.className = "msg fail"; msg.textContent = t("Files_Search_Off"); } else if (!s.tray) { msg.className = "msg fail"; msg.textContent = t("Files_Search_NoTray"); }
  });
  return box({ ico: "search", cls: "p-tool", title: t("Files_Search_Title"), sub: t("Files_Search_Sub"), i, a: "search",
    body: [h("div", { class: "btn-row", style: { marginTop: 0 } }, button("quick.open", "btn primary", quickLabel), button("search.open", "btn", label)), msg, how, keys] });
}

// ——— Each program's volume: a panel of the tray, opened from here or from the tray icon's menu ———
export function mixerBox(i) {
  const msg = h("p", { class: "msg", "aria-live": "polite" });
  const open = h("button", { class: "btn primary", onclick: async () => {
    const r = await call("mixer.open");
    msg.className = r.open ? "msg" : "msg fail"; msg.textContent = r.open ? "" : t("Files_Search_NoTray");
  } }, icon("volume"), t("Files_Mixer_Open"));
  return box({ ico: "volume", cls: "p-tool", title: t("Files_Mixer_Title"), sub: t("Files_Mixer_Sub"), i, a: "mixer",
    body: [h("div", { class: "btn-row", style: { marginTop: 0 } }, open), msg, h("p", { class: "note" }, t("Files_Mixer_How"))] });
}

// ——— The tray's round menu: hold the shortcut anywhere, move toward an option, let go ———
export function wheelBox(i) {
  const msg = h("p", { class: "msg", "aria-live": "polite" });
  const open = h("button", { class: "btn primary", onclick: async () => {
    const r = await call("wheel.open");
    msg.className = r.open ? "msg" : "msg fail"; msg.textContent = r.open ? "" : t("Files_Search_NoTray");
  } }, icon("apps"), t("Files_Wheel_Open"));
  return box({ ico: "apps", cls: "p-tool", title: t("Files_Wheel_Title"), sub: t("Files_Wheel_Sub"), i, a: "wheel",
    body: [h("div", { class: "btn-row", style: { marginTop: 0 } }, open), msg, h("p", { class: "note" }, t("Files_Wheel_How")), hotkeys(["wheel"])] });
}

// Pictures, PDF and Photoshop files to JPG, PNG or PDF: the converter is a window of the tray's, the same one Explorer's right-click entry opens.
export function convertBox(i) {
  const msg = h("p", { class: "msg", "aria-live": "polite" });
  const open = h("button", { class: "btn primary", onclick: async () => {
    const r = await call("convert.open");
    msg.className = r.open ? "msg" : "msg fail"; msg.textContent = r.open ? "" : t("Files_Search_NoTray");
  } }, icon("image"), t("Files_Convert_Open"));
  return box({ ico: "image", cls: "p-tool", title: t("Files_Convert_Title"), sub: t("Files_Convert_Sub"), i, a: "convert",
    body: [h("div", { class: "btn-row", style: { marginTop: 0 } }, open), msg, h("p", { class: "note" }, t("Files_Convert_How"))] });
}

// Bytes as people read them (1 KB = 1024 bytes, as Explorer shows), Latin digits in a .lat run.
export function bytes(n) {
  const u = ["B", "KB", "MB", "GB", "TB"]; let i = 0, v = n;
  while (v >= 1024 && i < u.length - 1) { v /= 1024; i++; }
  return `${v >= 100 || i === 0 ? Math.round(v) : v.toFixed(1)} ${u[i]}`;
}

// ——— Where the disk space went: a window of the tray's, opened from here or from the tray icon's menu ———
export function spaceBox(i) {
  const msg = h("p", { class: "msg", "aria-live": "polite" });
  const open = h("button", { class: "btn primary", onclick: async () => {
    const r = await call("space.open");
    msg.className = r.open ? "msg" : "msg fail"; msg.textContent = r.open ? "" : t("Files_Search_NoTray");
  } }, icon("drive"), t("Files_Space_Open"));
  return box({ ico: "drive", cls: "p-tool", title: t("Files_Space_Title"), sub: t("Files_Space_Sub"), i, a: "space",
    body: [h("div", { class: "btn-row", style: { marginTop: 0 } }, open), msg, h("p", { class: "note" }, t("Files_Space_Note"))] });
}

// ——— Files kept twice: by content, never by name. The copies ticked go to the recycle bin; the host always keeps one of each ———
export function dupBox(i, onEvent) {
  let paths = [], s = null; const picked = new Set();
  const where = h("p", { class: "fl-picked" }), msg = h("p", { class: "msg", "aria-live": "polite" }), list = h("div", { class: "dup-list" }), bar = h("div", { class: "progress", hidden: true }, h("i"));
  const min = h("select", { class: "field", "aria-label": t("Files_Dup_Min") }, [[1, "Files_Dup_All"], [1048576, "Files_Dup_1"], [10485760, "Files_Dup_10"], [104857600, "Files_Dup_100"]].map(([v, k]) => h("option", { value: v, selected: v === 1048576 }, t(k))));
  const run = h("button", { class: "btn primary", disabled: true, onclick: guard(async () => { picked.clear(); render(await call("dup.find", { paths, min: min.value })); }) }, icon("search"), t("Files_Dup_Run"));
  const stop = h("button", { class: "btn stop", hidden: true, onclick: () => call("dup.cancel") }, icon("stop"), t("Test_Cancel"));
  const all = h("button", { class: "btn quiet", hidden: true, onclick: () => { for (const g of s.groups) g.files.forEach((f, n) => (n ? picked.add(f.path) : picked.delete(f.path))); draw(); } }, icon("check"), t("Files_Dup_KeepOne"));
  const none = h("button", { class: "btn quiet", hidden: true, onclick: () => { picked.clear(); draw(); } }, t("Files_Dup_None"));
  const del = h("button", { class: "btn", hidden: true, onclick: guard(async () => {
    if (!await ask(t("Files_Dup_Ask", picked.size, bytes(chosen())))) return;
    const r = await call("dup.remove", { paths: [...picked] }); picked.clear(); render(r.state);
    msg.className = `msg ${r.left.length ? "" : "ok"}`; msg.textContent = t("Files_Dup_Done", r.removed, bytes(r.freed)) + (r.left.length ? " " + t("Files_Dup_Left", r.left.length) : "");
  }) });
  function guard(fn) { return async () => { try { await fn(); } catch (e) { msg.className = "msg fail"; msg.textContent = String(e.message || e); } }; }
  const chosen = () => (s?.groups || []).reduce((a, g) => a + g.size * g.files.filter((f) => picked.has(f.path)).length, 0);
  function buttons() { del.hidden = !picked.size; none.hidden = !picked.size; del.replaceChildren(icon("x"), t("Files_Dup_Delete", picked.size, bytes(chosen()))); }
  function draw() {
    list.replaceChildren(...(s.groups || []).map((g) => h("details", { class: "dup-group", open: s.groups.length <= 12 },
      h("summary", {}, h("b", { class: "lat" }, g.files[0].path.split("\\").pop()), h("span", { class: "caption" }, t("Files_Dup_Copies", g.files.length), " · ", lat(bytes(g.size)))),
      h("ul", { class: "fl-list" }, g.files.map((f) => h("li", {},
        h("label", { class: "fl-check" }, h("input", { type: "checkbox", class: "check", checked: picked.has(f.path), onchange: (e) => {
          e.target.checked ? picked.add(f.path) : picked.delete(f.path);
          if (g.files.every((x) => picked.has(x.path))) { picked.delete(f.path); e.target.checked = false; toast(t("Files_Dup_OneStays")); }
          buttons();
        } }), h("span", {}, lat(f.path), h("small", {}, f.date))),
        h("button", { class: "btn quiet", title: t("Files_Dup_Show"), "aria-label": t("Files_Dup_Show"), onclick: () => call("dup.show", { path: f.path }) }, icon("folder"))))))));
    buttons();
  }
  function render(x) {
    s = x; run.disabled = x.running || !paths.length; stop.hidden = bar.hidden = !x.running; all.hidden = x.running || !x.groups?.length;
    if (x.running) { list.replaceChildren(); del.hidden = none.hidden = true; msg.className = "msg"; bar.firstChild.style.setProperty("--p", x.step === "compare" ? x.part : 0); msg.textContent = x.step === "compare" ? t("Files_Dup_Comparing", Math.round(x.part * 100)) : t("Files_Dup_Listing", x.part); return; }
    if (!x.done) { msg.textContent = ""; list.replaceChildren(); return; }
    msg.className = `msg ${x.total ? "" : "ok"}`; msg.textContent = (x.total ? t("Files_Dup_Found", x.total, bytes(x.wasted)) : t("Files_Dup_Nothing", x.seen)) + (x.unreadable ? " " + t("Files_Dup_Unread", x.unreadable) : "");
    draw();
  }
  onEvent("dup", render); call("dup.state").then(render).catch(() => {});
  return box({ ico: "layers", cls: "p-tool", title: t("Files_Dup_Title"), sub: t("Files_Dup_Sub"), i, a: "duplicates", wide: true,
    body: [h("div", { class: "btn-row", style: { marginTop: 0 } }, pickBtn("folder", "Files_PickFolder", (p) => { paths = p; where.replaceChildren(shown(p)); run.disabled = !!s?.running; }), min, run, stop, h("span", { class: "grow" }), all, none, del), where, msg, bar, list, h("p", { class: "note" }, t("Files_Dup_Note"))] });
}
