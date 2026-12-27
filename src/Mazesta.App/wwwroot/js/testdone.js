// When a test session ends, one window says how it went, part by part (processor, memory, graphics card, drives): a plain verdict, the figures
// behind it (tests passed, the hottest reading, the load reached) and what the diagnosis found, folded. The words are the page's; the host
// judges (CheckupService) and sends the result once. The report's summary is one button away.
import { call, on } from "./bridge.js";
import { t, fa } from "./i18n.js";
import { h, icon } from "./ui.js";
import { part } from "./parts.js";
import { lengthText } from "./duration.js";
import { findingCard, bySeverity } from "./pages/checkup.js";

const LEVEL = { Good: "pass", Attention: "warn", Problem: "fail" };
let dialog = null;

export function start() { on("testdone", (s) => whenFree(() => show(s))); }

// A failure window (failures.js) goes first: this one opens when it is closed.
function whenFree(go) {
  const fail = document.querySelector("dialog.fail-dialog[open]");
  if (fail) fail.addEventListener("close", go, { once: true }); else go();
}

function card(p) {
  const pt = part(p.part), lvl = LEVEL[p.level] || "warn";
  const figs = [
    p.total ? [t("Done_Tests"), `${fa(p.passed)} / ${fa(p.total)}`] : null,   // none: a part shown for its heat alone
    // Every temperature the session reached on the part (core and hot spot, VRAM, the hottest core, the drive); the one figure when the host sent none.
    ...(p.temps?.length ? p.temps.map((x) => [t(x.key), `${fa(Math.round(x.value))} °C`]) : [p.tempMax != null ? [t("Done_TempMax"), `${fa(Math.round(p.tempMax))} °C`] : null]),
    p.load != null ? [t("Done_Load"), `${fa(Math.round(p.load))}%`] : null,
    p.fps != null ? [t("Done_Fps"), `${fa(Math.round(p.fps))} FPS`] : null,
    p.errors > 0 ? [t("Done_Errors"), fa(p.errors)] : null,
  ].filter(Boolean);
  const notGood = p.findings.filter((f) => f.level === "Problem" || f.level === "Attention");
  const good = p.findings.filter((f) => f.level === "Good");
  const broke = p.tests.filter((x) => x.outcome === "Failed" || x.outcome === "Error");
  return h("section", { class: `done-part ${pt.cls} ${lvl}` },
    h("header", { class: "done-head" }, h("span", { class: "ico" }, icon(pt.icon)),
      h("div", { class: "grow" }, h("h3", {}, t(pt.key)), p.name ? h("small", { class: "lat" }, p.name) : null),
      h("span", { class: `pill ${p.partial ? "pass" : lvl}` }, t(p.partial ? "Done_Level_Partial" : `Done_Level_${p.level}`))),
    // A part that is only short of time says it once, in the lines naming each test; the general sentence would repeat it.
    p.timeNotes?.length && !p.open ? null : h("p", { class: "done-say" }, t(p.say)),
    p.timeNotes?.length ? h("ul", { class: "done-list" }, p.timeNotes.map((x) => h("li", {}, icon("alert"), h("span", {}, `${x.name}: ${x.ok}`, x.advice ? h("span", { class: "warn-text" }, x.advice) : null)))) : null,
    p.timeNotes?.some((x) => x.coverage) ? h("details", { class: "done-more" }, h("summary", {}, t("Done_Details")), p.timeNotes.filter((x) => x.coverage).map((x) => h("p", { class: "done-say" }, `${x.name}: ${x.coverage}`))) : null,
    h("div", { class: "done-figs" }, figs.map(([n, v]) => h("div", {}, h("b", { class: "num" }, v), h("span", {}, n)))),
    // What needs a look, in words; what was checked and found right, as short ticks.
    notGood.length ? h("ul", { class: "done-list" }, bySeverity(notGood).map((f) => h("li", { class: LEVEL[f.level] }, icon("alert"), h("span", {}, f.title)))) : null,
    good.length ? h("ul", { class: "done-list ok" }, good.map((f) => h("li", { class: "pass" }, icon("check"), h("span", {}, f.title)))) : null,
    // A test that crashed is listed too, but not in the colour of a fault: nothing is known about the part from it.
    broke.length ? h("ul", { class: "done-list" }, broke.map((x) => h("li", { class: x.outcome === "Failed" ? "fail" : "warn" }, icon(x.outcome === "Failed" ? "x" : "alert"), h("span", {}, `${x.name}: ${x.outcomeText}`)))) : null,
    p.findings.length ? h("details", { class: "done-more" }, h("summary", {}, t("Done_Details")), bySeverity(p.findings).map(findingCard)) : null);
}

export function show(s) {
  dialog?.remove();
  const close = () => { dialog?.close(); dialog?.remove(); dialog = null; };
  // The summary of the report this session was saved as. The host knows which one that is; it is written some seconds after the run ends.
  // Said inside the window: a toast would sit behind a modal dialog.
  const note = h("p", { class: "msg fail", role: "status", hidden: true });
  const summary = h("button", { class: "btn", type: "button", onclick: async () => {
    summary.disabled = true; note.hidden = true;
    try {
      if (!await call("reports.sessionSummary")) { note.textContent = t("Done_NoReport"); note.hidden = false; return; }
      close(); location.hash = "#/reports";
    } catch (x) { note.textContent = String(x.message || x); note.hidden = false; } finally { summary.disabled = false; }
  } }, icon("doc"), t("Done_Summary"));
  const lvl = s.onlyPartial ? "pass" : LEVEL[s.level] || "warn";
  // A session the temperature guard stopped: which reading, how hot, in which test.
  const tr = s.trip, trip = tr ? h("div", { class: "done-trip", role: "alert" }, icon("alert"),
    h("span", {}, t(tr.sustained ? "Done_Thermal_Held" : "Done_Thermal_Over", t(tr.sensor), fa(tr.value), fa(tr.limit), fa(tr.minutes), tr.tests.length ? tr.tests.join(" + ") : "-"))) : null;
  // The design's first view: a banner (passed of all, in words), then one line per test with its verdict and how long it ran; the part-by-part account is folded below.
  const all = s.parts.flatMap((p) => p.tests.map((x) => ({ ...x, part: p.part })));
  const passed = all.filter((x) => x.outcome === "Passed").length, errors = s.parts.reduce((a, p) => a + (p.errors || 0), 0);
  const good = lvl === "pass" && !s.trip;
  const banner = h("div", { class: `done-banner ${lvl}` },
    h("div", { class: "done-ring", style: { "--p": all.length ? passed / all.length * 100 : 0 } }, h("b", { class: "num" }, `${fa(passed)}/${fa(all.length)}`)),
    h("div", {}, h("h3", {}, t(good ? "Done_AllPassed" : s.onlyPartial ? "Done_Overall_Partial" : `Done_Overall_${s.level}`)), good && !errors ? h("p", {}, t("Done_NoErrors")) : null));
  const OUT = { Passed: "pass", Failed: "fail" };
  const rows = h("div", { class: "done-tests" }, all.map((x) => h("div", { class: `done-test ${part(x.part).cls}` },
    h("span", { class: "hy-pict" }, icon(part(x.part).icon)), h("span", { class: "grow" }, x.name),
    h("span", { class: `done-out ${OUT[x.outcome] || "warn"}` }, x.outcomeText), x.seconds ? h("span", { class: "num done-len" }, lengthText(String(x.seconds))) : null)));
  dialog = h("dialog", { class: "upd-dialog done-dialog", "aria-labelledby": "done-title" },
    h("div", { class: "upd-box" },
      h("header", { class: "upd-head" }, h("h2", { class: "upd-title grow", id: "done-title" }, t("Done_SummaryTitle")),
        h("button", { class: "icon-btn", type: "button", title: t("Done_Close"), "aria-label": t("Done_Close"), onclick: close }, icon("x"))),
      h("div", { class: "done-body" }, banner, trip, rows,
        h("details", { class: "done-more done-all" }, h("summary", {}, t("Done_Details")), s.parts.map(card))),
      note,
      h("div", { class: "btn-row" }, h("button", { class: "btn primary", type: "button", autofocus: "", onclick: () => { close(); location.hash = "#/tests"; } }, icon("flask"), t("Done_BackToTests")), summary,
        h("button", { class: "btn", type: "button", onclick: () => { close(); location.hash = "#/checkup"; } }, icon("pulse"), t("Nav_Checkup")))));
  dialog.addEventListener("close", () => { dialog?.remove(); dialog = null; });
  document.body.append(dialog); dialog.showModal();
}
