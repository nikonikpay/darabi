"""Makes the home page's 3D art from the app's own model (wwwroot/js/model3d.js), so every picture has one camera and one light.

    python site/pages/build-home-art.py           # home3d.js (the live model) and img3d/*.webp (the stills)
    python site/pages/build-home-art.py psu cable # only those stills again

The stills are photographed by a headless Chrome or Edge. Shapes the app has no model of (monitor, power supply,
pen tablet, empty case, cable) are added here; the app's file is read, never written.
"""
import base64, io, pathlib, re, subprocess, sys, tempfile

from PIL import Image

here = pathlib.Path(__file__).resolve().parent
root = here.parents[1]


def part(name):
    return (root / "src/Mazesta.App/wwwroot/js" / name).read_text(encoding="utf-8").replace("\r\n", "\n")


EXTRA = r'''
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
'''


def bundle():
    """model3d.js as one plain script that defines window.mzModel3d: the app's imports replaced, the new shapes added."""
    js = part("model3d.js")
    js, a = re.subn(r'^import \{ t as word \} from "\./i18n\.js";$', 'const word = () => "مدل سه‌بعدی؛ با کشیدن می‌چرخد";', js, flags=re.M)
    js, b = re.subn(r"^const ramModules = .*$", "const ramModules = async () => 0;", js, flags=re.M)
    js, c = re.subn(r"^export ", "", js, flags=re.M)
    face = re.sub(r"^import .*\n", "", re.sub(r"^export ", "", part("logo.js") + part("cooler-face.js"), flags=re.M), flags=re.M)
    js, d = re.subn(r'^import \{ face \} from "\./cooler-face\.js";$', lambda _: "const face = (() => {\n" + face + "return face;\n})();", js, flags=re.M)
    js, e = re.subn(r'^import \{ call \} from "\./bridge\.js";$', 'const call = async () => { throw new Error("no app"); };', js, flags=re.M)
    js, f = re.subn(r"^(\s*)else board\(b\);$", r"\1else if (SHAPES[kind]) SHAPES[kind](b);" + "\n" + r"\1else board(b);", js, flags=re.M)
    js, g = re.subn(r"^// ——— printed pieces", lambda _: EXTRA + "\n// ——— printed pieces", js, flags=re.M)
    assert (a, b, c >= 1, d, e, f, g) == (1, 1, True, 1, 1, 1, 1) and not re.search(r"^import |import\(", js, re.M), f"model3d.js changed: check the replacements {(a, b, c, d, e, f, g)}"
    return "(() => {\n" + js + "\nwindow.mzModel3d = model3d;\n})();\n"


# name of the still: (model kind, width, height)
STILLS = {k: (k, 240, 240) for k in ("laptop", "cpu", "gpu", "board", "drive", "fan", "monitor", "psu", "tablet", "chassis", "cable", "ram")}
STILLS["pc"] = ("pc", 640, 720)
STILLS["tower"] = ("pc", 240, 240)


def photograph(js):
    browser = next((p for p in (r"C:\Program Files\Google\Chrome\Application\chrome.exe", r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe") if pathlib.Path(p).exists()), None)
    assert browser, "no Chrome or Edge to photograph the models with"
    out = here / "img3d"
    out.mkdir(exist_ok=True)
    src = base64.b64encode(js.encode()).decode()
    with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as tmp:
        for name, (kind, w, h) in STILLS.items():
            if len(sys.argv) > 1 and name not in sys.argv[1:]:
                continue
            page = pathlib.Path(tmp) / f"{name}.html"
            page.write_text(
                f'<!doctype html><html data-still data-theme="dark"><meta charset="utf-8"><body style="margin:0;background:transparent"><div id="h" style="width:{w}px;height:{h}px"></div>'
                f'<script src="data:text/javascript;base64,{src}"></script><script>mzModel3d(document.getElementById("h"), "{kind}", {{ modules: 4 }});</script></body></html>', encoding="utf-8")
            shot = pathlib.Path(tmp) / f"{name}.png"
            # Chrome's window has a smallest width, so it is made wider and the model at its left edge is cut out
            subprocess.run([browser, "--headless=new", "--hide-scrollbars", "--default-background-color=00000000", "--use-angle=swiftshader", "--enable-unsafe-swiftshader",
                            f"--user-data-dir={tmp}/profile", "--force-device-scale-factor=1", f"--window-size={max(w, 500)},{h}", "--virtual-time-budget=4000", f"--screenshot={shot}", page.as_uri()],
                           check=True, capture_output=True, timeout=180)
            im = Image.open(shot).convert("RGBA").crop((0, 0, w, h))
            assert im.getbbox() and im.getchannel("A").getextrema()[0] == 0, f"{name}: empty or not transparent"
            buf = io.BytesIO()
            im.save(buf, "WEBP", quality=86, method=6)
            (out / f"{name}.webp").write_bytes(buf.getvalue())
            print(f"{name}.webp {len(buf.getvalue()) // 1024} KB")


if __name__ == "__main__":
    code = bundle()
    (here / "home3d.js").write_text(code, encoding="utf-8", newline="\n")
    print("home3d.js", len(code.encode()) // 1024, "KB")
    photograph(code)
