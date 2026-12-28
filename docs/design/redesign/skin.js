// The proposed design's moving parts, on top of the app: two-tone icons, the 3D machine on the home page (its parts
// wired to their live readouts, each opening its page), a search over every page and box (Ctrl+K), and the inner pages' layouts.
import { h, icon } from "mz/js/ui.js";
import { t } from "mz/js/i18n.js";
import { go, PAGES, FAMILIES, TAB_ICON } from "mz/js/app.js";
import { call } from "mz/js/bridge.js";
import { topNodes, pick, value, subscribe } from "mz/js/store.js";
import { mark, norm, BOXES } from "mz/js/search.js";
import { model3d } from "mz/js/model3d.js";

const stage = document.getElementById("stage");
const S = (tag, a = {}, ...kids) => {
  const el = document.createElementNS("http://www.w3.org/2000/svg", tag);
  for (const [k, v] of Object.entries(a)) el.setAttribute(k, v);
  el.append(...kids); return el;
};

// ——— Two-tone icons: the closed shapes of each line icon get a soft fill of the same colour. ———
function duotone(root) {
  for (const svg of root.querySelectorAll?.('svg[viewBox="0 0 24 24"]:not([data-duo])') || []) {
    svg.dataset.duo = "";
    const p = svg.querySelector("path"); if (!p) continue;
    const d = (p.getAttribute("d") || "").split(/(?=M)/).filter((s) => /z|a[\d. ]+0 1 [01] /i.test(s)).join("");
    if (d) svg.prepend(S("path", { d, class: "duo" }));
  }
}

// ——— The machine: the open tower in 3D, the page's own live readouts wired to the parts they measure. ———
function machine(tiles) {
  const wires = S("svg", { class: "mz-wires", "aria-hidden": "true" }), host = h("div", { class: "mz-3d" }), left = h("div", { class: "mz-col" }), right = h("div", { class: "mz-col end" });
  const board = t("Web_Kind_Motherboard"), nodes = [];
  // a readout the page does not have as a tile of its own, in the same shape
  const node = (cls, label, ic, body, foot) => h("button", { type: "button", class: `tile ${cls}` }, h("div", { class: "tile-head" }, h("span", {}, label), icon(ic)), body, foot ? h("div", { class: "tile-foot" }, foot) : null);
  const drive = topNodes("Storage")[0], heat = drive && pick(drive, "StorageTemp"), num = h("span", {}, "—"), unit = h("small", {}, "°C"), boardName = h("span", { class: "lat" });
  // the board by its own name: the sensor tree only knows its monitoring chip
  call("specs.get").then((r) => { boardName.textContent = r.cards.find((c) => c.title === board)?.rows[1]?.value || ""; }).catch(() => {});
  const add = (col, part, el, act) => { if (!el) return; const g = S("g", {}, S("path"), S("circle", { r: 4 })); wires.append(g); nodes.push({ part, el, g, act, end: col === right }); col.append(el);
    el.addEventListener("pointerenter", () => lit(part)); el.addEventListener("pointerleave", () => lit(null)); el.addEventListener("focus", () => lit(part)); el.addEventListener("blur", () => lit(null)); if (el.tagName === "A") return; el.addEventListener("click", act);
    if (el.tagName !== "BUTTON") { el.tabIndex = 0; el.setAttribute("role", "link"); el.addEventListener("keydown", (e) => { if (e.key === "Enter") act(); }); } };   // the app's RAM tile leads nowhere by itself
  const of = (cls) => tiles.find((x) => x.classList.contains(cls));
  // each readout stands on the side of the case its part is on, so no wire crosses another
  add(right, "cpu", of("p-cpu"), () => go("cpu")); add(right, "storage", drive && node("p-storage", t("Nav_Storage"), "drive", h("div", { class: "tile-main" }, h("span", { class: "tile-val" }, num, unit)), drive.name), () => go("storage"));
  add(right, "gpu", of("p-gpu"), () => go("gpu")); add(right, "gpu", node("p-gpufan", t("Tuning_Tab_Fan"), "fan", h("div", { class: "tile-word" }, "منحنی فن کارت")), () => open("tuning", "fancurve"));
  add(left, "ram", of("p-ram"), () => go("ram")); add(left, "fans", node("p-fans", t("Nav_Fans"), "fan", h("div", { class: "tile-word" }, "سرعت و پروفایل فن‌ها")), () => go("fans"));
  add(left, "board", node("p-board", board, "board", h("div", { class: "tile-word" }, "مشخصات مادربرد"), boardName), () => toSystem(board)); add(left, "net", of("p-net"), () => go("network"));
  const stageEl = h("section", { class: "mz-stage" }, host, wires, left, right, h("p", { class: "mz-hint gl" }, "روی هر قطعه یا فن بزنید؛ برای چرخش بکشید"));
  const show = (part) => { for (const n of nodes) { const on = !!part && n.part === part; n.el.classList.toggle("on", on); n.g.classList.toggle("on", on); } };
  const lit = (part) => { show(part); host.light?.(part === "net" ? null : part); };
  // each wire: from its readout's edge to the part's place on the picture, as it stands in this frame
  const frame = (project) => {
    const box = stageEl.getBoundingClientRect(), pic = host.getBoundingClientRect(); if (!box.width) return;
    for (const n of nodes) { const at = project(n.part); if (at && n.part === "board") at[0] += .13;   // its middle is behind the M.2 drive
      n.g.style.display = at ? "" : "none"; if (!at) continue; const r = n.el.getBoundingClientRect(), onRight = !n.end;   // the stage keeps one direction: the case does not turn with the language
      const x0 = (onRight ? r.left : r.right) - box.left, y0 = r.top + r.height / 2 - box.top, x1 = pic.left - box.left + at[0] * pic.width, y1 = pic.top - box.top + at[1] * pic.height, m = x0 + (onRight ? -1 : 1) * 34;
      n.g.firstChild.setAttribute("d", `M${x0} ${y0}H${m}L${x1} ${y1}`); n.g.lastChild.setAttribute("cx", x1); n.g.lastChild.setAttribute("cy", y1); }
  };
  model3d(host, "pc", { onPick: (part) => nodes.find((n) => n.part === part)?.act(), onHover: show, onFrame: frame });
  const tick = () => { if (!stageEl.isConnected) return off(); const v = heat ? value(heat.id) : null; const none = v === null || v === undefined; num.textContent = none ? t("Value_NotAvailable") : (+v).toFixed(1); unit.hidden = none; };
  const off = subscribe(tick);
  queueMicrotask(tick);
  return stageEl;
}
// The system page, scrolled to the board's own card.
function toSystem(title, tries = 0) {
  if (!tries) go("system");
  const card = [...stage.querySelectorAll(".spec-card")].find((c) => c.querySelector(".h3")?.textContent === title);
  if (!card) { if (tries < 40) setTimeout(() => toSystem(title, tries + 1), 100); return; }
  const page = stage.querySelector(".page"), i = page.mz?.items.findIndex((it, k) => k && it.els.includes(card)); if (i > 0) show(page, "system", i);
  setTimeout(() => { card.scrollIntoView({ block: "center" }); card.classList.add("flash"); setTimeout(() => card.classList.remove("flash"), 3200); }, 250);
}

const PROBLEMS = [["fan", "سیستم داغ یا پرصداست", "fans"], ["gamepad", "بازی لگ دارد", "play", "gameboost"], ["net", "اینترنت قطع یا کند است", "tools", "netfix"],
  ["alert", "صفحهٔ آبی یا خاموشی ناگهانی", "tests"], ["stopwatch", "ویندوز دیر بالا می‌آید", "autorun"], ["pulse", "سیستم دست‌دوم خریده‌ام", "checkup"], ["drive", "تست نو بودن هارد یا SSD", "storage", "driveage"]];
const open = (page, box) => { go(page); if (box) mark(box); };

function home(page) {
  if (page.querySelector(".mz-stage") || !page.querySelector(".status-card")) return;
  const tiles = page.querySelector(".hero-row .tiles"), row = ([ic, text, act], cls = "") => h("button", { type: "button", class: cls, onclick: act }, h("span", { class: "hh-ico" }, icon(ic)), text, icon("chevronend"));
  const list = [...tiles.children]; tiles.remove();
  page.querySelector(".hero-row").after(machine(list), h("section", { class: "mz-help" }, h("h2", {}, "چه مشکلی دارید؟"),
    h("div", { class: "hh-list" }, PROBLEMS.map(([ic, text, p, box]) => row([ic, text, () => open(p, box)])), row(["pulse", "عیب‌یابی کامل سیستم", () => go("checkup")], "hh-cta"))));
}

// ——— A question of the app, in the design's own dialog in place of the browser's box: true for yes. ———
window.mzAsk = (say) => new Promise((done) => {
  const [title, ...rest] = String(say).split(/\n+/), end = (v) => { box.close(); box.remove(); done(v); };
  const box = h("dialog", { class: "sheet mz-ask", oncancel: (e) => { e.preventDefault(); end(false); } }, h("span", { class: "ask-ico" }, icon("alert")), h("h2", {}, rest.length ? title : "مطمئنید؟"), h("p", {}, rest.length ? rest.join("\n") : title),
    h("div", { class: "ask-acts" }, h("button", { type: "button", class: "btn", onclick: () => end(false) }, "انصراف"), h("button", { type: "button", class: "btn primary", onclick: () => end(true) }, "ادامه")));
  document.body.append(box); box.showModal();
});

// ——— Ctrl+K: every page and every box, with its icon. ———
function palette() {
  const input = h("input", { class: "field", type: "search", placeholder: "نام صفحه یا ابزار را بنویسید", "aria-label": "جستجو", autocomplete: "off" });
  const list = h("div", { class: "pal-list" });
  const box = h("dialog", { class: "pal" }, input, list);
  const draw = () => {
    const q = norm(input.value);
    const all = [...PAGES.map((p) => [p.id, null, t(p.key)]), ...BOXES.map(([p, b, k]) => [p, b, t(k)])].filter((e) => !q || norm(e[2]).includes(q));
    list.replaceChildren(...all.map(([p, b, name]) => h("button", { type: "button", onclick: () => { box.close(); open(p, b); } }, h("span", { class: "hh-ico" }, icon(TAB_ICON[p] || (p === "dashboard" ? "home" : "doc"))), h("span", {}, name), b ? h("small", {}, t(PAGES.find((x) => x.id === p).key)) : null)));
  };
  input.addEventListener("input", draw);
  input.addEventListener("keydown", (e) => { if (e.key === "Enter") { e.preventDefault(); list.firstChild?.click(); } });
  box.addEventListener("click", (e) => { if (e.target === box) box.close(); });
  document.body.append(box);
  const show = () => { input.value = ""; draw(); box.showModal(); input.focus(); };
  addEventListener("keydown", (e) => { if (e.ctrlKey && e.code === "KeyK") { e.preventDefault(); box.open ? box.close() : show(); } });
  for (const ev of ["focusin", "click"]) document.addEventListener(ev, (e) => { if (e.target.closest(".index-search") && !box.open) { e.target.blur(); show(); } });
}

// ——— Inner pages: one layout per kind of page. Nothing is moved or removed; a list (or tabs) says which section is on screen. ———
const chosen = new Map();   // page id -> the section last looked at
const pageId = () => location.hash.replace(/^#\/?/, "").split(/[/?]/)[0];
const text = (el) => el?.textContent.trim() || "";
const shownPanels = (page) => [...page.querySelectorAll(".panel")].filter((p) => !p.parentElement.closest(".panel") && !p.closest("[hidden]") && p.querySelector(".panel-title"));
const panelItem = (p) => ({ els: [p], name: text(p.querySelector(".panel-title")), sub: text(p.querySelector(".panel-sub")), icon: p.querySelector(".panel-head .ico svg") });
const LIST = ["autorun", "wake", "drivers", "shield", "checks", "play", "wallpaper", "appupdate"];
const PARTS = ["cpu", "gpu", "ram", "storage", "network"];

function sections(page, id) {
  if (LIST.includes(id)) return { kind: "list", items: shownPanels(page).map(panelItem) };
  if (id === "tools") return { kind: "list", items: [...page.querySelectorAll(".tool-tile")].map((tile) => { const p = tile.__panel, sec = p.closest(".tools-sec");
    return { els: [p], name: text(tile), sub: text(p.querySelector(".panel-sub")), icon: tile.querySelector("svg"), group: text(sec.querySelector(".tools-sec-title")),
      go: () => { [...page.querySelectorAll(".tl-chips .chip")].find((c) => c.__sec === sec)?.click(); tile.click(); } }; }) };
  if (id === "system") { const cards = [...page.querySelectorAll(".masonry > .spec-card")]; return { kind: "list", items: [{ els: cards, name: "همهٔ مشخصات", ic: "board" }, ...cards.map((c) => ({ els: [c], name: text(c.querySelector(".h3")), sub: text(c.querySelector("dd")), ic: "doc" }))] }; }
  if (PARTS.includes(id)) {
    const all = (sel) => [...page.querySelectorAll(`:scope > ${sel}`)];
    const [spec, sensors] = all(".section:not([data-a])");
    return { kind: "tabs", items: [
      { name: "نمای کلی", ic: "pulse", els: [...all(".part-plane"), ...all(".panel:not([data-a])"), ...all("[data-a=lan]")] },
      { name: t("Web_Spec"), ic: "doc", els: spec ? [spec] : [] },
      { name: "سنسورها", ic: "chart", els: sensors ? [sensors] : [] },
      { name: "ابزارها و تست", ic: "wrench", els: [...all("[data-a=driveage]"), ...all("[data-a=bitlocker]"), ...all("[data-a=cable]"), ...all(".bl-panel:not([data-a])")] },
    ].filter((i) => i.els.length) };
  }
  const q = (sel) => [...page.querySelectorAll(`:scope > ${sel}`)];
  const tabs = (items) => ({ kind: "tabs", items: items.filter((i) => i.els.length) });
  if (id === "tweaks") return tabs([...page.querySelectorAll(":scope > .tw-grid > .tw-col")].map((col, i) => ({ name: text(col.querySelector(".panel-title, h2, h3")), ic: i ? "doc" : "wrench", els: [col] })));
  if (id === "ai") return tabs([{ name: "مدل‌های گفتگو", ic: "pulse", els: [...q(".ai-top"), ...q(".ai-models")] },
    { name: "تولید عکس، ویدئو و صدا", ic: "chart", els: [...q(".ai-gen-head"), ...q(".ai-gen")] }]);
  if (id === "monitoring") return tabs([{ name: "سنسورها و نمودارها", ic: "chart", els: [...q(".toolbar"), ...q(".split")] },
    { name: "گزارش زندهٔ آزمون", ic: "pulse", els: q(".run-panel") }]);
  if (id === "fans") {
    const cards = [...page.querySelectorAll(".fan-cards > .fan-card")], common = [...q(".panel"), ...q(".btn-row")];
    const item = (card) => ({ els: [card], name: text(card.querySelector(".panel-title")), sub: text(card.querySelector(".panel-sub")) || "منحنی و سرعت این فن", icon: card.querySelector(".panel-head .ico svg") });
    return { kind: "list", items: cards.length > 1 ? [{ els: [...common, ...cards], name: "همهٔ فن‌ها", sub: "پروفایل یک‌جا و نمای کلی", ic: "fan" }, ...cards.map(item)] : [] };
  }
  return null;
}

function layout(page) {
  const id = pageId(), s = sections(page, id);
  if (!s || s.items.length < 2) return;
  let nav = page.querySelector(":scope > .mz-nav");
  const key = s.items.map((i) => i.name).join("|");
  if (!nav || nav.dataset.key !== key) {
    nav?.remove();
    let group = null;
    nav = h("nav", { class: `mz-nav mz-${s.kind}`, "data-key": key, "aria-label": "بخش‌های این صفحه" });
    s.items.forEach((it, i) => {
      if (it.group && it.group !== group) nav.append(h("h3", {}, group = it.group));
      nav.append(h("button", { type: "button", "data-i": i, onclick: () => show(page, id, i) }, h("span", { class: "hh-ico" }, it.icon ? it.icon.cloneNode(true) : icon(it.ic || "doc")),
        h("span", { class: "mz-name" }, it.name, s.kind === "list" && it.sub ? h("small", {}, it.sub) : null)));
    });
    page.classList.add("mz-page", `mz-has-${s.kind}`);
    const head = page.querySelector(":scope > .ribbon") || page.querySelector(":scope > .page-head");
    head ? head.after(nav) : page.prepend(nav);
  }
  page.mz = s;
  show(page, id, Math.min(chosen.get(id) ?? 0, s.items.length - 1), true);
}
function show(page, id, i, again) {
  const s = page.mz; chosen.set(id, i);
  if (!again) s.items[i].go?.();
  else if (s.items[i].go && s.items[i].els[0].classList.contains("tl-off")) s.items[i].go();
  const on = new Set(s.items[i].els);   // a box may belong to more than one section (all fans, and its own)
  for (const it of s.items) for (const el of it.els) el.classList.toggle("mz-off", !on.has(el));
  for (const b of page.querySelectorAll(":scope > .mz-nav button")) b.setAttribute("aria-current", String(+b.dataset.i === i));
}
// The search and the palette mark a box: the section holding it comes on screen first.
document.addEventListener("reveal", (e) => {
  const page = stage.querySelector(".page"), i = page?.mz?.items.findIndex((it) => it.els.some((el) => el.contains(e.target)));
  if (i >= 0) show(page, pageId(), i);
});

document.addEventListener("click", (e) => { const page = e.target.closest?.(".btn.stop") && stage.querySelector(".page"); if (page) page.dataset.stopped = 1; }, true);
// A run page says where the person is: choose, run, read the result.
function steps(page) {
  const id = pageId(); if (id !== "tests" && id !== "benchmarks") return;
  const hy = page.querySelector(".hy"); if (!hy) return;
  let bar = page.querySelector(".mz-steps");
  if (!bar) { bar = h("ol", { class: "mz-steps" }, ["انتخاب کنید", "اجرا", "نتیجه"].map((x) => h("li", {}, x))); hy.before(bar); }
  const run = hy.classList.contains("is-run"); if (run && !page.dataset.live) delete page.dataset.stopped;
  if (run) page.dataset.live = page.dataset.ran = 1; else delete page.dataset.live;
  const at = run ? 1 : page.dataset.ran && !page.dataset.stopped ? 2 : 0;   // a cancelled run is not a result
  [...bar.children].forEach((li, i) => li.setAttribute("aria-current", i === at ? "step" : "false"));
}

// ——— Cards arriving, and everything above kept up to date as a page draws itself. ———
const CARDS = ".panel, .tile, .plane, .hy-card, .apps-card, .fan-card, .set-group, .auto-card, .ov-card, .mz-stage";
let risen = {};
function dress() {
  duotone(document);
  for (const a of document.querySelectorAll(".index a[data-family]")) if (FAMILIES[a.dataset.family].pages.length < 2) a.querySelector(".no")?.style.setProperty("visibility", "hidden");
  for (const a of document.querySelectorAll(".index .tabs a:not([title])")) a.title = a.textContent.trim();
  const page = stage.querySelector(".page"); if (!page) return;
  home(page); layout(page); steps(page);
  if (page !== risen.page) risen = { page, until: performance.now() + 1500 };
  if (performance.now() > risen.until) return;
  let i = 0;
  for (const el of page.querySelectorAll(CARDS)) if (!el.dataset.fx) { el.dataset.fx = ""; el.style.setProperty("--d", `${Math.min(i++, 8) * 45}ms`); el.classList.add("rise"); }
}
let queued = false;
new MutationObserver(() => { if (queued) return; queued = true; queueMicrotask(() => { queued = false; dress(); }); }).observe(document.getElementById("app"), { childList: true, subtree: true, attributes: true, attributeFilter: ["hidden"] });
palette();
dress();
