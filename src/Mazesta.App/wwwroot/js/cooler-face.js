// What stands on the screen of the pump in the 3D computer: the picture or GIF last put on the cooler from this app, the one being tried on the lighting page before it is sent, or,
// with neither, a small animation with Mazesta's logo. A picture the maker's own program put there is not known here: the cooler does not report it.
import { LOGO_VIEWBOX, LOGO_PATHS } from "./logo.js";
import { call } from "./bridge.js";

const LONG = 360, KEY = "picture";   // the longer side the frames are kept at: the screen is small on the picture
const canvas = document.createElement("canvas"), g = canvas.getContext("2d"), logo = LOGO_PATHS.map((d) => new Path2D(d)), [, , LW, LH] = LOGO_VIEWBOX.split(" ").map(Number), TAU = Math.PI * 2;
let frames = null, round = 0, tried = null, fresh = true, last = "", stamp = 0, cooler = "", ready = null;
const size = (w, h) => { const k = LONG / Math.max(w, h); canvas.width = Math.round(w * k); canvas.height = Math.round(h * k); fresh = true; };
size(4, 3);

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

function standby(ms) {
  const W = canvas.width, H = canvas.height, s = ms / 1000, R = Math.min(W, H), cx = W / 2, cy = H / 2;
  g.setTransform(1, 0, 0, 1, 0, 0); g.globalAlpha = 1; g.fillStyle = "#07080b"; g.fillRect(0, 0, W, H);
  const warm = g.createRadialGradient(cx, cy, 0, cx, cy, R * .8), beat = .5 + .5 * Math.sin(s * 1.6); warm.addColorStop(0, `rgba(255,196,40,${.16 + .12 * beat})`); warm.addColorStop(1, "rgba(255,196,40,0)"); g.fillStyle = warm; g.fillRect(0, 0, W, H);
  // rings turning against each other
  g.lineCap = "round";
  for (const [r, n, arc, way, w, c] of [[.47, 3, .62, .5, 5, "#ffd533"], [.425, 5, .3, -.8, 2.5, "rgba(255,255,255,.55)"], [.385, 24, .06, .25, 6, "rgba(255,213,51,.5)"]]) { g.strokeStyle = c; g.lineWidth = w; for (let i = 0; i < n; i++) { const a = s * way + i * TAU / n; g.beginPath(); g.arc(cx, cy, R * r, a, a + arc * TAU / n * (n > 9 ? 6 : 1)); g.stroke(); } }
  // the liquid: two waves across the lower part
  for (const [k, c] of [[0, "rgba(255,190,40,.14)"], [1.9, "rgba(255,213,51,.22)"]]) { g.fillStyle = c; g.beginPath(); g.moveTo(0, H); for (let x = 0; x <= W; x += 6) g.lineTo(x, H * .8 + Math.sin(x / W * 7 + s * 1.5 + k) * H * .022 + Math.sin(x / W * 13 - s * 2.1 + k) * H * .012); g.lineTo(W, H); g.fill(); }
  // the logo, and a gleam that passes over it
  const k = R * .7 / LW, sweep = ((s * .42) % 1.6 - .3) * LW, shine = g.createLinearGradient(sweep - 330, 0, sweep + 330, 180); shine.addColorStop(0, "#ffd533"); shine.addColorStop(.5, "#ffffff"); shine.addColorStop(1, "#ffd533");
  g.setTransform(k, 0, 0, k, cx - LW * k / 2, cy - LH * k / 2); g.fillStyle = shine; for (const p of logo) g.fill(p);
}

export const face = {
  canvas,
  /// The cooler this computer has decides the screen's shape and whether the kept picture is its own; without one the logo plays on a wide screen.
  ready: () => ready ??= call("cooler.state").then(async (s) => {
    if (!s.found) return; cooler = s.name; size(s.width, s.height);
    const kept = await store("readonly", (o) => o.get(KEY)); if (kept?.cooler === cooler && !frames) show(await decode(kept.list));
  }).catch(() => { /* the logo plays */ }),
  /// Draws what is due at this moment; the number changes when the picture did.
  paint(ms) {
    let i = 0;
    if (!tried && frames && round > 0) { let at = ms % round; while (i < frames.length - 1 && at >= frames[i].delay) at -= frames[i++].delay; }
    const now = tried ? "tried" : frames ? `f${i}` : `s${Math.floor(ms / 70)}`; if (now === last && !fresh) return stamp;
    last = now; fresh = false; stamp++;
    if (!tried && !frames) standby(ms); else { g.setTransform(1, 0, 0, 1, 0, 0); g.globalAlpha = 1; g.drawImage(tried || frames[i].bitmap, 0, 0, canvas.width, canvas.height); }
    return stamp;
  },
  /// A picture being chosen (the page's own drawing of it, told again at each of its frames), not yet on the cooler; null: what is really there again.
  attempt(source) { if (source !== tried) last = ""; tried = source; told(); },
  /// The frames the cooler has just taken: [{ jpeg: Blob, delay }].
  async keep(list) { show(await decode(list)); await store("readwrite", (o) => o.put({ cooler, list }, KEY)).catch(() => { /* shown until the app closes */ }); },
  async clear() { show(null); await store("readwrite", (o) => o.delete(KEY)).catch(() => {}); },
};
