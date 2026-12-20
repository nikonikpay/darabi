// The test queue, in a folding panel per part (CPU, memory, storage, GPU …) so a long list stays readable: every test is a numbered step,
// ticked to run (one by one or a whole group), with its own length, repeat and options. The engine keeps running when the page is left; the
// page only mirrors it. A test that did not run is never shown as passed.
import { call, on } from "../bridge.js";
import { t, fa } from "../i18n.js";
import { h, icon } from "../ui.js";
import { partOfId, part } from "../parts.js";
import { groupPanel, byPart } from "../groups.js";
import { pageOfRun } from "../testrun.js";
import { durationField, lengthText } from "../duration.js";
import { frame, deck, filters, applyFilter, popup, queueLine, progressGauge } from "../hybrid.js";
import { findingCard, bySeverity } from "./checkup.js";
import { supportNote } from "../support.js";

export const OUTCOME = { Passed: "pass", Failed: "fail", Cancelled: "none", Unsupported: "warn", Error: "warn", Inconclusive: "warn", Running: "run", NotRun: "none" };

// Keeps a field's value unless the technician is typing in it.
export function setField(el, v) { if (el.type === "checkbox") { el.checked = v === "on"; return; } if (document.activeElement !== el && el.value !== (v ?? "")) el.value = v ?? ""; }

// "key=a|b": the option matters only while the option `key` of the same test is a or b.
export function applies(when, options) {
  if (!when) return true;
  const cut = when.indexOf("="), now = options.find((y) => y.key === when.slice(0, cut))?.value;
  return when.slice(cut + 1).split("|").includes(now);
}

export function mount(el) {
  // The Hybrid frame: part cards, the list with its filters, the summary and queue beside it (hybrid.js); the rows and every call to the host are the page's own.
  const hy = frame({ title: t("Nav_Tests"), tools: [] }), list = hy.slots.list;
  list.classList.add("groups");
  // Plain by default: a test is a line with its tick and, once run, whether it passed. Each part's "Advanced" button (at the end of its head, see
  // groupPanel) brings that part's test lengths, repeats and options forward, and the whole account of its results.
  const notice = h("div", { class: "banner", hidden: true });
  const blocked = h("div", { class: "banner", role: "status", hidden: true });
  // Ready-made selections: each picks its tests and their lengths; the note says what it covers and what it leaves out.
  const profiles = h("div", { class: "profiles", role: "group", "aria-label": t("Profile_Title") }), profileNote = h("p", { class: "caption profile-note", hidden: true });
  // The exit observation: for a machine that blue-screens as the program closes. Only ever on the user's own press, after a confirmation.
  const exitLast = h("p", { class: "caption", hidden: true }), exitHint = h("p", { class: "caption" });
  const exitGo = h("button", { class: "btn", type: "button", onclick: () => { if (confirm(t("Exit_Confirm"))) call("exit.start").then((r) => { if (r && r.say) { exitLast.hidden = false; exitLast.textContent = r.say; } }); } }, t("Exit_Start"));
  const exitBox = h("div", { class: "profile-bar", "data-a": "exit" }, h("span", { class: "caption" }, t("Exit_Title")), exitGo, exitHint, exitLast);
  call("exit.state").then((s) => {
    if (!s) return;
    exitHint.textContent = t("Exit_Hint", s.minutes);
    const l = s.last; if (!l) return;
    exitLast.hidden = false; exitLast.textContent = [l.at, l.status, l.code, l.closed, l.note].filter(Boolean).join(" — ");
  });
  // Start goes to the live monitor as soon as the queue is really running; a row with a bad field keeps the page here, where its error shows.
  let toMonitor = false;
  const start = h("button", { class: "btn go", "data-a": "start", onclick: () => { toMonitor = true; call("tests.exec", { cmd: "start" }).finally(() => { toMonitor = false; }); } }, icon("play"), t("Test_Start"));
  const watch = h("a", { class: "btn", href: "#/monitoring", hidden: true }, icon("pulse"), t("Web_Run_Live"));   // points at the running test's page
  const cancel = h("button", { class: "btn stop", onclick: () => call("tests.exec", { cmd: "cancel" }) }, icon("stop"), t("Test_Cancel"));
  // Side by side: the processor's, the memory's and the graphics card's tests load the machine together, as real work does.
  const togetherBox = h("input", { type: "checkbox", class: "switch", "aria-label": t("Test_Together"), onchange: (e) => call("tests.exec", { cmd: "together", value: e.target.checked }) });
  const together = h("label", { class: "run-follow", title: t("Test_Together_Hint") }, togetherBox, t("Test_Together"));
  // Stop the session when a part overheats: the limits are the settings' (tray) ones, so the hint reads them from the host.
  const thermalBox = h("input", { type: "checkbox", class: "switch", "aria-label": t("Test_Thermal"), onchange: (e) => call("tests.exec", { cmd: "thermal", value: e.target.checked }) });
  const thermal = h("label", { class: "run-follow", "data-a": "tests-thermal" }, thermalBox, t("Test_Thermal"));
  const hero = h("div", { class: "hy-hero" }), queueBox = h("div", { class: "hy-queue" });
  hy.slots.tools.append(h("div", { class: "profile-bar" }, h("span", { class: "caption" }, t("Profile_Title")), profiles));
  hy.slots.side.append(hero, queueBox, h("div", { class: "hy-notes" }, profileNote, exitBox, h("p", { class: "caption" }, t("Web_Tests_Lede"))));
  el.append(
    notice, blocked, hy.el,
    h("div", { class: "dock" }, h("span", { class: "dock-set" }, start, cancel, watch), h("span", { class: "dock-set" }, together, thermal), h("span", { class: "grow" }),
      // One length for every test at once (each can still be changed after); the box goes back to its title so it can be picked again.
      h("select", { class: "field dock-len", "aria-label": t("Test_DurationAll"), title: t("Test_DurationAll"), onchange: (e) => { if (e.target.value) call("tests.exec", { cmd: "durationAll", value: e.target.value }); e.target.value = ""; } },
        h("option", { value: "" }, t("Test_DurationAll")), [1, 3, 5, 10, 15, 30, 60].map((m) => h("option", { value: String(m * 60) }, t("Web_Minutes", m)))),
      h("button", { class: "btn quiet pick", onclick: () => call("tests.exec", { cmd: "selectAll" }) }, t("Test_SelectAll")),
      h("button", { class: "btn quiet pick", onclick: () => call("tests.exec", { cmd: "clear" }) }, t("Test_ClearSelection"))));

  const rows = new Map(), groups = [];
  let cards = null, flt = null, lastHy = "";
  function build(s) {
    const index = new Map(s.rows.map((r, i) => [r.id, i]));
    let gi = 0;
    for (const [kind, members] of byPart(s.rows, (r) => partOfId(r.id))) {
      const g = groupPanel("tests", kind, gi++, (on) => { for (const r of members) call("tests.set", { id: r.id, field: "selected", value: on }); }, { noAdv: true });
      groups.push({ g, ids: members.map((r) => r.id) }); list.append(g.el);
      for (const r of members) addRow(s, r, index.get(r.id), g.body);
    }
    // The part cards are the parts that have tests; picking one filters the list to it (and again shows everything).
    const kinds = [...byPart(s.rows, (r) => partOfId(r.id)).keys()], carded = kinds.filter((k) => ["Cpu", "Gpu", "Memory", "Storage", "Network"].includes(k));
    flt = filters(kinds, (st) => { applyFilter(list, st); cards.pick(st.kind); });
    cards = deck(carded, null, (k) => { flt.set(flt.state.kind === k ? "" : k); applyFilter(list, flt.state); cards.pick(flt.state.kind); });
    hy.slots.setDeck(cards); hy.slots.setFilters(flt);
  }
  function addRow(s, r, i, into) {
    const set = (field, value, extra = {}) => call("tests.set", { id: r.id, field, value, ...extra });
    const check = h("input", { type: "checkbox", class: "check", "aria-label": r.name, onchange: (e) => set("selected", e.target.checked) });
    const dur = durationField((v) => set("duration", v));
    const rep = h("select", { class: "field", onchange: (e) => set("repeat", e.target.value) }, s.repeatModes.map((m) => h("option", { value: m.value }, m.label)));
    const cnt = h("input", { class: "field lat short", inputmode: "numeric", oninput: (e) => set("count", e.target.value) });
    const par = h("input", { type: "checkbox", class: "switch", "aria-label": t("Test_Parallel"), onchange: (e) => set("parallel", e.target.checked) });
    const opts = r.options.map((o) => {
      // a choice between off and on is a switch; a list of steps or stages (a preset's "custom") gets room to be read and typed
      const steps = o.kind === "Text" && (o.key === "sequence" || o.key === "stages");
      const input = o.choices && o.choices.map((c) => c.value).join() === "off,on"
        ? h("input", { type: "checkbox", class: "switch", onchange: (e) => set("option", e.target.checked ? "on" : "off", { key: o.key }) })
        : o.choices
        ? h("select", { class: "field", onchange: (e) => set("option", e.target.value, { key: o.key }) }, o.choices.map((c) => h("option", { value: c.value }, c.label)))
        : steps
        ? h("textarea", { class: "field lat steps", rows: 3, spellcheck: false, oninput: (e) => set("option", e.target.value, { key: o.key }) })
        : h("input", { class: "field lat", style: { width: "110px" }, oninput: (e) => set("option", e.target.value, { key: o.key }) });
      // A test's preset is its first choice, so it is offered in the plain list too; the rest of its options wait for "Advanced".
      return { o, input, el: h("label", { class: o.key === "preset" ? "primary" : steps ? "wide" : null }, o.label, input) };
    });
    const bar = h("div", { class: "progress" }, h("i")), status = h("span", { class: "caption" }), pill = h("span", { class: "pill none" });
    const error = h("div", { class: "error", hidden: true }), detail = h("div", { class: "detail", hidden: true }), figs = h("div", { class: "metrics figs", hidden: true }), errs = h("span", { class: "caption lat" });
    const support = supportNote(); support.hidden = true;   // a test that failed: the customer is told they can reach Mazesta support
    const unavailable = h("div", { class: "unavailable", hidden: true }), advice = h("div", { class: "advice", hidden: true }), finds = h("details", { class: "row-checkup rec-more", hidden: true });
    const len = h("span", { class: "num hy-len", title: t("Hy_Length") });
    const gear = h("button", { type: "button", class: "icon-btn hy-gear", title: t("Hy_Options"), "aria-label": t("Hy_Options"), "aria-expanded": "false" }, icon("sliders"));
    const row = h("div", { class: "q-row", style: { "--i": i } },
      h("span", { class: "step" }, fa(String(i + 1).padStart(2, "0"))), check, h("span", { class: "hy-pict" }, icon(part(partOfId(r.id)).icon)), h("span", { class: "name" }, r.name), len, gear,
      h("div", { class: "ctrls" }, dur.el, rep, cnt, h("label", { class: "run-follow", title: t("Test_Parallel_Hint") }, par, t("Test_Parallel"))),
      opts.length ? h("div", { class: "extra" }, opts.map((x) => x.el)) : null,
      h("div", { class: "state" }, bar, h("span", {}, status, " ", errs), pill), unavailable, error, figs, detail, advice, support, finds);
    into.append(row);
    // The test's length, repeats, options and (once it has run) its figures and account open in a dialog; the row itself stays one plain line.
    let dlg = null;
    const show = () => { if (dlg) return; const kids = [...row.children].filter((c) => c.matches(".ctrls,.extra,.figs,.detail,.advice,.support,.row-checkup")); dlg = popup(r.name, kids, () => { for (const k of kids) row.append(k); dlg = null; gear.setAttribute("aria-expanded", "false"); }); gear.setAttribute("aria-expanded", "true"); };
    row.addEventListener("click", (e) => { if (!e.target.closest("button,input,select,textarea,label,a,summary,details,.dur-choice")) show(); });
    gear.addEventListener("click", (e) => { e.stopPropagation(); show(); });
    rows.set(r.id, { row, len, check, par, dur, rep, cnt, opts, bar, status, pill, error, figs, detail, errs, unavailable, advice, support, finds });
  }
  function update(s) {
    if (!rows.size) build(s);
    if (!profiles.childElementCount) profiles.append(...s.profiles.map((p) => h("button", { class: "btn chip", type: "button", onclick: () => call("tests.exec", { cmd: "profile", id: p.id }) },
      p.name, p.minutes ? h("span", { class: "chip-len" }, t("Web_Minutes", p.minutes)) : null)));   // (no "·" before it: in Persian it reads as a zero)
    for (const b of profiles.children) b.disabled = s.running;
    profileNote.hidden = !s.profileNote; profileNote.textContent = s.profileNote || "";
    exitGo.disabled = s.running;
    start.disabled = !s.canStart; cancel.disabled = !s.running; watch.hidden = !s.running;
    togetherBox.checked = !!s.together; togetherBox.disabled = s.running;
    thermalBox.checked = !!s.thermalStop; thermalBox.disabled = s.running;
    if (s.thermalLimits) thermal.title = t("Test_Thermal_Hint", s.thermalLimits.cpu, s.thermalLimits.gpu, s.thermalLimits.hotspot, s.thermalLimits.vram, s.thermalLimits.drive, s.thermalLimits.minutes);
    const livePage = s.current ? pageOfRun(s.current) : "monitoring";
    watch.href = `#/${livePage}`;
    // The tested part's page once the first test is under way (its page is known only then).
    // (A test really under way: never the last session's last one, which is what "current" still names until the engine reports this run.)
    if (toMonitor && s.running && s.current && s.current.outcome === "Running") { toMonitor = false; location.hash = `#/${livePage}`; return; }
    notice.hidden = !s.incomplete;
    blocked.hidden = !s.blocked; blocked.textContent = s.blocked || "";
    if (s.incomplete) notice.replaceChildren(h("span", { class: "grow" }, s.incomplete), h("button", { class: "btn", onclick: () => call("tests.exec", { cmd: "dismissIncomplete" }) }, t("Test_IncompleteSession_Dismiss")));
    for (const r of s.rows) {
      const x = rows.get(r.id); if (!x) continue;
      x.check.checked = r.selected; x.check.disabled = !!r.unavailable; x.par.checked = !!r.parallel; x.par.disabled = s.running; x.dur.set(r.duration); x.rep.value = r.repeat;
      x.len.textContent = lengthText(r.duration) + (r.repeat === "Count" ? ` × ${fa(r.count)}` : r.repeat === "Unlimited" ? " ∞" : "");
      x.row.classList.toggle("flag", r.outcome === "Failed" || r.outcome === "Error");   // a failure is never folded away
      // A test this machine cannot run is shown with the reason, never offered: it could only end Unsupported.
      x.row.classList.toggle("off", !!r.unavailable); x.unavailable.hidden = !r.unavailable; x.unavailable.textContent = r.unavailable || "";
      setField(x.cnt, r.count); x.cnt.hidden = r.repeat !== "Count";
      for (const o of x.opts) { const cur = r.options.find((y) => y.key === o.o.key); if (cur) setField(o.input, cur.value); }
      // An option that only matters for one choice of another (the variable load's percentages) is shown only with that choice.
      for (const o of x.opts) o.el.hidden = !applies(o.o.when, r.options);
      x.bar.firstChild.style.setProperty("--p", r.percent);
      x.status.textContent = r.status || ""; x.errs.textContent = r.errors || "";
      x.pill.className = `pill ${OUTCOME[r.outcome] || "none"}`; x.pill.textContent = r.outcomeText;
      x.row.classList.toggle("active", r.outcome === "Running");
      x.error.hidden = !r.error; x.error.textContent = r.error || "";
      // The detail as separate lines: the worded ones in the page's direction, an untranslated one left to right, so the two never mix in a line.
      // The measured figures that matter (highest temperature, hot spot, clock, power, load, frame rate) stand first and larger, in the benchmark's own style.
      const fKey = JSON.stringify(r.figures || []);
      if (fKey !== x.lastFigs) { x.lastFigs = fKey; x.figs.hidden = !r.figures?.length;
        x.figs.replaceChildren(...(r.figures || []).map((g) => h("div", { class: "metric", title: g.note || "" }, h("div", { class: "v" }, g.value), h("div", { class: "n" }, g.name)))); }
      const dKey = r.detail || "";
      if (dKey !== x.lastDetail) { x.lastDetail = dKey; x.detail.hidden = !r.detail; x.detail.replaceChildren(...(r.detailLines?.length ? r.detailLines.map((l) => h("div", { class: l.lat ? "dl lat" : "dl" }, l.text)) : [r.detail || ""])); }
      x.advice.hidden = !r.advice && !r.lead; x.advice.replaceChildren(...[r.lead ? h("span", { class: "lead" }, r.lead + " ") : null, r.advice ? h("span", { class: "more" }, r.advice) : null, r.coverage ? h("small", { class: "cover" }, r.coverage) : null].filter(Boolean));
      x.advice.classList.toggle("time", !!r.cleanShort); x.advice.classList.toggle("shown", !!r.cleanShort || r.outcome === "NotChecked"); x.support.hidden = r.outcome !== "Failed";
      // What this run showed about the part (the diagnosis), the ones that need action first; open by itself only when something needs a look.
      const checkKey = JSON.stringify(r.checkup || null);
      if (checkKey !== x.lastCheck) { x.lastCheck = checkKey; x.finds.hidden = !r.checkup?.length;
        x.finds.replaceChildren(h("summary", {}, t("Web_Bench_Checkup"), " ", h("span", { class: "lat" }, `(${r.checkup?.length || 0})`)), ...bySeverity(r.checkup || []).map(findingCard));
        x.finds.open = (r.checkup || []).some((f) => f.level === "Problem" || f.level === "Attention"); }
    }
    const byId = new Map(s.rows.map((r) => [r.id, r]));
    for (const { g, ids } of groups) {
      const rs = ids.map((id) => byId.get(id)).filter(Boolean);
      g.sync(rs.length, rs.filter((r) => r.selected).length, rs.some((r) => r.outcome === "Running"));
    }
    summarise(s); applyFilter(list, flt.state);
  }
  // The summary (the minutes a pass takes, by part) and the queue (the ticked tests, and how each is doing once they run) beside the list.
  function summarise(s) {
    const key = JSON.stringify([s.rows.map((r) => [r.id, r.selected, r.duration, r.outcome, r.unavailable, r.outcome === "Running" ? Math.round(r.percent * 100) : 0]), s.running, s.together]);
    hy.slots.title.querySelector(".hy-total").textContent = t("Hy_Items", fa(s.rows.length));
    const sel = s.rows.filter((r) => r.selected && !r.unavailable), per = new Map();
    for (const r of s.rows) { const k = partOfId(r.id); cards.set(k, t("Hy_InQueue", fa(s.rows.filter((x) => partOfId(x.id) === k && x.selected && !x.unavailable).length), fa(s.rows.filter((x) => partOfId(x.id) === k).length))); }
    if (key === lastHy) return; lastHy = key;
    for (const r of sel) per.set(partOfId(r.id), (per.get(partOfId(r.id)) || 0) + (Number.parseInt(r.duration, 10) || 0));
    const sum = [...per.values()].reduce((a, b) => a + b, 0), total = s.together ? Math.max(0, ...per.values()) : sum;
    let at = 0; const stops = [...per].map(([k, v]) => { const from = at / sum * 100; at += v; const to = at / sum * 100; return `var(${part(k).hue}) ${from}% ${Math.max(from, to - 0.6)}%, transparent ${Math.max(from, to - 0.6)}% ${to}%`; });
    const gauge = h("div", { class: "hy-gauge", style: { background: sum ? `conic-gradient(${stops.join(",")})` : "" } }, h("b", { class: "num" }, String(+(total / 60).toFixed(total % 60 ? 1 : 0))), h("small", {}, t("Hy_Minutes")));
    const live = s.running ? s.rows.find((r) => r.outcome === "Running") : null;   // a row run by its own button is not ticked and still shows
    const line = live && !sel.includes(live) ? [live, ...sel] : sel;
    if (live) hero.replaceChildren(h("h2", {}, live.name), h("div", { class: "hy-hero-row" }, progressGauge(partOfId(live.id), live.percent * 100), h("div", { class: "hy-legend" }, h("small", {}, t("Hy_Length")), h("b", { class: "num" }, lengthText(live.duration)))));
    else hero.replaceChildren(h("h2", {}, t("Hy_Plan")), h("div", { class: "hy-hero-row" }, gauge, h("div", { class: "hy-legend" }, ...[...per].map(([k, v]) => h("div", { class: `hy-key ${part(k).cls}` }, h("span", {}, t(part(k).key)), h("span", { class: "num" }, lengthText(v)))))));
    queueBox.replaceChildren(h("h2", {}, t("Hy_Queue", fa(line.length))), ...(line.length ? line.map((r) => queueLine({ kind: partOfId(r.id), name: r.name, length: lengthText(r.duration),
      state: s.running ? { cls: OUTCOME[r.outcome] || "none", text: r.outcomeText } : null, remove: () => call("tests.set", { id: r.id, field: "selected", value: false }) })) : [h("div", { class: "empty" }, t("Hy_QueueEmpty"))]));
  }
  // The assistant can open every test's options (the dialog of the first test) or close them.
  const onAdv = (e) => { if (e.detail) rows.values().next().value?.row.querySelector(".hy-gear")?.click(); else document.querySelector("dialog.hy-pop")?.close(); };
  window.addEventListener("tests:advanced", onAdv);
  call("tests.state").then(update);
  const off = on("tests", update);
  return () => { off(); window.removeEventListener("tests:advanced", onAdv); for (const { g } of groups) g.dispose(); };
}
