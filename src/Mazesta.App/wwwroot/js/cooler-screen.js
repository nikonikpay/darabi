import { call, on } from "./bridge.js";
import { t } from "./i18n.js";
import { h, icon } from "./ui.js";
import { box } from "./groups.js";

// The screen of a cooler that has one (a DeepCool MYSTIQUE): turned and made bright and dim. Turns are confirmed by the cooler; brightness only by the eye,
// so the person is asked. The box is shown only when such a cooler is there.
export function coolerScreen() {
  const now = h("p", { class: "msg", "aria-live": "polite" }), out = h("div", { class: "cooler-result" });
  const go = h("button", { class: "btn primary", type: "button", onclick: run }, icon("play"), t("Cooler_Test_Run"));
  const el = box({ cls: "p-cpu", ico: "fan", title: t("Cooler_Test_Title"), sub: t("Cooler_Test_Sub"), a: "cooler", body: [h("p", { class: "note" }, t("Cooler_Test_Note")), h("div", { class: "btn-row" }, go), now, out] });
  el.hidden = true;
  const line = (ok, text) => h("p", { class: `note ${ok ? "ok" : "warn"}` }, text);
  const off = on("cooler", (d) => { now.className = "msg"; now.textContent = t(d.what === "turn" ? "Cooler_Step_Turn" : "Cooler_Step_Light", d.value); });
  call("cooler.state").then((s) => { el.hidden = !s.found; go.disabled = !!s.busy; }).catch(() => {});
  async function run() {
    go.disabled = true; out.replaceChildren(); now.className = "msg"; now.textContent = t("Tools_Working");
    try {
      const r = await call("cooler.test");
      const seen = h("div", {});
      const answer = (yes) => seen.replaceChildren(line(yes, t(yes ? "Cooler_Light_Yes" : "Cooler_Light_No")));
      if (r.light) seen.append(h("p", { class: "note" }, t("Cooler_Light_Ask")), h("div", { class: "btn-row" }, h("button", { class: "btn primary", type: "button", onclick: () => answer(true) }, t("Cooler_Yes")), h("button", { class: "btn", type: "button", onclick: () => answer(false) }, t("Cooler_No"))));
      out.replaceChildren(...r.turns.map((x) => line(x.confirmed, t(x.confirmed ? "Cooler_Turn_Ok" : "Cooler_Turn_No", x.degrees))), seen,
        ...[r.error ? line(false, r.error) : null, r.restored ? null : line(false, t("Cooler_NotRestored")),
          line(r.maker !== "failed", t(r.maker === "back" ? "Cooler_Back" : r.maker === "failed" ? "Cooler_Back_Failed" : "Cooler_Back_Absent"))].filter(Boolean));
      now.textContent = "";
    } catch (e) { now.className = "msg fail"; now.textContent = String(e.message || e); } finally { go.disabled = false; }
  }
  return { el, stop: () => off?.() };
}
