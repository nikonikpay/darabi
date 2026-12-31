// The search: a word finds a page, or a box on a page (the same [data-a] marks the assistant points at), and a click or Enter goes there
// and marks it. It searches the names the page itself shows (the string table), so it follows the language; nothing is typed in twice.
import { t } from "./i18n.js";
import { h, icon } from "./ui.js";
import { boot, TAB_ICON } from "./app.js";
import { call } from "./bridge.js";

// [page, box mark, name key] - a box on a page; the pages themselves are added from the page list.
const BOXES = [
  ["dashboard", "machine", "Home_Machine_Title"], ["dashboard", "problems", "Home_Help_Title"],
  ["tests", "exit", "Exit_Title"],
  ["storage", "driveage", "DriveAge_Title"], ["storage", "cable", "Web_Storage_CableFixed"], ["storage", "bitlocker", "BitLocker_Title"], ["tools", "dns", "Dns_Title"], ["tools", "netfix", "NetFix_Title"], ["play", "gameboost", "GameBoost_Title"], ["play", "power", "Gaming_PowerPlan"], ["play", "gamemode", "Gaming_GameMode"],
  ["tools", "crashes", "Bsod_Title"], ["tools", "latency", "Lat_Title"], ["tools", "repair", "Tools_Repair"], ["tools", "cleanup", "Tools_Windows"], ["tools", "hibernate", "Tools_Hib_Title"], ["tools", "vm", "Tools_Vm_Title"], ["tools", "hosts", "Tools_Hosts_Title"], ["tools", "search", "Files_Search_Title"], ["tools", "space", "Files_Space_Title"], ["tools", "duplicates", "Files_Dup_Title"], ["tools", "locks", "Files_Lock_Title"], ["tools", "images", "Files_Img_Title"], ["tools", "rename", "Files_Ren_Title"], ["tools", "color", "Files_Color_Title"], ["tools", "mixer", "Files_Mixer_Title"], ["tools", "wheel", "Files_Wheel_Title"], ["tools", "convert", "Files_Convert_Title"],
  ["updates", "pause", "Updates_Pause_Title"],
  ["tuning", "curve", "Tuning_Curve_Title"], ["tuning", "fancurve", "Tuning_FanCurve_Title"], ["tuning", "profiles", "Tuning_Profiles"], ["tuning", "rules", "Tuning_Rules_Title"], ["tuning", "scene", "Tuning_SceneTest_Title"], ["ram", "memory", "Tuning_Memory"],["benchmarks", "bench.cpu.render.multi", "Bench_Render_Multi"], ["benchmarks", "bench.cpu.blast", "Bench_Blast"], ["benchmarks", "bench.cpu.water", "Bench_Water"], ["benchmarks", "bench.gpu.fur", "Bench_Gpu_Fur"], ["checks", "send", "Checks_Send_Title"], ["checks", "usb", "Checks_Usb"],
  ["fans", "fans", "Fans_Profiles_Title"], ["lights", "rgb", "Rgb_Title"], ["lights", "cooler", "Cooler_Test_Title"], ["settings", null, "Settings_DataFolder"], ["settings", "mcp", "Mcp_Title"], ["settings", "keys", "Settings_Keys_Title"], ["settings", null, "Settings_Tray_Section"], ["appupdate", null, "AppUpd_Version"],
  ["drivers", null, "Drivers_Board_Title"], ["drivers", "backup", "Drivers_Backup_Title"], ["drivers", null, "Drivers_Gpu_Title"], ["drivers", null, "Drivers_Wu_Title"], ["tweaks", null, "Tweaks_Essential"], ["tweaks", null, "Tweaks_Advanced"],
  ["wallpaper", "screens", "Wp_Screens_Title"], ["wallpaper", "library", "Wp_Library_Title"], ["wallpaper", "settings", "Wp_Settings_Title"],
  ["wake", "devices", "Wake_Dev_Title"], ["wake", "timers", "Wake_Timers_Title"], ["wake", "wol", "Wake_Net_Title"], ["wake", "lastwake", "Wake_Last_Title"], ["autorun", "services", "Autorun_Svc_Title"], ["autorun", "startup", "Autorun_Start_Title"],
];
const DIGITS = { "۰": 0, "۱": 1, "۲": 2, "۳": 3, "۴": 4, "۵": 5, "۶": 6, "۷": 7, "۸": 8, "۹": 9 };
export const norm = (s) => String(s).toLowerCase().replace(/[۰-۹]/g, (c) => DIGITS[c]).replace(/ي/g, "ی").replace(/ك/g, "ک").replace(/[‌\s]+/g, " ").trim();

export function mark(target, tries = 0) {
  const el = document.querySelector(`#stage [data-a="${CSS.escape(target)}"]`);
  if (!el) { if (tries < 30) setTimeout(() => mark(target, tries + 1), 100); return; }
  el.closest("details")?.setAttribute("open", "");
  el.dispatchEvent(new Event("reveal", { bubbles: true }));   // a page that shows one section at a time (GPU tuning) switches to the one holding the box
  el.scrollIntoView({ block: "center", behavior: "smooth" });
  el.classList.remove("flash"); void el.offsetWidth; el.classList.add("flash"); setTimeout(() => el.classList.remove("flash"), 3200);
}

// The search is one box over the page, opened from the side bar or with Ctrl+K: every page and box at first, fewer with each letter.
let box = null, draw = null;
export function toggleSearch() { if (!box) return; if (box.open) { box.close(); return; } box.firstChild.value = ""; draw(); box.showModal(); box.firstChild.focus(); }

export function searchBox(pages, go) {
  const input = h("input", { class: "field", type: "search", role: "combobox", "aria-expanded": "true", "aria-controls": "pal-list", placeholder: t("Pal_Hint"), "aria-label": t("Nav_Search"), autocomplete: "off", spellcheck: false });
  const list = h("div", { class: "pal-list", id: "pal-list", role: "listbox", "aria-label": t("Nav_Search") });
  let at = 0, coolerThere = false;
  call("cooler.state").then((s) => { coolerThere = s.found || !boot.laptop; }).catch(() => {});   // on a laptop the cooler's box is there only with such a cooler
  const entries = () => [...pages.map((p) => ({ page: p.id, target: null, name: t(p.key) })),
    ...BOXES.filter(([page, target]) => pages.some((p) => p.id === page) && (target !== "send" || boot.staff) && (target !== "memory" || !boot.laptop) &&(target !== "cooler" || coolerThere)).map(([page, target, key]) => ({ page, target, name: t(key), where: t(pages.find((p) => p.id === page).key) }))];
  const point = (i) => { const all = list.querySelectorAll("button"); if (!all.length) return; at = (i + all.length) % all.length; all.forEach((b, k) => b.setAttribute("aria-selected", String(k === at))); input.setAttribute("aria-activedescendant", all[at].id); all[at].scrollIntoView({ block: "nearest" }); };
  draw = () => {
    const q = norm(input.value), found = entries().filter((e) => norm(e.name).includes(q));
    list.replaceChildren(...found.map((e, i) => h("button", { type: "button", role: "option", id: `pal-${i}`, tabindex: "-1", onclick: () => { box.close(); go(e.page); if (e.target) mark(e.target); } },
      h("span", { class: "hh-ico" }, icon(TAB_ICON[e.page] || (e.page === "dashboard" ? "home" : "doc"))), h("span", {}, e.name), e.where ? h("small", {}, e.where) : null)));
    if (!found.length) { list.append(h("p", { class: "caption" }, t("Nav_Search_None"))); input.removeAttribute("aria-activedescendant"); }
    point(0);
  };
  input.addEventListener("input", draw);
  input.addEventListener("keydown", (e) => {
    if (e.key === "ArrowDown") { e.preventDefault(); point(at + 1); } else if (e.key === "ArrowUp") { e.preventDefault(); point(at - 1); }
    else if (e.key === "Enter") { e.preventDefault(); list.querySelectorAll("button")[at]?.click(); }
  });
  box?.remove(); box = h("dialog", { class: "pal", "aria-label": t("Nav_Search"), onclick: (e) => { if (e.target === box) box.close(); } }, input, list);
  document.body.append(box);
  return h("div", { class: "index-search" }, icon("search"), h("button", { class: "field", type: "button", title: `${t("Nav_Search")} · Ctrl+K`, "aria-label": t("Nav_Search"), onclick: toggleSearch }, h("span", {}, t("Nav_Search")), h("kbd", {}, "Ctrl K")));
}
