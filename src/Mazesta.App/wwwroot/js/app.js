// The shell: boot from the host, the numbered index (Ctrl+1 … Ctrl+9 open the families, so the numbers carry meaning), the stage where one
// page lives at a time, the assistant's column beside it (assistant.js; it stays while the pages change), and the status band. A page is a module exporting mount(el) that returns an unmount function.
import { ribbon } from "./ribbon.js";
import { call, on, live } from "./bridge.js";
import { setStrings, t, fa } from "./i18n.js";
import { setUnits } from "./format.js";
import { loadHardware } from "./store.js";
import { h, clear, icon, toast } from "./ui.js";
import { LOGO_VIEWBOX, LOGO_PATHS } from "./logo.js";
import { searchBox, mark as markBox } from "./search.js";
import { isLocked, lockedPage, startAccess } from "./access.js";
import { isLight, setTheme } from "./theme.js";

export const PAGES = [
  { id: "dashboard", key: "Nav_Dashboard", load: () => import("./pages/dashboard.js") },
  { id: "monitoring", key: "Nav_Monitoring", load: () => import("./pages/monitoring.js") },
  { id: "tests", key: "Nav_Tests", load: () => import("./pages/tests.js") },
  { id: "system", key: "Nav_SystemInfo", load: () => import("./pages/system.js") },
  { id: "benchmarks", key: "Nav_Benchmarks", load: () => import("./pages/benchmarks.js") },
  { id: "checkup", key: "Nav_Checkup", load: () => import("./pages/checkup.js") },
  { id: "apps", key: "Nav_Apps", load: () => import("./pages/apps.js") },
  { id: "games", key: "Nav_Games", load: () => import("./pages/games.js") },
  { id: "ai", key: "Nav_Ai", load: () => import("./pages/ai.js") },
  { id: "checks", key: "Nav_Checks", load: () => import("./pages/checks.js") },
  { id: "gpu", key: "Nav_Gpu", load: () => import("./pages/component.js"), arg: "Gpu" },
  { id: "cpu", key: "Nav_Cpu", load: () => import("./pages/component.js"), arg: "Cpu" },
  { id: "network", key: "Nav_Network", load: () => import("./pages/component.js"), arg: "Network" },
  { id: "ram", key: "Dashboard_Ram", load: () => import("./pages/component.js"), arg: "Memory" },
  { id: "storage", key: "Nav_Storage", load: () => import("./pages/component.js"), arg: "Storage" },
  { id: "overlay", key: "Nav_Overlay", load: () => import("./pages/overlay.js") },
  { id: "tuning", key: "Nav_Tuning", load: () => import("./pages/tuning.js") },
  { id: "lights", key: "Nav_Lights", load: () => import("./pages/lights.js") },
  { id: "fans", key: "Nav_Fans", load: () => import("./pages/fans.js") },
  { id: "play", key: "Nav_Gaming", load: () => import("./pages/play.js") },
  { id: "help", key: "Nav_Help", load: () => import("./pages/help.js") },
  { id: "tools", key: "Nav_WindowsTools", load: () => import("./pages/tools.js") },
  { id: "wallpaper", key: "Nav_Wallpaper", load: () => import("./pages/wallpaper.js") },
  { id: "tweaks", key: "Nav_Tweaks", load: () => import("./pages/tweaks.js") },
  { id: "wake", key: "Nav_Wake", load: () => import("./pages/wake.js") },
  { id: "autorun", key: "Nav_Autorun", load: () => import("./pages/autorun.js") },
  { id: "shield", key: "Nav_Shield", load: () => import("./pages/shield.js") },
  { id: "updates", key: "Nav_Updates", load: () => import("./pages/updates.js") },
  { id: "drivers", key: "Nav_Drivers", load: () => import("./pages/drivers.js") },
  { id: "reports", key: "Nav_Reports", load: () => import("./pages/reports.js") },
  { id: "messages", key: "Nav_Messages", load: () => import("./pages/messages.js") },
  { id: "settings", key: "Nav_Settings", load: () => import("./pages/settings.js") },
  { id: "appupdate", key: "Nav_AppUpdate", load: () => import("./pages/appupdate.js") },
];

// The side bar has one entry per family; a family of several pages shows them as tabs at the top of each. Ctrl+1 … Ctrl+9 open the families.
// Which programs and AI models this computer runs is a family of its own (it is a question about the machine, not a test).
// The overlay and GPU tuning have entries of their own; Windows' tools (gaming and DNS among them), its tweaks and Windows Update share one.
// Monitoring and the parts are one family: every sensor with its charts first, then each part with its specifications and its own sensors.
export const FAMILIES = [
  { key: "Nav_Dashboard", icon: "home", pages: ["dashboard"] },
  { key: "Nav_Group_Hardware", icon: "pulse", pages: ["monitoring", "system", "cpu", "gpu", "ram", "storage", "network"] },
  { key: "Nav_Group_Tests", icon: "flask", pages: ["tests", "benchmarks", "checkup", "checks"] },
  { key: "Nav_Group_Apps", icon: "apps", pages: ["apps", "ai"] },
  { key: "Nav_Group_Gaming", icon: "gamepad", pages: ["play", "games", "overlay"] },
  { key: "Nav_Tuning", icon: "sliders", pages: ["tuning"] },
  { key: "Nav_Group_Lights", icon: "bolt", pages: ["lights", "fans"] },
  { key: "Nav_Group_Windows", icon: "win", pages: ["tools", "tweaks", "wallpaper", "wake", "autorun", "shield", "updates", "drivers"] },
  { key: "Nav_Reports", icon: "doc", pages: ["reports"] },
  { key: "Nav_Messages", icon: "mail", pages: ["messages"], badge: "messages" },
  { key: "Nav_Settings", icon: "gear", pages: ["settings", "appupdate"] },
  { key: "Nav_Help", icon: "doc", pages: ["help"] },
];
// each tab in a colour of its own (neighbours in a family never share one), so the tabs read as buttons, not a grey line
const TAB_HUE = { monitoring: "#4fd68a", system: "#d9ccb0", cpu: "#5ba8ff", gpu: "#ff7f6b", ram: "#35d0e0", storage: "#ff9a4d", network: "#ff78b9",
  tests: "#4fd68a", benchmarks: "#fdd400", checkup: "#5ba8ff", checks: "#35d0e0", apps: "#5ba8ff", ai: "#ff7f6b", play: "#fdd400", games: "#ff78b9", overlay: "#ff7f6b",
  lights: "#fdd400", fans: "#35d0e0", tools: "#5ba8ff", tweaks: "#ff7f6b", wallpaper: "#ff78b9", wake: "#fdd400", autorun: "#ff9a4d", shield: "#4fd68a", updates: "#35d0e0", drivers: "#ff78b9",
  settings: "#9fb6cf", appupdate: "#4fd68a" };
export const TAB_ICON = { autorun: "play",  monitoring: "pulse", ram: "ram", tests: "flask", benchmarks: "trophy", checkup: "check", ai: "chat", apps: "apps", games: "gamepad", play: "bolt", checks: "eye", system: "board", cpu: "cpu", gpu: "gpu", storage: "drive", network: "net", overlay: "overlay", tuning: "sliders", lights: "bulb", fans: "fan", tools: "wrench", tweaks: "layers", wallpaper: "play", wake: "bolt", shield: "shield", updates: "update", drivers: "board", settings: "gear", appupdate: "update" };
const familyOf = (id) => FAMILIES.find((f) => f.pages.includes(id)) || FAMILIES[0];
const lastInFamily = new Map();   // the page last open in each family, so its entry returns there

export const boot = {};
// ?still turns motion off, for screenshots taken while the page is not on screen (a hidden page runs its animations slowly).
const still = new URLSearchParams(location.search).has("still");
if (still) document.documentElement.dataset.still = "";
const app = document.getElementById("app"), stage = document.getElementById("stage"), index = document.getElementById("index"), band = document.getElementById("band"), asst = document.getElementById("asst");
let unmount = null, current = null, ready = false, shownLocked = false;   // shownLocked: the open page is the lock's panel

window.addEventListener("theme:changed", () => { const id = current?.id; if (id) { current = null; show(id); } });

export function go(id) { if (location.hash !== `#/${id}`) location.hash = `#/${id}`; else show(id); }

async function show(id) {
  const page = PAGES.find((p) => p.id === id) || PAGES[0];
  if (!ready || page === current) return;
  current = page;
  const family = familyOf(page.id); lastInFamily.set(family, page.id);
  for (const a of index.querySelectorAll("a[data-family]")) {
    if (+a.dataset.family === FAMILIES.indexOf(family)) a.setAttribute("aria-current", "page"); else a.removeAttribute("aria-current");
    a.href = `#/${lastInFamily.get(FAMILIES[+a.dataset.family]) || FAMILIES[+a.dataset.family].pages[0]}`;
  }
  const locked = isLocked(page.id, family.key);   // a menu or tab the shop has locked for accounts without Pro (never, today)
  const mod = locked ? null : await page.load();
  const swap = () => {
    unmount?.(); unmount = null;
    clear(stage); stage.scrollTop = 0;
    if (family.pages.length > 1) stage.append(h("nav", { class: "tabs", "aria-label": t(family.key) }, family.pages.map((id, i) => {
      const p = PAGES.find((x) => x.id === id);
      return h("a", { href: `#/${id}`, "aria-current": id === page.id ? "page" : null, style: { "--hue": TAB_HUE[id] || "var(--yellow)", "--i": i } },
        h("span", { class: "t-ico" }, icon(TAB_ICON[id] || "doc")), t(p.key), isLocked(id, family.key) ? h("span", { class: "lock-mark", title: t("Access_Locked") }, icon("lock")) : null);
    })));
    const el = h("div", { class: "page" }); stage.append(el);
    stage.style.setProperty("--tabs-h", `${stage.querySelector(".tabs")?.offsetHeight || 0}px`);
    shownLocked = locked;
    if (locked) el.append(lockedPage(boot)); else { unmount = mod.mount(el, page.arg) || null; ribbon(el, page.id, t(page.key)); }
    document.title = `${t(page.key)} — Mazesta`;
  };
  if (document.startViewTransition && !still && !document.hidden && !matchMedia("(prefers-reduced-motion: reduce)").matches) {
    const vt = document.startViewTransition(swap);
    vt.ready.catch(() => {}); vt.finished.catch(() => {});   // a transition the browser skips still runs the swap; its promises just reject
  } else swap();
}

export function logo() {
  const svg = document.createElementNS("http://www.w3.org/2000/svg", "svg");
  svg.setAttribute("viewBox", LOGO_VIEWBOX); svg.setAttribute("role", "img"); svg.setAttribute("aria-label", "Mazesta");
  for (const d of LOGO_PATHS) { const p = document.createElementNS("http://www.w3.org/2000/svg", "path"); p.setAttribute("d", d); svg.append(p); }
  return svg;
}

// The narrow bar (icons only) is a per-viewer convenience kept in the browser profile.
function setNav(mini) { app.dataset.nav = mini ? "mini" : ""; try { localStorage.setItem("mazesta.nav", mini ? "mini" : ""); } catch { /* not kept */ } }

// the side menu's entries each in a colour of their own, in the order of FAMILIES (neighbours never share one)
const MENU_HUE = ["#fdd400", "#4fd68a", "#5ba8ff", "#ff7f6b", "#ff78b9", "#ff9a4d", "#35d0e0", "#5ba8ff", "#d9ccb0", "#ff6b8a", "#9fb6cf", "#4fd68a"];

function renderIndex(info) {
  clear(index);
  // Until the viewer picks, the bar is open (the search and the page names show); only their own choice narrows it.
  let kept = null; try { kept = localStorage.getItem("mazesta.nav"); } catch { /* default */ }
  app.dataset.nav = kept === "mini" ? "mini" : "";
  const toggle = h("button", { class: "icon-btn nav-toggle", type: "button", title: t("Nav_Collapse"), "aria-label": t("Nav_Collapse"), onclick: () => setNav(app.dataset.nav !== "mini") }, icon("menu"));
  index.append(
    h("div", { class: "brand" }, h("img", { src: "img/logo.png", alt: "" }), h("div", {}, h("div", { class: "brand-word" }, logo()), h("div", { class: "brand-sub" }, "TEST SUITE")), toggle),
    searchBox(PAGES, go),
    h("ul", { class: "index-list" }, FAMILIES.map((f, i) => [
      i === 2 || i === 6 ? h("li", { class: "sep", role: "presentation" }) : null,
      h("li", {}, h("a", { href: `#/${lastInFamily.get(f) || f.pages[0]}`, "data-family": i, title: `${t(f.key)} · Ctrl+${i + 1}`, style: { "--hue": MENU_HUE[i % MENU_HUE.length], "--i": i },
        onclick: (e) => { e.preventDefault(); go(lastInFamily.get(f) || f.pages[0]); } },
        h("span", { class: "n-ico" }, icon(f.icon)), h("span", { class: "nm" }, t(f.key)), h("span", { class: "no", "aria-hidden": "true" }, icon("chevronend")))),
    ])),
    // The assistant lives in its own column at the other edge; this entry, right under the pages, opens and folds it from any page.
    h("button", { class: "index-asst", type: "button", title: `${t("Nav_Assistant")} · Ctrl+J`, onclick: () => window.dispatchEvent(new Event("assistant:toggle")) },
      icon("chat"), h("span", { class: "nm" }, t("Nav_Assistant"))),
    h("div", { class: "index-gap" }),
    // The shop's two desks, a box at the foot: one dialog with the numbers and the messengers.
    h("button", { class: "index-support", type: "button", onclick: () => import("./support.js").then((m) => m.openSupport(boot)) },
      h("span", { class: "sup-ico" }, icon("phone")), h("span", { class: "nm" }, h("b", {}, t("Support_Button")), h("small", {}, t("Support_Sub"))), h("span", { class: "sup-short" }, t("Support_Short"))),
    // The service job's number is Mazesta's own (its edition only): the users' edition has no such field.
    ...(info.staff ? [h("div", { class: "index-foot" },
      h("label", { for: "svc" }, t("Service_Number")),
      h("input", { id: "svc", class: "field lat", style: { width: "100%", textAlign: "left" }, maxlength: "40", value: info.serviceNumber || "",
        onchange: async (e) => { e.target.value = await call("app.setServiceNumber", { value: e.target.value }); } }))] : []));   // not null: append(null) writes the word "null"
}

function renderBand(info) {
  clear(band);
  const status = h("span", { id: "prov" }, info.provider.text);
  const interval = h("span", { id: "intv" }, t("Status_Interval", info.interval));
  const overlay = h("button", { class: "btn quiet", id: "ovl", title: t("Overlay_ToggleHint"), onclick: () => call("app.toggleOverlay") }, t("Overlay_Toggle"));
  const pause = h("button", { class: "btn quiet", id: "pause", onclick: async () => setPause(await call("app.togglePause")) }, t(info.paused ? "Status_Resume" : "Status_Pause"));
  const bench = h("span", { class: "pill run", id: "bench-mode", hidden: true, title: t("Web_Quiet_Text") }, t("Web_Quiet_Title"));
  const fa = info.language === "fa";
  const lang = live ? h("button", { class: "btn quiet", id: "lang", title: t("Settings_Language"), lang: fa ? "en" : "fa", onclick: async () => { await call("app.setLanguage", { value: fa ? "en" : "fa" }); location.reload(); } }, fa ? "English" : "فارسی") : null;
  // Both looks named, the open one lit.
  const pick = (light) => h("button", { type: "button", "aria-pressed": "false", "data-light": String(light), onclick: () => { setTheme(light); paintTheme(); } }, icon(light ? "sun" : "moon"), t(light ? "Theme_Light" : "Theme_Dark"));
  const theme = h("span", { class: "theme-seg", id: "theme", role: "group", title: t("Theme_Toggle"), "aria-label": t("Theme_Toggle") }, pick(false), pick(true));
  const paintTheme = () => { for (const b of theme.children) b.setAttribute("aria-pressed", String((b.dataset.light === "true") === isLight())); }; paintTheme();
  band.append(...[status, interval, bench, h("span", { class: "grow" }), live ? null : h("span", { class: "pill warn" }, t("Web_DemoData")), overlay, pause, theme, lang].filter(Boolean));
}
function setPause(p) { const b = document.getElementById("pause"); if (b) b.textContent = t(p ? "Status_Resume" : "Status_Pause"); }

// `closed` runs when the person closes it: a notice about the last session must not come back at every start.
function banner(text, link, closed) {
  if (!text) return;
  const el = h("div", { class: "banner", role: "status" }, h("span", { class: "grow" }, text),
    link ? h("button", { class: "btn", onclick: async () => { if (!(await call("app.installPawnIo"))) call("app.openLink", { key: link }); } }, t("Banner_InstallPawnIoManual")) : null,
    link ? h("button", { class: "btn quiet", onclick: () => call("app.openLink", { key: link }) }, t("Banner_InstallPawnIo")) : null,
    h("button", { class: "btn quiet", onclick: () => { el.remove(); closed?.(); }, "aria-label": "close" }, icon("x")));
  stage.before(el); el.style.gridColumn = "2";
  app.style.gridTemplateRows = "auto 1fr auto"; index.style.gridRow = asst.style.gridRow = "1 / 4"; stage.style.gridRow = "2"; band.style.gridRow = "3";
  return el;
}

// A family whose pages are all locked shows a lock in the side bar. (Nothing is locked today: this changes nothing on screen.)
function markLocks() {
  FAMILIES.forEach((f, i) => {
    const a = index.querySelector(`a[data-family="${i}"]`); if (!a) return;
    a.querySelector(".lock-mark")?.remove();
    if (f.pages.every((id) => isLocked(id, f.key))) a.append(h("span", { class: "lock-mark", title: t("Access_Locked") }, icon("lock")));
  });
}
// The open page is drawn again only when the answer concerns it (it got locked or unlocked, or the lock's panel is showing and its text or account changed):
// otherwise a check with the site would blank the page under the user's hands.
function onAccess() {
  markLocks();
  if (!ready || !current || (!shownLocked && !isLocked(current.id, familyOf(current.id).key))) return;
  const id = current.id; current = null; show(id);
}

async function start() {
  const info = await call("app.boot");
  Object.assign(boot, info);
  setStrings(info.strings, info.rtl, info.language);
  setUnits(info.units);
  await startAccess(onAccess);
  renderIndex(info); renderBand(info); markLocks();
  import("./tips.js").then((m) => m.startTips(stage)).catch((e) => report(String(e && e.stack || e)));   // long explanations fold into a "?"
  if (info.banner) banner(info.banner, null, () => call("app.dismissBreak").catch(() => {}));
  // The assistant's column: loaded after the strings, apart from the pages (it imports the shell back for go()).
  import("./assistant.js").then((m) => m.mountAssistant(app, asst)).catch((e) => report(String(e && e.stack || e)));
  on("provider", (p) => {
    const el = document.getElementById("prov"); if (el) el.textContent = p.text;
    if (p.state === "Degraded" || p.state === "Failed") banner(t(p.state === "Degraded" ? "Banner_ProviderDegraded" : "Banner_ProviderFailed", p.reason || ""), p.pawnIo ? "pawnio" : null);
    if (!["Ready", "Degraded", "Failed"].includes(p.state)) return;
    if (!ready) whenReady(); else if (slow) lateScan();
  });
  on("engine", (e) => setPause(e.paused));
  on("interval", (s) => { const el = document.getElementById("intv"); if (el) el.textContent = t("Status_Interval", s); });
  on("overlay", (v) => document.getElementById("ovl")?.classList.toggle("primary", v));
  on("visibility", (v) => { app.dataset.visible = String(v); });
  // While a benchmark runs the host sends no live data and the page stands still: only the run's progress moves.
  const quiet = (q) => { app.dataset.bench = q ? "on" : "off"; document.getElementById("bench-mode")?.toggleAttribute("hidden", !q); };
  on("quiet", quiet); call("app.quiet").then(quiet).catch(() => {});
  on("toast", (m) => toast(m.text, m.kind));
  // Explorer's right-click entries (what holds it open, make pictures smaller, rename together): the host has the files; the tools page opens at that box with them
  const shell = async () => {
    const list = await call("files.pending").catch(() => null);
    if (!list?.length) return;
    (await import("./pages/files.js")).shellFiles(list);
    go("tools"); markBox({ lock: "locks", resize: "images", rename: "rename" }[list[list.length - 1].tool]);
  };
  on("shellfiles", shell); shell();
  // A new release on the site marks the settings entry (the app update page is there); the host checks once, a while after start-up.
  const mark = (u) => index.querySelector(`a[data-family="${FAMILIES.length - 1}"]`)?.classList.toggle("has-update", ["Available", "Ready"].includes(u?.state));
  on("upd", mark); call("upd.state").then(mark).catch(() => {});
  // The shop's messages: the entry is marked while one is unread (the dashboard's button shows the count).
  const unread = (s) => { boot.unread = s.unread; index.querySelector(`a[data-family="${FAMILIES.findIndex((f) => f.pages.includes("messages"))}"]`)?.classList.toggle("has-update", s.unread > 0); };
  on("messages", unread); call("messages.state").then(unread).catch(() => {});
  if (info.updated) toast(t("AppUpd_Done", info.version));
  if (info.welcome) welcome();
  import("./failures.js").then((m) => m.start(boot)).catch((e) => report(String(e && e.stack || e)));
  import("./testdone.js").then((m) => m.start(boot)).catch((e) => report(String(e && e.stack || e)));
  import("./updatenotice.js").then((m) => m.start(boot)).catch((e) => report(String(e && e.stack || e)));
  // The pages read the hardware list once; they wait until the sensor scan has settled, as the WPF edition does.
  if (await call("app.navReady")) whenReady();
  else bootCard(info.provider.text);
}

// Once, at the first start after installing: thanks and a word on where to begin.
function welcome() {
  const d = h("dialog", { class: "upd-dialog", "aria-labelledby": "welcome-title" },
    h("div", { class: "upd-box welcome-box" },
      h("img", { class: "welcome-logo", src: "img/logo.png", alt: "Mazesta" }),
      h("h2", { class: "upd-title", id: "welcome-title" }, t("Welcome_Title")),
      h("p", {}, t("Welcome_Text")),
      h("div", { class: "btn-row" }, h("button", { class: "btn primary", type: "button", onclick: () => { d.close(); d.remove(); } }, t("Welcome_Start")))));
  d.addEventListener("close", () => { d.remove(); call("app.welcomed").catch(() => {}); });
  document.body.append(d); d.showModal();
}

// The first sensor scan takes a minute on an older machine: the card says what is happening and counts the seconds, so it never looks hung.
let bootTimer = 0;
function bootCard(status) {
  const card = document.getElementById("boot"); if (!card) return;
  const secs = h("span", { class: "boot-secs lat" }), prov = h("p", { class: "boot-prov", id: "boot-prov" }, status || "");
  card.append(h("h2", { class: "boot-title" }, t("Web_Boot_Title")), h("p", { class: "boot-text" }, t("Web_Boot_Sensors")), prov, secs);
  const start = Date.now();
  const tick = () => { secs.textContent = t("Web_Boot_Elapsed", fa(String(Math.floor((Date.now() - start) / 1000)))); };
  tick(); bootTimer = setInterval(tick, 1000);
  on("provider", (p) => { const el = document.getElementById("boot-prov"); if (el) el.textContent = p.text; });
  // Some machines never finish the scan (a flash or external drive that hangs it): after 20 s the app opens anyway and the scan carries on behind it.
  setTimeout(giveUp, 20000);
}

let slow = null;   // the warning shown while the sensor scan is still running after the app has opened
async function giveUp() {
  if (ready) return;
  slow = banner(t("Banner_SensorsSlow"));
  await whenReady();
}

// The scan ended after the app had opened: take the hardware list again and redraw the open page with it.
async function lateScan() {
  slow?.remove(); slow = null;
  await loadHardware().catch(() => {});
  if (current) { const id = current.id; current = null; show(id); }
}

async function whenReady() {
  if (ready) return;
  await loadHardware().catch(() => {});
  clearInterval(bootTimer);
  ready = true; app.dataset.state = "ready";
  show((location.hash.match(/^#\/(\w+)/) || [])[1] || "dashboard");
}

window.addEventListener("hashchange", () => show((location.hash.match(/^#\/(\w+)/) || [])[1]));
window.addEventListener("keydown", (e) => {
  if (!e.ctrlKey || e.altKey || e.shiftKey) return;
  if (e.key.toLowerCase() === "j") { e.preventDefault(); window.dispatchEvent(new Event("assistant:toggle")); return; }
  const n = "123456789".indexOf(e.key);
  if (n >= 0 && FAMILIES[n]) { e.preventDefault(); go(lastInFamily.get(FAMILIES[n]) || FAMILIES[n].pages[0]); }
});
document.addEventListener("visibilitychange", () => { app.dataset.visible = String(!document.hidden); });

// A page error is logged by the host (once per message), next to the host's own, so a log brought back from a machine shows it too.
const reported = new Set();
function report(message) { if (!live || reported.has(message) || reported.size > 50) return; reported.add(message); call("app.logError", { message }).catch(() => {}); }
window.addEventListener("error", (e) => report(`${e.message} at ${e.filename}:${e.lineno}:${e.colno}`));
window.addEventListener("unhandledrejection", (e) => report(String(e.reason && e.reason.stack || e.reason)));

start().catch((err) => { stage.append(h("pre", { class: "console" }, String(err && err.stack || err))); });
