// The drivers page's backup box: every driver into one file, and back from that file's path on a fresh Windows.
import { call, on } from "./bridge.js";
import { t, fa } from "./i18n.js";
import { h, icon, toast, ask } from "./ui.js";
import { box } from "./groups.js";

export function driverBackupPanel(i) {
  const body = h("div", {}), path = h("input", { class: "field lat", type: "text", dir: "ltr", spellcheck: false, placeholder: "D:\\Drivers.zip", "aria-label": t("Drivers_Backup_Path"), style: { flex: "1 1 260px" } });
  const status = h("div", { "aria-live": "polite" });
  const guard = (fn) => async () => { try { await fn(); } catch (e) { toast(String(e.message || e), "fail"); } };
  const save = h("button", { class: "btn primary", onclick: guard(async () => render(await call("driverbackup.save"))) }, icon("drive"), t("Drivers_Backup_Save"));
  const pick = h("button", { class: "btn quiet", onclick: guard(async () => { const f = await call("driverbackup.pick"); if (f) path.value = f; }) }, icon("folder"), t("Drivers_Backup_Pick"));
  const restore = h("button", { class: "btn", onclick: guard(async () => {
    const x = await call("driverbackup.look", { path: path.value });
    const lines = [t("Drivers_Backup_Confirm", fa(x.count), x.computer, x.date), x.other ? t("Drivers_Backup_Other", x.board) : ""].filter(Boolean).join(" ");
    if (await ask(lines)) render(await call("driverbackup.restore", { path: x.path }));
  }) }, icon("update"), t("Drivers_Backup_Restore"));
  const stop = h("button", { class: "btn stop", onclick: () => call("driverbackup.cancel") }, icon("stop"), t("Test_Cancel"));
  body.append(h("div", { class: "btn-row" }, save), h("p", { class: "note" }, t("Drivers_Backup_SaveNote")), h("div", { class: "btn-row" }, path, pick, restore), h("p", { class: "note" }, t("Drivers_Backup_RestoreNote")), status);
  const size = (b) => (b >= 1e9 ? `${(b / 1e9).toFixed(1)} GB` : `${Math.round(b / 1e6)} MB`);
  function render(s) {
    const busy = s.state === "saving" || s.state === "restoring"; save.disabled = restore.disabled = pick.disabled = busy;
    if (busy) {
      const bar = h("div", { class: "progress" }, h("i")); bar.firstChild.style.setProperty("--p", s.part);
      status.replaceChildren(h("p", { class: "msg" }, s.step ? t(`Drivers_Backup_Step_${s.step}`, fa(Math.round(s.part * 100))) : t("Drivers_Checking")), bar, h("div", { class: "btn-row" }, stop));
    } else if (s.state === "saved") status.replaceChildren(h("p", { class: "msg ok" }, t("Drivers_Backup_Saved", fa(s.count), size(s.bytes))), h("p", { class: "caption lat", dir: "ltr" }, s.file));
    else if (s.state === "restored") status.replaceChildren(h("p", { class: `msg ${s.failed.length ? "fail" : "ok"}` }, t("Drivers_Backup_Restored", fa(s.used), fa(s.spare), fa(s.failed.length))),
      s.failed.length ? h("ul", { class: "drv-list" }, s.failed.map((f) => h("li", {}, h("span", { class: "lat" }, `${f.name} (${f.code})`)))) : "", s.reboot ? h("p", { class: "banner" }, t("Drivers_Reboot")) : "");
    else if (s.state === "failed") status.replaceChildren(h("p", { class: "msg fail" }, s.error)); else status.replaceChildren();
  }
  call("driverbackup.state").then(render).catch(() => {});
  return { panel: box({ kind: "Storage", ico: "drive", a: "backup", title: t("Drivers_Backup_Title"), sub: t("Drivers_Backup_Sub"), body, wide: true, i }), off: on("driverbackup", render) };
}
