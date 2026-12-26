// "My internet does not connect", as one box: one button checks and repairs by itself, showing each step as it happens, then looks at what each
// browser has of its own. "Check only" walks from the adapter to a web page and says where the connection stops; the repairs by hand (proxy,
// DNS, DNS cache, and the Winsock and IP reset) stay under "more".
import { call, on } from "../bridge.js";
import { t } from "../i18n.js";
import { h, icon, ask } from "../ui.js";
import { box } from "../groups.js";

const STEPS = ["adapter", "gateway", "internet", "dns", "web", "secure", "proxy"];
const PILL = { Ok: "pass", Failed: "fail", Skipped: "none" };
const FIXES = ["proxy", "dns", "flush", "reset"];

export function netfixBox(i) {
  const list = h("div", { class: "nf-steps" }), verdict = h("p", { class: "msg" }), results = h("ul", { class: "problems ran" }), runMsg = h("p", { class: "msg" });
  const auto = h("button", { class: "btn go", type: "button", "data-a": "netfix-auto", onclick: autoRepair }, icon("bolt"), t("NetFix_Auto"));
  const check = h("button", { class: "btn", type: "button", onclick: () => run(false) }, icon("pulse"), t("NetFix_Check"));
  const done = h("ul", { class: "problems ran" }), browsers = h("div", { class: "nf-steps" });
  const dns = h("select", { class: "field", "aria-label": t("NetFix_Fix_dns") }, h("option", { value: "auto" }, t("NetFix_Dns_Auto")), h("option", { value: "google" }, t("NetFix_Dns_Google")));
  const ticks = new Map(FIXES.map((id) => [id, h("input", { type: "checkbox", value: id })]));
  const fixes = h("div", { class: "choice" }, FIXES.map((id) => h("label", {}, ticks.get(id), h("b", {}, t(`NetFix_Fix_${id}`), id === "dns" ? h("span", { class: "nf-dns" }, dns) : null),
    h("small", {}, t(`NetFix_Fix_${id}_Note`)))));
  const fix = h("button", { class: "btn primary", type: "button", onclick: repair }, icon("bolt"), t("NetFix_Run"));

  function showChecks(checks) {
    const by = new Map(checks.map((c) => [c.id, c]));
    list.replaceChildren(...STEPS.map((id, n) => {
      const c = by.get(id) || { result: "Skipped" };
      return h("div", { class: "nf-step" }, h("span", { class: "step lat" }, String(n + 1)), h("b", {}, t(`NetFix_Step_${id}`)),
        h("span", { class: `pill ${PILL[c.result]}` }, t(`NetFix_Result_${c.result}`)), c.detail ? h("span", { class: "caption lat nf-detail" }, c.detail) : null);
    }));
  }
  function showBrowsers(all) {
    browsers.replaceChildren(h("h3", { class: "dns-h" }, t("NetFix_Browsers")), ...all.map((b) => {
      const [pill, key] = !b.installed ? ["none", "NetFix_Browser_Absent"] : b.problems.length ? ["fail", "NetFix_Browser_Found"] : ["pass", "NetFix_Browser_Clean"];
      return h("div", { class: "nf-step nf-browser" }, h("b", {}, b.name), h("span", { class: `pill ${pill}` }, t(key)),
        b.problems.map((p) => h("span", { class: "caption nf-detail" }, `${t(`NetFix_Browser_${p.kind}`)}${p.fixable ? "" : ` ${t("NetFix_Browser_ByHand")}`} `, h("span", { class: "lat" }, p.detail))));
    }));
  }
  function show(r) {
    showChecks(r.checks); showBrowsers(r.browsers || []);
    verdict.className = `msg ${r.verdict === "Connected" ? "ok" : "fail"}`; verdict.textContent = t(`NetFix_Verdict_${r.verdict}`);
    for (const [id, box] of ticks) box.checked = r.suggested.includes(id);
  }
  const lock = (busy) => { auto.disabled = check.disabled = fix.disabled = busy; };
  const line = (x) => h("li", { class: x.error ? "fail" : "" }, h("b", {}, t(`NetFix_Auto_${x.id}`), x.browser ? ` — ${x.browser}` : ""), x.error ? `: ${t("NetFix_Failed", x.error)}` : "",
    x.detail ? [": ", h("span", { class: "lat" }, x.detail)] : null);
  async function autoRepair() {
    if (!await ask(t("NetFix_Auto_Confirm"))) return;
    lock(true); runMsg.textContent = ""; results.replaceChildren(); done.replaceChildren(); browsers.replaceChildren();
    verdict.className = "msg"; verdict.textContent = t("NetFix_Checking");
    // The host reports each step as it goes: the checks' results, the repair under way, and what a repair answered.
    const off = on("netfix", (x) => {
      if (x.checks) showChecks(x.checks);
      else if (x.running) { verdict.textContent = t("NetFix_Auto_Running", t(`NetFix_Auto_${x.running}`)); }
      else done.append(line(x));
    });
    try {
      const r = await call("netfix.auto");
      showChecks(r.checks); showBrowsers(r.browsers);
      const ok = r.verdict === "Connected";
      verdict.className = `msg ${ok ? "ok" : "fail"}`;
      verdict.textContent = r.restart ? t("NetFix_Done_Restart") : ok ? t("NetFix_Verdict_Connected") : `${t(`NetFix_Verdict_${r.verdict}`)} ${t("NetFix_Auto_GiveUp")}`;
    } catch (e) { verdict.className = "msg fail"; verdict.textContent = String(e.message || e); }
    finally { off(); lock(false); }
  }
  async function run(after) {
    lock(true); if (!after) { verdict.className = "msg"; verdict.textContent = t("NetFix_Checking"); }
    try { show(await call("netfix.check")); }
    catch (e) { verdict.className = "msg fail"; verdict.textContent = String(e.message || e); }
    finally { lock(false); }
  }
  async function repair() {
    const steps = FIXES.filter((id) => ticks.get(id).checked);
    if (!steps.length) { runMsg.className = "msg fail"; runMsg.textContent = t("NetFix_NoneTicked"); return; }
    if (steps.includes("reset") && !await ask(t("NetFix_Reset_Confirm"))) return;
    lock(true); runMsg.className = "msg"; runMsg.textContent = t("Tools_Working"); results.replaceChildren();
    try {
      const r = await call("netfix.run", { steps, dns: dns.value });
      results.replaceChildren(...r.results.map((x) => h("li", { class: x.error ? "fail" : "" }, h("b", {}, t(`NetFix_Fix_${x.id}`)), ": ", x.error ? t("NetFix_Failed", x.error) : x.done)));
      runMsg.className = `msg ${r.results.some((x) => x.error) ? "fail" : "ok"}`; runMsg.textContent = t(r.restart ? "NetFix_Done_Restart" : "NetFix_Done");
      await run(true);
    } catch (e) { runMsg.className = "msg fail"; runMsg.textContent = String(e.message || e); lock(false); }
  }

  return box({ kind: "Network", title: t("NetFix_Title"), sub: t("NetFix_Sub"), i, wide: true, a: "netfix",
    body: [h("div", { class: "btn-row", style: { marginTop: 0 } }, auto, check), verdict, done, list, browsers],
    more: [h("p", { class: "note", style: { marginTop: 0 } }, t("NetFix_Note")), h("h3", { class: "dns-h" }, t("NetFix_Repairs")), fixes, h("div", { class: "btn-row" }, fix), runMsg, results] });
}
