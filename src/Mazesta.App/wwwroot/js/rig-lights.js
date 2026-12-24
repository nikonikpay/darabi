// What the tower of model3d.js is lit with: the devices the lights' server lists, laid on the parts they are, each playing the look it was given (the same effect maths as the
// drawings of the lighting page). What has no place in the case (a keyboard, a mouse, a loose strip) is left out; a part with no lights of its own here stays dark.
import { frame } from "./schematic.js";
import { LANE } from "./model3d.js";

// What the user says is plugged into a header of the board, for the drawings only (nothing is sent to the board).
export const plugKey = (d, z) => `rgb.plug.${d.key}|${z.name}`;
const isFan = (d, z) => z.resizable && z.leds > 0 && localStorage.getItem(plugKey(d, z)) !== "strip";

/// devices: as rgb.look and rgb.state give them; over: a look being tried on all of them, before it is applied. The answer is model3d's colors(); without devices it says null, "not known".
/// Its keys: the devices that are wholly on the tower; its of(part): the key of the device a clicked part is.
export function rigLights(devices, over = null) {
  if (!devices?.length) return Object.assign(() => null, { keys: new Set(), of: () => null });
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
  const lanes = [];
  lanes[LANE.board] = board && { p: board, spans: board.spans.filter((s) => !s.z.resizable) };
  for (let i = 0; i < 4; i++) lanes[LANE.ram + i] = whole(ram.length === 1 ? ram[0] : ram[i]);   // one entry for the memory is the whole kit
  lanes[LANE.cpu] = whole(coolers[0]); lanes[LANE.gpu] = whole(of("Graphics")[0]);
  for (let i = 0; i < 3; i++) lanes[LANE.fans + i] = fans[i % (fans.length || 1)];
  const shown = lanes.filter(Boolean).flatMap((l) => l.spans.map((s) => s.z));
  const keys = new Set(lanes.filter(Boolean).map((l) => l.p).filter((p) => p.spans.every((s) => shown.includes(s.z))).map((p) => p.d.key));   // a board with a strip on a header is not
  return Object.assign((lane, seconds) => {
    const on = lanes[lane], look = on && (over || on.p.d.shown); if (!on?.spans.length) return ["#000000"];
    if (look && on.p.when !== seconds) { on.p.when = seconds; on.p.out = frame(look, seconds, on.p.spans, on.p.d.leds); }
    const all = look ? on.p.out : on.p.d.colors, cs = on.spans.flatMap(({ from, n }) => all.slice(from, from + n)); return cs.length ? cs : [all[0] || "#000000"];
  }, { keys, of: (part) => lanes[LANE[part]]?.p.d.key });
}
