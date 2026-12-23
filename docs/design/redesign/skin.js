// The proposed design's moving parts, on top of the app: two-tone icons, the machine on the home page (fans turning, each part
// showing its live temperature and opening its page), a search over every page and box (Ctrl+K), cards that light under the pointer
// and rise in as their page opens.
import { h, icon } from "mz/js/ui.js";
import { t } from "mz/js/i18n.js";
import { go, PAGES, TAB_ICON } from "mz/js/app.js";
import { topNodes, pick, value, subscribe } from "mz/js/store.js";
import { mark, norm } from "mz/js/search.js";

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
  const svg = S("svg", { viewBox: "0 0 420 300", class: "pc", role: "img", "aria-label": "نمای سیستم" });
  const reads = [];
  const part = (cls, page, kind, roles, label, box, at) => {
    const num = S("text", { x: at[0], y: at[1] + 16, class: "pc-temp" }, "—");
    const g = S("g", { class: `pc-part ${cls}`, tabindex: "0", role: "link", "aria-label": label }, ...box, S("text", { x: at[0], y: at[1], class: "pc-name" }, label), num);
    const open = () => go(page);
    g.addEventListener("click", open); g.addEventListener("keydown", (e) => { if (e.key === "Enter") open(); });
    reads.push(() => { const n = topNodes(kind)[0], s = n && pick(n, ...roles), v = s ? value(s.id) : null; num.textContent = !roles.length ? "" : v === null || v === undefined ? t("Value_NotAvailable") : `${Math.round(v)}°`; });
    svg.append(g);
  };
  svg.append(S("rect", { x: 8, y: 8, width: 404, height: 284, rx: 18, class: "pc-case" }), S("path", { d: "M36 36H300V222H36z", class: "pc-board" }),
    S("path", { d: "M160 92H214V70H250M160 118H196V196H252M96 140V176H62M128 140V204", class: "pc-trace" }),
    S("path", { d: "M160 92H214V70H250M160 118H196V196H252M96 140V176H62M128 140V204", class: "pc-pulse" }));
  part("p-cpu", "cpu", "Cpu", ["CpuPackageTemp", "CpuTctlTdie"], "CPU", [S("rect", { x: 66, y: 46, width: 94, height: 112, rx: 8 }), fan(113, 120, 28, "p-cpu")], [113, 64]);
  part("p-ram", "ram", "Memory", [], "RAM", [0, 1, 2, 3].map((i) => S("rect", { x: 222 + i * 16, y: 56, width: 9, height: 102, rx: 3 })), [252, 176]);
  part("p-gpu", "gpu", "Gpu", ["GpuCoreTemp"], "GPU", [S("rect", { x: 52, y: 176, width: 214, height: 46, rx: 8 }), fan(82, 199, 18, "p-gpu"), fan(126, 199, 18, "p-gpu"), fan(170, 199, 18, "p-gpu")], [232, 196]);
  part("p-storage", "storage", "Storage", ["StorageTemp"], "SSD", [S("rect", { x: 52, y: 236, width: 130, height: 42, rx: 6 })], [117, 253]);
  svg.append(fan(356, 66, 34, "p-board"), fan(356, 150, 34, "p-board"), fan(356, 234, 34, "p-board"));
  const tick = () => { if (!svg.isConnected) return off(); for (const r of reads) r(); };
  const off = subscribe(tick);
  queueMicrotask(tick);
  return svg;
}

const PROBLEMS = [["fan", "سیستم داغ یا پرصداست", "fans"], ["gamepad", "بازی لگ دارد", "play", "gameboost"], ["net", "اینترنت قطع یا کند است", "tools", "netfix"],
  ["alert", "صفحهٔ آبی یا خاموشی ناگهانی", "tools", "crashes"], ["stopwatch", "ویندوز دیر بالا می‌آید", "autorun"], ["drive", "سیستم دست‌دوم خریده‌ام", "storage", "driveage"]];
const open = (page, box) => { go(page); if (box) mark(box); };

function home(page) {
  if (page.querySelector(".home-hero") || !page.querySelector(".status-card")) return;
  const hero = h("section", { class: "home-hero" }, h("div", { class: "hh-art" }, machine()),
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
  const BOXES = [["tests", "exit", "Exit_Title"], ["storage", "driveage", "DriveAge_Title"], ["storage", "bitlocker", "BitLocker_Title"], ["play", "gameboost", "GameBoost_Title"],
    ...["dns:Dns_Title", "netfix:NetFix_Title", "crashes:Bsod_Title", "repair:Tools_Repair", "cleanup:Tools_Windows", "hibernate:Tools_Hib_Title", "vm:Tools_Vm_Title", "hosts:Tools_Hosts_Title", "search:Files_Search_Title", "space:Files_Space_Title", "locks:Files_Lock_Title", "images:Files_Img_Title", "rename:Files_Ren_Title", "color:Files_Color_Title", "mixer:Files_Mixer_Title", "wheel:Files_Wheel_Title", "convert:Files_Convert_Title"].map((x) => ["tools", ...x.split(":")])];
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
  document.addEventListener("focusin", (e) => { if (e.target.closest(".index-search") && !box.open) { e.target.blur(); show(); } });
}

// ——— The pointer's light on cards, and cards rising in. ———
const CARDS = ".panel, .tile, .plane, .hy-card, .apps-card, .fan-card, .tool-tile, .set-group, .auto-card, .ov-card, .home-hero";
function dress() {
  duotone(document);
  for (const a of document.querySelectorAll(".index .tabs a:not([title])")) a.title = a.textContent.trim();
  const page = stage.querySelector(".page"); if (!page) return;
  home(page);
  let i = 0;
  for (const el of page.querySelectorAll(CARDS)) if (!el.dataset.fx) { el.dataset.fx = ""; el.style.setProperty("--d", `${Math.min(i++, 8) * 55}ms`); el.classList.add("rise"); }
}
let queued = false;
new MutationObserver(() => { if (queued) return; queued = true; queueMicrotask(() => { queued = false; dress(); }); }).observe(document.getElementById("app"), { childList: true, subtree: true });
document.addEventListener("pointermove", (e) => {
  const c = e.target.closest?.(CARDS); if (!c) return;
  const r = c.getBoundingClientRect(); c.style.setProperty("--mx", `${e.clientX - r.left}px`); c.style.setProperty("--my", `${e.clientY - r.top}px`);
}, { passive: true });
document.body.append(h("div", { class: "backdrop", "aria-hidden": "true" }, ...Array.from({ length: 7 }, (_, i) => h("i", { style: { "--i": i } }))));
palette();
dress();
