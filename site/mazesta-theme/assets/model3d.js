(() => {
// The 3D part pictures, drawn with WebGL2 from local geometry (no library, no image): bevelled solids, metal and plastic lit by a small studio
// (soft boxes, one key light with a real shadow), glowing light strips, printed labels. Drag to turn, double-click to stand back up. A picture is an
// illustration of its kind of part, never a model; what is written on one is what this machine
// says of itself: the processor's name, the memory's, and on a laptop its maker's. Drawing stops while
// the page is hidden or off screen, while a benchmark runs and with reduced motion (one still frame), and ends when its card leaves the page.
const word = () => "مدل سه‌بعدی؛ با کشیدن می‌چرخد";
const face = (() => {
const LOGO_VIEWBOX = "0 0 2096.27 564.04";
const LOGO_PATHS = [
  "M1758.64 65.98l14.62 -0.06 169.15 0 16.19 0.13c75.44,0.59 136.62,62.03 136.89,137.47l0.78 221.07c0.14,38.09 -13.37,70.93 -40.26,97.9 -26.9,26.96 -59.72,40.57 -97.78,40.55l-109.25 -0.05 0.25 -40.76 0.09 -20.67 -1.46 -79.46c-0.21,-11.43 3.79,-21.35 11.88,-29.43 8.08,-8.09 17.99,-12.08 29.42,-11.89 17.51,0.31 34.21,0.49 36.92,-2.22 7.9,-7.93 11.87,-17.58 11.83,-28.79l-0.28 -79.75c-0.08,-22.35 -18.36,-40.51 -40.72,-40.44l-74.82 0.26c-22.2,0.07 -40.36,18.1 -40.44,40.31l-1.04 293.89 -137.03 -0.18 -26.36 0.18 -93.74 -0.93 -10.42 0.17c-38.3,0.6 -71.48,-12.66 -98.82,-39.49 -27.34,-26.82 -41.21,-59.75 -41.33,-98.06l-1.24 -425.35 168.13 -0.38 -1.97 350.24c-0.12,22.23 17.8,40.5 40.04,40.79l1.88 0.03c11.26,0.15 20.99,-3.76 29.01,-11.66 8.02,-7.89 12.08,-17.56 12.11,-28.82l0.35 -147.06c0.19,-75.66 61.77,-137.25 137.42,-137.55z",
  "M1117.76 562.98l-661.11 0.12 -50.79 -50.73 -58.12 50.6 -167.88 0 -47.28 -0.18c-75.8,-0.29 -132.58,-62.16 -132.58,-137.96l0 -424.83 167.77 0 -0.78 349.83c-0.02,11.2 3.95,20.83 11.86,28.76 7.9,7.92 17.53,11.92 28.72,11.92l69.46 0c22.33,0 40.54,-18.22 40.58,-40.55l0.03 -21.52c0.04,-22.32 18.25,-40.51 40.58,-40.51l132.17 0 0.09 62.1c0.03,22.32 18.24,40.55 40.58,40.55l546.14 0.02c22.34,0 40.58,18.24 40.58,40.58l0 131.81z",
  "M1322.48 564.04l0 -390 -152.17 0 0 348.48c0,22.34 18.23,40.58 40.58,40.58l71.02 0 40.58 0.94z",
  "M364.39 136l0 0 67.96 0 58.02 -0.05 0 -77.93c0,-31.95 -26.06,-58.02 -58.02,-58.02l-67.96 0 -1.13 0 -130.95 0 -0.05 58.02 0 77.57 69.39 0.4 62.74 0z",
  "M1322.48 133.78l-152.17 0 0 -68.85c0,-35.76 29.16,-64.92 64.92,-64.92l87.25 0 0 133.78z",
];
// What stands on the screen of the pump in the 3D computer: the picture or GIF last put on the cooler from this app, the one being tried on the lighting page before it is sent, on a
// computer whose cooler takes no picture the one chosen for the 3D computer alone, or, with none of these, a small animation with Mazesta's logo. A picture the maker's own program put there is not known here: the cooler does not report it.

const LONG = 360, KEY = "picture", OWN = "model";   // the longer side the frames are kept at: the screen is small on the picture
const canvas = document.createElement("canvas"), g = canvas.getContext("2d"), logo = LOGO_PATHS.map((d) => new Path2D(d)), [, , LW, LH] = LOGO_VIEWBOX.split(" ").map(Number), TAU = Math.PI * 2;
let frames = null, round = 0, tried = null, fresh = true, last = "", stamp = 0, cooler = "", place = KEY, ready = null;
const size = (w, h) => { const k = LONG / Math.max(w, h); canvas.width = Math.round(w * k); canvas.height = Math.round(h * k); fresh = true; };
size(3, 4);

const store = (mode, act) => new Promise((done, fail) => {
  const open = indexedDB.open("mazesta-cooler", 1); open.onupgradeneeded = () => open.result.createObjectStore("screen"); open.onerror = () => fail(open.error);
  open.onsuccess = () => { const db = open.result, tx = db.transaction("screen", mode), r = act(tx.objectStore("screen")); tx.oncomplete = () => { db.close(); done(r.result); }; tx.onerror = tx.onabort = () => { db.close(); fail(tx.error); }; };
});
async function decode(list) {
  const out = []; for (const f of list) out.push({ bitmap: await createImageBitmap(f.jpeg, { resizeWidth: canvas.width, resizeHeight: canvas.height, resizeQuality: "high" }), delay: f.delay });
  return out;
}
const told = () => { fresh = true; dispatchEvent(new Event("cooler-face")); };   // for a picture that stands still: draw it once more
const show = (next) => { frames?.forEach((f) => f.bitmap.close()); frames = next; round = next ? next.reduce((a, f) => a + f.delay, 0) : 0; told(); };

// Mazesta's own animation, a round of six seconds: the logo, a solid piece of gold, sways, then whirls twice about its upright axis and lands with a burst of light, inside three rings
// that turn each on its own axis (their far half passes behind the logo, their near half before it), over sparks that fly out of the depth and a glowing liquid.
const ROUND = 6, SPIN = [3.4, 5.2], ease = (x) => x < .5 ? 4 * x ** 3 : 1 - (2 - 2 * x) ** 3 / 2, part = (x) => x - Math.floor(x);
const SPARKS = Array.from({ length: 46 }, (_, i) => ({ a: i * 2.39996, from: part(i * .618), speed: .16 + part(i * .37) * .2, w: 1 + part(i * .73) * 2.2 }));
const RINGS = [{ r: .47, tilt: 1.15, spin: .55, run: 1.5, w: 3.4, c: "255,213,51" }, { r: .43, tilt: -.95, spin: -.8, run: -2.1, w: 2.2, c: "255,255,255" }, { r: .385, tilt: .5, spin: 1.15, run: 2.7, w: 2.6, c: "255,150,30" }];
function standby(ms) {
  const W = canvas.width, H = canvas.height, s = ms / 1000, R = Math.min(W, H), cx = W / 2, cy = H / 2, at = s % ROUND, landed = at - SPIN[1], burst = landed >= 0 ? Math.exp(-landed * 4.5) : 0;
  const glow = (x, y, r, c, k) => { const q = g.createRadialGradient(x, y, 0, x, y, r); q.addColorStop(0, `rgba(${c},${k})`); q.addColorStop(1, `rgba(${c},0)`); g.fillStyle = q; g.fillRect(x - r, y - r, r * 2, r * 2); };
  g.setTransform(1, 0, 0, 1, 0, 0); g.globalCompositeOperation = "source-over"; g.globalAlpha = 1; g.fillStyle = "#06070b"; g.fillRect(0, 0, W, H); g.globalCompositeOperation = "lighter"; g.lineCap = "round";
  // beams that sweep round behind everything
  const beam = g.createConicGradient(s * .7, cx, cy); for (let i = 0; i <= 6; i++) beam.addColorStop(i / 6, i % 2 ? "rgba(255,170,30,.2)" : "rgba(255,170,30,0)"); g.fillStyle = beam; g.fillRect(0, 0, W, H);
  glow(cx, cy, R * .62, "255,176,30", .3 + .08 * Math.sin(s * 2) + .45 * burst);
  for (const p of SPARKS) {
    const z = part(p.from + s * p.speed), far = z * z * Math.hypot(W, H) * .56, tail = far * (.9 - .08 * z), c = Math.cos(p.a + s * .12), e = Math.sin(p.a + s * .12);
    g.strokeStyle = `rgba(255,${200 + 40 * z},${120 + 80 * z},${z * .8})`; g.lineWidth = p.w * (.3 + z); g.beginPath(); g.moveTo(cx + c * tail, cy + e * tail); g.lineTo(cx + c * far, cy + e * far); g.stroke();
  }
  // the liquid: two waves across the lower part, lifted by the landing
  for (const [k, c] of [[0, "rgba(255,150,20,.2)"], [1.9, "rgba(255,213,51,.26)"]]) { g.fillStyle = c; g.beginPath(); g.moveTo(0, H); for (let x = 0; x <= W; x += 6) g.lineTo(x, H * .87 + Math.sin(x / W * 7 + s * 2 + k) * H * (.018 + .03 * burst) + Math.sin(x / W * 13 - s * 2.8 + k) * H * .01); g.lineTo(W, H); g.fill(); }
  const ring = (o, front) => {
    g.lineCap = "butt";
    const turn = s * o.spin, ct = Math.cos(o.tilt), st = Math.sin(o.tilt), cs = Math.cos(turn), sn = Math.sin(turn), n = 64;
    const P = (a) => { const x = Math.cos(a), y = Math.sin(a) * ct, z = Math.sin(a) * st, k = R * o.r / (1.12 - .12 * (z * cs - x * sn)); return [cx + (x * cs + z * sn) * k, cy + y * k, z * cs - x * sn]; };
    let p = P(0);
    for (let i = 1; i <= n; i++) { const q = P(i / n * TAU), z = (p[2] + q[2]) / 2, head = part((s * o.run - i / n * TAU * Math.sign(o.run)) * Math.sign(o.run) / TAU);   // 0 at the light that runs round the ring, 1 at the end of its tail
      if (z > 0 === front) { g.strokeStyle = `rgba(${o.c},${(.16 + .84 * (1 - head) ** 3) * (.62 + .38 * z)})`; g.lineWidth = o.w * (.8 + .35 * z) * (1 + .8 * (1 - head) ** 6); g.beginPath(); g.moveTo(p[0], p[1]); g.lineTo(q[0], q[1]); g.stroke(); } p = q; }
    const h = P(s * o.run); if (h[2] > 0 === front) glow(h[0], h[1], R * .06, o.c, .9);
  };
  for (const o of RINGS) ring(o, false);
  // the logo: its thickness first, slice by slice, then the face that looks this way (never the mirrored back)
  const yaw = at > SPIN[0] && landed < 0 ? ease((at - SPIN[0]) / (SPIN[1] - SPIN[0])) * TAU * 2 : .3 * Math.sin((landed >= 0 ? landed : at + ROUND - SPIN[1]) / (ROUND - SPIN[1] + SPIN[0]) * TAU) , c = Math.cos(yaw), flat = Math.max(.02, Math.abs(c)), deep = Math.sin(yaw) * Math.sign(c || 1) * R * .05;
  const k = Math.min(W * .86 / LW, H * .5 / LH) * (1 + .1 * burst), place = (x) => g.setTransform(k * flat, 0, 0, k, cx - LW * k * flat / 2 + x, cy - LH * k / 2);
  g.globalCompositeOperation = "source-over"; const slices = Math.ceil(Math.abs(deep)); g.fillStyle = "#8a5a08"; for (let i = slices; i > 0; i--) { place(deep * (i / slices - .5)); for (const p of logo) g.fill(p); }
  const sweep = (part(s * .45) * 1.8 - .4) * LW, shine = g.createLinearGradient(sweep - 300, 0, sweep + 300, 160), lit = Math.round(150 + 63 * flat); shine.addColorStop(0, `rgb(255,${lit},40)`); shine.addColorStop(.5, "#fff"); shine.addColorStop(1, `rgb(255,${lit},40)`);
  place(-deep / 2); g.fillStyle = shine; for (const p of logo) g.fill(p);
  g.setTransform(1, 0, 0, 1, 0, 0); g.globalCompositeOperation = "lighter"; for (const o of RINGS) ring(o, true);
  if (burst > .01) { const r = R * (.2 + landed * 1.5); g.strokeStyle = `rgba(255,225,140,${burst})`; g.lineWidth = 7 * burst + 1; g.beginPath(); g.arc(cx, cy, r, 0, TAU); g.stroke(); for (let i = 0; i < 18; i++) { const a = i * TAU / 18 + .1, x = Math.cos(a), y = Math.sin(a); g.lineWidth = 3 * burst; g.beginPath(); g.moveTo(cx + x * r * 1.05, cy + y * r * 1.05); g.lineTo(cx + x * r * 1.3, cy + y * r * 1.3); g.stroke(); } }
  g.globalCompositeOperation = "source-over";
}

const face = {
  canvas,
  /// The cooler this computer has decides the screen's shape and whether the kept picture is its own. Where nothing can be sent to one, the picture chosen for the 3D computer stands there, or the last one a
  /// cooler that is no longer plugged in was given, in the shape it was laid out for.
  ready: () => ready ??= call("cooler.state").then(async (s) => {
    if (!s.found || !s.picture) {
      place = OWN; const kept = await store("readonly", (o) => o.get(OWN)) ?? (s.found ? null : await store("readonly", (o) => o.get(KEY)));
      if (kept?.list.length && !frames) { const one = await createImageBitmap(kept.list[0].jpeg); size(one.width, one.height); one.close(); show(await decode(kept.list)); } return;
    }
    cooler = s.name; size(s.width, s.height);
    const kept = await store("readonly", (o) => o.get(KEY)); if (kept?.cooler === cooler && !frames) show(await decode(kept.list));
  }).catch(() => { /* the logo plays */ }),
  /// Draws what is due at this moment; the number changes when the picture did.
  paint(ms) {
    let i = 0;
    if (!tried && frames && round > 0) { let at = ms % round; while (i < frames.length - 1 && at >= frames[i].delay) at -= frames[i++].delay; }
    const now = tried ? "tried" : frames ? `f${i}` : `s${Math.floor(ms / 45)}`; if (now === last && !fresh) return stamp;
    last = now; fresh = false; stamp++;
    if (!tried && !frames) standby(ms); else { g.setTransform(1, 0, 0, 1, 0, 0); g.globalAlpha = 1; g.drawImage(tried || frames[i].bitmap, 0, 0, canvas.width, canvas.height); }
    return stamp;
  },
  /// A picture being chosen (the page's own drawing of it, told again at each of its frames), not yet on the cooler; null: what is really there again.
  attempt(source) { if (source !== tried) last = ""; tried = source; told(); },
  /// The frames the cooler has just taken, or the ones chosen for the 3D computer: [{ jpeg: Blob, delay }].
  async keep(list) { show(await decode(list)); await store("readwrite", (o) => o.put({ cooler, list }, place)).catch(() => { /* shown until the app closes */ }); },
  async clear() { show(null); await store("readwrite", (o) => place === OWN ? o.put({ list: [] }, OWN) : o.delete(KEY)).catch(() => {}); },
};
return face;
})();
const call = async () => { throw new Error("no app"); };

let ramCount;
const ramModules = async () => 0;

// ——— small matrix kit (column major) ———
const mul = (a, b) => { const o = new Array(16).fill(0); for (let c = 0; c < 4; c++) for (let r = 0; r < 4; r++) for (let k = 0; k < 4; k++) o[c * 4 + r] += a[k * 4 + r] * b[c * 4 + k]; return o; };
const move = (x, y, z) => [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, x, y, z, 1];
const size = (s) => [s, 0, 0, 0, 0, s, 0, 0, 0, 0, s, 0, 0, 0, 0, 1];
const turn = (ax, a) => { const c = Math.cos(a), s = Math.sin(a); return ax === "x" ? [1, 0, 0, 0, 0, c, s, 0, 0, -s, c, 0, 0, 0, 0, 1] : ax === "y" ? [c, 0, -s, 0, 0, 1, 0, 0, s, 0, c, 0, 0, 0, 0, 1] : [c, s, 0, 0, -s, c, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1]; };
const dir = (m, p) => [0, 1, 2].map((r) => m[r] * p[0] + m[4 + r] * p[1] + m[8 + r] * p[2]);
const apply = (m, p) => dir(m, p).map((v, r) => v + m[12 + r]);
const apply4 = (m, p) => [0, 1, 2, 3].map((r) => m[r] * p[0] + m[4 + r] * p[1] + m[8 + r] * p[2] + m[12 + r]);
// the way back out of a place that only turns and moves
const unmove = (m) => { const r = [m[0], m[4], m[8], 0, m[1], m[5], m[9], 0, m[2], m[6], m[10], 0, 0, 0, 0, 1], o = dir(r, [m[12], m[13], m[14]]); return [...r.slice(0, 12), -o[0], -o[1], -o[2], 1]; };
const unit = (v) => { const l = Math.hypot(...v) || 1; return v.map((x) => x / l); };
const cross = (a, b) => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];
const sub = (a, b) => a.map((x, i) => x - b[i]);
const ID = size(1), TAU = Math.PI * 2, MIRROR = [-1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1];
// a soft curve through the given points
const smooth = (pts, k = 7) => [...pts.slice(1).flatMap((_, i) => { const [a, b, c, d] = [-1, 0, 1, 2].map((j) => pts[Math.max(0, Math.min(pts.length - 1, i + j))]); return Array.from({ length: k }, (_, j) => { const t = j / k; return b.map((v, e) => .5 * (2 * v + (c[e] - a[e]) * t + (2 * a[e] - 5 * v + 4 * c[e] - d[e]) * t * t + (3 * v - a[e] - 3 * c[e] + d[e]) * t ** 3)); }); }), pts.at(-1)];

// Materials: [metalness, roughness]. Kinds: 0 solid, 1 light strip (u = place on the strip), 2 printed (atlas), 3 lamp of its own colour, 4 lit screen (atlas), 5 floor shadow, 6 the pump's live screen, 7 brushed, 8 turned (a disk's platter), 9 a round light guide (as 1, dimmer at its edges), 10 a plate of six-sided holes (u, v in holes).
const PLASTIC = [0, .5], SATIN = [.35, .42], METAL = [1, .3], DULL = [1, .5], GOLD = [1, .26], RUBBER = [0, .85], BOARD = [.1, .48];
const C = { black: 0x0f1115, ink: 0x1b1f24, dark: 0x2b3037, mid: 0x474e57, steel: 0x9aa2a9, silver: 0xc9cdd0, white: 0xe9e7e0, gold: 0xe7b24a, copper: 0xc77b4a, pcb: 0x1a1f25, yellow: 0xffd533 };
const FLOATS = 15;   // place 3, normal 3, colour 3, metalness, roughness, kind, part, u, v
// The light strips' rows: on the tower each part that lights up has its own (four memory sticks, three case fans); any other model is all in row 0.
const LANE = { board: 0, ram: 1, cpu: 5, gpu: 6, fans: 7, keyboard: 10, under: 11, mouse: 12, cable: 13, radiator: 14 }; const LANES = 15;

function builder() {
  const data = [], rotors = [], parts = new Map();
  let M = ID, partId = 0, kind = 0;
  const lin = (c) => [16, 8, 0].map((s) => (((c >> s) & 255) / 255) ** 2.2);
  // written out without the matrix kit's small arrays: this runs once for every point of a model
  const vert = (p, n, c, m, uv) => {
    const [px, py, pz] = p, [a, b, e] = n, x = M[0] * a + M[4] * b + M[8] * e, y = M[1] * a + M[5] * b + M[9] * e, z = M[2] * a + M[6] * b + M[10] * e, l = Math.sqrt(x * x + y * y + z * z) || 1;
    data.push(M[0] * px + M[4] * py + M[8] * pz + M[12], M[1] * px + M[5] * py + M[9] * pz + M[13], M[2] * px + M[6] * py + M[10] * pz + M[14], x / l, y / l, z / l, c[0], c[1], c[2], m[0], m[1], kind, partId, uv ? uv[0] : 0, uv ? uv[1] : 0);
  };
  const quad = (p, n, c, m, uv) => { for (const i of [0, 1, 2, 2, 3, 0]) vert(p[i], n.length === 4 ? n[i] : n[0], c, m, uv?.[i]); };
  const b = { lane: 0,
    data, rotors, parts,
    at(T, f) { const keep = M; M = mul(M, T); f(); M = keep; },
    as(k, f) { const keep = kind; kind = k; f(); kind = keep; },
    // T: the place the part is built in; it is picked by its box there, so a leaning lid is picked where it is. pad: room round a part too small to hit.
    part(name, f, pad = 0) { const keep = partId; partId = parts.size + 1; const from = data.length; f(); parts.set(name, { id: partId, from, to: data.length, T: M, pad }); partId = keep; },
    // what is built inside turns round the z axis of the current place
    rotor(speed, f) { const from = data.length / FLOATS; f(); rotors.push({ from, count: data.length / FLOATS - from, o: apply(M, [0, 0, 0]), ax: unit(dir(M, [0, 0, 1])), speed }); },
    box(x, y, z, w, h, d, col, mat = PLASTIC, r = Math.min(.035, Math.min(w, h, d) * .22)) {
      const c = lin(col), H = [w / 2, h / 2, d / 2], o = [x, y, z];
      // one point per corner and face: pulled in by the bevel on the two other axes
      const pt = (s, f) => s.map((v, i) => o[i] + v * (H[i] - (i === f ? 0 : r))), nr = (s, f) => [0, 1, 2].map((i) => (i === f ? s[i] : 0));
      const corner = (f, g, a, e) => { const q = [0, 0, 0]; q[f] = g; q[(f + 1) % 3] = a; q[(f + 2) % 3] = e; return q; };
      for (let f = 0; f < 3; f++) for (const g of [-1, 1]) { const k = [corner(f, g, -1, -1), corner(f, g, 1, -1), corner(f, g, 1, 1), corner(f, g, -1, 1)]; quad(k.map((q) => pt(q, f)), [nr(k[0], f)], c, mat); }
      if (r <= 0) return;
      for (let f = 0; f < 3; f++) { const u = (f + 1) % 3, v = (f + 2) % 3;   // edges run along f
        for (const a of [-1, 1]) for (const e of [-1, 1]) { const p = corner(f, -1, a, e), q = corner(f, 1, a, e); quad([pt(p, u), pt(q, u), pt(q, v), pt(p, v)], [nr(p, u), nr(q, u), nr(q, v), nr(p, v)], c, mat); } }
      for (const i of [-1, 1]) for (const j of [-1, 1]) for (const k of [-1, 1]) for (let f = 0; f < 3; f++) vert(pt([i, j, k], f), nr([i, j, k], f), c, mat);
    },
    // a shape turned on the z axis: profile [[radius, z], …]
    lathe(x, y, z, prof, col, mat = PLASTIC, n = 32) {
      const c = lin(col);
      for (let k = 0; k < prof.length - 1; k++) { const [p, q] = [prof[k], prof[k + 1]], N = unit([q[1] - p[1], p[0] - q[0]]);
        for (let i = 0; i < n; i++) { const A = (i / n) * TAU, B = ((i + 1) / n) * TAU, P = (s, t) => [x + s[0] * Math.cos(t), y + s[0] * Math.sin(t), z + s[1]], Q = (t) => [N[0] * Math.cos(t), N[0] * Math.sin(t), N[1]];
          quad([P(p, A), P(p, B), P(q, B), P(q, A)], [Q(A), Q(B), Q(B), Q(A)], c, mat, [[p, A], [p, B], [q, B], [q, A]].map(([s, t]) => [s[0] * Math.cos(t), s[0] * Math.sin(t)])); } }
    },
    cyl(x, y, z, r, h, col, mat, n = 28, bev = Math.min(.02, r * .2, h * .3)) { b.lathe(x, y, z, [[0, -h / 2], [r - bev, -h / 2], [r, -h / 2 + bev], [r, h / 2 - bev], [r - bev, h / 2], [0, h / 2]], col, mat, n); },
    ring(x, y, z, r0, r1, h, col, mat, n = 64, bev = Math.min(.012, h * .3)) { b.lathe(x, y, z, [[r0, -h / 2], [r1 - bev, -h / 2], [r1, -h / 2 + bev], [r1, h / 2 - bev], [r1 - bev, h / 2], [r0 + bev, h / 2], [r0, h / 2 - bev], [r0, -h / 2]], col, mat, n); },
    // a w×h plate with a round hole
    hole(x, y, z, w, h, d, r, col, mat, n = 48) {
      const c = lin(col), k = Math.atan2(h, w), as = [...Array.from({ length: n }, (_, i) => (i / n) * TAU), k, Math.PI - k, Math.PI + k, TAU - k].sort((p, q) => p - q);
      const O = (t) => { const s = Math.min(w / 2 / Math.max(1e-6, Math.abs(Math.cos(t))), h / 2 / Math.max(1e-6, Math.abs(Math.sin(t)))); return [x + s * Math.cos(t), y + s * Math.sin(t)]; }, I = (t) => [x + r * Math.cos(t), y + r * Math.sin(t)], in2 = (t) => [-Math.cos(t), -Math.sin(t), 0];
      as.forEach((A, i) => { const B = i + 1 < as.length ? as[i + 1] : TAU, o = O(A), e = O(B);
        for (const g of [-1, 1]) quad([[...o, z + g * d / 2], [...e, z + g * d / 2], [...I(B), z + g * d / 2], [...I(A), z + g * d / 2]], [[0, 0, g]], c, mat);
        quad([[...I(A), z - d / 2], [...I(B), z - d / 2], [...I(B), z + d / 2], [...I(A), z + d / 2]], [in2(A), in2(B), in2(B), in2(A)], c, mat);
        const mx = (o[0] + e[0]) / 2 - x, my = (o[1] + e[1]) / 2 - y, out = Math.abs(mx) * h > Math.abs(my) * w ? [Math.sign(mx), 0, 0] : [0, Math.sign(my), 0];
        quad([[...o, z - d / 2], [...e, z - d / 2], [...e, z + d / 2], [...o, z + d / 2]], [out], c, mat); });
    },
    // a round bar along a path
    tube(pts, r, col, mat, n = 12, lit = false) {   // lit: a light guide, the strip's places along it
      let side = null; const c = lin(col), rings = pts.map((p, i) => { const t = unit(sub(pts[Math.min(i + 1, pts.length - 1)], pts[Math.max(i - 1, 0)])), k = side ? t[0] * side[0] + t[1] * side[1] + t[2] * side[2] : 0, u = side = unit(side ? side.map((x, e) => x - k * t[e]) : cross(t, Math.abs(t[1]) > .9 ? [1, 0, 0] : [0, 1, 0])), v = cross(t, u);   // each ring carries on from the one before, so a bend does not twist the bar
        return Array.from({ length: n + 1 }, (_, j) => { const q = (j / n) * TAU, k = u.map((x, e) => x * Math.cos(q) + v[e] * Math.sin(q)); return [p.map((x, e) => x + k[e] * r), k]; }); });
      for (let i = 0; i < rings.length - 1; i++) for (let j = 0; j < n; j++) { const k = [rings[i][j], rings[i][j + 1], rings[i + 1][j + 1], rings[i + 1][j]]; const u = [i, i, i + 1, i + 1].map((v) => [.01 + .98 * v / (rings.length - 1), (b.lane + .5) / LANES]), draw = () => quad(k.map((q) => q[0]), k.map((q) => q[1]), c, mat, lit ? u : undefined); lit ? b.as(9, draw) : draw(); }
    },
    // a flat outline pushed out along z (convex enough to fan from its middle)
    slab(pts, z, d, col, mat) {
      const c = lin(col), m = [0, 1].map((k) => pts.reduce((s, p) => s + p[k], 0) / pts.length), way = Math.sign(pts.reduce((s, p, i) => { const q = pts[(i + 1) % pts.length]; return s + p[0] * q[1] - q[0] * p[1]; }, 0)) || 1;
      pts.forEach((p, i) => { const q = pts[(i + 1) % pts.length], n = unit([way * (q[1] - p[1]), way * (p[0] - q[0]), 0]);
        for (const g of [-1, 1]) for (const v of [m, p, q]) vert([...v, z + g * d / 2], [0, 0, g], c, mat);
        quad([[...p, z - d / 2], [...q, z - d / 2], [...q, z + d / 2], [...p, z + d / 2]], [n], c, mat); });
    },
    // a printed piece: region [u0,v0,u1,v1] of the atlas, over a base colour
    print(x, y, z, w, h, reg, col = C.ink, mat = PLASTIC, k = 2) { b.as(k, () => quad([[x - w / 2, y - h / 2, z], [x + w / 2, y - h / 2, z], [x + w / 2, y + h / 2, z], [x - w / 2, y + h / 2, z]], [[0, 0, 1]], lin(col), mat, [[reg[0], reg[3]], [reg[2], reg[3]], [reg[2], reg[1]], [reg[0], reg[1]]])); },
    // a sheet of six-sided holes, step apart
    mesh(x, y, z, w, h, col = C.dark, step = .1) { b.as(10, () => quad([[x - w / 2, y - h / 2, z], [x + w / 2, y - h / 2, z], [x + w / 2, y + h / 2, z], [x - w / 2, y + h / 2, z]], [[0, 0, 1]], lin(col), [.6, .45], [[0, 0], [w, 0], [w, h], [0, h]].map((q) => q.map((v) => v / step)))); },
    // piece i of n of the light strip
    glow(i, n, x, y, z, w, h, d) { const f = data.length; b.as(1, () => b.box(x, y, z, w, h, d, 0xffffff, PLASTIC, 0)); for (let k = f; k < data.length; k += FLOATS) [data[k + 13], data[k + 14]] = [(i + .5) / n, (b.lane + .5) / LANES]; },
    lamp(x, y, z, w, h, d, col) { b.as(3, () => b.box(x, y, z, w, h, d, col, PLASTIC, Math.min(w, h, d) * .3)); },
    screw(x, y, z, r = .055, col = C.steel) { b.cyl(x, y, z, r, .03, col, METAL, 14); b.box(x, y, z + .013, r * 1.2, r * .28, .012, C.black, PLASTIC, 0); b.box(x, y, z + .013, r * .28, r * 1.2, .012, C.black, PLASTIC, 0); },
    pins(n, x, y, z, step, w, h, d, skip = -1) { for (let i = 0; i < n; i++) if (i !== skip) b.box(x + i * step, y, z, w, h, d, C.gold, GOLD, 0); },
    surface(f, nu, nv, col, mat) { const c = lin(col), e = .001, N = (u, v) => cross(sub(f(u + e, v), f(u - e, v)), sub(f(u, v + e), f(u, v - e)));
      for (let i = 0; i < nu; i++) for (let j = 0; j < nv; j++) { const k = [[i, j], [i + 1, j], [i + 1, j + 1], [i, j + 1]].map(([p, q]) => [p / nu, q / nv]); quad(k.map(([u, v]) => f(u, v)), k.map(([u, v]) => N(u, v)), c, mat); } },
  };
  return b;
}

// ——— parts, each about 3 to 6 units wide round its own middle ———
const REG = { trace: [0, 0, .5, .5], main: [.5, 0, 1, .5], plate: [0, .5, .5, .625], label: [.75, .5, 1, 1] };   // places on the printed atlas
const back = (x, y, z) => mul(move(x, y, z), turn("y", Math.PI));   // facing away

// reverse: the blades of the other hand. Turning the same way they push the air out of the face, so a fan can bring air in and still show its good side.
function blades(b, r, { n = 9, speed = 4.2, col = 0x2a2f36, hub = .3, depth = .2, reverse = false, tie = false } = {}) {
  b.rotor(speed, () => {
    b.at(reverse ? MIRROR : ID, () => { for (let j = 0; j < n; j++) { const t = (j / n) * TAU, w = (TAU / n) * .86;
      const at = (s, l) => { const a = t + .62 * s * s + l * w * (1 - .12 * s), R = r * (hub * .92 + ((tie ? .955 : .985) - hub * .92) * s); return [R * Math.cos(a), R * Math.sin(a), depth * (l - .5) * (1 - .25 * s) + depth * .2 * Math.sin(l * Math.PI)]; };
      b.surface(at, 9, 5, col, [.1, .34]);
      b.tube(Array.from({ length: 8 }, (_, i) => at(i / 7, 1)), r * .009, C.mid, SATIN, 5); } });   // the leading edge has a body
    if (tie) b.ring(0, 0, 0, r * .95, r * .985, depth * .5, C.dark, SATIN, 48);   // the blades' tips are tied by a ring, as on today's cards
    b.lathe(0, 0, 0, [[r * hub, -depth * .6], [r * hub, depth * .45], [r * hub * .9, depth * .62], [r * hub * .62, depth * .68], [0, depth * .68]], C.ink, PLASTIC, 36);
    b.lathe(0, 0, depth * .685, [[r * hub * .56, 0], [r * hub * .5, .012], [0, .012]], C.steel, [1, .22], 36);
    b.box(0, 0, depth * .685 + .018, r * hub * .5, r * hub * .13, .008, C.yellow, PLASTIC, 0);
  });
}
function caseFan(b, { r = 1.3, speed = 4.2, struts = true, reverse = false } = {}) {
  const w = r * 2.24, d = .5 * r / 1.3;
  for (const s of [-1, 1]) b.hole(0, 0, s * d * .42, w, w, d * .16, r, C.ink, SATIN);
  b.ring(0, 0, 0, r, r * 1.05, d * .7, C.dark, SATIN);
  for (let j = 0; j < 72; j++) b.at(mul(turn("z", (j + .5) / 72 * TAU), move(r * 1.035, 0, d * .505)), () => b.glow(j, 72, 0, 0, 0, r * .052, r * .092, .02));
  for (const x of [-1, 1]) for (const y of [-1, 1]) { const p = w / 2 - r * .13; b.cyl(x * p, y * p, 0, r * .13, d, C.dark, RUBBER, 20); b.ring(x * p, y * p, d * .5, r * .035, r * .1, .02, C.mid, RUBBER, 20); }
  if (struts) { for (let i = 0; i < 4; i++) b.at(turn("z", i * Math.PI / 2 + .5), () => b.box(r * .62, 0, -d * .4, r * .78, r * .07, d * .12, C.ink)); b.cyl(0, 0, -d * .4, r * .3, d * .14, C.ink, PLASTIC, 32); }
  blades(b, r * .965, { speed, depth: d * .52, col: 0x343a42, reverse });
}
function gpu(b, { low = false } = {}) {
  // board, fin stack, heat pipes, shroud with three wells, back plate, bracket with ports
  b.box(.02, -.02, -.3, 5.8, 1.98, .06, C.pcb, BOARD);
  if (!low) { b.pins(38, -2.5, -1.1, -.3, .068, .05, .2, .068, 7); b.box(-1.25, -1.04, -.3, 2.62, .1, .05, C.pcb, BOARD); }
  for (let i = 0, n = low ? 34 : 96; i < n; i++) b.box(-2.85 + i * 5.7 / n, 0, .02, low ? .05 : .02, 1.92, .5, C.silver, [1, .36], 0);
  for (const y of [-.62, -.3, .3, .62]) b.tube([[-2.8, y, -.12], [2.8, y, -.12], [2.93, y, -.05], [2.95, y, .06], [2.9, y, .15], [2.4, y, .2]], .055, C.copper, [1, .22], 10);
  for (const [i, x] of [-1.98, 0, 1.98].entries()) {
    b.hole(x, 0, .4, 1.98, 2.1, .1, .92, C.dark, SATIN); b.ring(x, 0, .3, .915, .935, .26, C.ink, SATIN); b.ring(x, 0, .465, .925, .985, .05, C.black, [0, .3]);
    for (let j = 0, n = low ? 40 : 72; j < n; j++) b.at(mul(move(x, 0, .492), mul(turn("z", (j + .5) / n * TAU), move(.955, 0, 0))), () => b.glow(2 * Math.min(j, n - 1 - j), n, 0, 0, 0, .042, TAU * .96 / n, .018));   // out along the strip and back, so the round has no seam
    b.at(move(x, 0, .34), () => blades(b, .905, { speed: i === 1 ? -5 : 5, reverse: i === 1, depth: .2, hub: .3, col: 0x343a42, tie: true }));   // the middle one turns against its neighbours, with blades of the other hand
    for (let k = 0; k < 3; k++) b.at(mul(move(x, 0, .16), turn("z", k * TAU / 3 + .4)), () => b.box(.5, 0, 0, .95, .07, .04, C.ink));
  }
  // angled armour over the seams between the wells
  for (const s of [-1, 1]) {
    for (const x of [-.99, .99]) { b.as(7, () => b.slab([[x - .42, s * 1.05], [x + .42, s * 1.05], [x + .1, s * .62], [x - .1, s * .62]], .49, .07, 0x7d868f, [1, .3])); b.slab([[x - .2, s * 1.0], [x + .2, s * 1.0], [x + .05, s * .74], [x - .05, s * .74]], .53, .02, C.ink, [.3, .3]); b.box(x, s * .9, .545, .16, .02, .01, C.yellow, PLASTIC, 0); }
    for (const x of [-1, 1]) b.as(7, () => b.slab([[x * 2.97, s * 1.05], [x * 2.35, s * 1.05], [x * 2.97, s * .5]], .49, .07, 0x7d868f, [1, .3]));
    b.box(0, s * 1.03, .2, 5.94, .06, .46, C.dark, SATIN); b.box(s * 2.95, 0, .2, .06, 2.1, .46, C.dark, SATIN);
    for (const x of [-2.8, 2.8]) b.screw(x, s * .92, .53, .045);
  }
  b.box(0, 0, -.4, 5.9, 2.06, .05, C.dark, [1, .4]);
  b.as(7, () => b.box(-.6, 0, -.43, 3.9, 1.7, .02, C.mid, [1, .36]));
  for (let i = 0; i < 9; i++) b.at(mul(move(1.75 + i * .125, 0, -.44), turn("z", -.35)), () => b.box(0, 0, 0, .05, 1.35, .02, C.black, PLASTIC, 0));
  b.at(back(-.9, -.35, -.445), () => b.print(0, 0, 0, 2.3, .575, REG.plate, C.mid, [1, .36]));
  for (const x of [-2.75, 2.75]) for (const y of [-.88, .88]) b.at(back(x, y, -.43), () => b.screw(0, 0, 0, .05));
  b.box(-3.05, .02, -.02, .045, 2.42, 1.0, C.silver, [1, .3]);
  for (let j = 0; j < 4; j++) { b.box(-3.08, -.72 + j * .46, -.22, .05, .34, .17, C.black); b.box(-3.1, -.72 + j * .46, -.22, .03, .27, .06, C.steel, METAL, 0); }
  for (let j = 0; j < 9; j++) b.box(-3.08, -.8 + j * .2, .24, .02, .12, .26, C.black, PLASTIC, 0);
  for (let j = 0; j < 44; j++) b.glow(j, 44, -2.72 + j * .126, 1.075, .28, .127, .03, .13);
  b.box(1.0, 1.05, -.12, .62, .2, .26, C.black); for (let j = 0; j < 6; j++) for (const k of [0, 1]) b.box(.76 + j * .096, 1.155, -.17 + k * .1, .06, .01, .06, C.gold, GOLD, 0);
}
function ramStick(b, { low = false } = {}) {
  b.box(0, -.12, 0, 5.4, 1.2, .07, C.pcb, BOARD);
  if (!low) { b.pins(62, -2.6, -.66, 0, .0852, .055, .17, .085, 33); for (let i = 0; i < 12; i++) b.box(-2.3 + i * .42, -.5, .05, .09, .05, .03, C.steel, METAL, 0); }
  for (const s of [-1, 1]) {
    const z = s * .1;
    b.slab([[-2.74, -.5], [-.9, -.5], [-.72, -.42], [.72, -.42], [.9, -.5], [2.74, -.5], [2.74, .34], [2.5, .5], [-2.5, .5], [-2.74, .34]], z, .09, 0x2b3037, [1, .38]);
    for (const m of [-1, 1]) {
      b.as(7, () => b.slab([[m * 2.6, .02], [m * 1.2, .02], [m * .86, .42], [m * 2.45, .42], [m * 2.6, .3]], z + s * .055, .03, 0x4a515a, [1, .32]));
      if (!low) for (let i = 0; i < 9; i++) b.at(mul(move(m * (1.02 + i * .175), -.24, z + s * .05), turn("z", m * -.5)), () => b.box(0, 0, 0, .06, .3, .02, C.black, PLASTIC, 0));
    }
    b.at(s > 0 ? move(0, .02, z + .062) : back(0, .02, z - .062), () => { b.box(0, 0, 0, 1.6, .46, .03, C.black, [0, .3]); b.print(0, 0, .017, 1.52, .38, REG.plate, C.black, [0, .3]); });
  }
  for (let j = 0; j < 20; j++) b.glow(j, 20, -2.44 + j * .257, .6, 0, .2575, .2, .2);
  for (const x of [-1, 1]) b.box(x * 2.64, .56, 0, .2, .24, .28, 0x2b3037, [1, .38]);
}
function cpu(b, socket) {
  const ultra = socket === "Ultra", tr = socket === "TR", intel = socket === "Intel" || ultra, am5 = socket === "AM5", am4 = !ultra && !tr && !intel && !am5, w = tr ? 3.7 : intel ? 2.4 : 2.8, h = tr ? 3 : 2.8, green = 0x0f4a38;
  b.box(0, 0, 0, w, h, .13, green, [.05, .4], .02); b.print(0, 0, .067, w - .04, h - .04, REG.trace, green, [.05, .4]);
  b.at(turn("y", Math.PI), () => { const q = am4 ? 25 : 27, at = (i, s) => (i - (q - 1) / 2) * s / (q + 2);
    for (let i = 0; i < q; i++) for (let j = 0; j < q; j++) if (i < 9 || i > q - 10 || j < 9 || j > q - 10) am4 ? b.box(at(i, w), at(j, h), .15, .032, .032, .2, C.gold, GOLD, 0) : b.box(at(i, w), at(j, h), .068, .062, .062, .012, C.gold, GOLD, 0);
    for (let i = 0; i < 5; i++) for (let j = 0; j < 4; j++) b.box((i - 2) * .16, (j - 1.5) * .18, .09, .09, .055, .05, 0xb98a5c, SATIN, .008); });
  const smd = (x, y, r) => { b.box(x, y, .09, r ? .05 : .1, r ? .1 : .05, .05, 0xb98a5c, SATIN, .008); for (const s of [-1, 1]) b.box(x + (r ? 0 : s * .045), y + (r ? s * .045 : 0), .09, r ? .052 : .022, r ? .022 : .052, .052, C.silver, METAL, 0); };
  if (am5) {
    const lid = 0xc4c8c9; b.box(0, 0, .19, 1.98, 1.98, .24, lid, [1, .27], .045); b.box(0, 0, .325, 1.84, 1.84, .05, lid, [1, .24], .02);
    for (const k of [-1, 1]) for (const q of [-1, 0, 1]) { if (q || k) { b.box(q * .74, 1.08 * k, .13, .3, .3, .12, lid, [1, .3], .03); if (q) b.box(1.08 * k, q * .74, .13, .3, .3, .12, lid, [1, .3], .03); } }
    for (const j of [-1, 1]) for (const k of [-1, 1]) for (let i = 0; i < 4; i++) { smd(j * (.27 + i * .085), k * 1.12, 1); smd(k * 1.12, j * (.27 + i * .085), 0); }
  } else {
    b.box(0, 0, .13, w - .3, h - .36, .12, 0xb4b9bb, [1, .34], .04); b.box(0, 0, .24, w - .46, h - .52, .16, 0xc8cccd, [1, .27], .06);
    if (ultra) for (const i of [-1, 1]) b.box(i * (w / 2 - .2), .1, .15, .16, 1.1, .1, 0xb4b9bb, [1, .34], .03);
    if (tr) for (const i of [-1, 1]) b.box(i * (w / 2 - .4), 0, .325, .06, h - .9, .02, 0x9aa3a6, DULL);
    for (let i = 0; i < 9; i++) for (const k of [-1, 1]) smd((i - 4) * .2, k * (h / 2 - .09), 0);
  }
  b.print(0, 0, am5 ? .354 : .324, tr ? 2.2 : 1.86, tr ? 2.2 : 1.86, REG.main, 0xc8cccd, [1, .3]);
  b.at(move(-w / 2 + .12, -h / 2 + .12, .068), () => b.slab([[-.06, -.06], [.1, -.06], [-.06, .1]], .006, .008, C.gold, GOLD));
}
function board(b, { low = false } = {}) {
  b.box(0, 0, 0, 3.3, 4, .08, C.pcb, BOARD, .015); b.print(0, 0, .043, 3.28, 3.98, REG.trace, C.pcb, BOARD);
  if (!low) b.at(back(0, 0, -.043), () => { b.print(0, 0, 0, 3.28, 3.98, REG.trace, C.pcb, BOARD); b.at(mul(move(.42, .98, .02), turn("z", Math.PI / 4)), () => b.ring(0, 0, 0, .44, .72, .04, C.steel, [1, .34], 4)); for (let i = 0; i < 4; i++) for (let j = 0; j < 26; j++) b.box(-.52 - i * .19, .2 + j * .064, .01, .05, .022, .02, C.silver, METAL, 0); for (let i = 0; i < 3; i++) for (let j = 0; j < 28; j++) b.box(-.4 + j * .064, -.42 - i * .59, .01, .022, .07, .02, C.silver, METAL, 0); });
  for (const x of [-1.52, .3, 1.52]) for (const y of [-1.88, .35, 1.88]) b.ring(x, y, .045, .05, .09, .02, C.silver, METAL, 18);
  // the socket with its frame and lever
  b.box(-.42, .98, .1, 1.0, 1.06, .12, C.steel, [1, .32]); b.box(-.42, .98, .165, .78, .84, .03, C.black); b.box(-.42, .98, .19, .7, .76, .03, 0xc3c8ca, [1, .3], .01); b.print(-.42, .98, .209, .6, .6, REG.main, 0xc3c8ca, [1, .3]);
  b.tube([[.13, .5, .15], [.13, 1.42, .15], [.06, 1.5, .18]], .02, C.silver, METAL, 8);
  // power stage coolers and the port cover
  const fins = (x, y, w, h, n, v) => { b.box(x, y, .18, w, h, .26, C.dark, [1, .42]); for (let i = 0; i < n; i++) v ? b.box(x, y - h / 2 + (i + .5) * h / n, .36, w, h / n * .5, .16, C.mid, [1, .36], .008) : b.box(x - w / 2 + (i + .5) * w / n, y, .36, w / n * .5, h, .16, C.mid, [1, .36], .008); };
  fins(-.42, 1.74, 1.05, .28, 12, false); fins(-1.1, .98, .26, 1.1, 12, true);
  b.box(-1.44, .98, .33, .36, 1.95, .6, C.ink, SATIN, .05); b.as(7, () => b.box(-1.46, .98, .64, .2, 1.7, .02, C.mid, [1, .35])); for (let i = 0; i < 16; i++) b.glow(i, 16, -1.3, .22 + i * .1, .642, .03, .1, .02);
  for (let i = 0; i < 6; i++) b.box(-1.66, .25 + i * .29, .22, .06, .2, .24, i % 2 ? C.steel : 0x2a55a8, i % 2 ? METAL : PLASTIC, .01);
  // chokes and capacitors
  for (let i = 0; i < 6; i++) { b.box(-.84 + i * .17, 1.53, .1, .13, .13, .12, 0x4a4f55, SATIN, .015); b.box(-.92, .56 + i * .16, .1, .1, .13, .12, 0x4a4f55, SATIN, .015); }
  if (!low) for (const [x, y] of [[.28, .42], [.28, .3], [.16, .36], [-1.3, -.9], [-1.3, -1.05], [-1.42, -.98], [1.38, -.2], [1.38, -.34], [-1.3, -1.72]]) { b.cyl(x, y, .13, .052, .18, C.silver, METAL, 18); b.box(x - .02, y, .222, .03, .09, .004, C.black, PLASTIC, 0); }
  // memory slots
  for (let i = 0; i < 4; i++) { const x = .52 + i * .19; b.box(x, 1.02, .12, .12, 1.72, .16, i % 2 ? C.mid : C.ink, PLASTIC, .012); b.box(x, 1.02, .2, .035, 1.6, .02, C.black, PLASTIC, 0); for (const s of [-1, 1]) b.box(x, 1.02 + s * .9, .16, .11, .09, .24, C.white, PLASTIC, .015); }
  // expansion slots, drive covers, chipset
  for (const [i, y] of [-.42, -1.0, -1.6].entries()) { b.box(-.5, y, .12, 1.9, .13, .17, i ? C.ink : C.steel, i ? PLASTIC : [1, .34], .012); b.box(-.5, y, .21, 1.78, .04, .01, C.black, PLASTIC, 0); }
  for (const [x, y] of [[-.42, -.12], [-.5, -.72], [-.5, -1.31]]) { b.as(7, () => b.box(x, y, .11, 1.5, .26, .1, C.dark, [1, .36], .02)); b.screw(x + .66, y, .165, .04); for (let i = 0; i < 5; i++) b.at(mul(move(x - .6 + i * .07, y, .162), turn("z", -.4)), () => b.box(0, 0, 0, .025, .17, .008, i ? C.black : C.yellow, PLASTIC, 0)); }
  b.box(1.05, -1.1, .15, .82, .95, .2, C.dark, [1, .4], .04); b.as(7, () => b.slab([[.7, -1.5], [1.4, -1.5], [1.4, -.95], [1.15, -.7], [.7, -.7]], .262, .03, C.mid, [1, .33])); for (let i = 0; i < 10; i++) b.glow(i, 10, .75 + i * .066, -1.5, .282, .066, .02, .012);
  // connectors at the edge
  b.box(1.54, .72, .16, .17, .95, .24, C.ink); for (let i = 0; i < 12; i++) for (const k of [0, 1]) b.box(1.505 + k * .07, .3 + i * .077, .282, .042, .045, .01, C.gold, GOLD, 0);
  b.box(-.98, 1.93, .16, .38, .13, .24, C.ink); for (let i = 0; i < 3; i++) b.box(1.56, -.35 - i * .24, .14, .2, .2, .18, C.ink);
  b.cyl(.35, -.75, .08, .13, .06, C.silver, [1, .25], 28); for (let i = 0; i < 9; i++) b.box(-1.2 + i * .28, -1.93, .11, .18, .07, .12, C.ink, PLASTIC, .01);
}
function hdd(b) {
  // a hard disk with its lid off: cast frame, polished platter, arm and its magnet
  const w = 2.5, h = 3.5;
  b.box(0, 0, -.16, w, h, .3, 0x868c91, [1, .46], .06);
  for (const s of [-1, 1]) { b.box(s * (w / 2 - .06), 0, .1, .12, h - .06, .34, 0xa9afb3, [1, .38], .04); b.box(0, s * (h / 2 - .06), .1, w - .06, .12, .34, 0xa9afb3, [1, .38], .04); }
  b.box(0, 0, 0, w - .2, h - .2, .03, 0x3a3f45, [1, .42], 0);
  b.hole(0, .48, .1, 2.3, 2.32, .2, 1.13, 0x7c8287, [1, .4], 64);
  b.as(8, () => b.lathe(0, .48, .13, [[.28, -.012], [1.08, -.012], [1.09, 0], [1.08, .012], [.28, .012]], 0xe3e5e6, [1, .16], 96));
  b.ring(0, .48, .165, .28, .4, .07, 0xb8bdc0, [1, .25], 48); b.cyl(0, .48, .17, .27, .1, 0x8d9499, [1, .3], 40);
  b.at(move(0, .48, 0), () => b.rotor(1.4, () => { for (let i = 0; i < 6; i++) { const t = i * TAU / 6; b.screw(Math.cos(t) * .335, Math.sin(t) * .335, .205, .036, 0x5d646a); } b.cyl(0, 0, .225, .07, .03, 0x4b5157, METAL, 20); }));
  b.slab([[.05, -1.62], [.98, -1.62], [1.1, -1.42], [1.1, -.92], [.86, -.72], [.5, -.86], [.1, -1.22]], .14, .22, 0x777e84, [1, .36]);
  b.at(mul(move(.62, -1.02, .2), turn("z", 2.06)), () => { b.slab([[-.1, -.16], [.5, -.1], [1.52, -.035], [1.52, .035], [.5, .1], [-.1, .16]], .04, .06, 0xc6cacc, [1, .28]); b.box(1.55, 0, .04, .13, .09, .04, C.ink); b.box(.42, 0, .075, .5, .05, .012, 0xb06a2e, SATIN, 0); });
  b.cyl(.62, -1.02, .27, .17, .18, 0xd2d5d6, [1, .24], 36); b.screw(.62, -1.02, .37, .07);
  b.box(-.72, -1.32, .1, .62, .5, .14, 0x4b5158, SATIN); for (let i = 0; i < 8; i++) b.box(-.94 + i * .063, -1.32, .175, .03, .3, .01, C.gold, GOLD, 0);
  for (const x of [-1, 1]) for (const y of [-1, .02, 1]) b.screw(x * 1.18, y * 1.68, .28, .05, 0x5d646a);
  // its board and connector underneath
  b.at(back(0, 0, -.33), () => { b.box(0, -.5, 0, 2.2, 2.1, .05, 0x12442f, BOARD, .01); b.print(0, -.5, .028, 2.16, 2.06, REG.trace, 0x12442f, BOARD); b.box(.1, -.4, .06, .62, .62, .08, C.black); b.box(-.7, -.1, .05, .4, .56, .06, C.black); b.cyl(0, .98, .02, .5, .06, 0x9aa0a4, [1, .3], 48); });
  b.box(-.2, -1.77, -.2, 1.3, .1, .18, C.black); b.pins(18, -.75, -1.825, -.18, .062, .035, .02, .09);
}
function m2(b) {
  // standing on its connector
  b.box(0, 0, 0, .98, 3.5, .06, C.pcb, BOARD, .01); b.print(0, 0, .032, .96, 3.48, REG.trace, C.pcb, BOARD);
  for (let i = 0; i < 15; i++) if (i !== 11) for (const s of [-1, 1]) b.box(-.42 + i * .06, -1.67, s * .031, .036, .2, .012, C.gold, GOLD, 0);
  b.box(0, -1.05, .085, .66, .66, .11, C.black, [0, .35], .02); b.box(0, -1.05, .145, .5, .5, .015, 0xb7bcbf, [1, .28], .005);
  b.box(0, -.44, .075, .5, .32, .09, C.black, [0, .38], .02);
  for (const y of [.24, 1.05]) b.box(0, y, .08, .8, .7, .1, C.black, [0, .36], .02);
  b.print(0, .645, .134, .84, 1.6, REG.label, C.ink, [0, .4]);
  for (let i = 0; i < 10; i++) { b.box(-.42, -1.35 + i * .12, .05, .05, .07, .04, 0xb98a5c, SATIN, .006); b.box(.42, -1.3 + i * .12, .05, .05, .07, .04, i % 3 ? 0xb98a5c : C.black, SATIN, .006); }
  b.ring(0, 1.68, 0, .07, .13, .075, C.gold, GOLD, 28);
  b.box(0, .2, -.07, .8, 1.8, .06, C.black, [0, .36], .02);
}
function modem(b) {
  // lying flat, its front towards the viewer, the sockets at the back
  const W = 4.6, D = 2.7, rear = -D / 2;
  b.box(0, -.06, 0, W, .34, D, C.ink, [0, .42], .12); b.box(0, -.25, 0, W - .3, .08, D - .3, C.black, RUBBER, .02);
  b.at(turn("x", -Math.PI / 2), () => {   // the lid, seen from above: two winged plates round a vented spine
    for (const s of [-1, 1]) b.at(mul(move(s * 1.42, 0, .16), turn("y", s * .1)), () => {
      b.slab([[s * -.72, -1.2], [s * .66, -1.2], [s * .78, -.95], [s * .78, .95], [s * .66, 1.2], [s * -.72, 1.2], [s * -.55, 0]], .02, .09, C.dark, [.2, .36]);
      for (let i = 0; i < 7; i++) for (const e of [-1, 1]) b.at(mul(move(s * (-.26 + i * .125), e * .52, .068), turn("z", s * e * .55)), () => b.box(0, 0, 0, .045, .62, .02, C.black, RUBBER, 0));
    });
    b.box(0, 0, .16, 1.02, 2.42, .14, 0x1b1f24, [0, .3], .05);
    for (let i = 0; i < 15; i++) b.box(0, -.35 + i * .095, .235, .72, .042, .02, C.black, RUBBER, 0);
    b.box(0, -.72, .235, .5, .26, .02, C.yellow, [0, .35], .008); b.box(0, -.72, .248, .3, .05, .01, C.ink, PLASTIC, 0);
  });
  // the lamps along the front edge
  b.box(0, -.02, D / 2 + .005, 2.5, .15, .03, C.black, [0, .18], .012);
  for (let i = 0; i < 8; i++) b.lamp(-1.05 + i * .3, -.02, D / 2 + .026, .075, .03, .012, i === 6 ? 0x3a4048 : i === 1 ? 0xffc23a : 0x59f0a0);
  // network sockets, the line in, telephone, power, reset
  const jack = (x, w, h, col, mat) => { b.box(x, -.04, rear - .01, w, h, .05, col, mat, .015); b.box(x, -.05, rear - .035, w * .78, h * .7, .02, C.black, PLASTIC, 0); };
  for (let i = 0; i < 4; i++) { const x = -.75 + i * .36; jack(x, .31, .27, C.steel, METAL); for (let k = 0; k < 6; k++) b.box(x - .08 + k * .032, .03, rear - .046, .012, .05, .008, C.gold, GOLD, 0); b.box(x, -.2, rear - .02, .31, .03, .05, C.yellow, PLASTIC, .005); }
  jack(.78, .31, .27, 0x2e63c8, PLASTIC); jack(1.18, .22, .21, 0x7d848a, PLASTIC);
  b.at(back(-1.32, -.03, rear - .01), () => { b.cyl(0, 0, 0, .1, .06, C.steel, METAL); b.cyl(0, 0, .02, .065, .04, C.black, PLASTIC); b.cyl(0, 0, .03, .022, .05, C.gold, GOLD, 12); });
  b.at(back(1.6, -.03, rear - .01), () => b.cyl(0, 0, 0, .07, .07, 0xb3361a, PLASTIC, 20));
  // four hinged aerials, leaning out a little
  for (const [x, lean] of [[-1.7, .16], [-.62, .05], [.62, -.05], [1.7, -.16]]) b.at(mul(move(x, .02, rear + .02), mul(turn("z", lean), turn("x", -.1))), () => {
    b.at(turn("y", Math.PI / 2), () => b.cyl(0, 0, 0, .13, .24, C.dark, SATIN, 24)); b.at(turn("x", -Math.PI / 2), () => b.cyl(0, 0, .13, .095, .2, C.ink, PLASTIC, 24));
    b.at(move(0, 1.42, 0), () => { b.slab([[-.13, -1.2], [.13, -1.2], [.17, -.9], [.15, 1.05], [.07, 1.25], [-.07, 1.25], [-.15, 1.05], [-.17, -.9]], 0, .1, C.dark, [.2, .38]); b.box(0, -.2, .055, .05, 1.5, .012, C.mid, [1, .34], 0); b.box(0, .78, .055, .16, .035, .014, C.yellow, PLASTIC, 0); });
  });
}
// The pump of a liquid cooler: a block with a lit rim round its screen, as long as the cooler's own screen is to its width.
const pumpFace = (aspect) => { const h = Math.min(1.36, 1.2 / aspect); return [h * aspect, h]; };   // the screen's width and height
function pump(b, aspect) {
  const [w, h] = pumpFace(aspect), rim = rounded(w + .2, h + .2, .14), len = rim.map((p, i) => Math.hypot(...sub(rim[(i + 1) % rim.length], p))), all = len.reduce((p, q) => p + q, 0), n = 64;
  b.box(0, 0, .22, 1, 1, .2, C.copper, [1, .24]); b.slab(rounded(w + .06, h + .06, .12), .5, .44, C.ink, [.3, .4]); b.slab(rounded(w + .24, h + .24, .16), .8, .2, C.dark, [.9, .34]);
  for (let j = 0; j < n; j++) { let at = (j + .5) / n * all, i = 0; while (at > len[i]) at -= len[i++]; const p = rim[i], q = rim[(i + 1) % rim.length], k = at / len[i]; b.at(mul(move(p[0] + (q[0] - p[0]) * k, p[1] + (q[1] - p[1]) * k, .905), turn("z", Math.atan2(q[1] - p[1], q[0] - p[0]))), () => b.glow(j, n, 0, 0, 0, all / n, .04, .02)); }
  b.slab(rounded(w + .13, h + .13, .11), .91, .03, C.black, [0, .12]); b.print(0, 0, .93, w, h, [0, 0, 1, 1], C.black, [0, .14], 6);
  for (const s of [-1, 1]) b.at(mul(move(w / 2 + .04, s * .2, .5), turn("y", Math.PI / 2)), () => b.cyl(0, 0, 0, .12, .2, C.steel, [1, .28], 20));
}
// Its radiator, seen from the side the fans are on: rails, flat channels with fins between them, a tank at each end and the hoses' ports.
function radiator(b) {
  const L = 4.62;
  for (const s of [-1, 1]) { b.box(0, s * .73, 0, L, .07, .34, C.ink, [.4, .42], .015); b.box(s * (L / 2 + .14), 0, 0, .28, 1.54, .36, C.ink, [.4, .42], .06); b.cyl(L / 2 + .14, s * .3, .24, .12, .16, C.steel, [1, .28], 20); }
  for (let i = 0; i < 9; i++) b.box(0, -.6 + i * .15, 0, L, .025, .28, C.dark, [.6, .5], 0); for (let i = 0; i < 90; i++) b.box(-L / 2 + (i + .5) * L / 90, 0, 0, .012, 1.4, .24, C.mid, [.8, .5], 0);
  for (const x of [-1.53, 0, 1.53]) b.at(move(x, 0, .31), () => { caseFan(b, { r: .68, struts: false, speed: 5 }); for (let j = 0; j < 20; j++) b.glow(j, 20, (j - 9.5) * .066, .768, 0, .066, .03, .07); });   // the lit line on the edge is what is seen of a fan that looks down
}
// The back of the case, x to the glass and z out of it: the board's sockets behind its port cover, the fan that blows out, the covers of the slots, the card's own bracket where it stands, and the power supply.
function rear(b, W, D, y0, top) {
  const steel = [.9, .4], wall = (x0, x1, lo, hi) => b.box((x0 + x1) / 2, (lo + hi) / 2, 0, x1 - x0, hi - lo, .1, C.dark, steel, 0), fx = .42, fy = 1.9, fr = .75;
  b.at(mul(move(-W / 2, 0, 0), turn("y", -Math.PI / 2)), () => {
    wall(-D / 2, D / 2, y0, fy - fr); wall(-D / 2, D / 2, fy + fr, top); wall(-D / 2, fx - fr, fy - fr, fy + fr); wall(fx + fr, D / 2, fy - fr, fy + fr);
    b.hole(fx, fy, 0, fr * 2, fr * 2, .1, .7, C.dark, steel); b.mesh(fx, fy, .02, fr * 2, fr * 2, C.mid); for (const x of [-1, 1]) for (const y of [-1, 1]) b.screw(fx + x * .64, fy + y * .64, .06, .05);
    b.part("exhaust", () => b.at(mul(move(fx, fy, -.2), turn("y", Math.PI)), () => { b.lane = LANE.fans; caseFan(b, { r: .68 }); }));
    // the sockets: [across, up, width, height, tongue]
    b.at(move(-.86, 1.54, .05), () => {
      b.box(0, 0, 0, .74, 2.14, .03, C.black, PLASTIC, .01); b.box(0, 0, .012, .68, 2.08, .03, C.silver, [1, .32], .01);
      for (const [x, y, w, h, col] of [[-.19, .86, .1, .25, C.black], [.1, .84, .13, .3, C.black], [-.19, .5, .1, .25, C.black], ...[[.15, C.mid], [-.17, 0x2a6fd0], [-.49, C.mid]].flatMap(([y, col]) => [-.22, -.09].map((x) => [x, y, .085, .22, col]))]) { b.box(x, y, .03, w + .03, h + .03, .03, C.steel, METAL, .006); b.box(x, y, .04, w, h, .02, C.black, PLASTIC, 0); b.box(x - .012, y, .046, w * .34, h * .76, .016, col, PLASTIC, 0); }
      b.cyl(.13, .15, .035, .085, .03, C.black, PLASTIC, 24); b.box(.13, .15, .052, .05, .05, .01, 0x7a4fc0, PLASTIC, 0);
      b.box(.13, -.49, .035, .22, .24, .04, C.steel, METAL, .008); b.box(.13, -.5, .05, .16, .16, .02, C.black, PLASTIC, 0); for (const y of [-.09, .09]) b.lamp(.22, -.49 + y, .058, .02, .03, .006, y > 0 ? 0x59f0a0 : 0xffb02e);
      for (const x of [-.15, .15]) { b.cyl(x, -.74, .06, .05, .1, C.gold, GOLD, 20); b.cyl(x, -.74, .112, .02, .02, C.black, PLASTIC, 12); }
      [0xe87fa0, 0x7ac86a, 0x4aa0e0].forEach((col, i) => { b.ring((i - 1) * .2, -.93, .035, .032, .062, .03, col, PLASTIC, 24); b.cyl((i - 1) * .2, -.93, .024, .034, .02, C.black, PLASTIC, 16); });
    });
    // seven covers beside the board, and the card's bracket: it stands on its edge, so its sockets come out nearer the glass
    b.box(-.66, -.68, .052, 1.22, 2.2, .01, C.black, PLASTIC, 0);
    for (let i = 0; i < 7; i++) { const y = .26 - i * .31; b.box(-.68, y, .062, 1.1, .25, .03, 0x23282e, [.7, .42], .012); for (const x of [-1, -.52]) { b.box(x, y, .079, .12, .025, .004, C.black, PLASTIC, 0); b.box(x, y, .079, .025, .12, .004, C.black, PLASTIC, 0); } b.screw(-.2, y, .085, .042); }
    b.box(.42, -1.23, .058, .72, 1.66, .02, C.black, PLASTIC, 0); b.box(.42, -1.23, .068, .64, 1.58, .02, C.silver, [1, .3], .008); b.screw(.42, -.5, .085, .042);
    for (let i = 0; i < 4; i++) { const y = -.76 - i * .3; b.box(.27, y, .08, .13, .25, .02, C.steel, METAL, .006); b.box(.27, y, .09, .09, .2, .01, C.black, PLASTIC, 0); } b.mesh(.57, -1.23, .0795, .24, 1.3, C.silver, .08); b.box(.57, -1.23, .0785, .24, 1.3, .001, C.black, RUBBER, 0);
    // the power supply
    b.at(move(0, y0 + .69, .05), () => { b.box(0, 0, 0, 2.2, 1.24, .03, C.black, RUBBER, .01); b.mesh(0, 0, .02, 2.14, 1.18, C.mid, .085); for (const x of [-1, 1]) for (const y of [-1, 1]) b.screw(x * 1.02, y * .54, .035, .05);
      b.at(mul(move(-.1, .2, 0), size(1.15)), () => { b.box(-.62, .02, .04, .5, .36, .06, C.ink, PLASTIC, .015); b.box(-.62, .02, .068, .36, .24, .01, 0x050608, PLASTIC, 0); for (const [x, y] of [[-.09, -.03], [.09, -.03], [0, .05]]) b.box(-.62 + x, .02 + y, .076, .022, .07, .02, C.steel, METAL, 0);
      b.box(-.2, .02, .04, .17, .27, .06, C.ink, PLASTIC, .015); b.box(-.2, .02, .075, .11, .19, .03, C.dark, PLASTIC, .012); b.box(-.2, .065, .091, .012, .05, .004, C.white, PLASTIC, 0); }); });
  });
}
// The front of the case under its glass: the power button in its lit ring (it turns the drawing off and on, see model3d), reset, two USB sockets, sound and the drive's lamp.
function front(b, W, D, y0) {
  b.at(mul(move(W / 2, y0 + .69, 0), mul(turn("y", Math.PI / 2), size(1.15))), () => {
    b.box(0, 0, 0, D / 1.15, 1.18, .104, C.dark, [.9, .4], .03);
    b.part("power", () => { b.as(3, () => b.ring(.86, 0, .062, .155, .185, .02, 0xffd533, PLASTIC, 40)); b.cyl(.86, 0, .07, .15, .04, C.steel, [1, .3], 36); b.as(3, () => b.ring(.86, 0, .092, .035, .05, .004, 0xf3f0e4, PLASTIC, 24)); b.lamp(.86, .045, .093, .013, .05, .006, 0xf3f0e4); });
    b.cyl(.5, 0, .068, .075, .03, C.steel, [1, .34], 28); b.cyl(.5, 0, .084, .025, .004, C.black, PLASTIC, 16);
    for (const x of [.13, -.3]) { b.box(x, 0, .062, .34, .16, .02, C.steel, METAL, .01); b.box(x, 0, .068, .29, .11, .02, C.black, PLASTIC, 0); b.box(x, .02, .074, .24, .04, .012, 0x2a6fd0, PLASTIC, 0); }
    b.ring(-.65, 0, .065, .045, .075, .02, C.steel, METAL, 24); b.cyl(-.65, 0, .06, .046, .012, C.black, PLASTIC, 16); b.lamp(-.9, 0, .064, .05, .05, .01, 0x59f0a0);
  });
}
// The open tower of the home page: every part it names can be picked. aspect: the pump's screen, width to height.
function tower(b, sticks, aspect) {
  const W = 6.5, D = 2.7, y0 = -3.4, top = 3.5, H = top - y0, cy = (top + y0) / 2, plate = (x0, x1, lo, hi) => b.box((x0 + x1) / 2, (lo + hi) / 2, -D / 2, x1 - x0, hi - lo, .07, 0x343a42, [.5, .45], .02);
  // the back: solid behind the board, an open mesh behind the three fans that draw air through it
  const net = { x0: 1.3, x1: 2.94, lo: -1.92, hi: 2.78 }; plate(-W / 2, net.x0, y0, top); plate(net.x1, W / 2, y0, top); plate(net.x0, net.x1, y0, net.lo); plate(net.x0, net.x1, net.hi, top);
  for (let i = 1; i < 15; i++) b.box(net.x0 + i * (net.x1 - net.x0) / 15, (net.lo + net.hi) / 2, -D / 2, .024, net.hi - net.lo, .03, C.dark, [.8, .4], 0);
  for (let i = 1; i < 43; i++) b.box((net.x0 + net.x1) / 2, net.lo + i * (net.hi - net.lo) / 43, -D / 2, net.x1 - net.x0, .024, .026, C.dark, [.8, .4], 0);
  b.box(0, y0, 0, W, .12, D, C.dark, [.9, .4], .04); rear(b, W, D, y0, top); front(b, W, D, y0);
  // the roof is a frame with slats, open over the radiator
  for (const s of [-1, 1]) { b.box(0, top, s * (D / 2 - .16), W, .12, .32, C.dark, [.9, .4], .04); b.box(s * (W / 2 - .1), top, 0, .2, .12, D, C.dark, [.9, .4], .04); }
  for (let i = 0; i < 48; i++) b.box(-3.06 + i * .13, top, 0, .045, .06, D - .5, C.dark, [.8, .4], 0);
  for (const x of [-1, 1]) for (const z of [-1, 1]) { b.box(x * (W / 2 - .04), cy, z * (D / 2 - .05), .14, H, .14, C.dark, [.9, .36], .03); b.at(mul(move(x * 2.6, y0 - .16, z * .95), turn("x", Math.PI / 2)), () => b.cyl(0, 0, 0, .2, .2, C.black, RUBBER, 24)); }
  // the cover over the power supply: closed at the front of the case, open to the air under the graphics card, on its top and on its side; so is the floor
  const ch = 1.29, cover = y0 + .05 + ch / 2, vx = -.98, vw = 4.3, skin = (T, w, h) => b.at(T, () => { for (const k of [-1, 1]) { b.box(0, k * (h / 2 - .05), 0, w, .1, .05, 0x23282e, [.5, .46], .01); b.box(k * (w / 2 - .05), 0, 0, .1, h, .05, 0x23282e, [.5, .46], .01); } b.mesh(0, 0, .01, w - .16, h - .16, 0x474e57); });
  b.box(vx, cover, -.02, vw - .06, ch - .08, D - .34, 0x050608, RUBBER, 0); b.box(2.165, cover, -.02, 1.99, ch, D - .22, 0x23282e, [.5, .46], .04);
  skin(move(vx, cover, D / 2 - .15), vw, ch); skin(mul(move(vx, cover + ch / 2 - .02, -.02), turn("x", -Math.PI / 2)), vw, D - .22); skin(mul(move(0, y0 - .07, 0), turn("x", Math.PI / 2)), 4.6, 2.1);
  for (let i = 0; i < 5; i++) b.at(mul(move(1.9 + i * .14, cover, D / 2 - .125), turn("z", -.35)), () => b.box(0, 0, 0, .05, .7, .012, i ? C.black : C.yellow, PLASTIC, 0));
  const by = .47, pcb = move(-1.12, by, -D / 2 + .13);
  b.part("board", () => b.at(mul(pcb, size(1.08)), () => board(b, { low: true })));
  const filled = (i) => sticks >= 4 || (sticks === 3 ? i < 3 : sticks === 2 ? i % 2 === 1 : i === 1);
  b.part("ram", () => { for (let i = 0; i < 4; i++) if (filled(i)) { b.lane++; b.at(mul(pcb, mul(move((.52 + i * .19) * 1.08, 1.1, .5), mul(turn("z", Math.PI / 2), mul(turn("x", Math.PI / 2), size(.33))))), () => ramStick(b, { low: true })); } });
  // the liquid cooler: the pump with its screen on the processor, the radiator and its three fans under the roof, and the two hoses over the memory
  const rx = -.55, ry = top - .25, tank = rx + 2.45; b.lane = LANE.cpu;
  b.part("cpu", () => b.at(mul(pcb, move(-.45, 1.06, 0)), () => pump(b, aspect)));
  b.lane = LANE.radiator; b.part("radiator", () => b.at(mul(move(rx, ry, -.05), turn("x", Math.PI / 2)), () => radiator(b)));
  for (const s of [-1, 1]) { const x = -1.57 + pumpFace(aspect)[0] / 2, y = by + 1.06 + s * .2, z = s * .3 - .05; b.tube(smooth([[x, y, -.72], [x + .26, y, -.66], [x + .75, y + .16, -.24 + s * .1], [tank - 1.05, y + .5, .05 + s * .16], [tank - .28, ry - .95, z], [tank, ry - .5, z], [tank, ry - .3, z]]), .085, C.ink, [.05, .62], 12); }
  b.part("storage", () => b.at(mul(pcb, mul(move(-.45, -.1, .2), mul(turn("z", Math.PI / 2), size(.5)))), () => m2(b)));
  b.lane = LANE.gpu; b.part("gpu", () => b.at(mul(move(-1.02, -1.23, .42), size(.66)), () => gpu(b, { low: true })));
  b.lane = LANE.fans; b.part("fans", () => { for (const y of [1.98, .43, -1.12]) b.at(move(2.12, y, -D / 2 + .2), () => { caseFan(b, { r: .68, reverse: true }); b.lane++; }); });
  // the board's 24-pin lead: a plug, a band of light guides that bends out over the board's edge and goes back through the plate before the fans, and the clips that hold it
  b.lane = LANE.cable; b.part("cable", () => b.at(move(.543, by + .778, -.92), () => {
    const way = smooth([[0, .24], [.01, .46], [.12, .74], [.37, .88], [.62, .74], [.72, .46], [.725, .1], [.725, -.36]], 5), line = (y, r, ...rest) => b.tube(way.map(([x, z]) => [x, y, z]), r, ...rest);
    for (let i = 0; i < 12; i++) { const y = (i - 5.5) * .083; line(y, .037, 0xffffff, [0, .3], 8, true); if (i) line(y - .0415, .024, C.white, PLASTIC, 5); }
    b.box(0, 0, .12, .24, 1.08, .3, C.white, [0, .36], .035); b.box(.125, 0, .14, .03, .2, .2, C.white, PLASTIC, .01); for (let i = 0; i < 12; i++) b.box(-.121, (i - 5.5) * .083, .12, .008, .05, .22, C.steel, PLASTIC, 0);
    for (const i of [9, 27]) { const p = way[i], q = way[i + 1]; b.at(mul(move(p[0], 0, p[1]), turn("y", Math.atan2(q[0] - p[0], q[1] - p[1]))), () => { for (const s of [-1, 1]) b.box(0, s * .535, 0, .15, .07, .13, C.silver, [.1, .2], .02); b.box(-.055, 0, 0, .012, 1.05, .1, C.silver, [.1, .2], 0); }); }
    b.box(.725, 0, -.36, .2, 1.2, .06, C.black, RUBBER, .02);
  }));
}

// What stands on the desk before the tower. The keyboard's strip is a sheet of 6 rows by 21 places (rig-lights.js lays the device's own keys on it); the mouse's is the wheel, the logo and 8 places down each side.
const KEYS = [[[0, 1], [2, 1, 4], [6.5, 1, 4], [11, 1, 4], [15.25, 1, 3]], [[0, 1, 13], [13, 2], [15.25, 1, 3], [18.5, 1, 4]], [[0, 1.5], [1.5, 1, 12], [13.5, 1.5], [15.25, 1, 3], [18.5, 1, 4]], [[0, 1.75], [1.75, 1, 11], [12.75, 2.25], [18.5, 1, 4]],
  [[0, 2.25], [2.25, 1, 10], [12.25, 2.75], [16.25, 1], [18.5, 1, 4]], [[0, 1.25, 3], [3.75, 6.25], [10, 1.25, 4], [15.25, 1, 3], [18.5, 2], [20.5, 1, 2]]];   // [start, width, how many], in keys; a full-size board
function keyboard(b) {
  const u = .2, W = 22.5 * u + .2, D = 6.4 * u + .2;
  b.at(mul(move(0, .09, D / 2), mul(turn("x", .42), move(0, .06, -D / 2))), () => {
    b.box(0, 0, 0, W, .13, D, C.dark, [.8, .4], .04); b.box(0, .06, 0, W - .1, .03, D - .1, C.black, RUBBER, .01);
    b.lane = LANE.keyboard;
    KEYS.forEach((row, r) => { for (const [x0, w, n = 1] of row) for (let k = 0; k < n; k++) { const x = x0 + w * k + w / 2, z = (r + .5 + (r ? .4 : 0)) * u - 3.2 * u; const i = r * 21 + Math.min(20, Math.floor(x / 22.5 * 21)), at = (x - 11.25) * u; b.glow(i, 128, at, .085, z, w * u - .02, .02, u - .02); b.box(at, .13, z, w * u - .065, .08, u - .065, C.ink, [.1, .5], .012); b.glow(i, 128, at, .171, z - .01, Math.min(.07, w * u * .3), .004, .05); } });
    b.lane = LANE.under; for (let j = 0; j < 44; j++) b.glow(j, 44, (j - 21.5) * (W - .1) / 44, -.02, D / 2 + .005, (W - .1) / 44, .035, .02);
    for (const x of [-1, 1]) b.box(x * (W / 2 - .5), -.26, -D / 2 + .22, .5, .42, .08, C.ink, RUBBER, .02);
  });
}
function mouse(b) {
  const L = 1.25, half = (v) => .36 * Math.sqrt(Math.max(0, Math.sin(Math.PI * v))) * (.92 + .12 * v), top = (v) => .4 * Math.sqrt(Math.max(0, Math.sin(Math.PI * v))) * (.72 + .36 * v);
  b.surface((s, v) => [half(v) * Math.cos(Math.PI * s), .05 + top(v) * Math.sin(Math.PI * s), L * (v - .5)], 22, 24, C.ink, [.2, .36]); b.box(0, .03, 0, .56, .05, L * .86, C.black, RUBBER, .02);
  b.lane = LANE.mouse;
  for (let i = 0; i < 6; i++) { const v = .08 + i * .055; b.at(mul(move(0, .055 + top(v), L * (v - .5)), turn("x", -.42)), () => b.box(0, 0, 0, .018, .012, .08, C.black, RUBBER, 0)); }
  b.box(0, .05 + top(.22), L * -.28, .13, .05, .28, C.black, RUBBER, .02); b.glow(0, 18, 0, .08 + top(.22), L * -.28, .07, .07, .19);
  b.at(mul(move(0, .055 + top(.74), L * .24), turn("x", .16)), () => b.glow(1, 18, 0, 0, 0, .2, .02, .16));
  for (const s of [-1, 1]) for (let i = 0; i < 8; i++) { const v = .16 + i * .095; b.glow((s < 0 ? 2 : 10) + i, 18, s * half(v), .075, L * (v - .5), .035, .05, L * .098); }
}

// An open laptop: every part that has a check of its own can be picked. Its keyboard's lights are the same sheet as the desk keyboard's; bar: it has lights that are not keys, shown along its front edge.
const TOPS = [["Esc", "F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9", "F10", "F11", "F12", "Del", "\u23fb"], ["`", ..."1234567890-=", "\u232b*2"], ["Tab*1.5", ..."QWERTYUIOP[]", "\\*1.5"], ["Caps*1.75", ..."ASDFGHJKL;'", "Enter*2.25"],
  ["Shift*2.25", ..."ZXCVBNM,./", "Shift*2.75"], ["Ctrl*1.25", "Fn", "\u229e", "Alt*1.25", "*5.5", "Alt", "Ctrl", "\u25c0", "\u25b2|\u25bc", "\u25b6"]].map((row) => { let x = 0; return row.map((k) => { const [word, w = 1] = k.length > 1 ? k.split("*") : [k], key = { word, x, w: +w }; x += +w; return key; }); });   // 15 keys wide
const LID = { screen: [0, 0, .8125, .5078], keys: [0, .51, .8789, .8615], name: [0, .875, .5, 1] };   // places on its own printed atlas
const rounded = (w, h, r) => [[1, 1, 0], [-1, 1, 1], [-1, -1, 2], [1, -1, 3]].flatMap(([x, y, q]) => Array.from({ length: 7 }, (_, i) => { const t = (q + i / 6) * Math.PI / 2; return [x * (w / 2 - r) + r * Math.cos(t), y * (h / 2 - r) + r * Math.sin(t)]; }));
function laptop(b, bar) {
  const W = 5.7, D = 3.86, T = .17, top = T / 2, shell = 0x8d9299, alu = [1, .38], u = .3, y0 = D / 2 - .44;
  const plate = (w, h, r, z, d, col, mat) => { b.slab(rounded(w, h, r), z, d, col, mat); b.slab(rounded(w - .035, h - .035, r - .015), z, d + .022, col, mat); };   // the smaller one makes the bevel
  b.at(turn("x", -Math.PI / 2), () => {   // the body from above: x to the right, y to the hinge, z up
    b.part("body", () => {
      plate(W, D, .2, 0, T, shell, alu); b.slab(rounded(W - .24, D - .24, .2), -top - .03, .06, C.dark, [.6, .5]);
      for (const x of [-1, 1]) for (const y of [-1, 1]) b.box(x * 2.3, y * 1.55, -top - .08, .7, .1, .05, C.black, RUBBER, .02);
      b.at(move(0, y0 - 2.81 * u, 0), () => b.slab(rounded(15 * u + .1, 5.62 * u + .1, .07), top + .006, .014, C.black, [0, .6])); b.box(0, -D / 2, top - .01, .9, .05, .045, C.dark, SATIN, .012);
      if (bar) { b.lane = LANE.under; for (let j = 0; j < 44; j++) b.glow(j, 44, (j - 21.5) * .118, -D / 2 - .004, -.01, .118, .012, .03); }
    });
    b.part("keyboard", () => { b.lane = LANE.keyboard; b.box(0, y0 - 2.81 * u, top + .014, 15 * u, 5.62 * u, .004, C.black, RUBBER, 0);
      TOPS.forEach((row, r) => { const h = (r ? 1 : .62) * u, y = y0 - (r ? r - .38 : 0) * u - h / 2;
        for (const { x, w, word: legend } of row) { const at = (x + w / 2 - 7.5) * u, i = r * 21 + Math.min(20, Math.floor((x + w / 2) / 15 * 21)), W1 = w * u - .034, two = legend.includes("|");
          b.glow(i, 128, at, y, top + .018, w * u - .008, h - .008, .012);
          for (const s of two ? [1, -1] : [0]) b.box(at, y + s * h / 4, top + .042, W1, two ? h / 2 - .022 : h - .034, .036, 0x17191d, [.05, .5], .012);
          const [U0, V0, U1, V1] = LID.keys, k = (V1 - V0) / 5.62, v = V0 + (r ? r - .38 : 0) * k, e = (U1 - U0) / 15;
          b.print(at, y, top + .0612, W1 - .02, h - .05, [U0 + (x + .08) * e, v + .08 * k, U0 + (x + w - .08) * e, v + (h / u - .08) * k], 0x17191d, [.05, .5]); } }); });
    b.part("touchpad", () => b.at(move(0, -1.07, 0), () => { b.slab(rounded(2.26, 1.42, .09), top + .006, .014, C.dark, SATIN); b.slab(rounded(2.23, 1.39, .08), top + .009, .014, 0x9a9fa6, [.85, .3]); }));
    for (const s of [-1, 1]) b.part(s < 0 ? "speakerl" : "speakerr", () => { for (let i = 0; i < 5; i++) for (let j = 0; j < 30; j++) b.cyl(s * 2.57 + (i - 2) * .052, y0 - .03 - j * .057, top + .011, .015, .003, C.black, RUBBER, 8, 0); }, .03);
    b.part("fans", () => { for (let i = 0; i < 74; i++) if (i < 33 || i > 40) b.box((i - 36.5) * .062, D / 2 - .29, top + .011, .032, .15, .004, C.black, RUBBER, 0);
      for (const s of [-1, 1]) for (let i = 0; i < 22; i++) b.box(s * (.75 + i * .075), D / 2, -.005, .045, .02, .09, C.black, RUBBER, 0); }, .01);
    // the sockets on the two sides
    const port = (s, y, w, h, tongue = C.black) => { b.box(s * W / 2, y, -.005, .024, w + .03, h + .026, C.steel, METAL, .008); b.box(s * (W / 2 + .008), y, -.005, .016, w, h, C.black, PLASTIC, 0); b.box(s * (W / 2 + .013), y, -.005 + h * .12, .01, w * .8, h * .22, tongue, PLASTIC, 0); };
    const round = (s, y, r) => b.at(mul(move(s * W / 2, y, -.005), turn("y", s * Math.PI / 2)), () => { b.cyl(0, 0, 0, r, .03, C.steel, METAL, 20); b.cyl(0, 0, .012, r * .68, .012, C.black, PLASTIC, 20); });
    b.part("power", () => { round(-1, 1.32, .06); b.lamp(-W / 2 - .004, 1.17, 0, .012, .035, .022, 0xf3f0e4); }, .05);
    b.part("portsl", () => { port(-1, .72, .3, .085); port(-1, .34, .17, .05); port(-1, .06, .17, .05); }, .03);
    b.part("portsr", () => { port(1, .86, .26, .085, 0x2a55a8); port(1, .46, .26, .085, 0x2a55a8); round(1, .14, .045); }, .03);
  });
  b.at(mul(move(0, top + .015, -D / 2 + .06), turn("x", -.34)), () => {   // the lid, leaning back: x to the right, y up, z to the viewer
    const H = D, m = H / 2 + .07, cam = .07 + H - .078, sh = (W - .26) / 1.6;
    // the hinges stand outside the lid's part: its box would reach before the screen and take its clicks
    b.at(turn("y", Math.PI / 2), () => { for (const x of [-1.75, 1.75]) b.cyl(0, .03, x, .062, 1.1, C.dark, [1, .35], 20); });
    b.part("lid", () => {
      b.at(move(0, m, -.04), () => plate(W, H, .2, 0, .055, shell, alu)); b.at(move(0, m, -.002), () => b.slab(rounded(W - .05, H - .05, .18), 0, .022, 0x08090b, [0, .24]));
      b.at(back(0, m + .15, -.0795), () => b.print(0, 0, 0, 2.5, .625, LID.name, shell, alu)); b.print(0, .225, .0095, .92, .23, LID.name, 0x08090b, [0, .24]);
    });
    b.part("screen", () => b.print(0, .07 + H - .15 - sh / 2, .011, W - .26, sh, LID.screen, 0x07090c, [0, .1], 4));
    b.part("webcam", () => { b.cyl(0, cam, .012, .036, .01, 0x1c2026, [.4, .2], 20); b.cyl(0, cam, .018, .018, .006, 0x24406b, [0, .06], 16); b.box(.11, cam, .012, .016, .016, .006, C.mid, PLASTIC, 0); }, .04);
    b.part("mic", () => { for (const s of [-1, 1]) for (const k of [0, 1]) b.box(s * (.42 + k * .05), cam, .0115, .018, .018, .003, 0x3a4048, PLASTIC, 0); }, .03);
  });
}


// ——— the home page's own shapes, in the same materials as the app's parts ———
function monitor(b) {
  b.box(0, .6, 0, 5.2, 3.1, .16, C.ink, [.3, .4], .05); b.box(0, .64, .085, 5, 2.88, .012, 0x0a0d12, [0, .14], 0);
  for (let i = 0; i < 6; i++) b.lamp(-1.9 + i * .52, -.05 + i * .2, .095, 1.5 - i * .1, .05, .004, i % 2 ? 0x3b4658 : 0xffd533);
  b.box(0, -.95, -.12, .4, 1.1, .12, C.steel, [1, .34], .03); b.box(0, -1.55, .1, 2.1, .1, 1.1, C.steel, [1, .34], .03); b.lamp(2.25, -.86, .085, .09, .03, .01, 0x59f0a0);
}
function psu(b) {
  b.box(0, 0, 0, 3.4, 1.9, 2.6, C.ink, [.5, .45], .1); b.at(mul(move(-.55, .96, 0), turn("x", -Math.PI / 2)), () => { b.ring(0, 0, .02, 1.02, 1.14, .05, C.steel, METAL, 48); caseFan(b, { r: .98, struts: false }); for (const r of [.35, .6, .85]) b.ring(0, 0, .22, r, r + .035, .02, C.steel, METAL, 48); });
  b.mesh(0, 0, 1.31, 3, 1.6, C.mid, .12); b.box(.9, 0, 1.33, 1.1, .5, .02, C.yellow, [0, .35], .008); b.box(.9, 0, 1.345, .8, .08, .01, C.ink, PLASTIC, 0);
  for (let i = 0; i < 5; i++) for (const y of [-.3, .2]) b.box(1.72, y, -.85 + i * .4, .05, .3, .3, C.black, PLASTIC, .01);
}
function tablet(b) {
  b.at(turn("x", -.95), () => { b.slab(rounded(5.2, 3.3, .22), 0, .18, C.ink, [.2, .4]); b.box(.35, 0, .095, 3.9, 2.7, .012, 0x2a2f36, [.1, .5], 0);
    for (let i = 0; i < 5; i++) b.cyl(-2.16, .9 - i * .36, .11, .11, .04, C.dark, SATIN, 20); b.ring(-2.16, -1.05, .11, .14, .2, .03, C.steel, METAL, 32);
    for (let i = 0; i < 9; i++) b.lamp(-.9 + i * .26, -.5 + Math.sin(i * .8) * .42, .11, .2, .05, .004, 0xffd533); });
  b.tube([[1.3, .62, 1.5], [2.2, 1.75, .9], [2.55, 2.15, .7]], .11, C.dark, [.6, .35], 20); b.tube([[1.14, .43, 1.6], [1.3, .62, 1.5]], .055, C.steel, METAL, 16);
}
function chassis(b) {
  const W = 3.6, H = 4.4, D = 3.4, x = W / 2, y = H / 2, z = D / 2;
  for (const s of [-1, 1]) for (const t of [-1, 1]) { b.box(s * x, 0, t * z, .14, H, .14, C.dark, [.9, .36], .03); b.box(0, s * y, t * z, W, .14, .14, C.dark, [.9, .36], .03); b.box(s * x, t * y, 0, .14, .14, D, C.dark, [.9, .36], .03); }
  b.box(0, 0, -z, W - .1, H - .1, .06, 0x343a42, [.5, .45], .02); b.box(0, -y + .45, 0, W - .14, .8, D - .14, C.ink, [.4, .45], .05); b.box(0, -y, 0, W, .1, D, C.dark, [.9, .4], .03);
  for (let i = 0; i < 26; i++) b.box(-1.55 + i * .124, y, 0, .045, .06, D - .4, C.dark, [.8, .4], 0);
  for (let i = 0; i < 3; i++) b.at(move(1.05, 1.35 - i * 1.02, -z + .24), () => caseFan(b, { r: .46 }));
  b.box(0, -y + .45, z - .05, .9, .08, .02, C.yellow, [0, .35], .008); for (const s of [-1, 1]) for (const t of [-1, 1]) b.cyl(s * 1.4, -y - .16, t * 1.3, .2, .2, C.black, RUBBER, 24);
}
function cable(b) {
  const loop = smooth(Array.from({ length: 22 }, (_, i) => { const t = i / 21 * Math.PI * 4.3; return [Math.cos(t) * (1.7 - i * .02), Math.sin(t) * (1.25 - i * .01), -.5 + i * .05]; }), 6);
  b.tube(loop, .15, C.dark, [.1, .55], 14);
  for (const [p, q] of [[loop[1], loop[0]], [loop.at(-2), loop.at(-1)]]) b.at(mul(move(q[0], q[1], q[2]), turn("z", Math.atan2(q[1] - p[1], q[0] - p[0]))), () => {
    b.box(.34, 0, 0, .7, .62, .3, C.yellow, [0, .36], .08); b.box(.86, 0, 0, .36, .46, .16, C.steel, METAL, .02); for (let i = 0; i < 5; i++) b.box(1.02, -.16 + i * .08, .085, .12, .035, .012, C.gold, GOLD, 0); });
}
const SHAPES = { monitor, psu, tablet, chassis, cable };

// ——— printed pieces, on one 1024 px square ———
// The laptop's own: a wallpaper, the legends of its keys and its maker's name.
function laptopAtlas(brand, doc) {
  const cv = doc.createElement("canvas"); cv.width = cv.height = 1024; const g = cv.getContext("2d"), W = 832, H = 520;
  g.save(); g.beginPath(); g.rect(0, 0, W, H); g.clip();
  const sky = g.createLinearGradient(0, 0, W, H); [[0, "#0d1b33"], [.55, "#1d3a63"], [1, "#5b4a3c"]].forEach(([k, c]) => sky.addColorStop(k, c)); g.fillStyle = sky; g.fillRect(0, 0, W, H);
  for (let k = 0; k < 9; k++) { const y = 210 + k * 34, f = g.createLinearGradient(0, y - 60, W, y + 120); f.addColorStop(0, `rgba(${40 + k * 10},${100 + k * 9},190,.28)`); f.addColorStop(.6, `rgba(255,${190 - k * 7},70,${.1 + k * .035})`); f.addColorStop(1, "rgba(255,213,51,.5)"); g.fillStyle = f;
    g.beginPath(); g.moveTo(0, H); for (let x = 0; x <= W; x += 8) g.lineTo(x, y + Math.sin(x * .0068 + k * .55) * (62 - k * 3) - x * (.16 - k * .012)); g.lineTo(W, H); g.fill(); }
  g.fillStyle = "rgba(10,14,22,.62)"; g.fillRect(0, H - 34, W, 34); for (let i = 0; i < 7; i++) { g.fillStyle = i ? "rgba(233,235,236,.5)" : "#ffd533"; g.beginPath(); g.roundRect(W / 2 - 98 + i * 30, H - 26, 18, 18, 5); g.fill(); }
  g.restore(); g.textAlign = "center"; g.textBaseline = "middle"; g.fillStyle = "rgba(238,240,242,.92)";
  const e = 60, y0 = LID.keys[1] * 1024; TOPS.forEach((row, r) => { for (const { x, w, word: s } of row) s.split("|").forEach((c, i, all) => { g.font = `600 ${all.length > 1 || r === 0 ? 17 : s.length > 1 ? 18 : 27}px Archivo, "Segoe UI Symbol", Arial`; g.fillText(c, (x + w / 2) * e, y0 + (r ? r - .38 + .52 : .32) * e * .998 + (all.length > 1 ? (i - .5) * 30 : 0)); }); });
  if (brand) { g.fillStyle = "#e9ebec"; g.font = "700 88px Archivo, Arial"; g.fillText(brand, 256, 962, 480); }
  return cv;
}
function atlas(kind, name, doc) {
  const cv = doc.createElement("canvas"); cv.width = cv.height = 1024; const g = cv.getContext("2d");
  // copper traces: bundles that run straight, then turn by 45 degrees, with their vias (the same drawing every time)
  let seed = 7; const rnd = () => (seed = (seed * 16807) % 2147483647) / 2147483647, green = kind === "cpu" || kind === "drive";
  g.save(); g.beginPath(); g.rect(0, 0, 511, 511); g.clip(); g.lineCap = "round"; g.lineWidth = 1.6; g.strokeStyle = green ? "rgba(120,200,150,.2)" : "rgba(170,185,200,.15)"; g.fillStyle = "rgba(226,184,96,.55)";
  for (let k = 0; k < 46; k++) { const x = rnd() * 512, y = rnd() * 512, n = 2 + Math.floor(rnd() * 5), flat = rnd() < .5, up = rnd() < .5 ? 1 : -1, l = 40 + rnd() * 150, m = 20 + rnd() * 60;
    for (let i = 0; i < n; i++) { const px = flat ? x : x + i * 5, py = flat ? y + i * 5 : y, qx = px + (flat ? l : 0), qy = py + (flat ? 0 : l); g.beginPath(); g.moveTo(px, py); g.lineTo(qx, qy); g.lineTo(qx + (flat ? m : m * up), qy + (flat ? m * up : m)); g.stroke(); g.beginPath(); g.arc(px, py, 2.6, 0, 7); g.fill(); } }
  g.restore(); g.textAlign = "center";
  // the name engraved on the processor's lid
  const rows = [""]; for (const w of String(name || "").split(/\s+/)) { const s = `${rows.at(-1)} ${w}`.trim(); if (s.length > 14 && rows.at(-1)) rows.push(w); else rows[rows.length - 1] = s; }
  g.fillStyle = "rgba(38,42,46,.86)"; g.font = "600 50px Archivo, Arial"; rows.slice(0, 4).forEach((r, i) => g.fillText(r, 768, 130 + i * 60, 450));
  if (name) for (let i = 0; i < 17; i++) for (let j = 0; j < 17; j++) if (!i || !j || (i * 3 + j * 13 + i * j) % 7 > 2) g.fillRect(717 + i * 6, 376 + j * 6, 6, 6);
  // the name plate of a memory stick and of the graphics card's back
  g.fillStyle = "#e9ebec"; g.font = "italic 700 62px Archivo, Arial"; g.fillText(name || "", 256, 594, 470); g.fillStyle = "#ffd533"; g.fillRect(56, 614, 400, 5);
  // the solid-state drive's label: its kind only, no maker and no capacity
  g.fillStyle = "#15181c"; g.fillRect(768, 512, 256, 512); g.fillStyle = "#ffd533"; g.fillRect(768, 512, 256, 20); g.fillStyle = "#e9ebec"; g.font = "700 84px Archivo, Arial"; g.fillText("M.2", 896, 690, 220); g.font = "500 36px Archivo, Arial"; g.fillText("NVMe SSD", 896, 744, 220);
  for (let i = 0; i < 40; i++) if ((i * 7) % 5 > 1) g.fillRect(806 + i * 4.6, 900, 2.8, 58);
  return cv;
}

// ——— shaders ———
const VS = `#version 300 es
in vec3 p,n,c;in vec4 m;in vec2 uv;uniform mat4 R,P,L;uniform vec3 ro,ra;uniform float rt;out vec3 W,N,B,O;out vec4 T,S;out vec2 U;
vec3 spin(vec3 v){float k=cos(rt),s=sin(rt);return v*k+cross(ra,v)*s+ra*dot(ra,v)*(1.-k);}
void main(){vec3 q=p,w=n;if(rt!=0.){q=spin(p-ro)+ro;w=spin(n);}O=p;W=(R*vec4(q,1.)).xyz;N=mat3(R)*w;B=c;T=m;U=uv;S=L*vec4(W,1.);gl_Position=P*vec4(W,1.);}`;
const FS = `#version 300 es
precision highp float;precision highp sampler2DShadow;in vec3 W,N,B,O;in vec4 T,S;in vec2 U;uniform sampler2D decal,strip,live;uniform sampler2DShadow sh;uniform vec3 eye,key;uniform float hot,lift,on;uniform vec2 px;out vec4 o;
float bx(float x,float w,float e){return 1.-smoothstep(w-e,w+e,abs(x));}
vec3 env(vec3 r,float g){float e=mix(.05,.7,g);vec3 c=mix(vec3(.05,.047,.045),vec3(.30,.31,.33),smoothstep(-.7,1.,r.y));
 float f=max(dot(r,normalize(vec3(-.45,.75,.5))),0.);c+=vec3(3.1,3.0,2.85)*bx(dot(r,vec3(.82,.45,.06)),.42,e)*bx(dot(r,normalize(vec3(-.2,-.45,.8))),.34,e)*smoothstep(0.,.35,f)/(1.+g*1.4);
 c+=vec3(1.25,1.3,1.45)*bx(r.x-.86,.13,e*.6)*bx(r.y-.1,.62,e)*step(-.4,r.z)/(1.+g);c+=vec3(.62,.61,.58)*smoothstep(-.2,1.,r.z)*(.34+.9*smoothstep(-.34,.3,r.y*.75+r.x*.65));c+=vec3(1.0,.78,.42)*bx(r.x+.9,.1,e*.6)*bx(r.y+.05,.55,e)/(1.+g);return c;}
float hash(vec2 v){return fract(sin(dot(v,vec2(127.1,311.7)))*43758.5453);}
float hole(vec2 q){const vec2 r=vec2(1.,1.732);vec2 a=mod(q,r)-r*.5,b=mod(q-r*.5,r)-r*.5,g=abs(dot(a,a)<dot(b,b)?a:b);return max(g.x,dot(g,vec2(.5,.866)));}
float shade(){vec3 s=S.xyz*.5+.5;if(s.x<0.||s.x>1.||s.y<0.||s.y>1.||s.z>1.)return 1.;float a=0.;for(int i=-1;i<=1;i++)for(int j=-1;j<=1;j++)a+=texture(sh,vec3(s.xy+vec2(i,j)*px*1.5,s.z-.0025));return a/9.;}
void main(){int k=int(T.z+.5);if(k==5){o=vec4(0.,0.,0.,lift*pow(max(0.,1.-length(U-.5)*2.),1.7));return;}
 if(k==10&&hole(U)<.4)discard;
 vec3 V=normalize(eye-W),n=normalize(N);if(dot(n,V)<0.)n=-n;vec3 b=B;float me=T.x,g=T.y;vec3 em=vec3(0.);
 if(k==1){vec3 s=texture(strip,U).rgb;em=s*s*1.15;b=vec3(.12);}
 if(k==9){vec3 s=texture(strip,U).rgb;em=s*s*(.12+.62*max(dot(n,V),0.));b=vec3(.04);}
 if(k==2){vec4 t=texture(decal,U);b=mix(b,t.rgb*t.rgb,t.a);if(me>.9)me=mix(me,.1,t.a);}
 if(k==3)em=b*1.6*on;
 if(k==4){vec3 t=texture(decal,U).rgb;em=t*t*1.25*on;}
 if(k==7){float q=hash(vec2(floor(O.y*90.),floor(O.z*90.)));g=clamp(g+(q-.5)*.12,.1,1.);b*=.95+.1*q;}
 if(k==8){float q=atan(U.y,U.x)+.5*eye.x+W.x*.12,z=pow(abs(cos(q-.9)),18.)+.7*pow(abs(cos(q+.55)),40.);b*=.3+.75*z;b*=.96+.04*sin(length(U)*170.);}
 g=clamp(g,.06,1.);float nv=max(dot(n,V),.001),nl=max(dot(n,key),0.),s=nl>0.?shade():0.;vec3 H=normalize(V+key);float nh=max(dot(n,H),0.),vh=max(dot(V,H),0.),a=g*g,a2=a*a,d=nh*nh*(a2-1.)+1.;
 vec3 f0=mix(vec3(.04),b,me),F=f0+(1.-f0)*pow(max(1.-vh,0.),5.);float kk=(g+1.)*(g+1.)/8.,G=1./((nl*(1.-kk)+kk)*(nv*(1.-kk)+kk)*4.);
 vec3 spec=F*min(a2/(3.1416*d*d),14.)*G,dif=b*(1.-me)*(1.-F)/3.1416,col=(spec+dif)*nl*s*vec3(3.5,3.38,3.15);
 vec4 e=g*vec4(-1.,-.0275,-.572,.022)+vec4(1.,.0425,1.04,-.04);float a4=min(e.x*e.x,exp2(-9.28*nv))*e.x+e.y;vec2 ab=vec2(-1.04,1.04)*a4+e.zw;
 float occ=.62+.38*s;col+=env(reflect(-V,n),g)*(f0*ab.x+ab.y)*occ;col+=b*(1.-me)*(mix(vec3(.16,.155,.15),vec3(.46,.47,.5),n.y*.5+.5)+.12*max(n.z,0.))*occ;
 col=col*1.5+em;if(hot>0.&&abs(T.w-hot)<.5)col=col*1.35+vec3(1.,.72,.1)*(.05+.5*pow(max(1.-nv,0.),2.));
 col=col*(2.51*col+.03)/(col*(2.43*col+.59)+.14);o=vec4(pow(clamp(col,0.,1.),vec3(1./2.2)),1.);
 if(k==6)o.rgb=min(texture(live,U).rgb*.97*on+env(reflect(-V,n),.12)*.03,1.);}`;
const DEPTH = `#version 300 es
precision mediump float;void main(){}`;

const built = new Map();   // a model's points, kept: the same part is shown again on every visit to its page
let told = "";   // how the models are drawn, said to the app's log once: a broken picture reported from another PC is traced to it
const tell = (how) => { if (how !== told) call("app.model3d", { how: told = how }).catch(() => {}); };

// name (the part's own; for a laptop its maker's), socket, ram (name on the sticks), colors(lane, seconds) (live light colours, see LANE; null = not known), modules (sticks), onPick(part), onHover(part or null), onFrame(project)
function model3d(host, kind, { name = "", socket = "AM4", ram = "", colors = null, modules = 0, onPick = null, onHover = null, onFrame = null } = {}) {
  const doc = host.ownerDocument, canvas = doc.createElement("canvas");
  canvas.style.cssText = "width:100%;height:100%;display:block;cursor:grab;touch-action:none";
  canvas.setAttribute("role", "img"); canvas.setAttribute("aria-label", word("Hy_Orbit")); host.append(canvas);
  // Where the browser has no graphics card for the page (no working driver, a blocked one, the software drawing setting) it can still draw
  // WebGL with the processor: the whole picture, once for each change and never on a timer. Only without any WebGL2 is it the flat one.
  const want = { antialias: true, alpha: true, premultipliedAlpha: true, preserveDrawingBuffer: true };
  let gl = canvas.getContext("webgl2", { ...want, failIfMajorPerformanceCaveat: true });
  const slow = !gl && !!(gl = canvas.getContext("webgl2", want));
  const still = !gl || slow || matchMedia("(prefers-reduced-motion: reduce)").matches || "still" in doc.documentElement.dataset;
  const REST = { modem: [-.42, .5], drive: [-.36, .3], pc: [-.2, -.05], laptop: [-.34, .5], ram: [-.4, .3] }[kind] || [-.36, .32], rig = kind === "pc" || kind === "laptop", face3 = kind === "pc" || kind === "aio", SWING = rig ? .13 : .42, FOV = .46, SH = 1024, KEY = unit(kind === "pc" ? [-.36, .42, .86] : [-.42, .78, .62]);   // into the open case from the front, under its roof
  let [a, tilt] = REST, zoom = 1, grab = false, dragged = false, stopped = false, seen = false, visible = true, hot = 0, off = false, power = 1, turned = 0, last = 0, frame = 0, timer = 0, sticks = Math.min(4, modules || 2), desk = "", mesh, dist, fitted = 0, R, PV, prog, dprog, vao, vbo, tex, strip, live, shown = 0, shadowTex, fbo, U, DU;

  const aspect = () => face.canvas.width / face.canvas.height;
  function build() {
    const key = `${kind}|${sticks}|${socket}|${desk}|${face3 ? aspect() : ""}`; mesh = built.get(key); if (!mesh) built.set(key, mesh = shape());
    fitted = 0; if (gl) { gl.bindBuffer(gl.ARRAY_BUFFER, vbo); gl.bufferData(gl.ARRAY_BUFFER, mesh.data, gl.STATIC_DRAW); }
  }
  function shape() {
    const b = builder();
    if (kind === "gpu") gpu(b);
    else if (kind === "ram") { const pos = Array.from({ length: sticks }, (_, i) => i + (i >= 2 ? .7 : 0)), mid = pos.at(-1) / 2; for (const p of pos) b.at(move((p - mid) * .42, (p - mid) * -.1, (mid - p) * .92), () => ramStick(b)); }
    else if (kind === "fan") caseFan(b); else if (kind === "cpu") cpu(b, socket); else if (kind === "aio") { pump(b, aspect()); const w = pumpFace(aspect())[0] / 2; for (const s of [-1, 1]) b.tube(smooth([[w + .1, s * .2, .5], [w + .4, s * .2, .5], [w + .75, .25 + s * .16, .42], [w + .95, .75 + s * .06, .3], [w + 1 + s * -.03, 1.25, .2 + s * .1]], 10), .085, C.ink, [.05, .62], 16); } else if (kind === "modem") modem(b); 
    else if (kind === "pc") { tower(b, sticks, aspect());
      if (desk.includes("keyboard")) b.part("keyboard", () => b.at(mul(move(-.62, -3.66, 2.2), size(.94)), () => keyboard(b)));
      if (desk.includes("mouse")) b.part("mouse", () => b.at(mul(move(2.4, -3.66, 2.8), turn("y", -.12)), () => mouse(b))); }
    else if (kind === "laptop") { laptop(b, desk.includes("bar")); if (desk.includes("mouse")) b.part("mouse", () => b.at(mul(move(3.7, -.17, .5), turn("y", -.12)), () => mouse(b))); }
    else if (kind === "drive") { b.at(mul(move(-.75, 0, 0), turn("y", .1)), () => hdd(b)); b.at(mul(move(1.35, -.02, .35), turn("y", -.12)), () => m2(b)); }
    else if (SHAPES[kind]) SHAPES[kind](b);
    else board(b);
    const d = b.data, box = (from, to, inv = ID) => { const lo = [9, 9, 9], hi = [-9, -9, -9]; for (let i = from; i < to; i += FLOATS) { const q = inv === ID ? [d[i], d[i + 1], d[i + 2]] : apply(inv, [d[i], d[i + 1], d[i + 2]]); for (let k = 0; k < 3; k++) { lo[k] = Math.min(lo[k], q[k]); hi[k] = Math.max(hi[k], q[k]); } } return { lo, hi }; };
    const solid = d.length / FLOATS, { lo, hi } = box(0, d.length), mid = lo.map((v, k) => (v + hi[k]) / 2); if (desk && kind === "pc") { mid[1] -= .12; mid[2] = .45; }   // turned round the case, and raised: what stands before it reaches lower on the picture
    for (const p of b.parts.values()) { p.inv = p.T === ID ? ID : unmove(p.T); const { lo, hi } = box(p.from, p.to, p.inv); Object.assign(p, { lo: lo.map((v) => v - p.pad), hi: hi.map((v) => v + p.pad) }); }
    // the soft shadow it stands on, after the solids
    const fy = lo[1] - (rig || kind === "modem" ? .02 : .3), sx = (hi[0] - lo[0]) * .78, sz = Math.max((hi[2] - lo[2]) * 1.2, 1.5);
    for (const [x, z] of [[-1, -1], [1, -1], [1, 1], [1, 1], [-1, 1], [-1, -1]]) d.push(mid[0] + x * sx, fy, mid[2] + z * sz, 0, 1, 0, 0, 0, 0, 0, 1, 5, 0, x / 2 + .5, z / 2 + .5);
    return { data: new Float32Array(d), solid, rotors: b.rotors, parts: b.parts, mid, radius: Math.hypot(...hi.map((v, k) => v - lo[k])) / 2 };
  }
  const view = (yaw, pitch) => mul(mul(turn("x", pitch), turn("y", yaw)), move(...mesh.mid.map((v) => -v)));
  // how far the camera stands for the whole part to stay inside at every angle of its swing
  function fit(aspect) {
    const kept = mesh.fits ??= new Map(), at = aspect.toFixed(2); if (kept.has(at)) return kept.get(at);
    let need = 0; const t = Math.tan(FOV / 2), d = mesh.data, step = FLOATS * Math.max(1, Math.floor(mesh.solid / 1500));
    for (const y of [-SWING, 0, SWING]) { const V = view(REST[0] + y, REST[1]); for (let i = 0; i < mesh.solid * FLOATS; i += step) { const q = apply(V, [d[i], d[i + 1], d[i + 2]]); need = Math.max(need, q[2] + Math.abs(q[0]) / (t * aspect), q[2] + Math.abs(q[1]) / t); } }
    kept.set(at, need * 1.05); return need * 1.05;
  }
  function program(fs) {
    const p = gl.createProgram(); for (const [t, s] of [[gl.VERTEX_SHADER, VS], [gl.FRAGMENT_SHADER, fs]]) { const x = gl.createShader(t); gl.shaderSource(x, s); gl.compileShader(x); gl.attachShader(p, x); }
    ["p", "n", "c", "m", "uv"].forEach((n, i) => gl.bindAttribLocation(p, i, n)); gl.linkProgram(p); if (!gl.getProgramParameter(p, gl.LINK_STATUS)) tell(`failed: ${gl.getProgramInfoLog(p)}`); return p;
  }
  const uniforms = (p) => new Proxy({}, { get: (o, n) => (o[n] ??= gl.getUniformLocation(p, n)) });
  if (gl) {
    prog = program(FS); dprog = program(DEPTH); U = uniforms(prog); DU = uniforms(dprog); vbo = gl.createBuffer(); vao = gl.createVertexArray(); gl.bindVertexArray(vao); gl.bindBuffer(gl.ARRAY_BUFFER, vbo);
    let off = 0; [3, 3, 3, 4, 2].forEach((n, i) => { gl.enableVertexAttribArray(i); gl.vertexAttribPointer(i, n, gl.FLOAT, false, FLOATS * 4, off * 4); off += n; });
    tex = gl.createTexture(); strip = gl.createTexture(); shadowTex = gl.createTexture(); fbo = gl.createFramebuffer();
    gl.bindTexture(gl.TEXTURE_2D, strip); gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR);
    gl.bindTexture(gl.TEXTURE_2D, shadowTex); gl.texImage2D(gl.TEXTURE_2D, 0, gl.DEPTH_COMPONENT24, SH, SH, 0, gl.DEPTH_COMPONENT, gl.UNSIGNED_INT, null);
    for (const [k, v] of [[gl.TEXTURE_MIN_FILTER, gl.LINEAR], [gl.TEXTURE_MAG_FILTER, gl.LINEAR], [gl.TEXTURE_COMPARE_MODE, gl.COMPARE_REF_TO_TEXTURE], [gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE], [gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE]]) gl.texParameteri(gl.TEXTURE_2D, k, v);
    gl.bindFramebuffer(gl.FRAMEBUFFER, fbo); gl.framebufferTexture2D(gl.FRAMEBUFFER, gl.DEPTH_ATTACHMENT, gl.TEXTURE_2D, shadowTex, 0); gl.bindFramebuffer(gl.FRAMEBUFFER, null);
    const print = () => { gl.activeTexture(gl.TEXTURE0); gl.bindTexture(gl.TEXTURE_2D, tex); gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, gl.RGBA, gl.UNSIGNED_BYTE, kind === "laptop" ? laptopAtlas(name, doc) : atlas(kind, kind === "ram" ? ram || "MEMORY" : ["cpu", "gpu"].includes(kind) ? name : "", doc)); gl.generateMipmap(gl.TEXTURE_2D); };
    print(); doc.fonts?.ready.then(() => { if (!stopped) { print(); draw(); } });
    if (face3) { live = gl.createTexture(); gl.bindTexture(gl.TEXTURE_2D, live); for (const [k, v] of [[gl.TEXTURE_MIN_FILTER, gl.LINEAR_MIPMAP_LINEAR], [gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE], [gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE]]) gl.texParameteri(gl.TEXTURE_2D, k, v); gl.bindTexture(gl.TEXTURE_2D, tex); }
    const an = gl.getExtension("EXT_texture_filter_anisotropic"); if (an) gl.texParameterf(gl.TEXTURE_2D, an.TEXTURE_MAX_ANISOTROPY_EXT, 8);
    gl.enable(gl.DEPTH_TEST);
  }
  if (!told.startsWith("failed")) { const info = gl?.getExtension("WEBGL_debug_renderer_info"); tell(gl ? `${slow ? "software " : ""}WebGL2, ${gl.getParameter(info ? info.UNMASKED_RENDERER_WEBGL : gl.RENDERER)}` : "flat (no WebGL2)"); }
  build();
  const again = () => draw(); if (face3 && still) addEventListener("cooler-face", again);
  if (face3) { const was = aspect(); face.ready().then(() => { if (!stopped) { if (aspect() !== was) build(); draw(); } }); }
  if ((kind === "ram" || kind === "pc") && !modules) ramModules().then((n) => { if (n > 0 && Math.min(4, n) !== sticks && !stopped) { sticks = Math.min(4, n); build(); draw(); } });

  // the strips' colours now, a row for each lane: the real ones when the caller has them, else a slow run of hues (warm white in the tower, dark on a laptop: its keyboard is lit only where its lights are known)
  const pixels = new Uint8Array(512 * LANES);
  function lights(t) {
    const seconds = still ? .7 : t / 1000, hue = (h, n) => { const k = (n + h / 30) % 12; return 255 * (.52 - .48 * Math.max(-1, Math.min(k - 3, 9 - k, 1))); };
    for (let lane = 0; lane < (rig ? LANES : 1); lane++) {
      const own = colors?.(lane, seconds)?.map((hex) => /^#[0-9a-f]{6}$/i.test(hex) ? [1, 3, 5].map((i) => parseInt(hex.slice(i, i + 2), 16)) : null);
      for (let j = 0; j < 128; j++) { const q = j / 128, w = .5 + .5 * Math.sin(q * TAU + t * .0007), h = ((q * .35 + t * .00006) % 1) * 360;
        const at = Math.max(0, q * own?.length - .5), l = own?.[Math.floor(at)], m = own?.[Math.ceil(at)] || l;
        const c = (kind === "pc" && lane === LANE.cable ? l?.map((v, k) => v + (m[k] - v) * (at % 1)) : own?.[Math.floor(q * own.length)])   // light guides run one colour into the next
          || (kind === "pc" && (lane === LANE.cable || lane === LANE.radiator) ? [0, 8, 4].map((n) => hue((q * 300 + t * .03) % 360, n)) : kind === "laptop" ? [0, 0, 0] : face3 ? [255, 176 + 44 * w, 40 + 110 * w] : [hue(h, 0), hue(h, 8), hue(h, 4)]);
        pixels.set([...c.map((v) => v * power), 255], (lane * 128 + j) * 4); }
    }
  }
  function draw(now = performance.now()) {
    const q = slow ? devicePixelRatio || 1 : Math.min(2, Math.max(1.5, devicePixelRatio || 1)), w = Math.round(canvas.clientWidth * q), h = Math.round(canvas.clientHeight * q); if (!w || !h || stopped) return;
    if (canvas.width !== w || canvas.height !== h) { canvas.width = w; canvas.height = h; }
    const asp = w / h; if (fitted !== asp) { fitted = asp; dist = fit(asp); }
    const dt = Math.max(0, Math.min(100, now - last)) / 1000; last = now;   // the power button: the lights fade and the fans run down
    power = still ? +!off : Math.max(0, Math.min(1, power + (off ? -dt : dt) / 1.2)); if (!still) turned = (turned + dt * power) % 1e4;
    const t = still ? 0 : now, D = dist / zoom, r = mesh.radius, f = 1 / Math.tan(FOV / 2), near = Math.max(.1, D - r * 1.4), far = D + r * 1.6;
    R = view(a + (grab || still ? 0 : SWING * Math.sin(t * .00045)), tilt);
    PV = mul([f / asp, 0, 0, 0, 0, f, 0, 0, 0, 0, (far + near) / (near - far), -1, 0, 0, 2 * far * near / (near - far), 0], move(0, 0, -D));
    lights(t); if (!gl) { flat(w, h); onFrame?.(project); return; }
    gl.bindVertexArray(vao);
    // the key light's own view, looking down KEY at the middle
    const z = KEY, x = unit(cross([0, 1, 0], z)), y = cross(z, x), s = 1 / (r * 1.02), L = [x[0] * s, y[0] * s, -z[0] * s, 0, x[1] * s, y[1] * s, -z[1] * s, 0, x[2] * s, y[2] * s, -z[2] * s, 0, 0, 0, 0, 1];
    const run = (u, from, n, angle) => { gl.uniform1f(u.rt, angle); if (n > 0) gl.drawArrays(gl.TRIANGLES, from, n); };
    const pass = (u) => { let from = 0; for (const o of mesh.rotors) { run(u, from, o.from - from, 0); gl.uniform3fv(u.ro, o.o); gl.uniform3fv(u.ra, o.ax); run(u, o.from, o.count, (turned * o.speed) % TAU || .001); from = o.from + o.count; } run(u, from, mesh.solid - from, 0); };
    gl.disable(gl.BLEND); gl.useProgram(dprog); gl.activeTexture(gl.TEXTURE2); gl.bindTexture(gl.TEXTURE_2D, null); gl.bindFramebuffer(gl.FRAMEBUFFER, fbo); gl.viewport(0, 0, SH, SH); gl.clear(gl.DEPTH_BUFFER_BIT); gl.uniformMatrix4fv(DU.R, false, R); gl.uniformMatrix4fv(DU.P, false, L); gl.uniformMatrix4fv(DU.L, false, L); pass(DU);
    gl.bindFramebuffer(gl.FRAMEBUFFER, null); gl.viewport(0, 0, w, h); gl.clearColor(0, 0, 0, 0); gl.clear(gl.COLOR_BUFFER_BIT | gl.DEPTH_BUFFER_BIT); gl.useProgram(prog);
    gl.bindTexture(gl.TEXTURE_2D, shadowTex); gl.activeTexture(gl.TEXTURE1); gl.bindTexture(gl.TEXTURE_2D, strip); gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, 128, LANES, 0, gl.RGBA, gl.UNSIGNED_BYTE, pixels); gl.activeTexture(gl.TEXTURE0); gl.bindTexture(gl.TEXTURE_2D, tex);
    if (live) { const now = face.paint(still ? 700 : t); gl.activeTexture(gl.TEXTURE3); gl.bindTexture(gl.TEXTURE_2D, live); if (now !== shown) { shown = now; gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, gl.RGBA, gl.UNSIGNED_BYTE, face.canvas); gl.generateMipmap(gl.TEXTURE_2D); } gl.activeTexture(gl.TEXTURE0); }
    gl.uniform1i(U.live, live ? 3 : 0); gl.uniform1i(U.decal, 0); gl.uniform1i(U.strip, 1); gl.uniform1i(U.sh, 2); gl.uniformMatrix4fv(U.R, false, R); gl.uniformMatrix4fv(U.P, false, PV); gl.uniformMatrix4fv(U.L, false, L); gl.uniform3f(U.eye, 0, 0, D); gl.uniform3fv(U.key, KEY); gl.uniform2f(U.px, 1 / SH, 1 / SH); gl.uniform1f(U.hot, hot); gl.uniform1f(U.on, power); gl.uniform1f(U.lift, doc.documentElement.dataset.theme === "light" ? .42 : .62);
    pass(U);
    gl.enable(gl.BLEND); gl.blendFunc(gl.ONE, gl.ONE_MINUS_SRC_ALPHA); gl.depthMask(false); run(U, mesh.solid, 6, 0); gl.depthMask(true);
    onFrame?.(project);
  }
  // without WebGL2: the same solids as flat shaded faces, far ones first
  // ponytail: no shadow, prints or turning blades here; the software path is a plain picture
  function flat(w, h) {
    const g = canvas.getContext("2d"), d = mesh.data, faces = []; if (!g) return; g.clearRect(0, 0, w, h);
    for (let i = 0; i < mesh.solid * FLOATS; i += FLOATS * 3) {
      const n = dir(R, [d[i + 3], d[i + 4], d[i + 5]]); if (n[2] < 0) continue;
      const pts = [0, 1, 2].map((k) => { const j = i + k * FLOATS, q = apply(R, [d[j], d[j + 1], d[j + 2]]), s = apply4(PV, q); return [(s[0] / s[3] + 1) * w / 2, (1 - s[1] / s[3]) * h / 2, q[2]]; }), l = .35 + .65 * Math.max(0, n[0] * KEY[0] + n[1] * KEY[1] + n[2] * KEY[2]);
      faces.push([pts[0][2] + pts[1][2] + pts[2][2], pts, `rgb(${[6, 7, 8].map((k) => d[i + 11] === 1 || d[i + 11] === 9 ? pixels[(Math.floor(d[i + 14] * LANES) * 128 + Math.floor(d[i + 13] * 128)) * 4 + k - 6] : Math.round(255 * Math.min(1, d[i + k] ** .4545 * l))).join()})`]); }
    for (const [, p, c] of faces.sort((x, y) => x[0] - y[0])) { g.fillStyle = g.strokeStyle = c; g.beginPath(); p.forEach((q) => g.lineTo(q[0], q[1])); g.closePath(); g.fill(); g.stroke(); }
  }
  // where a part stands on the picture, in shares of its width and height
  function project(part) { const p = mesh.parts.get(part); if (!p) return null; const s = apply4(PV, apply(mul(R, p.T), [(p.lo[0] + p.hi[0]) / 2, (p.lo[1] + p.hi[1]) / 2, p.hi[2]])); return [(s[0] / s[3] + 1) / 2, (1 - s[1] / s[3]) / 2]; }
  // the nearest part under the pointer: its ray against each part's box
  function under(e) {
    const c = canvas.getBoundingClientRect(), t = Math.tan(FOV / 2), x = (((e.clientX - c.left) / c.width) * 2 - 1) * t * c.width / c.height, y = (1 - ((e.clientY - c.top) / c.height) * 2) * t;
    const inv = unmove(R), from = apply(inv, [0, 0, dist / zoom]), way = dir(inv, [x, y, -1]);
    let best = null, near = 1e9;
    for (const [name, p] of mesh.parts) { const o = apply(p.inv, from), v = dir(p.inv, way); let t0 = -1e9, t1 = 1e9; for (let k = 0; k < 3; k++) { const i = (p.lo[k] - o[k]) / v[k], j = (p.hi[k] - o[k]) / v[k]; t0 = Math.max(t0, Math.min(i, j)); t1 = Math.min(t1, Math.max(i, j)); } if (t0 > t1 || name === "power" && v[2] > 0) continue; if (name === "board") t0 = 1e8;   // everything else sits on it, so it is picked only where nothing else is
      if (t0 < near) { near = t0; best = name; } }
    return best;
  }
  const light = (part) => { const id = mesh.parts.get(part)?.id || 0; if (id === hot) return; hot = id; canvas.style.cursor = id ? "pointer" : "grab"; onHover?.(id ? part : null); draw(); };
  canvas.addEventListener("click", (e) => { if (dragged) return e.stopPropagation(); const p = onPick && under(e); if (p === "power") { off = !off; draw(); } else if (p) onPick(p); });
  canvas.onpointerdown = (e) => { dragged = false; grab = true; canvas.setPointerCapture(e.pointerId); };
  canvas.onpointerup = canvas.onpointercancel = () => { if (!dragged) grab = false; };
  canvas.onpointermove = (e) => {
    if (!canvas.hasPointerCapture(e.pointerId)) { if (onPick) light(under(e)); return; }
    if (Math.abs(e.movementX) + Math.abs(e.movementY) > 1) dragged = true;
    a += e.movementX * .011; tilt = Math.max(-1.4, Math.min(1.4, tilt + e.movementY * .011)); draw();
  };
  canvas.onpointerleave = () => { if (onPick) light(null); };
  canvas.ondblclick = () => { [a, tilt] = REST; grab = false; zoom = 1; draw(); };
  // wheel zoom, 100% to 150%; the page keeps scrolling once the limit is reached
  canvas.addEventListener("wheel", (e) => { if (onPick) return; const z = Math.max(1, Math.min(1.5, zoom * (e.deltaY < 0 ? 1.1 : 1 / 1.1))); if (z === zoom) return; e.preventDefault(); zoom = z; draw(); }, { passive: false });
  // it also fires when the host leaves the page (its size becomes nothing), which ends the drawing
  const ro = new ResizeObserver(() => { if (host.isConnected) { seen = true; draw(); } else if (seen) stop(); }); ro.observe(host);
  const watch = new IntersectionObserver((es) => (visible = es[0].isIntersecting)); watch.observe(host);
  const pace = rig ? 50 : mesh.rotors.length ? 34 : 65;
  // a timer between the frames, so the page is not woken at the screen's own rate; at rest it only looks again now and then
  const app = doc.getElementById("app"), resting = () => doc.hidden || !visible || !host.offsetWidth || app?.dataset.visible === "false" || app?.dataset.bench === "on" || doc.querySelector(":modal");
  function tick(t) {
    if (stopped || still) return;
    const rest = resting(); if (!rest) draw(t);
    timer = setTimeout(() => { frame = requestAnimationFrame(tick); }, rest ? 400 : pace - 8);
  }
  function stop() { stopped = true; removeEventListener("cooler-face", again); clearTimeout(timer); cancelAnimationFrame(frame); ro.disconnect(); watch.disconnect(); if (gl) setTimeout(() => gl.getExtension("WEBGL_lose_context")?.loseContext(), 400); }   // after the next page is up: letting go of the card takes a moment
  // what is on the desk with it: some of "keyboard" and "mouse"; "bar" for a laptop with lights of its own beside the keys
  host.desk = (names) => { const now = names.join(); if (now === desk || stopped) return; desk = now; build(); draw(); };
  host.light = light; host.redraw = () => { if (still) draw(); }; tick(performance.now());
  return stop;
}

window.mzModel3d = model3d;
})();
