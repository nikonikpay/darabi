// What the tower of model3d.js is lit with: the devices the lights' server lists, laid on the parts they are, each playing the look it was given (the same effect maths as the
// drawings of the lighting page). A keyboard and a mouse stand before the case. What has no place there (a loose strip) is left out; a part with no lights of its own here stays dark.
import { frame } from "./schematic.js";
import { LANE } from "./model3d.js";

// What the user says is plugged into a header of the board, for the drawings only (nothing is sent to the board).
export const plugKey = (d, z) => `rgb.plug.${d.key}|${z.name}`;
const isFan = (d, z) => z.resizable && z.leds > 0 && localStorage.getItem(plugKey(d, z)) !== "strip";

// The device's own LED for each place of the model, -1 where it has none (dark there).
/// A keyboard: the sheet of 6 rows by 21 places (and 2 spare, so the strip's 128 points match), by the matrix the device reports; one that reports none is spread left to right. under: its lights that are not keys.
export function keySheet(d) {
  let at = 0; const zones = d.zones.map((z) => ({ ...z, from: (at += z.leds) - z.leds })), m = zones.find((z) => z.matrix && z.width > 0), keys = [], rows = m && Math.ceil(m.matrix.length / m.width);
  for (let r = 0; r < 6; r++) for (let c = 0; c < 21; c++) {
    if (!m) { keys.push(d.leds ? Math.floor((c + .5) / 21 * d.leds) : -1); continue; }
    const row = Math.floor((r + .5) / 6 * rows), col = Math.floor((c + .5) / 21 * m.width); let led = -1;
    for (let off = 0; off < m.width && led < 0; off++) for (const k of [col - off, col + off]) { const i = k >= 0 && k < m.width ? m.matrix[row * m.width + k] : -1; if (led < 0 && i >= 0 && i < m.leds) led = m.from + i; }   // a gap in the matrix (a wide key) takes its neighbour
    keys.push(led);
  }
  const under = m ? zones.filter((z) => z !== m).flatMap((z) => Array.from({ length: z.leds }, (_, i) => z.from + i)) : [];
  return { keys: [...keys, -1, -1], under: under.length ? under : [-1] };
}
/// A mouse, as the drawing of the lighting page has it: the first light is the wheel, the second the logo, the rest go down the two sides by turns; a single light is the logo.
export function mouseSpots(n) {
  const side = (s) => { const own = []; for (let i = 2 + s; i < n; i += 2) own.push(i); return Array.from({ length: 8 }, (_, k) => own.length ? own[Math.floor((k + .5) / 8 * own.length)] : -1); };
  return n > 1 ? [0, 1, ...side(0), ...side(1)] : [-1, n - 1, ...side(0), ...side(1)];
}

/// devices: as rgb.look and rgb.state give them; over: a look being tried on all of them, before it is applied. The answer is model3d's colors(); without devices it says null, "not known".
/// laptop: the picture is a laptop: only its own keyboard and a mouse beside it have a place there.
/// Its desk: which of the keyboard and the mouse there are ("bar": the laptop has lights beside its keys). Its keys: the devices that are wholly on the picture; its of(part): the key of the device a clicked part is.
export function rigLights(devices, over = null, laptop = false) {
  if (!devices?.length) return Object.assign(() => null, { desk: [], keys: new Set(), of: () => null });
  // the separate lines of a device, as RgbDevice.Runs(): a header is a line of its own, fixed zones that follow one another are one
  const parts = devices.map((d) => {
    const spans = []; let at = 0, open = false;
    for (const z of d.zones) { if (!z.leds) continue; if (open && !z.resizable) spans.at(-1).n += z.leds; else spans.push({ from: at, n: z.leds, z }); at += z.leds; open = !z.resizable; }
    return { d, spans: at === d.leds ? spans : [{ from: 0, n: d.leds, z: {} }], when: -1, out: [] };
  });
  const of = (kind) => parts.filter((p) => p.d.kind === kind), whole = (p) => p && { p, spans: p.spans };
  const board = of("Motherboard")[0], ram = of("Memory"), coolers = of("Cooler");
  const heads = parts.filter((p) => p.d.kind === "Motherboard").flatMap((p) => p.spans.filter((s) => isFan(p.d, s.z)).map((s) => ({ p, spans: [s] })));
  const fans = heads.length ? heads : [...coolers.slice(1), ...of("Case")].map(whole);   // a fan hub is listed as a cooler
  const lanes = [], cable = parts.find((p) => /strimer|24.?pin/i.test(p.d.name || ""));
  if (!laptop) {
  lanes[LANE.board] = board && { p: board, spans: board.spans.filter((s) => !s.z.resizable) };
  for (let i = 0; i < 4; i++) lanes[LANE.ram + i] = whole(ram.length === 1 ? ram[0] : ram[i]);   // one entry for the memory is the whole kit
  lanes[LANE.cpu] = lanes[LANE.radiator] = whole(coolers[0]); lanes[LANE.gpu] = whole(of("Graphics")[0]);
  lanes[LANE.cable] = whole(cable);
  for (let i = 0; i < 3; i++) lanes[LANE.fans + i] = fans[i % (fans.length || 1)];
  }
  const kb = of("Keyboard").find((p) => !laptop || p.d.builtIn), ms = of("Mouse")[0];
  if (kb) { const { keys, under } = keySheet(kb.d); lanes[LANE.keyboard] = { ...whole(kb), lay: keys }; lanes[LANE.under] = { ...whole(kb), lay: under }; }
  if (ms) lanes[LANE.mouse] = { ...whole(ms), lay: mouseSpots(ms.d.leds) };
  const shown = lanes.filter(Boolean).flatMap((l) => l.spans.map((s) => s.z));
  const keys = new Set(lanes.filter(Boolean).map((l) => l.p).filter((p) => p.spans.every((s) => shown.includes(s.z))).map((p) => p.d.key));   // a board with a strip on a header is not
  // A lead that does not name itself plays with a loose strip (a lead with lights on a header is one), else with the board it is plugged into; put in after the keys, so that strip keeps its own drawing.
  const strip = of("Strip")[0], header = parts.filter((p) => p.d.kind === "Motherboard").flatMap((p) => p.spans.filter((s) => s.z.resizable && !isFan(p.d, s.z)).map((s) => ({ p, spans: [s] })))[0];
  if (!laptop) lanes[LANE.cable] ||= whole(strip) || header || (lanes[LANE.board]?.spans.length ? lanes[LANE.board] : null);
  if (!laptop) lanes[LANE.radiator] ||= fans[0] || lanes[LANE.cable];   // the radiator's fans, on a computer whose cooler has no lights of its own to ask
  return Object.assign((lane, seconds) => {
    if ((lane === LANE.cable || lane === LANE.radiator) && !lanes[lane]) return null;   // nothing to follow: the model's own run of hues
    const on = lanes[lane], look = on && (over || on.p.d.shown); if (!on?.spans.length) return ["#000000"];
    if (look && lane === LANE.cable) return frame(look, seconds, [{ from: 0, n: 24 }], 24);   // the look itself along the lead, not the few lights of the board it is plugged into
    if (look && on.p.when !== seconds) { on.p.when = seconds; on.p.out = frame(look, seconds, on.p.spans, on.p.d.leds); }
    const all = look ? on.p.out : on.p.d.colors; if (on.lay) return on.lay.map((i) => all[i] || "#000000");
    const cs = on.spans.flatMap(({ from, n }) => all.slice(from, from + n)); return cs.length ? cs : [all[0] || "#000000"];
  }, { keys, desk: [kb && "keyboard", ms && "mouse", laptop && kb && lanes[LANE.under].lay[0] >= 0 && "bar"].filter(Boolean), of: (part) => lanes[LANE[part === "exhaust" ? "fans" : part]]?.p.d.key });
}
