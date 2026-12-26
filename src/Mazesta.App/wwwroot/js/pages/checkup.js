// The diagnosis: whether this machine works as it should, said in words so nobody has to compare numbers themselves. It is made from the Tests
// page's own tests - a short sample of each part, run from here - each with how it ended and what the sensors said meanwhile, and from the
// setup (memory, power plan, drive links and health) as it is now. A benchmark run of this session is judged too, further down. The host does
// the judging; this page only shows it, the findings that need action first.
import { call, on } from "../bridge.js";
import { t, fa } from "../i18n.js";
import { h, icon } from "../ui.js";
import { supportNote } from "../support.js";
import { go } from "../app.js";

const PILL = { Good: "pass", Note: "none", Attention: "warn", Problem: "fail" };
const RANK = { Problem: 0, Attention: 1, Note: 2, Good: 3 };
export const bySeverity = (list) => [...list].sort((a, b) => RANK[a.level] - RANK[b.level]);

// One finding: its level as a stamp, its title, what it means and what to do, the line its measurements point to, and the numbers themselves.
// bare: without its head (the priority list's folding row already shows it).
export function findingCard(f, bare = false) {
  return h("div", { class: `finding lv-${f.level}` },
    bare === true ? null : h("div", { class: "finding-head" }, h("span", { class: `pill ${PILL[f.level] || "none"}` }, f.levelName), h("b", {}, f.title), f.subject ? h("span", { class: "caption lat" }, f.subject) : null),
    h("p", { class: "finding-text" }, f.text),
    f.hint ? h("p", { class: "finding-hint" }, f.hint) : null,
    f.level === "Problem" ? supportNote() : null,
    f.measures.length ? h("dl", { class: "finding-m" }, f.measures.flatMap((m) => [h("dt", {}, m.name), h("dd", { class: "num" }, m.value)])) : null,
    f.source ? h("p", { class: "caption finding-src", title: f.source }, t("Check_Source", new URL(f.source).host)) : null);
}

const OUTCOME = { Passed: "pass", Failed: "fail", Cancelled: "none", Unsupported: "warn", Error: "warn", Inconclusive: "warn", Running: "run", NotRun: "none" };

export function mount(el) {
  const run = h("button", { class: "btn go", "data-a": "run", onclick: async () => { run.disabled = true; if (await call("checkup.run")) go("tests"); else run.disabled = false; } }, icon("play"), t("Checkup_Run"));
  const hint = h("span", { class: "caption" }, t("Checkup_RunHint"));
  const live = h("a", { class: "btn", href: "#/tests", hidden: true }, icon("flask"), t("Checkup_Watch"));
  const summary = h("div", { class: "checkup-sum" }), stats = h("div", { class: "ck-stats" });
  const priority = h("div", { class: "ck-acc" }), setup = h("div", { class: "findings" }, h("p", { class: "page-lede" }, t("Checkup_Loading")));
  const tests = h("div", { class: "findings checkup-runs" }), runs = h("div", { class: "findings checkup-runs" }), latest = h("div", { class: "ck-latest" });
  // The design's order: what needs attention first, then the tests' own account, the setup, the benchmarks.
  const TABS = [["Checkup_Tab_Priority", priority], ["Checkup_Tests", tests], ["Checkup_Setup", setup], ["Checkup_Runs", runs]];
  const tabBar = h("div", { class: "ck-tabs", role: "tablist" }, TABS.map(([key, pane], i) => h("button", { type: "button", role: "tab", "aria-selected": String(i === 0), onclick: () => pick(i) }, t(key))));
  const panes = TABS.map(([, pane], i) => { pane.hidden = i > 0; return pane; });
  function pick(i) { panes.forEach((p, j) => { p.hidden = j !== i; }); [...tabBar.children].forEach((b, j) => b.setAttribute("aria-selected", String(j === i))); }
  el.append(h("header", { class: "page-head ck-banner" }, h("div", {}, h("h1", { class: "page-title" }, t("Nav_Checkup")), summary, h("p", { class: "page-lede" }, t("Checkup_Lede"))),
    h("div", { class: "checkup-run" }, run, live, hint)),
    stats, tabBar,
    h("div", { class: "ck-work" }, h("section", { class: "ck-main" }, h("h2", { class: "h2" }, t("Checkup_Priority")), ...panes), h("aside", { class: "ck-side" }, h("h2", { class: "h2" }, t("Checkup_LastRuns")), latest)));

  let setupList = [], state = null;
  // Everything the diagnosis has said, most important first. A test that failed is a problem by itself, whatever the sensors said; one that did not
  // finish is something to look at, never a pass.
  function everything() {
    const own = (state?.tests || []).filter((r) => r.outcome !== "Passed").map((r) => ({ level: r.outcome === "Failed" ? "Problem" : "Attention", levelName: r.outcomeText, title: r.name, subject: r.at, text: r.note || r.lead || "", measures: [] }));
    return bySeverity([...own, ...setupList, ...(state?.tests || []).flatMap((r) => r.findings), ...(state?.runs || []).flatMap((r) => r.findings)]);
  }
  function paintSummary() {
    const all = everything(), failed = (state?.tests || []).filter((r) => r.outcome === "Failed").length;
    const problems = all.filter((f) => f.level === "Problem").length, looks = all.filter((f) => f.level === "Attention").length;
    const [cls, text] = problems ? ["fail", t("Checkup_Summary_Problem", fa(problems))] : looks ? ["warn", t("Checkup_Summary_Attention", fa(looks))] : ["pass", t("Checkup_Summary_Good")];
    summary.replaceChildren(all.length || state?.tests?.length ? h("span", { class: `pill ${cls}` }, text) : "");
    if (problems && looks) summary.append(h("span", { class: "pill warn" }, t("Checkup_Summary_Attention", fa(looks))));
    const tile = (key, n, c) => h("div", { class: `ck-stat ${c}` }, h("b", { class: "num" }, fa(n)), h("span", {}, t(key)));
    stats.replaceChildren(tile("Checkup_Stat_Run", state?.tests?.length || 0, ""), tile("Checkup_Stat_Failed", failed, failed ? "fail" : ""), tile("Checkup_Stat_Problems", problems, problems ? "fail" : ""), tile("Checkup_Stat_Review", looks, looks ? "warn" : ""));
    priority.replaceChildren(...(all.length ? all.map((f, i) => h("details", { class: `ck-item lv-${f.level}`, open: i === 0 && f.level !== "Good" },
      h("summary", {}, h("span", { class: `pill ${PILL[f.level] || "none"}` }, f.levelName), h("b", {}, f.title), f.subject ? h("span", { class: "caption lat" }, f.subject) : null, h("i", { class: "ck-plus", "aria-hidden": "true" })),
      findingCard(f, true))) : [h("p", { class: "rec-none" }, t("Checkup_Loading"))]));
  }
  function paint(s) {
    state = s; run.disabled = !!s.running; live.hidden = !s.own;
    hint.textContent = s.own ? t("Checkup_Running") : t("Checkup_RunHint", fa(s.minutes), (s.plan || []).join("، "));
    latest.replaceChildren(...(s.tests.length ? s.tests.map((r) => h("div", { class: "ck-last" }, h("span", { class: "grow" }, r.name, h("small", { class: "caption lat" }, r.at)), h("span", { class: `pill ${OUTCOME[r.outcome] || "none"}` }, r.outcomeText))) : [h("p", { class: "rec-none" }, t("Checkup_NoTests"))]),
      h("div", { class: "btn-row" }, h("a", { class: "btn", href: "#/monitoring" }, t("Nav_Monitoring")), h("a", { class: "btn", href: "#/reports" }, t("Nav_Reports"))));
    tests.replaceChildren(...(s.tests.length ? s.tests.map((r) => h("div", { class: "checkup-run-block" },
      h("div", { class: "col-head" }, h("span", { class: "h3" }, r.name), h("span", { class: `pill ${OUTCOME[r.outcome] || "none"}` }, r.outcomeText), h("span", { class: "caption lat" }, r.at)),
      r.lead ? h("p", { class: "done-say", dir: "auto" }, r.lead) : null,
      r.note ? h("p", { class: "done-say warn-text", dir: "auto" }, r.note) : null,
      r.coverage ? h("details", { class: "done-more" }, h("summary", {}, t("Done_Details")), h("p", { class: "done-say", dir: "auto" }, r.coverage)) : null,
      ...bySeverity(r.findings).map((f) => findingCard(f)))) : [h("p", { class: "rec-none" }, t("Checkup_NoTests"))]));
    runs.replaceChildren(...(s.runs.length ? s.runs.map((r) => h("div", { class: "checkup-run-block" },
      h("div", { class: "col-head" }, h("span", { class: "h3" }, r.name), h("span", { class: "caption lat" }, r.at)),
      ...(r.findings.length ? bySeverity(r.findings).map((f) => findingCard(f)) : [h("p", { class: "rec-none" }, t("Checkup_Nothing"))]))) : [h("p", { class: "rec-none" }, t("Checkup_Nothing"))]));
    paintSummary();
  }
  call("checkup.state").then(paint);
  call("checkup.setup").then((list) => { setupList = list || []; setup.replaceChildren(...bySeverity(setupList).map((f) => findingCard(f))); paintSummary(); })
    .catch(() => setup.replaceChildren());
  return on("checkup", paint);
}
