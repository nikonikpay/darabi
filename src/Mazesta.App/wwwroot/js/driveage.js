// The used-drive check on the storage page: a button reads every drive's own counters and says, drive by drive, whether it is new, doubtful or
// used - the verdict first, then each counter with its value, the limit for a new drive and its own mark. It only reads.
import { call } from "./bridge.js";
import { t } from "./i18n.js";
import { h, icon, toast } from "./ui.js";

const PILL = { New: "pass", Doubtful: "warn", Used: "fail", Unknown: "none" };

export function driveAgePanel() {
  const body = h("div", {});
  const run = h("button", { class: "btn primary", type: "button", "data-a": "drive-age", onclick: async () => {
    run.disabled = true; body.replaceChildren(h("p", { class: "caption" }, t("DriveAge_Running")));
    try { show(await call("drives.age")); } catch (e) { body.replaceChildren(); toast(String(e.message || e), "fail"); }
    run.disabled = false;
  } }, icon("check"), t("DriveAge_Run"));
  const show = (r) => body.replaceChildren(...(r.drives.length ? r.drives.map((d) => h("div", { class: "age-drive" },
    h("div", { class: "age-head" }, h("strong", { class: "lat" }, d.name), d.added ? h("span", { class: "pill run" }, icon("star"), t("DriveAge_Added") + " ", h("bdi", { class: "lat" }, d.added)) : null, h("span", { class: `pill ${PILL[d.verdict]}` }, t("DriveAge_Verdict_" + d.verdict))),
    h("p", { class: `age-lead ${PILL[d.verdict]}` }, t("DriveAge_Lead_" + d.verdict)),
    d.health === "Fail" ? h("p", { class: "bl-bad" }, t("DriveAge_Faulty")) : null,
    ...d.signals.map((s) => h("div", { class: "age-row" }, h("span", { class: "age-name" }, t("DriveAge_" + s.key)), h("span", { class: "num lat" }, s.value),
      h("span", { class: `pill ${PILL[s.verdict]}` }, t("DriveAge_Verdict_" + (s.key === "Life" && s.verdict === "New" ? "Healthy" : s.verdict))), h("span", { class: "caption" }, t("DriveAge_Limit") + " ", h("bdi", { class: "lat" }, s.limit)))))) : [h("p", { class: "chk-text" }, t("DriveAge_Empty"))]));
  return h("section", { class: "panel bl-panel", "data-a": "driveage" },
    h("header", { class: "panel-head" }, h("span", { class: "ico" }, icon("drive")),
      h("div", { class: "ttl" }, h("h2", { class: "panel-title" }, t("DriveAge_Title")), h("div", { class: "panel-sub fa" }, t("DriveAge_Sub")))),
    h("p", { class: "caption" }, t("DriveAge_Note")), h("div", { class: "btn-row" }, run), body);
}
