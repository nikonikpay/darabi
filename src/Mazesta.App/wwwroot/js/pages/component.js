// One part of the machine per page, all in the part's own hue: its band with the numbers that matter for it, its specification and its sensors
// (with the live panel of a test running on it). Benchmarks have their own page.
import { call, on } from "../bridge.js";
import { t } from "../i18n.js";
import { topNodes, pick, subscribe, net, netRank, loadNetwork } from "../store.js";
import { h } from "../ui.js";
import { liveTile, percentOf } from "../tiles.js";
import { card, cachedNote } from "./system.js";
import { part } from "../parts.js";
import { mount as sensors } from "./monitoring.js";
import { lanPanel } from "../lanpeer.js";
import { bitlockerPanel } from "../bitlocker.js";
import { driveAgePanel } from "../driveage.js";
import { chartCard } from "../chartcard.js";
import { box } from "../groups.js";
import { boot } from "../app.js";

// XMP / DOCP / EXPO is set in the firmware, so the box only shows the modules' speeds and restarts into it. A laptop's firmware has no such switch.
function biosBox() {
  const speeds = h("dl", { class: "kv" });
  call("tuning.state").then((s) => speeds.replaceChildren(...s.memory.flatMap((m) => [h("dt", { class: "lat" }, m.label), h("dd", {}, m.value)]))).catch(() => {});
  return h("div", { class: "panels", style: { gridTemplateColumns: "1fr" } }, box({ kind: "Memory", title: t("Tuning_Memory"), sub: t("Tuning_Memory_Sub"), a: "memory",
    actions: h("button", { class: "btn stop", type: "button", onclick: () => call("tuning.exec", { cmd: "firmware" }) }, t("Tuning_RestartToFirmware")),
    body: [speeds, h("p", { class: "note" }, t("Tuning_Memory_Note"))] }));
}

const FIGURES = {
  Cpu: [["Overlay_Temp", ["CpuPackageTemp", "CpuTctlTdie"]], ["Overlay_Load", ["CpuTotalLoad"]], ["Overlay_Clock", ["CpuEffectiveClockAverage", "CpuCoreClockAverage", "CpuCoreClock"]], ["Overlay_Power", ["CpuPackagePower"]]],
  Gpu: [["Overlay_Temp", ["GpuCoreTemp"]], ["Overlay_Load", ["GpuLoad3D", "GpuLoadD3D3D"]], ["Overlay_Clock", ["GpuCoreClock"]], ["Overlay_Power", ["GpuPower"]]],
  Storage: [["Overlay_Temp", ["StorageTemp"]], ["Web_Dash_UsedSpace", ["StorageUsedSpace"]], ["Web_Read", ["StorageReadRate"]], ["Web_Write", ["StorageWriteRate"]]],
  Network: [["Overlay_Down", ["NetDownload"]], ["Overlay_Up", ["NetUpload"]], ["Overlay_Load", ["NetUtilization"]]],
  Memory: [["Overlay_Load", ["RamLoad"]], ["Web_Ram_Used", ["RamUsed"]], ["Web_Ram_Free", ["RamFree"]], ["Overlay_Temp", ["DimmTemp"]]],
};
const NAV = { Cpu: "Nav_Cpu", Gpu: "Nav_Gpu", Storage: "Nav_Storage", Network: "Nav_Network", Memory: "Dashboard_Ram" };
const PAGE = { Cpu: "cpu", Gpu: "gpu", Storage: "storage", Network: "network", Memory: "ram" };

export function mount(el, kind) {
  if (kind === "Network") loadNetwork();   // for the next visit: adapters come and go (a cable plugged in, Wi-Fi joined)
  // A part's band shows the devices that report one of its figures (for memory: the total, not the page file's "virtual memory").
  let nodes = topNodes(kind).filter((n) => (kind !== "Network" || !/^vEthernet/i.test(n.name)) && FIGURES[kind].some(([, roles]) => pick(n, ...roles)));
  // Network: the adapter the internet goes through, then the other connected ones; an unplugged port is not shown while one is connected.
  if (kind === "Network") {
    nodes = nodes.map((n, at) => ({ n, at })).sort((a, b) => netRank(a.n) - netRank(b.n) || a.at - b.at).map((x) => x.n);
    if (nodes.some((n) => netRank(n) < 2)) nodes = nodes.filter((n) => netRank(n) < 2);
  }
  el.classList.add(part(kind).cls, "part-page");
  // The part's card: its device names, then a live tile per figure that matters for it (a share of something draws its bar).
  const tiles = nodes.slice(0, 3).flatMap((n, ni) => FIGURES[kind].filter(([, roles]) => kind !== "Memory" || pick(n, ...roles)).map(([key, roles], fi) => {
    const s = pick(n, ...roles);
    return liveTile({ kind, label: t(key), main: s, share: s && s.unit === "Percent" ? percentOf(s) : null, foot: nodes.length > 1 ? n.name : null, i: ni * 4 + fi });
  }));
  const band = h("section", { class: "plane part-plane enter" },
    h("h2", { class: "plane-head lat" }, kind === "Memory" ? t(NAV[kind]) : kind === "Network" && net.internet && nodes[0]?.name === net.internet
      ? [t("Web_Net_Internet", nodes[0].name), ...nodes.slice(1).map((n) => "  ·  " + n.name)] : nodes.map((n) => n.name).join("  ·  ") || t(NAV[kind])),
    h("div", { class: "tiles compact" }, tiles.map((x) => x.el)));
  // The first device's first two figures over the last ten minutes, so the overview says where the numbers came from.
  const charts = nodes.length ? FIGURES[kind].map(([, roles]) => pick(nodes[0], ...roles)).filter(Boolean).slice(0, 2).map((s) => chartCard(s, { kind, nodeName: nodes[0].name, windowSec: () => 600 })) : [];
  const specs = h("div", { class: "cols spec", style: { marginTop: "4px" } });
  const sensorBox = h("div", {}), runSlot = h("div", {});
  const lan = kind === "Network" ? lanPanel() : null;
  // After a cable or the drive's slot was changed, the old connection errors are set aside; only a new one warns again.
  const ioBox = h("div", { class: "banner", role: "status", hidden: true });
  const loadIo = () => call("drives.ioFaults").then((l) => { ioBox.hidden = !l.length; ioBox.replaceChildren(...l.map((f) => h("p", {}, t("Web_Storage_IoFault", f.drive, f.count, new Date(f.last).toLocaleDateString())))); });
  if (kind === "Storage") loadIo();
  const fixed = kind === "Storage" ? h("div", { class: "section", "data-a": "cable" }, ioBox, h("button", { class: "btn quiet", type: "button", title: t("Web_Storage_CableFixed_Hint"), onclick: () => call("drives.cableFixed").then(() => { load(); loadIo(); }) }, t("Web_Storage_CableFixed")), h("p", { class: "caption" }, t("Web_Storage_CableFixed_Hint"))) : null;
  el.append(runSlot, band, charts.length ? h("div", { class: "part-charts" }, charts.map((c) => c.el)) : "", lan?.el ?? "", kind === "Memory" && !boot.laptop ? biosBox() : "", ...(kind === "Storage" ? [driveAgePanel(), bitlockerPanel(), fixed] : []),
    h("div", { class: "section" }, h("div", { class: "section-head" }, h("h2", { class: "h2" }, t("Web_Spec"))), specs),
    h("div", { class: "section" }, h("div", { class: "section-head" }, h("h2", { class: "h2" }, t("Nav_Monitoring"))), sensorBox));
  const offSensors = sensors(sensorBox, null, { kinds: [kind], page: PAGE[kind], runSlot });

  function tick() { for (const x of tiles) x.update(); for (const c of charts) if (c.el.offsetParent) { c.update(); c.refresh(); } }
  tick();
  const off = subscribe(tick);
  specs.append(h("p", { class: "page-lede" }, t("Spec_Loading")));
  // The last start's read of the same parts draws at once (said so), and is replaced when this start's own read is done.
  let cached = false;
  const load = () => call("specs.get", { kind }).then((r) => { cached = r.cached; specs.replaceChildren(...(r.cached ? [cachedNote()] : []), ...r.cards.map(card)); });
  load();
  const offFresh = on("hardwareFresh", () => { if (cached) load(); });
  return () => { off(); offFresh(); offSensors?.(); lan?.off(); };
}
