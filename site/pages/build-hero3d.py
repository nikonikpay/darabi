"""Puts the app's 3D tower (wwwroot/js/model3d.js) into the product page's banner. Run after either one changes.
The code goes in as a base64 data: script, so WordPress's text filters cannot rewrite its && and & (the page's rule)."""
import base64, pathlib, re

root = pathlib.Path(__file__).resolve().parents[2]
page = root / 'site/pages/mazesta-test.html'
js = (root / 'src/Mazesta.App/wwwroot/js/model3d.js').read_text(encoding='utf-8').replace('\r\n', '\n')

# the app's own imports: the page has no bridge and one label
js, a = re.subn(r'^import \{ t as word \} from "\./i18n\.js";$', 'const word = () => "مدل سه‌بعدی کامپیوتر؛ با کشیدن می‌چرخد";', js, flags=re.M)
js, b = re.subn(r'^const ramModules = .*$', 'const ramModules = async () => 0;', js, flags=re.M)
js, c = re.subn(r'^export ', '', js, flags=re.M)
# the pump screen (cooler-face.js, with the logo) goes in too, in its own scope: there is no cooler or app to ask here, so Mazesta's animation plays
def part(name):
    return re.sub(r'^export ', '', (root / 'src/Mazesta.App/wwwroot/js' / name).read_text(encoding='utf-8').replace('\r\n', '\n'), flags=re.M)

face = re.sub(r'^import .*\n', '', part('logo.js') + part('cooler-face.js'), flags=re.M)
js, d = re.subn(r'^import \{ face \} from "\./cooler-face\.js";$', lambda _: 'const face = (() => {\n' + face + 'return face;\n})();', js, flags=re.M)
js, e = re.subn(r'^import \{ call \} from "\./bridge\.js";$', 'const call = async () => { throw new Error("no app"); };', js, flags=re.M)
assert a == 1 and b == 1 and c == 2 and d == 1 and e == 1 and not re.search(r'^import |import\(', js, re.M), 'model3d.js changed: check the replacements'

glue = r'''
// The banner: the model in place of the flat drawing, which stays where WebGL2 is not there.
const root = document.getElementById("mzt"), host = document.getElementById("mzt-home");
// The site's cache plugin defers scripts and can run this one first, so it waits for the page's own drawing before replacing it.
const boot = (tries) => {
  if (!host.querySelector(".led")) { if (tries) setTimeout(boot, 100, tries - 1); return; }
  const TAGS = [["cpu", "CPU", "58,2,0", "°C", "l", 6], ["gpu", "GPU", "71,1,0", "°C", "l", 40], ["storage", "SSD", "41,0,0", "°C", "l", 74], ["ram", "RAM", "18.4,.2,1", "GB", "r", 6], ["fans", "FAN", "920,15,0", "RPM", "r", 74]];
  const NS = "http://www.w3.org/2000/svg", SVG = ["svg", "line", "circle"];
  const make = (tag, attrs, into) => { const e = SVG.includes(tag) ? document.createElementNS(NS, tag) : document.createElement(tag); for (const k in attrs) e.setAttribute(k, attrs[k]); into.append(e); return e; };
  host.textContent = ""; host.classList.add("m3d"); host.setAttribute("role", "group");
  const stage = make("div", { class: "stage" }, host), wires = make("svg", { class: "wires", "aria-hidden": "true" }, host);
  const tags = TAGS.map(([part, label, j, unit, side, top]) => {
    const tag = make("div", { class: "rd " + side, style: "top:" + top + "%" }, host);
    make("small", {}, tag).textContent = label;
    const value = make("b", {}, tag), v = make("span", { "data-j": j }, value); v.textContent = j.split(",")[0]; make("i", {}, value).textContent = unit;
    return { part, side, tag, line: make("line", {}, wires), dot: make("circle", { r: 3.5 }, wires) };
  });
  const place = (project) => { const box = host.getBoundingClientRect(); for (const t of tags) {
    const p = project(t.part), r = t.tag.getBoundingClientRect(); if (!p) continue;
    const x = p[0] * box.width, y = p[1] * box.height;
    t.line.setAttribute("x1", (t.side === "l" ? r.right : r.left) - box.left); t.line.setAttribute("y1", r.top + r.height / 2 - box.top); t.line.setAttribute("x2", x); t.line.setAttribute("y2", y);
    t.dot.setAttribute("cx", x); t.dot.setAttribute("cy", y); } };
  const hex = (h) => "#" + [0, 8, 4].map((n) => { const k = (n + h / 30) % 12; return Math.round(255 * (.52 - .48 * Math.max(-1, Math.min(k - 3, 9 - k, 1)))).toString(16).padStart(2, "0"); }).join("");
  const colors = (lane, s) => Array.from({ length: 32 }, (_, i) => hex((((i * 4 + lane * 29 - s * 45) % 360) + 360) % 360));
  const GO = { cpu: "mzt-rgb", radiator: "mzt-rgb", cable: "mzt-rgb", board: "mzt-check", ram: "mzt-spec", gpu: "mzt-gaming", storage: "mzt-drive", fans: "mzt-fans", keyboard: "mzt-manual", mouse: "mzt-manual" };
  host.nextElementSibling?.append(" روی هر قطعه‌ی مدل بزنید تا به توضیحش بروید.");
  model3d(stage, "pc", { modules: 4, colors, onFrame: place, onPick: (p) => document.getElementById(GO[p])?.scrollIntoView({ behavior: "smooth" }) });
  stage.desk(["keyboard", "mouse"]);
  stage.firstChild.style.touchAction = "pan-y";   // a finger moving up or down scrolls the page; sideways turns the model
};
if (root && host && document.createElement("canvas").getContext("webgl2", { failIfMajorPerformanceCaveat: true })) boot(200);
'''
src = base64.b64encode(('(() => {\n' + js + glue + '})();\n').encode()).decode()
tag = f'<script id="mzt-3d" src="data:text/javascript;base64,{src}"></script>'

html = page.read_text(encoding='utf-8').replace('\r\n', '\n')
css = ("/* the banner's 3D tower (build-hero3d.py) */\n"
       '#mzt .pc.m3d{aspect-ratio:1/.92;container-type:inline-size}\n'
       '#mzt .pc.m3d .stage{position:absolute;inset:0}\n'
       '#mzt .pc.m3d .wires{position:absolute;inset:0;width:100%;height:100%;pointer-events:none;animation:none}\n'
       '#mzt .pc.m3d .wires line{stroke:#969388;stroke-width:1;stroke-dasharray:3 4}#mzt .pc.m3d .wires circle{fill:#ffd400}\n'
       '#mzt .pc.m3d .rd{position:absolute;pointer-events:none;background:#1d1d1b;border:1px solid var(--rule);border-radius:12px;padding:6px 10px;min-width:78px;font-family:var(--lat);line-height:1.25;text-align:left}\n'
       '#mzt .pc.m3d .rd.l{left:0}#mzt .pc.m3d .rd.r{right:0}\n'
       '#mzt .pc.m3d .rd small{display:block;font-size:12px;color:var(--paper-2)}#mzt .pc.m3d .rd b{font-size:20px;color:var(--paper);font-variant-numeric:tabular-nums}#mzt .pc.m3d .rd i{font-style:normal;font-size:12px;margin-left:3px;color:var(--paper-2)}\n'
       '@container (max-width:420px){#mzt .pc.m3d .rd{min-width:58px;padding:4px 7px}#mzt .pc.m3d .rd b{font-size:15px}}\n')
anchor = '#mzt .home .note{text-align:center}\n'
if '#mzt .pc.m3d' not in html:
    html = html.replace(anchor, anchor + css, 1)
assert '#mzt .pc.m3d' in html
if 'id="mzt-3d"' in html:
    html = re.sub(r'<script id="mzt-3d"[^>]*></script>', lambda _: tag, html)
else:
    at = html.rindex('</script>') + len('</script>')
    html = html[:at] + '\n' + tag + html[at:]
page.write_text(html, encoding='utf-8', newline='\n')
print(len(html.encode()), 'bytes')
