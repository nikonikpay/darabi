// The global shortcuts' boxes: click one and press the keys wanted. One list for the settings and for each tool's own box; the host refuses a
// combination that is unusable, another of ours has, or another program holds.
import { call } from "./bridge.js";
import { t } from "./i18n.js";
import { h, toast } from "./ui.js";

export const TOOL_KEYS = ["quickSearch", "fileSearch", "wheel", "colorPick"];
export const OVERLAY_KEYS = ["overlayToggle", "overlayMove", "overlayLayout", "overlayPreset", "overlayMenu"];
const LABEL = {
  quickSearch: "Keys_QuickSearch", fileSearch: "Keys_FileSearch", wheel: "Keys_Wheel", colorPick: "Keys_ColorPick",
  overlayToggle: "Settings_Keys_Toggle", overlayMove: "Settings_Keys_Move", overlayLayout: "Settings_Keys_Layout", overlayPreset: "Settings_Keys_Preset", overlayMenu: "Settings_Keys_Menu",
};
// by the physical key, not the letter it types: a Persian layout types another one
const keyName = (e) => /^Key[A-Z]$/.test(e.code) ? e.code[3] : /^Digit\d$/.test(e.code) ? e.code[5] : /^F\d{1,2}$/.test(e.code) ? e.code : e.code === "Backquote" ? "~"
  : ["Insert", "Delete", "Home", "End", "PageUp", "PageDown", "Space"].includes(e.code) ? e.code : null;

/** onChange gets the shortcuts in force, when they are first read and after each change. */
export function hotkeys(names, onChange) {
  // on its default the colour picker takes a second combination when another program holds the first, which the box alone would not say
  const spare = h("small", { class: "caption", hidden: true }, t("Keys_ColorFallback"));
  const show = (s) => { if (!s?.keys) return; for (const n of names) boxes[n].value = s.keys[n]; spare.hidden = s.keys.colorPick !== "Shift+Win+C"; onChange?.(s.keys); };
  const send = (method, args) => call(method, args).then(show).catch((x) => toast(String(x.message || x), "fail"));
  const boxes = Object.fromEntries(names.map((name) => [name, h("input", { class: "field lat key-capture", readonly: "", "data-key": name, "aria-label": t(LABEL[name]), title: t("Keys_Hint"), onkeydown: (e) => {
    if (e.key === "Tab") return;
    e.preventDefault(); e.stopPropagation();   // the app's own Ctrl+K and the like stay out of it
    const key = keyName(e); if (!key || e.repeat) return;
    send("keys.set", { name, value: [e.ctrlKey && "Ctrl", e.altKey && "Alt", e.shiftKey && "Shift", e.metaKey && "Win"].filter(Boolean).concat(key).join("+") });
  } })]));
  call("keys.state").then(show);
  return h("div", { class: "hotkeys" },
    h("dl", { class: "kv" }, names.map((n) => h("div", { class: "set-row" }, h("dt", {}, t(LABEL[n])), h("dd", {}, boxes[n], n === "colorPick" ? spare : null)))),
    h("div", { class: "btn-row" }, h("button", { class: "btn quiet", type: "button", onclick: () => send("keys.reset", { names }) }, t("Settings_Keys_Reset"))),
    h("p", { class: "caption set-note" }, t("Keys_Hint")));
}
