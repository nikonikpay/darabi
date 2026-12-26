// "Clean up Windows", as one box: the temporary files and Windows' other left-overs, each with its measured size and a tick, and for a Windows
// update that will not finish, the reset of its download store. Every result is what was really removed or what Windows answered.
import { call } from "../bridge.js";
import { t, fa } from "../i18n.js";
import { h, icon, ask } from "../ui.js";
import { box } from "../groups.js";

const TEMP = ["usertemp", "wintemp"];
// Ticked at the start: what Windows makes again by itself. The component store takes minutes, and the Recycle Bin holds a person's own files.
const ITEMS = [["usertemp", true], ["wintemp", true], ["wer", true], ["shader", true], ["delivery", true], ["components", false], ["recycle", false]];

const size = (bytes) => (bytes >= 1073741824 ? `${fa((bytes / 1073741824).toFixed(1))} GB` : `${fa(Math.round(bytes / 1048576))} MB`);

export function cleanupBox(i, windowsButtons) {
  const ticks = new Map(ITEMS.map(([id, on]) => [id, h("input", { type: "checkbox", value: id, checked: on })]));
  const sizes = new Map(ITEMS.map(([id]) => [id, h("span", { class: "caption" })]));
  const list = h("div", { class: "choice" }, ITEMS.map(([id]) => h("label", {}, ticks.get(id), h("b", {}, t(`Clean_${id}`), " ", sizes.get(id)), h("small", {}, t(`Clean_${id}_Note`)))));
  const msg = h("p", { class: "msg" }), results = h("ul", { class: "problems ran" });
  const temp = h("button", { class: "btn go", type: "button", "data-a": "clean-temp", onclick: () => run(TEMP) }, icon("bolt"), t("Clean_Temp"));
  const ticked = h("button", { class: "btn", type: "button", onclick: () => run([...ticks].filter(([, x]) => x.checked).map(([id]) => id)) }, t("Clean_Run"));

  const upMsg = h("p", { class: "msg" }), upSteps = h("ul", { class: "problems ran" });
  const reset = h("button", { class: "btn", type: "button", "data-a": "clean-updates", onclick: resetUpdates }, icon("refresh"), t("Update_Reset"));
  const restart = h("button", { class: "btn primary", type: "button", hidden: true, onclick: restartNow }, t("Update_Restart"));
  let servicing = false;
  const lock = (on) => { temp.disabled = ticked.disabled = reset.disabled = on; };

  async function scan() {
    const r = await call("clean.scan");
    servicing = r.servicing;
    for (const x of r.items) sizes.get(x.id).textContent = x.bytes === null || x.bytes === undefined ? "" : `(${size(x.bytes)})`;
    temp.title = r.temp;
  }
  async function run(ids) {
    if (!ids.length) { msg.className = "msg fail"; msg.textContent = t("Clean_NoneTicked"); return; }
    if (ids.includes("recycle") && !await ask(t("Clean_Recycle_Confirm"))) return;
    lock(true); msg.className = "msg"; msg.textContent = t("Tools_Working"); results.replaceChildren();
    try {
      const r = await call("clean.run", { ids });
      results.replaceChildren(...r.results.map((x) => h("li", { class: x.error ? "fail" : "" }, h("b", {}, t(`Clean_${x.id}`)), ": ",
        x.error ? t("NetFix_Failed", x.error) : x.bytes === null || x.bytes === undefined ? t("Clean_Done_NoSize")
          : [t("Clean_Done", size(x.bytes), fa(x.deleted)), x.kept ? ` ${t("Clean_Kept", fa(x.kept))}` : ""])));
      const failed = r.results.some((x) => x.error), freed = r.results.reduce((n, x) => n + (x.bytes || 0), 0);
      msg.className = `msg ${failed ? "fail" : "ok"}`; msg.textContent = t("Clean_Total", size(freed));
      await scan();
    } catch (e) { msg.className = "msg fail"; msg.textContent = String(e.message || e); }
    finally { lock(false); }
  }
  async function resetUpdates() {
    await scan().catch(() => {});
    if (!await ask(`${t("Update_Reset_Confirm")}${servicing ? `\n${t("Update_Reset_Busy")}` : ""}`)) return;
    lock(true); restart.hidden = true; upMsg.className = "msg"; upMsg.textContent = t("Tools_Working"); upSteps.replaceChildren();
    try {
      const r = await call("clean.updates");
      upSteps.replaceChildren(...r.steps.map((s) => h("li", { class: s.error ? "fail" : "" }, t(`Update_Step_${s.id}`), " ", h("b", { class: "lat" }, s.name), s.error ? `: ${s.error}` : "")));
      upMsg.className = `msg ${r.done ? "ok" : "fail"}`; upMsg.textContent = t(r.done ? "Update_Reset_Done" : "Update_Reset_Failed");
      restart.hidden = !r.done;
    } catch (e) { upMsg.className = "msg fail"; upMsg.textContent = String(e.message || e); }
    finally { lock(false); }
  }
  async function restartNow() {
    if (!await ask(t("Update_Restart_Confirm"))) return;
    const r = await call("clean.restart");
    if (r.error) { upMsg.className = "msg fail"; upMsg.textContent = r.error; }
  }

  scan().catch((e) => { msg.className = "msg fail"; msg.textContent = String(e.message || e); });
  return box({ kind: "Storage", ico: "drive", title: t("Tools_Windows"), sub: t("Tools_Windows_Sub"), i, wide: true, a: "cleanup",
    body: [h("div", { class: "btn-row", style: { marginTop: 0, marginBottom: "12px" } }, temp, ticked), list, msg, results,
      h("h3", { class: "dns-h" }, t("Update_Title")), h("p", { class: "note" }, t("Update_Note")), h("div", { class: "btn-row" }, reset, restart), upMsg, upSteps, windowsButtons] });
}
