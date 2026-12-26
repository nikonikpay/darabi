// The laptop of model3d.js: what each of its parts is and where a click on it leads, to the check that only a person can judge where there is one.
import { t } from "./i18n.js";
import { go, boot } from "./app.js";
import { mark } from "./search.js";

const usb = ["Checks_Usb", "checks", "usb"], speakers = ["Checks_Speakers", "checks", "speakers"], system = ["Nav_SystemInfo", "system", "board"];
const PARTS = {
  screen: ["Checks_Display", "checks", "display"], keyboard: ["Checks_Keys", "checks", "keys"], touchpad: ["Checks_Mouse", "checks", "mouse"], mouse: ["Checks_Mouse", "checks", "mouse"], speakerl: speakers, speakerr: speakers,
  webcam: ["Checks_Webcam", "checks", "webcam"], mic: ["Checks_Mic", "checks", "mic"], power: ["Checks_Battery", "checks", "battery"], portsl: usb, portsr: usb, fans: ["Nav_Fans", "fans"], body: system, lid: system,
};
/// This machine's picture: the laptop with its maker's name, or the open tower.
export const rigKind = () => boot.laptop ? "laptop" : "pc";
export const rigName = () => boot.laptop?.brand || "";
export const partName = (part) => PARTS[part] ? t(PARTS[part][0]) : "";
export function openPart(part) { const [, page, box] = PARTS[part] || []; if (!page) return; go(page); if (box) mark(box); }
