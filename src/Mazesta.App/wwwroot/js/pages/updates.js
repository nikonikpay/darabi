// Windows Update profiles, as WinUtil offers them: three plates side by side, what each one does in plain lines, and the one Windows has now
// marked. The profile is read from the registry, not remembered: a policy changed outside the app shows as "custom", never as a profile.
import { call } from "../bridge.js";
import { t, rtl } from "../i18n.js";
import { h, icon, toast, ask } from "../ui.js";

const DAY = 86_400_000;
const PRESETS = [[7, "Updates_Pause_Week"], [30, "Updates_Pause_1m"], [60, "Updates_Pause_2m"], [90, "Updates_Pause_3m"], [180, "Updates_Pause_6m"]];

// Windows' own "Pause updates", to any date within a year. The date is picked from the days ahead, grouped by the months of the language's own
// calendar: a native date field is Gregorian only, and a Persian user thinks in Persian dates.
function pauseBox(changed) {
  const locale = rtl ? "fa-IR-u-ca-persian" : "en-GB";
  const fmt = (o) => new Intl.DateTimeFormat(locale, o);
  const full = fmt({ day: "numeric", month: "long", year: "numeric" }), dayNum = fmt({ day: "numeric" }), weekday = fmt({ weekday: "long" });
  // "month year" and "weekday day" are put together here: the browser's own Persian forms read "۱۴۰۵ بهمن" and "پنجشنبه ۱م"
  const part = (d, type) => full.formatToParts(d).find((p) => p.type === type).value;
  const months = new Map();
  for (let i = 1, now = Date.now(); i <= 365; i++) {
    const d = new Date(now + i * DAY), m = `${part(d, "month")} ${part(d, "year")}`;
    if (!months.has(m)) months.set(m, []);
    months.get(m).push(d);
  }
  const day = h("select", { class: "field", "aria-label": t("Updates_Pause_Day") });
  const month = h("select", { class: "field", "aria-label": t("Updates_Pause_Month"), onchange: () => fill() }, [...months.keys()].map((m) => h("option", { value: m }, m)));
  const fill = () => day.replaceChildren(...months.get(month.value).map((d) => h("option", { value: d.toISOString() }, `${weekday.format(d)} ${dayNum.format(d)}`)));
  month.selectedIndex = 1; fill();

  const status = h("p", { class: "upd-until", role: "status" });
  const resume = h("button", { class: "btn", hidden: true, onclick: () => pause("") }, icon("refresh"), t("Updates_Pause_Resume"));
  const box = h("section", { class: "panel upd-pause", "data-a": "pause" },
    h("header", { class: "panel-head" }, h("span", { class: "ico" }, icon("hourglass")),
      h("div", { class: "ttl" }, h("h2", { class: "panel-title" }, t("Updates_Pause_Title")), h("div", { class: "panel-sub fa" }, t("Updates_Pause_Sub")))),
    status,
    h("div", { class: "btn-row" }, ...PRESETS.map(([days, key]) => h("button", { class: "btn", onclick: () => pause(new Date(Date.now() + days * DAY).toISOString()) }, t(key))), resume),
    h("div", { class: "btn-row" }, h("span", {}, t("Updates_Pause_Date")), month, day, h("button", { class: "btn primary", onclick: () => pause(day.value) }, t("Updates_Pause_Go"))),
    h("p", { class: "upd-small" }, t("Updates_Pause_Note")));   // not "note": that folds into a "?", and this must be read before pressing

  let off = false;
  async function pause(until) {
    if (until && off && !await ask(t("Updates_Pause_WasOff"))) return;
    box.inert = true;
    try {
      const r = await call("tweaks.pause", { until });
      changed(r);
      toast(r.error ? t("Tweaks_Failed", t("Updates_Pause_Title"), r.error) : r.pausedUntil ? t("Updates_Paused_Until", full.format(new Date(r.pausedUntil))) : t("Updates_Resumed"), r.error ? "fail" : "ok");
    } catch (e) { toast(String(e.message || e), "fail"); }
    finally { box.inert = false; }
  }
  return {
    box,
    show(profile, until) {
      off = profile === "Disabled";
      status.textContent = until ? t("Updates_Paused_Until", full.format(new Date(until))) : t("Updates_Paused_None");
      resume.hidden = !until;
    },
  };
}

const PROFILES = [
  { id: "Recommended", cls: "p-upd-rec", ico: "check", key: "Updates_Recommended" },
  { id: "Default", cls: "p-upd-def", ico: "win", key: "Updates_Default" },
  { id: "Disabled", cls: "p-upd-off", ico: "alert", key: "Updates_Disabled" },
];

export function mount(el) {
  const plates = h("div", { class: "upd-plates" }), custom = h("p", { class: "banner", hidden: true }, t("Updates_Custom"));
  el.append(h("header", { class: "page-head" }, h("div", {}, h("h1", { class: "page-title" }, t("Nav_Updates")), h("p", { class: "page-lede" }, t("Updates_Lede")))),
    custom, plates);
  const pause = pauseBox(render);
  el.append(pause.box, h("p", { class: "upd-foot" }, icon("refresh"), t("Updates_Note")));

  function render({ update: current, pausedUntil }) {
    pause.show(current, pausedUntil);
    custom.hidden = current !== "Custom";
    plates.replaceChildren(...PROFILES.map((p, i) => {
      const on = current === p.id;
      const btn = h("button", { class: `btn ${p.id === "Recommended" ? "primary" : p.id === "Disabled" ? "stop" : ""}`, disabled: on, onclick: () => apply(p, btn) }, t(`${p.key}_Apply`));
      return h("section", { class: `panel upd ${p.cls} ${on ? "current" : ""}`, style: { "--i": i } },
        h("header", { class: "panel-head" }, h("span", { class: "ico" }, icon(p.ico)),
          h("div", { class: "ttl" }, h("h2", { class: "panel-title" }, t(p.key)), h("div", { class: "panel-sub fa" }, t(`${p.key}_Sub`))),
          on ? h("span", { class: "pill run" }, t("Updates_Current")) : null),
        h("ul", { class: "upd-points" }, t(`${p.key}_Points`).split("\n").map((line) => h("li", {}, line))),
        h("p", { class: "upd-small" }, t(`${p.key}_Foot`)),
        h("div", { class: "btn-row" }, btn));
    }));
  }
  async function apply(p, btn) {
    if (p.id === "Disabled" && !await ask(t("Updates_ConfirmDisable"))) return;
    btn.disabled = true;
    try {
      const r = await call("tweaks.update", { profile: p.id });
      render(r);
      toast(r.error ? t("Tweaks_Failed", t(p.key), r.error) : t("Updates_Done", t(p.key)), r.error ? "fail" : "ok");
    } catch (e) { toast(String(e.message || e), "fail"); btn.disabled = false; }
  }
  call("tweaks.state").then(render);
}
