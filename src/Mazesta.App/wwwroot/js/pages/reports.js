// Reports: every saved report in its own box with its formats and its one-page summary (the highest temperatures while its tests ran), and
// before/after comparison of two ticked reports.
import { call, on } from "../bridge.js";
import { t } from "../i18n.js";
import { h, icon, toast } from "../ui.js";
import { boot } from "../app.js";

const BADGE = { Passed: "pass", Failed: "fail", Incomplete: "warn", Benchmark: "run" };

export function mount(el) {
  const compare = h("button", { class: "btn primary", "data-a": "compare", onclick: () => call("reports.exec", { cmd: "compare" }) }, t("Reports_Compare"));
  const remove = h("button", { class: "btn stop", "data-a": "delete-selected", onclick: () => call("reports.exec", { cmd: "deleteSelected" }) }, t("Reports_DeleteSelected"));
  // The company's edition lists the users' copy's reports (the installed one, or a Data folder chosen with Browse).
  const sourceLine = h("p", { class: "caption", style: { minHeight: "1.6em" } });
  const pick = (cmd) => call("reports.setSource", { cmd }).then((r) => { if (r.error) toast(r.error, "fail"); else update(r); }).catch((e) => toast(String(e.message || e), "fail"));
  const sourceBar = boot.staff ? h("div", { class: "btn-row" }, h("button", { class: "btn primary", "data-a": "browse", onclick: () => pick("browse") }, t("Reports_Source_Browse")),
    h("button", { class: "btn", onclick: () => pick("usual") }, t("Reports_Source_Usual")), h("button", { class: "btn quiet", onclick: () => pick("own") }, t("Reports_Source_Own"))) : null;
  const list = h("div", { class: "rp-list" }), status = h("p", { class: "caption", style: { minHeight: "1.6em" } });
  const count = h("span", { class: "group-count" }), side = h("aside", { class: "rp-side" });
  // The design's archive: a bar with the search and the selection's buttons, tabs by kind, the list, and the chosen report's own card beside it.
  let tab = "all", last = null;
  const search = h("input", { class: "field", type: "search", placeholder: t("Reports_Search"), "aria-label": t("Reports_Search"), oninput: () => filterList() });
  const tabs = h("div", { class: "ck-tabs", role: "tablist" }, [["all", "Hy_All"], ["tests", "Nav_Tests"], ["bench", "Nav_Benchmarks"]].map(([k, key]) => h("button", { type: "button", role: "tab", "aria-selected": String(k === tab), onclick: (e) => {
    tab = k; for (const b of tabs.children) b.setAttribute("aria-selected", String(b === e.currentTarget)); filterList();
  } }, t(key))));
  el.append(h("header", { class: "page-head ck-banner" }, h("div", {}, h("h1", { class: "page-title" }, t("Reports_Saved")), h("p", { class: "page-lede" }, t("Reports_CompareHint"))),
    h("div", { class: "rp-bar" }, search, count, remove, compare)),
    ...(boot.staff ? [sourceLine, sourceBar] : []), status, tabs, h("div", { class: "ck-work" }, list, side));
  // A row shows when its kind is the chosen tab's and the search words are in its title or summary.
  function filterList() {
    const q = search.value.trim().toLowerCase();
    for (const row of list.querySelectorAll(".rp")) row.hidden = !(tab === "all" || (tab === "bench") === (row.dataset.kind === "Benchmark")) || (!!q && !row.textContent.toLowerCase().includes(q));
  }
  const act = (cmd, id, key, cls = "btn") => h("button", { class: cls, onclick: () => call("reports.exec", { cmd, id }) }, t(key));
  let shown = "", making = false;
  // The summary of one report goes to the shop's site, where colleagues print it for the serviced case.
  async function send(id, button, pick) {
    button.disabled = true;
    try {
      const r = await call("site.report", pick ? { id, caseKind: pick.kind, caseId: pick.id } : { id });
      if (r.error) toast(r.error, "fail");
      else {
        // kept on the site and attached to a case are two things: a kept report that did not reach its case is said so, and sending again is safe
        const a = r.attach || { status: "skipped" }, n = a.number || "";
        if (a.status === "attached") toast(t("Site_Attach_Ok").replace("{0}", n), "ok");
        else if (a.status === "skipped") toast(t(r.updated ? "Site_Report_Updated" : "Site_Report_Sent"), "ok");
        else {
          toast(t({ none: "Site_Attach_None", ambiguous: "Site_Attach_Ambiguous", mismatch: "Site_Attach_Mismatch", stale: "Site_Attach_Stale", unsupported: "Site_Attach_Unsupported" }[a.status] || "Site_Attach_Failed").replace("{0}", n), "fail");
          if (a.status === "ambiguous" && a.cases) a.cases.forEach((c) => { const b = h("button", { class: "btn", onclick: () => send(id, b, c) }, t(c.kind === "build" ? "Site_Attach_Build" : "Site_Attach_Service") + " " + c.number); status.append(b); });
        }
        call("reports.state").then(update);
      }
    } catch (e) { toast(String(e.message || e), "fail"); }
    button.disabled = false;
  }
  // The service number and the notes on the work done, written into the report before it is sent.
  function notesEditor(r) {
    const service = h("input", { class: "field", value: r.service || "", dir: "ltr", "aria-label": t("Reports_Notes_Service"), placeholder: t("Reports_Notes_Service") });
    const notes = h("textarea", { class: "field", rows: 5, placeholder: t("Reports_Notes_Hint"), style: { width: "100%" } }); notes.value = r.notes || "";
    const save = h("button", { class: "btn primary", onclick: async () => {
      save.disabled = true;
      try { const x = await call("reports.notes", { id: r.id, service: service.value, notes: notes.value }); if (x.error) toast(x.error, "fail"); else toast(t("Reports_Notes_Saved"), "ok"); }
      catch (e) { toast(String(e.message || e), "fail"); }
      save.disabled = false;
    } }, t("Reports_Notes_Save"));
    return h("div", { class: "notes", style: { gridColumn: "1 / -1", display: "grid", gap: "8px" } }, service, notes, h("div", {}, save));
  }
  // Before or after the service: the site puts the report in that place of the service's form and sets the two side by side.
  function stagePick(r) {
    const pick = h("select", { class: "field", "data-a": "stage", "aria-label": t("Reports_Stage"), title: t("Reports_Stage"), style: { width: "auto" }, onchange: async () => {
      pick.disabled = true;
      try { const x = await call("reports.stage", { id: r.id, value: pick.value }); if (x.error) toast(x.error, "fail"); else toast(t("Reports_Notes_Saved"), "ok"); }
      catch (e) { toast(String(e.message || e), "fail"); }
      pick.disabled = false;
    } }, ...[["", "Reports_Stage_None"], ["Before", "Reports_Stage_Before"], ["After", "Reports_Stage_After"]].map(([v, k]) => h("option", { value: v }, t(k))));
    pick.value = r.stage || "";
    return pick;
  }
  let openId = null;   // the report whose card is shown beside the list (a click on its row)
  // The chosen report's card: what it is, how it ended, and everything that can be done with it.
  function detail({ r, acts, notes }) {
    side.replaceChildren(h("div", { class: "rp-head" }, h("span", { class: "rp-file" }, icon("doc")), h("small", { class: "lat" }, "MAZESTA / SYSTEM REPORT"), h("h2", { class: "lat" }, r.title), h("span", { class: `pill ${BADGE[r.badge] || "none"}` }, r.verdict), h("p", {}, r.summary)),
      h("h3", { class: "h3" }, t("Reports_Actions")), acts, notes);
  }
  function update(s) {
    if (boot.staff && s.source) sourceLine.textContent = s.source.own ? t("Reports_Source_Own") : t("Reports_Source_Current", s.source.path);
    if (boot.staff && s.source && s.source.own && !s.source.usual && !s.items.length) sourceLine.textContent = t("Reports_Source_Missing");
    compare.disabled = !s.canCompare; remove.disabled = !s.canDelete; status.textContent = s.status || "";
    if (s.making !== making) { making = s.making; for (const b of list.querySelectorAll("button[data-summary]")) b.disabled = making; }
    const key = JSON.stringify([s.source, s.items.map((i) => [i.id, i.selected, i.site, i.service, i.notes, i.stage])]);
    if (key === shown) return; shown = key;
    count.textContent = s.items.length ? t("Web_Group_Count", s.items.length, s.items.filter((i) => i.selected).length) : "";
    if (!s.items.length) { list.replaceChildren(h("p", { class: "caption" }, t("Reports_Empty"))); side.replaceChildren(); return; }
    const cards = new Map();
    list.replaceChildren(...s.items.map((r) => {
      const summary = act("summary", r.id, "Reports_Summary", "btn primary"); summary.dataset.summary = ""; summary.disabled = making;
      const acts = h("div", { class: "acts" }, boot.staff ? stagePick(r) : null, summary, act("html", r.id, "Reports_Html"), act("pdf", r.id, "Reports_Pdf"), act("text", r.id, "Reports_Text"), act("json", r.id, "Reports_Json"),
          act("folder", r.id, "Reports_Folder"),
          boot.staff ? h("button", { class: "btn", "data-a": "send-site", onclick: (e) => send(r.id, e.currentTarget) }, t("Site_Report_Send")) : null,
          boot.staff && r.site ? h("button", { class: "btn quiet", onclick: () => call("site.open", { url: r.site }) }, t("Site_Report_Open")) : null,
          act("delete", r.id, "Reports_Delete", "btn stop"));
      const notes = boot.staff ? h("details", {}, h("summary", { class: "caption" }, t("Reports_Notes") + (r.service ? ` · ${r.service}` : "") + (r.notes ? " ✓" : "")), notesEditor(r)) : null;
      cards.set(r.id, { r, acts, notes });
      const row = h("div", { class: `report rp${openId === r.id ? " open" : ""}`, "data-kind": r.badge, onclick: (e) => { if (e.target.closest("button,input,select,textarea,label,a,summary,details")) return; openId = r.id; for (const x of list.children) x.classList.toggle("open", x === row); detail(cards.get(r.id)); } },
        h("input", { type: "checkbox", class: "check", checked: r.selected, "aria-label": t("Reports_CompareHint"), onchange: (e) => call("reports.select", { id: r.id, value: e.target.checked }) }),
        h("span", { class: `pill ${BADGE[r.badge] || "none"}` }, r.verdict), h("span", { class: "title" }, r.title), h("span", { class: "sum" }, r.summary));
      return row;
    }));
    last = cards; filterList();
    const chosen = cards.get(openId) || cards.get(s.items[0].id); openId = chosen.r.id; for (const x of list.children) x.classList.toggle("open", x.querySelector(".title").textContent === chosen.r.title); detail(chosen);
  }
  call("reports.state").then(update);
  return on("reports", update);
}
