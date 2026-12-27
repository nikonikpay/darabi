// The home page's machine: the open tower in 3D, or the laptop when it is one (a click on its screen, keyboard and so on opens that part's check), each live readout wired to the part it measures. A part and its readout open the same page. Under it,
// the questions people come with, each leading to the page that answers it.
import { h, icon } from "./ui.js";
import { t } from "./i18n.js";
import { go } from "./app.js";
import { mark } from "./search.js";
import { model3d } from "./model3d.js";
import { call } from "./bridge.js";
import { rigLights } from "./rig-lights.js";
import { rigKind, rigName, partName, openPart } from "./laptop-parts.js";

const S = (tag, a = {}, ...kids) => { const el = document.createElementNS("http://www.w3.org/2000/svg", tag); for (const [k, v] of Object.entries(a)) el.setAttribute(k, v); el.append(...kids); return el; };
const open = (page, box) => { go(page); if (box) mark(box); };

/// tiles: { cpu, gpu, ram, net, storage }, the page's own live tiles (any may be missing); boardName: the element that holds the board's name.
export function machine(tiles, boardName) {
  const wires = S("svg", { class: "mz-wires", "aria-hidden": "true" }), host = h("div", { class: "mz-3d" }), left = h("div", { class: "mz-col" }), right = h("div", { class: "mz-col end" }), nodes = [];
  const show = (part) => { for (const n of nodes) { const on = !!part && n.part === part; n.el.classList.toggle("on", on); n.g.classList.toggle("on", on); } };
  const lit = (part) => { show(part); host.light?.(part === "net" ? null : part); };
  const door = (cls, label, ic, word, foot, act) => h("button", { type: "button", class: `tile ${cls}`, onclick: act }, h("div", { class: "tile-head" }, h("span", {}, label), icon(ic)), h("div", { class: "tile-word" }, word), foot ? h("div", { class: "tile-foot" }, foot) : null);
  // each readout stands on the side of the case its part is on, so no wire crosses another
  const add = (col, part, el) => {
    if (!el) return;
    const g = S("g", {}, S("path"), S("circle", { r: 4 })); wires.append(g); nodes.push({ part, el, g, end: col === right }); col.append(el);
    for (const ev of ["pointerenter", "focus"]) el.addEventListener(ev, () => lit(part));
    for (const ev of ["pointerleave", "blur"]) el.addEventListener(ev, () => lit(null));
  };
  add(right, "cpu", tiles.cpu); add(right, "storage", tiles.storage); add(right, "gpu", tiles.gpu);
  if (tiles.gpu) add(right, "gpu", door("p-gpufan", t("Tuning_Tab_Fan"), "fan", t("Home_GpuCurve"), null, () => open("tuning", "fancurve")));
  add(left, "ram", tiles.ram); add(left, "fans", door("p-fans", t("Nav_Fans"), "fan", t("Home_Fans"), null, () => go("fans")));
  add(left, "board", door("p-board", t("Web_Kind_Motherboard"), "board", t("Home_Board"), boardName, () => open("system", "board"))); add(left, "net", tiles.net);
  const laptop = rigKind() === "laptop", idle = t(laptop ? "Home_Hint_Laptop" : "Home_Hint"), hint = h("p", { class: "mz-hint gl", role: "status" }, idle);
  const el = h("section", { class: "mz-stage", "data-a": "machine" }, host, wires, left, right, hint);
  // each wire: from its readout's edge to the part's place on the picture, as it stands in this frame. Everything is measured first and written after, so a frame lays out once. A laptop is closed: its parts are inside and the one wire left, to the vents, would cross the screen.
  const frame = (project) => {
    const box = el.getBoundingClientRect(), pic = host.getBoundingClientRect(); if (!box.width) return;
    const at = nodes.map((n) => [laptop ? null : project(n.part), n.el.getBoundingClientRect()]);
    nodes.forEach((n, i) => {
      const [p, r] = at[i]; n.g.style.display = p ? "" : "none"; if (!p) return;
      // the stage keeps one direction (the case does not turn with the language); the board's middle is behind the M.2 drive
      const x0 = (n.end ? r.right : r.left) - box.left, y0 = r.top + r.height / 2 - box.top, x1 = pic.left - box.left + (p[0] + (n.part === "board" ? .13 : 0)) * pic.width, y1 = pic.top - box.top + p[1] * pic.height;
      n.g.firstChild.setAttribute("d", `M${x0} ${y0}H${x0 + (n.end ? 1 : -1) * 34}L${x1} ${y1}`); n.g.lastChild.setAttribute("cx", x1); n.g.lastChild.setAttribute("cy", y1);
    });
  };
  let light = () => null;
  const asNode = (part) => part === "exhaust" ? "fans" : part;   // the rear fan stands for the case fans
  model3d(host, rigKind(), { name: rigName(), onPick: (part) => { if (laptop) return openPart(part); const n = nodes.find((x) => x.part === asNode(part)); if (n) n.el.click(); else go("lights"); }, onHover: (part) => { show(asNode(part)); if (laptop) hint.textContent = partName(part) || idle; }, onFrame: frame, colors: (lane, seconds) => light(lane, seconds) });
  // the lights as they are set: asked again soon while they are still being looked for, and now and then after that, since the tray's menu changes them too
  let seen = "", empty = 0;
  (async function ask() {
    let wait = seen ? 15000 : 2500;
    if (!seen || !document.hidden && document.getElementById("app")?.dataset.visible !== "false") try {
      const s = await call("rgb.look"), now = JSON.stringify(s); wait = s.waiting || s.connected && !s.devices.length && empty++ < 12 ? 2500 : 15000;   // the server answers before it has found the parts
      if (now !== seen) { seen = now; light = rigLights(s.connected ? s.devices : null, null, laptop); host.desk?.(light.desk); host.redraw?.(); }
    } catch { /* the picture keeps the lights it has */ }
    if (host.isConnected) setTimeout(() => host.isConnected && ask(), wait);
  })();
  return el;
}

export function problems() {
  const row = (ic, words, page, box, cls = "") => h("button", { type: "button", class: cls, onclick: () => open(page, box) }, h("span", { class: "hh-ico" }, icon(ic)), words, icon("chevronend"));
  return h("section", { class: "mz-help", "data-a": "problems" }, h("h2", {}, t("Home_Help_Title")), h("div", { class: "hh-list" },
    row("fan", t("Home_P_Heat"), "fans"), row("gamepad", t("Home_P_Lag"), "play", "gameboost"), row("net", t("Home_P_Net"), "tools", "netfix"), row("alert", t("Home_P_Blue"), "tests"),
    row("stopwatch", t("Home_P_Boot"), "autorun"), row("pulse", t("Home_P_Used"), "checkup"), row("drive", t("Home_P_Drive"), "storage", "driveage"), row("pulse", t("Home_P_Full"), "checkup", null, "hh-cta")));
}
