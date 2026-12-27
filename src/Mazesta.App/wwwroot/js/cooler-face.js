// What stands on the screen of the pump in the 3D computer: the picture or GIF last put on the cooler from this app, the one being tried on the lighting page before it is sent, on a
// computer whose cooler takes no picture the one chosen for the 3D computer alone, or, with none of these, a small animation with Mazesta's logo. A picture the maker's own program put there is not known here: the cooler does not report it.
import { LOGO_VIEWBOX, LOGO_PATHS } from "./logo.js";
import { call } from "./bridge.js";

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

export const face = {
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
