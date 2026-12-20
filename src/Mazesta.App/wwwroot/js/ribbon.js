// The band at the top of a part's page, as the design has it: the page's mark, its title and lede, and the part as a 3D model that turns when dragged
// (model3d.js). The page keeps its own head (its buttons stay); only its title and lede move up here.
import { h, icon } from "./ui.js";
import { t } from "./i18n.js";
import { model3d } from "./model3d.js";
import { nameOf, socketOf } from "./hybrid.js";

// page id -> [model, the part whose name goes on it, the mark]
const KIND = { cpu: ["cpu", "Cpu", "cpu"], gpu: ["gpu", "Gpu", "gpu"], ram: ["ram", "Memory", "ram"], fans: ["fan", null, "fan"], system: ["board", null, "board"], drivers: ["board", null, "board"],
  apps: ["cpu", "Cpu", "apps"], games: ["gpu", "Gpu", "gamepad"], play: ["gpu", "Gpu", "gamepad"] };

export function ribbon(el, id, name) {
  const k = KIND[id]; if (!k) return;
  const head = el.querySelector(":scope > .page-head"), title = head?.querySelector("h1")?.textContent || name, lede = head?.querySelector(".page-lede")?.textContent;
  if (!title) return;
  const who = k[1] ? nameOf(k[1])?.name || "" : "";
  const orbit = h("div", { class: "orbit" }, h("small", {}, t("Hy_Orbit")));
  model3d(orbit, k[0], { name: who, ram: who, socket: socketOf(who) });
  el.prepend(h("div", { class: "ribbon" }, h("span", { class: "rb-ico" }, icon(k[2])), h("div", {}, h("h1", {}, title), lede ? h("p", {}, lede) : null), orbit));
  head?.classList.add("rb-head");
}
