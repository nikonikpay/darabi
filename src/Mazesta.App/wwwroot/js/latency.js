// The box that names the driver behind hitches and sound drop-outs: a minute of listening to the kernel's own events, the longest hold of each driver.
import { call } from "./bridge.js";
import { t } from "./i18n.js";
import { h, icon } from "./ui.js";
import { box } from "./groups.js";

const lat = (s) => h("span", { class: "lat" }, s), ms = (v) => v.toFixed(v < 10 ? 2 : 1);
const MARK = { Bad: "fail", Fair: "warn", Good: "pass" };
export function latencyBox(i, onEvent) {
  const msg = h("p", { class: "msg", "aria-live": "polite" }), fix = h("p", { class: "fl-picked" }), list = h("ul", { class: "fl-list" }), bar = h("div", { class: "progress", hidden: true }, h("i"));
  const go = (m) => async () => { try { render(await call(m)); } catch (e) { msg.className = "msg fail"; msg.textContent = String(e.message || e); } };
  const start = h("button", { class: "btn primary", onclick: go("latency.start") }, icon("play"), t("Lat_Start")), stop = h("button", { class: "btn stop", hidden: true, onclick: go("latency.stop") }, icon("stop"), t("Test_Cancel"));
  const row = (d) => h("li", {},
    h("div", {}, h("b", {}, lat(d.file)), d.name ? h("span", { class: "caption" }, " ", lat(d.name)) : null, h("small", {}, lat([d.company, d.version].filter(Boolean).join(" · ")))),
    h("div", { class: "lat-row" }, h("b", { class: "num" }, `${ms(d.max)} ms`), d.over ? h("small", {}, `${t("Lat_Often")}: `, t("Lat_Times", d.over)) : null, h("span", { class: `pill ${MARK[d.state]}` }, t(`Lat_State_${d.state}`))));
  function render(s) {
    start.hidden = s.running; stop.hidden = bar.hidden = !s.running; bar.firstChild.style.setProperty("--p", s.part || 0);
    const worst = s.drivers?.[0]; fix.textContent = ""; list.replaceChildren(...(s.running || s.done ? s.drivers || [] : []).map(row)); msg.className = "msg"; msg.textContent = "";
    if (s.running) msg.textContent = t("Lat_Listening", s.left);
    else if (s.error) { msg.className = "msg fail"; msg.textContent = s.error; }
    else if (s.done && worst) {
      msg.className = `msg ${s.verdict === "Bad" ? "fail" : s.verdict === "Good" ? "ok" : ""}`; msg.textContent = (s.verdict === "Good" ? t("Lat_Good") : t(`Lat_${s.verdict}`, worst.file, ms(worst.max))) + (s.lost ? " " + t("Lat_Lost", s.lost) : "");
      if (s.verdict !== "Good") fix.textContent = t(`Lat_Fix_${worst.area || "other"}`);
    }
  }
  onEvent("latency", render); call("latency.state").then((s) => s && render(s)).catch(() => {});
  return box({ ico: "stopwatch", cls: "p-tool", title: t("Lat_Title"), sub: t("Lat_Sub"), i, a: "latency", wide: true,
    body: [h("div", { class: "btn-row", style: { marginTop: 0 } }, start, stop), msg, bar, fix, list, h("p", { class: "note" }, t("Lat_Note"))] });
}
