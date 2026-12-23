// The proposed design's moving parts, on top of the app: two-tone icons, the machine on the home page (fans turning, each part
// showing its live temperature and opening its page), a search over every page and box (Ctrl+K), and the inner pages' layouts.
import { h, icon } from "mz/js/ui.js";
import { t } from "mz/js/i18n.js";
import { go, PAGES, FAMILIES, TAB_ICON } from "mz/js/app.js";
import { topNodes, pick, value, subscribe } from "mz/js/store.js";
import { mark, norm, BOXES } from "mz/js/search.js";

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

// ——— The machine: a tower drawn open, its parts where they sit. ———
function fan(x, y, r, cls) {
  const g = S("g", { class: `pc-fan ${cls}`, transform: `translate(${x} ${y})` }, S("circle", { r, class: "pc-ring" }));
  const rotor = S("g", { class: "pc-rotor" });
  for (let i = 0; i < 7; i++) rotor.append(S("path", { d: `M0 0Q${r * 0.55} ${-r * 0.15} ${r * 0.78} ${-r * 0.55}Q${r * 0.45} ${-r * 0.82} 0 0`, transform: `rotate(${(i * 360) / 7})` }));
  g.append(rotor, S("circle", { r: r * 0.2, class: "pc-hub" }));
  return g;
}
function machine() {
  const svg = S("svg", { viewBox: "0 0 420 300", class: "pc", role: "group", "aria-label": "نمای سیستم" });
  const reads = [];
  // Anything that can be clicked: a part, or a fan inside one (the fan wins over its part).
  const link = (g, label, act) => {
    g.setAttribute("tabindex", "0"); g.setAttribute("role", "link"); g.setAttribute("aria-label", label);
    g.addEventListener("click", (e) => { e.stopPropagation(); act(); });
    g.addEventListener("keydown", (e) => { if (e.key === "Enter") { e.stopPropagation(); act(); } });
    g.prepend(S("title", {}, label));
    return g;
  };
  const part = (cls, kind, roles, label, box, at, act) => {
    const num = S("text", { x: at[0], y: at[1] + 16, class: "pc-temp" }, "");
    const g = link(S("g", { class: `pc-part ${cls}` }, ...box, S("text", { x: at[0], y: at[1], class: "pc-name" }, label), num), label, act);
    if (roles.length) reads.push(() => { const s = topNodes(kind).map((n) => pick(n, ...roles)).find(Boolean), v = s ? value(s.id) : null; num.textContent = v === null || v === undefined ? t("Value_NotAvailable") : `${Math.round(v)}°`; });
    svg.append(g);
  };
  const fanLink = (label, act, ...fans) => link(S("g", { class: "pc-fanlink" }, ...fans), label, act);
  svg.append(S("rect", { x: 8, y: 8, width: 404, height: 284, rx: 18, class: "pc-case" }));
  const board = t("Web_Kind_Motherboard");
  part("p-board", "Motherboard", [], board, [S("rect", { x: 36, y: 36, width: 264, height: 192, rx: 6, class: "pc-board" }),
    S("path", { d: "M160 92H214V70H250M160 118H196V196H252M96 140V176H62M128 140V204", class: "pc-trace" }), S("path", { d: "M160 92H214V70H250M160 118H196V196H252", class: "pc-pulse" })], [191, 142],
    () => toSystem(board));
  part("p-cpu", "Cpu", ["CpuPackageTemp", "CpuTctlTdie"], "CPU", [S("rect", { x: 66, y: 46, width: 94, height: 112, rx: 8 }), fanLink(t("Nav_Fans"), () => go("fans"), fan(113, 120, 28, "p-cpu"))], [113, 64], () => go("cpu"));
  part("p-ram", "Memory", [], "RAM", [0, 1, 2, 3].map((i) => S("rect", { x: 222 + i * 16, y: 68, width: 9, height: 96, rx: 3 })), [252, 56], () => go("ram"));
  part("p-gpu", "Gpu", ["GpuCoreTemp"], "GPU", [S("rect", { x: 52, y: 176, width: 214, height: 46, rx: 8 }), fanLink(t("Tuning_Tab_Fan"), () => open("tuning", "fancurve"), fan(82, 199, 18, "p-gpu"), fan(126, 199, 18, "p-gpu"), fan(170, 199, 18, "p-gpu"))], [232, 196], () => go("gpu"));
  part("p-storage", "Storage", ["StorageTemp"], "SSD", [S("rect", { x: 52, y: 236, width: 130, height: 42, rx: 6 })], [117, 253], () => go("storage"));
  svg.append(fanLink(t("Nav_Fans"), () => go("fans"), S("rect", { x: 316, y: 26, width: 80, height: 248, rx: 12, class: "pc-fanbay" }), fan(356, 66, 32, "p-board"), fan(356, 142, 32, "p-board"), fan(356, 218, 32, "p-board"), S("text", { x: 356, y: 268, class: "pc-name" }, t("Nav_Fans"))));
  const tick = () => { if (!svg.isConnected) return off(); for (const r of reads) r(); };
  const off = subscribe(tick);
  queueMicrotask(tick);
  return svg;
}
// The system page, scrolled to the board's own card.
function toSystem(title, tries = 0) {
  if (!tries) go("system");
  const card = [...stage.querySelectorAll(".spec-card")].find((c) => c.querySelector(".h3")?.textContent === title);
  if (!card) { if (tries < 40) setTimeout(() => toSystem(title, tries + 1), 100); return; }
  setTimeout(() => { card.scrollIntoView({ block: "center" }); card.classList.add("flash"); setTimeout(() => card.classList.remove("flash"), 3200); }, 250);
}

const PROBLEMS = [["fan", "سیستم داغ یا پرصداست", "fans"], ["gamepad", "بازی لگ دارد", "play", "gameboost"], ["net", "اینترنت قطع یا کند است", "tools", "netfix"],
  ["alert", "صفحهٔ آبی یا خاموشی ناگهانی", "tests"], ["stopwatch", "ویندوز دیر بالا می‌آید", "autorun"], ["pulse", "سیستم دست‌دوم خریده‌ام", "checkup"], ["drive", "تست نو بودن هارد یا SSD", "storage", "driveage"]];
const open = (page, box) => { go(page); if (box) mark(box); };

function home(page) {
  if (page.querySelector(".home-hero") || !page.querySelector(".status-card")) return;
  const hero = h("section", { class: "home-hero" }, h("div", { class: "hh-art" }, machine(), h("p", { class: "hh-hint" }, "روی هر قطعه یا فن بزنید")),
    h("div", { class: "hh-side" }, h("h2", {}, "چه مشکلی دارید؟"),
      h("div", { class: "hh-list" }, PROBLEMS.map(([ic, text, p, box], i) => h("button", { type: "button", style: { "--i": i }, onclick: () => open(p, box) }, h("span", { class: "hh-ico" }, icon(ic)), text, icon("chevronend")))),
      h("button", { type: "button", class: "btn primary hh-cta", onclick: () => go("checkup") }, icon("pulse"), "عیب‌یابی کامل سیستم")));
  page.querySelector(".hero-row").after(hero);
}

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
const CARDS = ".panel, .tile, .plane, .hy-card, .apps-card, .fan-card, .set-group, .auto-card, .ov-card, .home-hero";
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
