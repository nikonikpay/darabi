// The machine's inventory as ruled columns: every field the system reported, and "not available" where it reported nothing. The specifications
// can be saved whole as HTML, PDF or JSON.
import { call, on } from "../bridge.js";
import { t } from "../i18n.js";
import { h, val, toast, icon } from "../ui.js";

// A specification card: the rows that matter, the rest folded under "more", a table (a module's speed profiles, the one in use marked) and a note.
const latin = (s) => /[a-z]/i.test(s) && !/[؀-ۿ]/.test(s);
// A row may carry a level (Good green, Watch amber, Fail red), a bar (0..1) under its value, and an explanation: then its label is a button that opens it.
function rows(list) {
  return h("dl", { class: "kv" }, list.map((r) => {
    const lv = r.level ? ` lv-${r.level}` : "";
    const why = r.why ? h("dd", { class: `spec-why${lv}`, hidden: true }, r.why) : null;
    const label = why ? h("button", { type: "button", class: "spec-open", "aria-expanded": "false", onclick: (e) => { why.hidden = !why.hidden; e.currentTarget.setAttribute("aria-expanded", String(!why.hidden)); } }, icon("chevron"), r.label) : r.label;
    return [h("dt", { class: (latin(r.label) ? "lat" : "") + lv }, label),
      h("dd", { class: (/[؀-ۿ]/.test(r.value) ? "" : "lat") + lv, style: { textAlign: /[؀-ۿ]/.test(r.value) ? null : "left" } }, r.value,
        r.bar === null || r.bar === undefined ? null : h("span", { class: "spec-bar", role: "presentation" }, h("i", { style: { "--p": r.bar } }))), why];
  }));
}
export function card(c, i) {
  const main = c.rows.filter((r) => !r.more), more = c.rows.filter((r) => r.more);
  const worst = c.alerts?.some((a) => a.level === "Fail") ? "fail" : "warn";
  return h("div", { class: "col spec-card", "data-a": c.title === t("SystemInfo_Motherboard") ? "board" : null, style: { "--i": i } }, h("div", { class: "col-head" }, h("span", { class: "h3" }, c.title)),
    c.alerts?.length ? h("ul", { class: `spec-alert ${worst}`, role: worst === "fail" ? "alert" : null }, c.alerts.map((a) => h("li", { class: `lv-${a.level}` }, a.text))) : null,
    main.length ? rows(main) : null,
    c.table ? h("div", { class: "spec-table-wrap" }, h("table", { class: "table spec-table" },
      h("thead", {}, h("tr", {}, c.table.headers.map((x, j) => h("th", { class: j ? "lat" : "" }, x)))),
      h("tbody", {}, c.table.rows.map((r, k) => h("tr", { class: k === c.table.highlight ? "on" : "" }, r.map((x, j) => h("td", { class: j ? "lat" : "lat nm" }, x))))))) : null,
    more.length ? h("details", { class: "spec-more" }, h("summary", {}, t("Spec_More"), h("span", { class: "lat caption" }, `(${more.length})`)), rows(more)) : null,
    c.note ? h("p", { class: "caption spec-note" }, c.note) : null);
}

export function section(s, i) {
  return h("div", { class: "col", style: { "--i": i } }, h("div", { class: "col-head" }, h("span", { class: "h3" }, s.title)),
    h("dl", { class: "kv" }, s.rows.map((r) => [h("dt", { class: /[a-z]/i.test(r.label) && !/[؀-ۿ]/.test(r.label) ? "lat" : "" }, r.label),
      h("dd", { class: "lat", style: { textAlign: "left" } }, val(r.value === t("Value_NotAvailable") ? null : r.value, "lat"))])));
}

export function mount(el) {
  const body = h("div", { class: "masonry" }, h("p", { class: "page-lede" }, t("Web_Loading")));
  const buttons = ["html", "pdf", "json"].map((format) => h("button", { class: format === "pdf" ? "btn primary" : "btn", type: "button", onclick: () => save(format) },
    t(`System_Export_${format[0].toUpperCase()}${format.slice(1)}`)));
  async function save(format) {
    for (const b of buttons) b.disabled = true;
    if (format === "pdf") toast(t("System_Export_Busy"));
    try { const r = await call("specs.export", { format }); if (r?.error) toast(r.error, "fail"); }
    finally { for (const b of buttons) b.disabled = false; }
  }
  el.append(h("header", { class: "page-head" }, h("div", {}, h("h1", { class: "page-title" }, t("Nav_SystemInfo")), h("p", { class: "page-lede" }, t("Web_System_Lede"))),
    h("div", { class: "export", "data-a": "export", role: "group", "aria-label": t("System_Export") }, h("span", { class: "caption" }, t("System_Export")), buttons)), body);
  // The last start's read of the same parts draws at once (said so), and is replaced when this start's own read is done.
  let cached = false;
  const load = () => call("specs.get").then((r) => {
    cached = r.cached;
    body.replaceChildren(...(r.cached ? [cachedNote()] : []), ...r.cards.map(card));
    if (r.errors?.length) body.append(h("div", { class: "col" }, h("div", { class: "col-head" }, h("span", { class: "h3" }, t("Web_System_Errors"))), h("p", { class: "caption lat" }, r.errors.join("\n"))));
  });
  load();
  return on("hardwareFresh", () => { if (cached) load(); });
}

export const cachedNote = () => h("p", { class: "caption spec-cached" }, t("Spec_Cached"));
