// The band at the top of a part's page, as the design has it: the page's mark, its title and lede, and the part as a 3D model that turns when dragged
// (model3d.js). The page keeps its own head (its buttons stay); only its title and lede move up here.
import { h, icon } from "./ui.js";
import { t } from "./i18n.js";
import { model3d } from "./model3d.js";
import { nameOf, socketOf } from "./hybrid.js";

// page id -> [model, the part whose name goes on it, the mark]
const KIND = { cpu: ["cpu", "Cpu", "cpu"], gpu: ["gpu", "Gpu", "gpu"], ram: ["ram", "Memory", "ram"], fans: ["fan", null, "fan"], system: ["board", null, "board"], drivers: ["board", null, "board"],
  apps: ["cpu", "Cpu", "apps"], games: ["gpu", "Gpu", "gamepad"], play: ["gpu", "Gpu", "gamepad"],
  // pages with no part to show: the band without a model
  ai: [null, null, "sparkle"], tools: [null, null, "win"], checkup: [null, null, "pulse"], checks: [null, null, "check"], monitoring: [null, null, "chart"], settings: [null, null, "gear"],
  messages: [null, null, "chat"], help: [null, null, "bulb"], network: ["modem", null, "net"], storage: ["drive", null, "drive"], wallpaper: [null, null, "layers"], tweaks: [null, null, "sliders"],
  trend: [null, null, "chart"], wake: [null, null, "clock"], autorun: [null, null, "play"], shield: [null, null, "shield"], updates: [null, null, "update"], appupdate: [null, null, "update"], overlay: [null, null, "overlay"] };

export function ribbon(el, id, name) {
  const k = KIND[id]; if (!k) return;
  const head = el.querySelector(":scope > .page-head"), title = head?.querySelector("h1")?.textContent || name, lede = head?.querySelector(".page-lede")?.textContent;
  if (!title) return;
  const who = k[1] ? nameOf(k[1])?.name || "" : "";
  const orbit = k[0] ? h("div", { class: "orbit" }, h("small", {}, t("Hy_Orbit"))) : null;
  if (orbit) model3d(orbit, k[0], { name: who, ram: who, socket: socketOf(who) });
  el.prepend(h("div", { class: k[0] ? "ribbon" : "ribbon flat" }, h("span", { class: "rb-ico" }, icon(k[2])), h("div", {}, h("h1", {}, title), lede ? h("p", {}, lede) : null), orbit));
  head?.classList.add("rb-head");
}
