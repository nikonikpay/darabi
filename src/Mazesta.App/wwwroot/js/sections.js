// The inner pages' layout: a page with many boxes gets a list (or tabs) of its sections, and one section is on screen at a time. Nothing is moved or
// removed, so a page keeps its own boxes, state and marks; this only says which of them show. It also gives a page its one entrance.
import { h, icon } from "./ui.js";
import { t } from "./i18n.js";

const LIST = ["autorun", "wake", "drivers", "shield", "checks", "play", "wallpaper", "appupdate"], PARTS = ["cpu", "gpu", "ram", "storage", "network"];
const CARDS = ".panel, .plane, .mz-stage, .hy-card, .apps-card, .set-group, .auto-card, .ov-card, .spec-card, .hh-list button, .hy-sheet, .hy-side";
const chosen = new Map();   // page id -> the section last looked at
const text = (el) => el?.textContent.trim() || "";

function sectionsOf(page, id) {
  const all = (sel) => [...page.querySelectorAll(`:scope > ${sel}`)], tabs = (items) => ({ kind: "tabs", items: items.filter((i) => i.els.length) });
  if (LIST.includes(id)) return { kind: "list", items: [...page.querySelectorAll(".panel")].filter((p) => !p.parentElement.closest(".panel") && !p.closest("[hidden]") && p.querySelector(".panel-title"))
    .map((p) => ({ els: [p], name: text(p.querySelector(".panel-title")), sub: text(p.querySelector(".panel-sub")), svg: p.querySelector(".panel-head .ico svg") })) };
  if (id === "tools") return { kind: "list", items: [...page.querySelectorAll(".tool-tile")].map((tile) => {
    const p = tile.__panel, sec = p.closest(".tools-sec");
    return { els: [p], name: text(tile), sub: text(p.querySelector(".panel-sub")), svg: tile.querySelector("svg"), group: text(sec.querySelector(".tools-sec-title")), groupSvg: sec.querySelector(".sec-ico svg"), hue: sec.style.getPropertyValue("--sec"),
      go: () => { [...page.querySelectorAll(".tl-chips .chip")].find((c) => c.__sec === sec)?.click(); tile.click(); } };
  }) };
  if (id === "system") {
    const cards = [...page.querySelectorAll(".masonry > .spec-card")];
    return { kind: "list", items: cards.length ? [{ els: cards, name: t("Sec_AllSpecs"), ic: "board" }, ...cards.map((c) => ({ els: [c], name: text(c.querySelector(".h3")), sub: text(c.querySelector("dd")), ic: "doc" }))] : [] };
  }
  if (PARTS.includes(id)) {
    const [spec, sensors] = all(".section:not([data-a])");
    return tabs([
      { name: t("Sec_Overview"), ic: "pulse", els: [...all(".part-plane"), ...all(".part-charts"), ...all(".panel:not([data-a])"), ...all("[data-a=lan]")] },
      { name: t("Web_Spec"), ic: "doc", els: spec ? [spec] : [] }, { name: t("Sec_Sensors"), ic: "chart", els: sensors ? [sensors] : [] },
      { name: t("Sec_Tools"), ic: "wrench", els: [...all("[data-a=driveage]"), ...all("[data-a=bitlocker]"), ...all("[data-a=cable]"), ...all(".bl-panel:not([data-a])")] }]);
  }
  if (id === "tweaks") return tabs([...page.querySelectorAll(":scope > .tw-grid > .tw-col")].map((col, i) => ({ name: text(col.querySelector(".panel-title, h2, h3")), ic: i ? "doc" : "wrench", els: [col] })));
  if (id === "ai") return tabs([{ name: t("Sec_AiChat"), ic: "pulse", els: [...all(".ai-top"), ...all(".ai-models")] }, { name: t("Sec_AiGen"), ic: "chart", els: [...all(".ai-gen-head"), ...all(".ai-gen")] }]);
  if (id === "monitoring") return tabs([{ name: t("Sec_Charts"), ic: "chart", els: [...all(".toolbar"), ...all(".split")] }, { name: t("Sec_Run"), ic: "pulse", els: all(".run-panel") }]);
  if (id === "fans") {
    const cards = [...page.querySelectorAll(".fan-cards > .fan-card")];
    return { kind: "list", items: cards.length > 1 ? [{ els: [...all(".panel"), ...all(".btn-row"), ...cards], name: t("Sec_FansAll"), sub: t("Sec_FansAll_Sub"), ic: "fan" },
      ...cards.map((c) => ({ els: [c], name: text(c.querySelector(".panel-title")), sub: text(c.querySelector(".panel-sub")) || t("Sec_Fan_Sub"), svg: c.querySelector(".panel-head .ico svg") }))] : [] };
  }
  return null;
}

// Blocks arrive once, the first eight a beat apart; the rest are below the fold and just stand there.
function enter(blocks) { blocks.slice(0, 8).forEach((el, i) => { el.style.setProperty("--d", `${i * 35}ms`); el.classList.add("rise"); }); }

export function dress(page, id) {
  let s = null, key = "", raf = 0;
  const until = performance.now() + 1500, risen = new WeakSet();
  const show = (i, asked) => {
    const it = s.items[i]; chosen.set(id, i);
    if (it.go && (asked || it.els[0].classList.contains("tl-off") || it.els[0].closest(".tl-off"))) it.go();
    const on = new Set(it.els);   // a box may belong to more than one section (all the fans, and its own)
    for (const x of s.items) for (const el of x.els) el.classList.toggle("mz-off", !on.has(el));
    for (const b of page.querySelectorAll(":scope > .mz-nav button")) b.setAttribute("aria-current", String(+b.dataset.i === i));
    if (asked) enter(it.els);   // a box that was not on screen plays its entrance by coming back
  };
  const layout = () => {
    s = sectionsOf(page, id); if (!s || s.items.length < 2) return;
    const now = s.items.map((i) => i.name).join("|");
    if (now !== key) {
      key = now; page.querySelector(":scope > .mz-nav")?.remove();
      const nav = h("nav", { class: `mz-nav mz-${s.kind}`, "aria-label": t("Sec_Nav") }); let group = null;
      s.items.forEach((it, i) => {
        // A group's heading carries its icon and colour, or it reads as the end of the line above it.
        if (it.group && it.group !== group) nav.append(h("h3", { style: { "--sec": it.hue || "var(--yellow)" } }, it.groupSvg ? h("span", { class: "mz-gico" }, it.groupSvg.cloneNode(true)) : null, group = it.group));
        nav.append(h("button", { type: "button", "data-i": i, onclick: () => show(i, true) }, h("span", { class: "hh-ico" }, it.svg ? it.svg.cloneNode(true) : icon(it.ic || "doc")),
          h("span", { class: "mz-name" }, it.name, s.kind === "list" && it.sub ? h("small", {}, it.sub) : null)));
      });
      page.classList.add("mz-page", `mz-has-${s.kind}`);
      const head = page.querySelector(":scope > .ribbon") || page.querySelector(":scope > .page-head");
      head ? head.after(nav) : page.prepend(nav);
    }
    show(Math.min(chosen.get(id) ?? 0, s.items.length - 1));
  };
  const run = () => {
    layout();
    if (performance.now() > until) { if (!s) watch.disconnect(); return; }   // a page with no sections has nothing more to follow
    const fresh = [...page.querySelectorAll(CARDS)].filter((el) => !risen.has(el) && !el.parentElement.closest(CARDS) && !el.closest(".mz-off, .tl-off, [hidden]"));
    for (const el of fresh) risen.add(el);
    enter(fresh);
  };
  const watch = new MutationObserver(() => { raf ||= requestAnimationFrame(() => { raf = 0; run(); }); });
  // The search, the help and the assistant mark a box: the smallest section holding it comes on screen first.
  const reveal = (e) => {
    const found = s?.items.map((it, i) => [it.els.length, i, it.els.some((el) => el.contains(e.target))]).filter((x) => x[2]).sort((a, b) => a[0] - b[0])[0];
    if (found) show(found[1], true);
  };
  page.addEventListener("reveal", reveal);
  run();
  watch.observe(page, { childList: true, subtree: true, attributes: true, attributeFilter: ["hidden"] });
  return () => { watch.disconnect(); cancelAnimationFrame(raf); };
}
