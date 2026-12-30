// The Hybrid layout of the Tests and Benchmarks pages: part cards on top (which also filter the list), a compact list of every test or
// benchmark in the middle, a summary and the run queue beside it, and the run bar under it all. This file only builds the frame and its small
// parts; each page keeps its own rows, its own state and its own calls to the host.
import { t, fa } from "./i18n.js";
import { h, icon } from "./ui.js";
import { part } from "./parts.js";
import { hw } from "./store.js";
import { model3d } from "./model3d.js";

// The cards' pictures: drawn with the part's hue (currentColor), one per kind of part. (CPU, graphics card and memory are the design's own; the
// drive and the network are drawn in the same hand.)
const rotor = (x) => `<g transform="translate(${x} 49)"><circle r="23" fill="#121d23"/>${Array.from({ length: 9 }, (_, j) => `<path transform="rotate(${j * 40})" d="M0 -5Q-10 -11 -4 -21Q2 -21 6 -18L3 -5Z" fill="currentColor" fill-opacity=".54" stroke-width=".6"/>`).join("")}<circle r="6" fill="#34444e"/></g>`;
const DRAW = {
  Cpu: `<g transform="translate(78 54) scale(1 .69) rotate(-35)"><rect x="-47" y="-38" width="94" height="94" rx="8" fill="#0e1e2b"/><rect x="-47" y="-47" width="94" height="94" rx="8" fill="#243b4c"/><rect x="-35" y="-35" width="70" height="70" rx="6" fill="currentColor" fill-opacity=".17"/><rect x="-23" y="-23" width="46" height="46" rx="4" fill="#122636"/>${Array.from({ length: 4 }, (_, j) => `<g transform="rotate(${90 * j})">${Array.from({ length: 11 }, (_, n) => `<path d="M${-35 + n * 7} -43v6"/>`).join("")}</g>`).join("")}<text text-anchor="middle" x="0" y="5" fill="currentColor" stroke="none" font-family="Archivo, sans-serif" font-size="16">CPU</text></g>`,
  Gpu: `<g transform="translate(2 21) skewY(-12)"><path d="M14 16h119l11 9v57H14Z" fill="#131b1c"/><path d="M8 16h122l9 9v52H8Z" fill="#413c27"/><path d="M2 9h6v80m17-12v7h60v-7m8 0v7h16v-7M38 20h78" fill="none"/>${rotor(43)}${rotor(104)}</g>`,
  Memory: [0, 1].map((j) => `<g transform="translate(${9 + j * 9} ${44 + j * 23}) skewY(-14)"><path d="M0 0h119v36H0Z" fill="#153f3d"/><path d="M4 36v5h57v-5m6 0v5h48v-5M8 5h64" fill="none"/>${Array.from({ length: 7 }, (_, n) => `<rect x="${6 + n * 16}" y="10" width="12" height="19" rx="1" fill="#102728" stroke-width=".7"/>`).join("")}</g>`).join(""),
  Storage: `<g transform="translate(12 30) skewY(-10)"><path d="M10 6h124l6 8v40H10Z" fill="#1a1c2b"/><path d="M4 0h124l6 8v40H4Z" fill="#2c2a40"/><rect x="14" y="10" width="34" height="28" rx="3" fill="currentColor" fill-opacity=".2"/><rect x="56" y="10" width="26" height="28" rx="3" fill="#161826"/><rect x="88" y="10" width="26" height="28" rx="3" fill="#161826"/><path d="M118 8v32M18 44h20" fill="none"/></g>`,
  Network: `<g transform="translate(77 66)" fill="none"><path d="M-52 -14q52 -50 104 0M-36 2q36 -36 72 0M-20 18q20 -20 40 0" stroke-width="2.2"/><circle cx="0" cy="32" r="5" fill="currentColor" stroke="none"/><path d="M-70 40h140" stroke-opacity=".4"/></g>`,
};
// Each part is a 3D model (model3d.js) that turns when dragged; a kind without one keeps its drawn picture.
const MODEL = { Cpu: "cpu", Gpu: "gpu", Memory: "ram", Storage: "drive", Network: "modem" };
// the shape only (picked from the processor's own name); no socket is written on the part
export const socketOf = (n) => /threadripper|epyc|xeon/i.test(n) ? "TR" : /core\s*ultra|ultra\s*\d/i.test(n) ? "Ultra" : /intel|core\s*i|pentium|celeron/i.test(n) ? "Intel" : /ryzen\s*(?:[3579]\s*)?[789]\d{3}/i.test(n) ? "AM5" : "AM4";
export const drawing = (kind) => {
  const d = h("div", { class: "hy-art", "aria-hidden": "true" });
  if (MODEL[kind]) { const who = nameOf(kind)?.name || ""; d.classList.add("hy-3d"); model3d(d, MODEL[kind], { name: who, ram: who, socket: socketOf(who) }); return d; }
  d.innerHTML = `<svg viewBox="0 0 154 110" stroke="currentColor" stroke-width="1.5" stroke-linejoin="round">${DRAW[kind] || ""}</svg>`; return d; };

// What this machine calls the part: its first device's name, and how many more there are (two graphics cards, three drives).
export function nameOf(kind) {
  const ns = hw.nodes.filter((n) => n.kind === kind && !n.parent);
  return ns.length ? { name: ns[0].name, more: ns.length - 1 } : null;
}

// The part cards. `count(kind)` gives the line under the name; clicking one filters the list to that part (and again clears it).
export function deck(kinds, count, onPick) {
  const el = h("div", { class: "hy-deck" }), cards = new Map();
  for (const kind of kinds) {
    const p = part(kind), who = nameOf(kind);
    const line = h("span", { class: "hy-count" });
    const card = h("button", { type: "button", class: `hy-card ${p.cls}`, "aria-pressed": "false", onclick: () => onPick(kind) },
      drawing(kind),
      h("div", { class: "hy-card-text" }, h("small", {}, t(p.key)), h("h3", { class: "lat", dir: "auto" }, who ? who.name : t("Value_NotAvailable"), who?.more > 0 ? h("span", { class: "hy-more" }, ` +${fa(who.more)}`) : null), line));
    cards.set(kind, { card, line }); el.append(card);
  }
  return { el, set(kind, text) { cards.get(kind)?.line.replaceChildren(text); }, pick(active) { for (const [k, c] of cards) c.card.setAttribute("aria-pressed", String(k === active)); } };
}

// The part chips and the search box above the list. Returns the bar and the current choice; `onChange` runs on every change.
export function filters(kinds, onChange) {
  const state = { kind: "", query: "" };
  const btn = (kind, label) => h("button", { type: "button", class: "hy-chip", "aria-pressed": String(state.kind === kind), "data-kind": kind, onclick: () => { state.kind = kind; paint(); onChange(state); } }, label);
  const chips = [btn("", t("Hy_All")), ...kinds.map((k) => btn(k, t(part(k).key)))];
  const input = h("input", { type: "search", class: "hy-search-in", placeholder: t("Hy_Search"), "aria-label": t("Hy_Search"), oninput: (e) => { state.query = e.target.value.trim().toLowerCase(); onChange(state); } });
  const paint = () => chips.forEach((c) => c.setAttribute("aria-pressed", String(c.dataset.kind === state.kind)));
  const el = h("div", { class: "hy-filters" }, ...chips, h("label", { class: "hy-search" }, icon("search"), input));
  return { el, state, set(kind) { state.kind = kind; paint(); } };
}

// The frame: title row, cards, then the list beside the summary, and the run bar. A page fills `slots`.
export function frame({ title, tools }) {
  const slots = {
    title: h("div", { class: "hy-title" }, h("h1", { class: "page-title" }, title), h("small", { class: "hy-total" })),
    tools: h("div", { class: "hy-tools" }, tools),
    deck: null, filters: null,
    list: h("div", { class: "hy-list" }),
    foot: h("div", { class: "hy-foot" }),
    side: h("aside", { class: "hy-side" }),
  };
  const sheet = h("section", { class: "hy-sheet" }, h("div", { class: "hy-filters-host" }), slots.list, slots.foot);
  const el = h("div", { class: "hy" }, h("div", { class: "hy-top" }, slots.title, slots.tools), h("div", { class: "hy-deck-host" }), h("div", { class: "hy-work" }, sheet, slots.side));
  slots.setDeck = (d) => el.querySelector(".hy-deck-host").replaceChildren(d.el);
  slots.setFilters = (f) => sheet.querySelector(".hy-filters-host").replaceChildren(f.el);
  return { el, slots };
}

// A group's rows are shown when the chosen part (if any) is theirs and the search words are in the row's name; a group with nothing shown is hidden.
export function applyFilter(list, { kind, query }) {
  for (const g of list.querySelectorAll(":scope > .group")) {
    let any = false;
    for (const r of g.querySelectorAll(".q-row")) { const on = !query || (r.querySelector(".name")?.textContent || "").toLowerCase().includes(query); r.hidden = !on; any ||= on; }
    g.hidden = (!!kind && g.dataset.kind !== kind) || !any;
  }
}

// A row is opened (its options, results and details shown) by a click anywhere on it that is not a control, or by its gear.
export function openable(row, gear) {
  const flip = () => { row.classList.toggle("open"); gear?.setAttribute("aria-expanded", String(row.classList.contains("open"))); };
  row.addEventListener("click", (e) => { if (!e.target.closest("button,input,select,textarea,label,a,summary,details,.dur-choice")) flip(); });
  gear?.addEventListener("click", (e) => { e.stopPropagation(); flip(); });
  return flip;
}

// A row's settings and results in a dialog, as the design has them (a click on the row, no folding "Advanced"): the nodes move in while it is open and
// are handed back to `back()` when it closes, so everything the page keeps bound to them goes on working.
export function popup(title, nodes, back) {
  const d = h("dialog", { class: "sheet hy-pop" },
    h("header", { class: "sheet-head" }, h("div", { class: "ttl" }, h("h2", { class: "panel-title" }, title)),
      h("button", { class: "icon-btn", type: "button", "aria-label": t("Web_Peers_Close"), title: t("Web_Peers_Close"), onclick: () => d.close() }, icon("x"))),
    h("div", { class: "sheet-body q-row hy-poprow" }, nodes.filter(Boolean)),
    h("footer", { class: "hy-pop-foot" }, h("button", { class: "btn primary", type: "button", onclick: () => d.close() }, t("Hy_Done"))));
  d.addEventListener("close", () => { back(); d.remove(); });
  document.body.append(d); d.showModal();
  return d;
}

// The queue in the side panel: one line per ticked row (its part's mark, its name, its length, and a button that unticks it).
// While something runs the summary's ring is that run's progress (its percent in the middle, filled in the part's hue); nothing else shows it.
// With `left` (seconds still to run) the ring is the time left and runs down; its middle says it as m:ss.
// Whole seconds first, then split: rounding only the seconds showed 59:60.
export const minSec = (seconds) => { const s = Math.ceil(seconds - 0.001); return `${Math.floor(s / 60)}:${String(s % 60).padStart(2, "0")}`; };
export function progressGauge(kind, percent, left = null) {
  const p = Math.max(0, Math.min(100, Math.round(percent || 0))), fill = left === null ? p : 100 - p;
  const mid = left === null ? `${fa(p)}%` : fa(minSec(left));
  return h("div", { class: "hy-gauge", role: "progressbar", "aria-valuenow": String(p), style: { background: `conic-gradient(var(${part(kind).hue}) ${fill}%, #434c50 ${fill}%)` } }, h("b", { class: "num" }, mid), h("small", {}, t(left === null ? "Hy_Progress" : "Hy_Left")));
}
export function queueLine({ kind, name, length, state, remove }) {
  const p = part(kind);
  return h("div", { class: `hy-q ${p.cls}` }, h("span", { class: "hy-pict" }, icon(p.icon)), h("span", { class: "hy-q-name" }, name), length ? h("span", { class: "num hy-q-len" }, length) : null,
    state ? h("span", { class: `pill ${state.cls}` }, state.cls === "pass" ? icon("check") : null, state.text) : remove ? h("button", { type: "button", class: "icon-btn", title: t("Hy_Remove"), "aria-label": t("Hy_Remove"), onclick: remove }, icon("x")) : null);
}

// A run page says where the person is: choose, run, read the result. A cancelled run has no result.
export function stepBar() {
  let was = false, ran = false, stopped = false;
  const el = h("ol", { class: "mz-steps" }, [t("Step_Choose"), t("Step_Run"), t("Step_Result")].map((x) => h("li", {}, x)));
  return { el, stop() { stopped = true; }, update(running) {
    if (running && !was) { ran = true; stopped = false; }
    was = running; const at = running ? 1 : ran && !stopped ? 2 : 0;
    [...el.children].forEach((li, i) => li.setAttribute("aria-current", i === at ? "step" : "false"));
  } };
}
