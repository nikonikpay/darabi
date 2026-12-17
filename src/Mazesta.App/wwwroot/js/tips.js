// A long explanation (a page's lede, a box's note) folds into a round "?" beside its title; the text opens on a click, so the page reads as controls, not paragraphs.
// The text stays in the page (hidden), so a page that rewrites it still owns it; the popup reads it when it opens.
import { t } from "./i18n.js";
import { h } from "./ui.js";

const SEL = ".page-lede, p.note, p.caption:not(.spec-note)", LONG = 100;
const keep = (el) => el.matches("[role=alert], [role=status], [aria-live], .err, .error, .warn, .bad, .fail") || el.closest("dialog, .sheet, .help, .banner") || el.querySelector("a, button, input, select, textarea");
let pop = null;

function close() { pop?.remove(); pop = null; document.querySelector(".tip[aria-expanded=true]")?.setAttribute("aria-expanded", "false"); }

function open(btn, el) {
  const was = btn.getAttribute("aria-expanded") === "true"; close(); if (was) return;
  btn.setAttribute("aria-expanded", "true");
  pop = h("div", { class: "tip-pop", role: "note" }); pop.append(...[...el.childNodes].map((n) => n.cloneNode(true)));
  document.body.append(pop);
  const r = btn.getBoundingClientRect(), w = pop.offsetWidth, ht = pop.offsetHeight;
  const left = Math.min(Math.max(8, r.left + r.width / 2 - w / 2), innerWidth - w - 8), below = r.bottom + 8;
  pop.style.left = `${left}px`; pop.style.top = `${below + ht > innerHeight - 8 ? Math.max(8, r.top - ht - 8) : below}px`;
}

function fold(el) {
  const prev = el.previousElementSibling, head = prev?.matches("h1, h2, h3, .page-title, .panel-head, .panel-title") ? prev : null;
  const btn = h("button", { class: "tip", type: "button", title: t("Tip_Label"), "aria-label": t("Tip_Label"), "aria-expanded": "false", onclick: (e) => { e.stopPropagation(); open(btn, el); } }, "?");
  el.classList.add("tip-src"); el.dataset.tip = "";
  if (head) (head.querySelector(".panel-title, h1, h2, h3, .page-title") || head).append(btn); else el.before(btn);
}

export function startTips(stage) {
  const scan = () => { if (location.hash === "#/help") return; for (const el of stage.querySelectorAll(SEL)) if (!("tip" in el.dataset) && el.textContent.trim().length > LONG && !keep(el)) fold(el); };
  let q = 0;
  new MutationObserver(() => { cancelAnimationFrame(q); q = requestAnimationFrame(scan); }).observe(stage, { childList: true, subtree: true, characterData: true });
  document.addEventListener("click", (e) => { if (pop && !pop.contains(e.target)) close(); });
  document.addEventListener("keydown", (e) => { if (e.key === "Escape") close(); });
  addEventListener("hashchange", close);
  scan();
}
